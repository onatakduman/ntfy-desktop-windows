using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NtfyDesktop.Models;
using NtfyDesktop.Services;
using Windows.ApplicationModel;

namespace NtfyDesktop.ViewModels;

/// <summary>
/// Backs the Settings page. Edits the shared <see cref="AppSettings"/> and
/// persists changes immediately, applying theme/history changes live. Also
/// manages the subscribed-topics list and saved server credentials
/// (Authentication), mirroring the ntfy web settings.
/// </summary>
public partial class SettingsPageViewModel : ObservableObject
{
    private bool _loading;

    public SettingsPageViewModel()
    {
        _loading = true;
        var s = App.Settings;
        DefaultServerUrl = s.DefaultServerUrl;
        NotificationsEnabled = s.NotificationsEnabled;
        MinimizeToTrayOnClose = s.MinimizeToTrayOnClose;
        MaxHistory = s.MaxHistory;
        ThemeIndex = s.Theme switch
        {
            "Light" => 1,
            "Dark" => 2,
            _ => 0,
        };

        Credentials = new ObservableCollection<ServerCredential>(s.Credentials);
        CredServer = s.DefaultServerUrl;

        CustomSounds = new ObservableCollection<CustomSound>(s.CustomSounds);
        RebuildSoundLists();
        MinPriorityIndex = System.Math.Clamp(s.MinNotificationPriority - 1, 0, 4);
        MessageOrderIndex = s.NewestFirst ? 0 : 1;
        LanguageIndex = Math.Max(0, Array.IndexOf(LanguageCodes, s.Language ?? string.Empty));
        _startupLanguageIndex = LanguageIndex;
        _loading = false;

        RefreshNotificationPermission();
        _ = LoadStartupStateAsync();
        _ = LoadSupporterAsync();
    }

    // --- Windows notification permission ---

    /// <summary>Why Windows won't show our toasts, or null when it will.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotificationsBlocked))]
    public partial string? NotificationsBlockedMessage { get; set; }

    public bool IsNotificationsBlocked => NotificationsBlockedMessage is not null;

    /// <summary>
    /// Re-reads the Windows setting. Called when the page loads and whenever the window
    /// is activated, so the warning clears after the user returns from Windows Settings.
    /// </summary>
    public void RefreshNotificationPermission() =>
        NotificationsBlockedMessage = NotificationService.GetBlockedReason();

    // --- Support Notidesk (optional one-time Store add-on; nothing is locked) ---

    /// <summary>Card is shown when the add-on can be sold here or is already owned.</summary>
    [ObservableProperty]
    public partial bool ShowSupporterCard { get; set; }

    [ObservableProperty]
    public partial bool IsSupporter { get; set; }

    [ObservableProperty]
    public partial string SupporterButtonText { get; set; } = Loc.S("Supporter_Button");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PurchaseSupporterCommand))]
    public partial bool IsPurchasingSupporter { get; set; }

    [ObservableProperty]
    public partial string? SupporterError { get; set; }

    private async Task LoadSupporterAsync()
    {
        await App.Supporter.LoadAsync();
        ApplySupporterState();
    }

    private void ApplySupporterState()
    {
        var supporter = App.Supporter;
        IsSupporter = supporter.IsSupporter;
        ShowSupporterCard = supporter.IsSupporter || supporter.IsAvailable;
        SupporterButtonText = supporter.FormattedPrice is { } price
            ? Loc.F("Supporter_ButtonWithPrice", price)
            : Loc.S("Supporter_Button");
    }

    private bool CanPurchaseSupporter() => !IsPurchasingSupporter;

    [RelayCommand(CanExecute = nameof(CanPurchaseSupporter))]
    private async Task PurchaseSupporterAsync()
    {
        IsPurchasingSupporter = true;
        SupporterError = null;
        try
        {
            SupporterError = await App.Supporter.PurchaseAsync();
            ApplySupporterState();
        }
        finally
        {
            IsPurchasingSupporter = false;
        }
    }

    // --- Start with Windows (packaged StartupTask declared in Package.appxmanifest) ---

    private const string StartupTaskId = "NotideskStartup";

    /// <summary>Set while the toggle is being synced from the OS state (not a user change).</summary>
    private bool _syncingStartup;

    [ObservableProperty]
    public partial bool LaunchAtStartup { get; set; }

    /// <summary>False when Windows doesn't let the app change the setting itself.</summary>
    [ObservableProperty]
    public partial bool CanChangeLaunchAtStartup { get; set; }

    /// <summary>Explains why the toggle is off/locked (e.g. disabled in Task Manager).</summary>
    [ObservableProperty]
    public partial string? StartupStatusText { get; set; }

    private async Task LoadStartupStateAsync()
    {
        try
        {
            var task = await StartupTask.GetAsync(StartupTaskId);
            ShowStartupState(task.State);
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"StartupTask lookup failed: {ex.Message}");
            CanChangeLaunchAtStartup = false;
            StartupStatusText = Loc.S("Startup_NotAvailable");
        }
    }

    partial void OnLaunchAtStartupChanged(bool value)
    {
        if (!_syncingStartup)
        {
            _ = ApplyStartupAsync(value);
        }
    }

    private async Task ApplyStartupAsync(bool enable)
    {
        try
        {
            var task = await StartupTask.GetAsync(StartupTaskId);
            if (enable)
            {
                ShowStartupState(await task.RequestEnableAsync());
            }
            else
            {
                task.Disable();
                ShowStartupState(task.State);
            }
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"StartupTask change failed: {ex.Message}");
            await LoadStartupStateAsync();
        }
    }

    private void ShowStartupState(StartupTaskState state)
    {
        _syncingStartup = true;
        try
        {
            LaunchAtStartup = state is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy;
            CanChangeLaunchAtStartup = state is StartupTaskState.Enabled or StartupTaskState.Disabled;
            StartupStatusText = state switch
            {
                StartupTaskState.DisabledByUser =>
                    Loc.S("Startup_DisabledByUser"),
                StartupTaskState.DisabledByPolicy => Loc.S("Startup_DisabledByPolicy"),
                StartupTaskState.EnabledByPolicy => Loc.S("Startup_EnabledByPolicy"),
                _ => null,
            };
        }
        finally
        {
            _syncingStartup = false;
        }
    }

    // --- Notification sounds + minimum priority ---

    private readonly List<string> _soundKeys = new();

    /// <summary>Labels for the notification-sound dropdown (built-in, then custom sounds).</summary>
    public ObservableCollection<string> SoundLabels { get; } = new();

    /// <summary>The same list after "Same as above", for the high-priority dropdown.</summary>
    public ObservableCollection<string> HighSoundLabels { get; } = new();

    /// <summary>Index into <see cref="SoundLabels"/>.</summary>
    [ObservableProperty]
    public partial int NotificationSoundIndex { get; set; }

    /// <summary>Index into <see cref="HighSoundLabels"/>; 0 is "Same as above".</summary>
    [ObservableProperty]
    public partial int HighPrioritySoundIndex { get; set; }

    /// <summary>0..4 maps to minimum priority 1..5.</summary>
    [ObservableProperty]
    public partial int MinPriorityIndex { get; set; }

    public ObservableCollection<CustomSound> CustomSounds { get; }

    public bool HasCustomSounds => CustomSounds.Count > 0;

    /// <summary>Why the last "Add sound…" failed, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSoundError))]
    public partial string? SoundError { get; set; }

    public bool HasSoundError => !string.IsNullOrEmpty(SoundError);

    private bool _rebuildingSounds;

    /// <summary>Refills both sound dropdowns and re-selects the saved sounds.</summary>
    private void RebuildSoundLists()
    {
        _rebuildingSounds = true;
        try
        {
            var options = NotificationService.SoundOptions();
            _soundKeys.Clear();
            SoundLabels.Clear();
            HighSoundLabels.Clear();
            HighSoundLabels.Add(Loc.S("Sound_SameAsAbove"));
            foreach (var (key, label) in options)
            {
                _soundKeys.Add(key);
                SoundLabels.Add(label);
                HighSoundLabels.Add(label);
            }
            NotificationSoundIndex = Math.Max(0, IndexOfSoundKey(App.Settings.NotificationSound));
            HighPrioritySoundIndex = string.IsNullOrEmpty(App.Settings.HighPrioritySound)
                ? 0
                : IndexOfSoundKey(App.Settings.HighPrioritySound) + 1;
        }
        finally
        {
            _rebuildingSounds = false;
        }
        OnPropertyChanged(nameof(HasCustomSounds));
    }

    private int IndexOfSoundKey(string? key) =>
        _soundKeys.FindIndex(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

    partial void OnNotificationSoundIndexChanged(int value)
    {
        if (_rebuildingSounds || value < 0 || value >= _soundKeys.Count)
        {
            return;
        }
        App.Settings.NotificationSound = _soundKeys[value];
        Persist();
    }

    partial void OnHighPrioritySoundIndexChanged(int value)
    {
        if (_rebuildingSounds || value < 0 || value > _soundKeys.Count)
        {
            return;
        }
        App.Settings.HighPrioritySound = value == 0 ? null : _soundKeys[value - 1];
        Persist();
    }

    partial void OnMinPriorityIndexChanged(int value)
    {
        App.Settings.MinNotificationPriority = Math.Clamp(value, 0, 4) + 1;
        Persist();
    }

    [RelayCommand]
    private void PreviewSound()
    {
        if (NotificationSoundIndex >= 0 && NotificationSoundIndex < _soundKeys.Count)
        {
            App.Notifications.PreviewSound(_soundKeys[NotificationSoundIndex]);
        }
    }

    [RelayCommand]
    private void PreviewHighPrioritySound() =>
        App.Notifications.PreviewSound(App.Settings.SoundKeyForPriority(4));

    public void PreviewCustomSound(CustomSound sound) => App.Notifications.PreviewSound(sound.Key);

    /// <summary>Imports a picked audio file and offers it in both dropdowns.</summary>
    public async Task AddCustomSoundAsync(Windows.Storage.StorageFile file)
    {
        SoundError = null;
        try
        {
            var sound = await SoundLibrary.ImportAsync(file);
            App.Settings.CustomSounds.Add(sound);
            CustomSounds.Add(sound);
            RebuildSoundLists();
            Persist();
        }
        catch (SoundImportException ex)
        {
            SoundError = ex.Message;
        }
        catch (Exception ex)
        {
            SoundError = Loc.F("Sound_ErrorImport", ex.Message);
        }
    }

    /// <summary>Removes a custom sound; pickers that used it go back to their defaults.</summary>
    public void RemoveCustomSound(CustomSound sound)
    {
        var s = App.Settings;
        s.CustomSounds.RemoveAll(c => c.Id == sound.Id);
        CustomSounds.Remove(sound);
        if (s.NotificationSound == sound.Key)
        {
            s.NotificationSound = "Default";
        }
        if (s.HighPrioritySound == sound.Key)
        {
            s.HighPrioritySound = null;
        }
        SoundLibrary.Delete(sound);
        RebuildSoundLists();
        Persist();
    }

    // --- Language ---

    /// <summary>Language picker values: follow Windows, English, Turkish.</summary>
    private static readonly string[] LanguageCodes = { string.Empty, "en-US", "tr-TR" };

    /// <summary>The language this run of the app started with.</summary>
    private readonly int _startupLanguageIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LanguageRestartNeeded))]
    public partial int LanguageIndex { get; set; }

    /// <summary>True when the chosen language differs from the one the app started with.</summary>
    public bool LanguageRestartNeeded => LanguageIndex != _startupLanguageIndex;

    partial void OnLanguageIndexChanged(int value)
    {
        if (_loading || value < 0 || value >= LanguageCodes.Length)
        {
            return;
        }
        App.Settings.Language = value == 0 ? null : LanguageCodes[value];
        Persist();
    }

    [RelayCommand]
    private void RestartNow() => App.RestartApplication();

    /// <summary>The subscribed topics, shown as a management list.</summary>
    public ObservableCollection<Subscription> Subscriptions => App.Subscriptions.Subscriptions;

    public bool HasSubscriptions => Subscriptions.Count > 0;

    // --- Authentication (saved server credentials) ---

    public ObservableCollection<ServerCredential> Credentials { get; }

    public bool HasCredentials => Credentials.Count > 0;

    [ObservableProperty]
    public partial bool IsAddingCredential { get; set; }

    [ObservableProperty]
    public partial string CredServer { get; set; } = "https://ntfy.sh";

    /// <summary>0 = Access token, 1 = Username/Password.</summary>
    [ObservableProperty]
    public partial int CredAuthIndex { get; set; } = 1;

    [ObservableProperty]
    public partial string CredToken { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CredUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CredPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? CredError { get; set; }

    /// <summary>The credential currently being edited (null when adding a new one).</summary>
    private ServerCredential? _editingCredential;

    public string CredFormTitle => Loc.S(_editingCredential is null ? "Credential_AddTitle" : "Credential_EditTitle");

    public bool ShowCredToken => CredAuthIndex == 0;

    public bool ShowCredUserPass => CredAuthIndex == 1;

    public bool HasCredError => !string.IsNullOrWhiteSpace(CredError);

    partial void OnCredAuthIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ShowCredToken));
        OnPropertyChanged(nameof(ShowCredUserPass));
    }

    partial void OnCredErrorChanged(string? value) => OnPropertyChanged(nameof(HasCredError));

    [RelayCommand]
    private void BeginAddCredential()
    {
        _editingCredential = null;
        CredServer = string.IsNullOrWhiteSpace(DefaultServerUrl) ? "https://ntfy.sh" : DefaultServerUrl;
        CredAuthIndex = 1;
        CredToken = string.Empty;
        CredUsername = string.Empty;
        CredPassword = string.Empty;
        CredError = null;
        OnPropertyChanged(nameof(CredFormTitle));
        IsAddingCredential = true;
    }

    [RelayCommand]
    private void EditCredential(ServerCredential? cred)
    {
        if (cred is null)
        {
            return;
        }
        _editingCredential = cred;
        CredServer = cred.ServerUrl;
        CredAuthIndex = cred.AuthMode == AuthMode.Token ? 0 : 1;
        CredToken = cred.Token;
        CredUsername = cred.Username;
        CredPassword = cred.Password;
        CredError = null;
        OnPropertyChanged(nameof(CredFormTitle));
        IsAddingCredential = true;
    }

    [RelayCommand]
    private void CancelAddCredential()
    {
        IsAddingCredential = false;
        CredError = null;
    }

    /// <summary>
    /// Validates the credential form (synchronous, no list mutation). Pairs with
    /// <see cref="CommitCredential"/> so the dialog only mutates the bound list after
    /// it has closed — mutating during the dialog dismiss crashes the WARP compositor.
    /// </summary>
    public bool ValidateCredential()
    {
        var server = (CredServer ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(server) ||
            (!server.StartsWith("http://") && !server.StartsWith("https://")))
        {
            CredError = Loc.S("Subscribe_ErrorServerUrl");
            return false;
        }

        var mode = CredAuthIndex == 0 ? AuthMode.Token : AuthMode.UsernamePassword;
        if (mode == AuthMode.Token && string.IsNullOrWhiteSpace(CredToken))
        {
            CredError = Loc.S("Credential_ErrorToken");
            return false;
        }
        if (mode == AuthMode.UsernamePassword && string.IsNullOrWhiteSpace(CredUsername))
        {
            CredError = Loc.S("Credential_ErrorUsername");
            return false;
        }
        CredError = null;
        return true;
    }

    /// <summary>Persists the validated credential. Call only after the dialog closed.</summary>
    public void CommitCredential()
    {
        var server = (CredServer ?? string.Empty).Trim();
        var mode = CredAuthIndex == 0 ? AuthMode.Token : AuthMode.UsernamePassword;

        if (_editingCredential is { } existing)
        {
            existing.ServerUrl = server;
            existing.AuthMode = mode;
            existing.Token = CredToken ?? string.Empty;
            existing.Username = CredUsername ?? string.Empty;
            existing.Password = CredPassword ?? string.Empty;

            var idx = Credentials.IndexOf(existing);
            if (idx >= 0)
            {
                Credentials[idx] = existing;
            }
            _editingCredential = null;
        }
        else
        {
            var cred = new ServerCredential
            {
                ServerUrl = server,
                AuthMode = mode,
                Token = CredToken ?? string.Empty,
                Username = CredUsername ?? string.Empty,
                Password = CredPassword ?? string.Empty,
            };
            Credentials.Add(cred);
            App.Settings.Credentials.Add(cred);
        }

        OnPropertyChanged(nameof(HasCredentials));
        IsAddingCredential = false;
        Persist();
    }

    [RelayCommand]
    private void SaveCredential()
    {
        var server = (CredServer ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(server) ||
            (!server.StartsWith("http://") && !server.StartsWith("https://")))
        {
            CredError = Loc.S("Subscribe_ErrorServerUrl");
            return;
        }

        var mode = CredAuthIndex == 0 ? AuthMode.Token : AuthMode.UsernamePassword;
        if (mode == AuthMode.Token && string.IsNullOrWhiteSpace(CredToken))
        {
            CredError = Loc.S("Credential_ErrorToken");
            return;
        }
        if (mode == AuthMode.UsernamePassword && string.IsNullOrWhiteSpace(CredUsername))
        {
            CredError = Loc.S("Credential_ErrorUsername");
            return;
        }

        if (_editingCredential is { } existing)
        {
            existing.ServerUrl = server;
            existing.AuthMode = mode;
            existing.Token = CredToken ?? string.Empty;
            existing.Username = CredUsername ?? string.Empty;
            existing.Password = CredPassword ?? string.Empty;

            // Refresh the bound row in place.
            var idx = Credentials.IndexOf(existing);
            if (idx >= 0)
            {
                Credentials[idx] = existing;
            }
            _editingCredential = null;
        }
        else
        {
            var cred = new ServerCredential
            {
                ServerUrl = server,
                AuthMode = mode,
                Token = CredToken ?? string.Empty,
                Username = CredUsername ?? string.Empty,
                Password = CredPassword ?? string.Empty,
            };
            Credentials.Add(cred);
            App.Settings.Credentials.Add(cred);
        }

        OnPropertyChanged(nameof(HasCredentials));
        IsAddingCredential = false;
        Persist();
    }

    [RelayCommand]
    private void RemoveCredential(ServerCredential? cred)
    {
        if (cred is null)
        {
            return;
        }
        Credentials.Remove(cred);
        App.Settings.Credentials.RemoveAll(c => c.Id == cred.Id);
        OnPropertyChanged(nameof(HasCredentials));
        Persist();
    }

    [RelayCommand]
    private async Task Unsubscribe(Subscription? sub)
    {
        if (sub is null)
        {
            return;
        }
        App.Subscriptions.ClearMessagesForTopic(sub.ServerUrl, sub.Topic);
        await App.Subscriptions.RemoveSubscriptionAsync(sub);
        OnPropertyChanged(nameof(HasSubscriptions));
    }

    [ObservableProperty]
    public partial string DefaultServerUrl { get; set; } = "https://ntfy.sh";

    [ObservableProperty]
    public partial bool NotificationsEnabled { get; set; } = true;

    [ObservableProperty]
    public partial bool MinimizeToTrayOnClose { get; set; } = true;

    /// <summary>
    /// Bound to the NumberBox (which works in doubles). Coerced to an int when
    /// applied to settings.
    /// </summary>
    [ObservableProperty]
    public partial double MaxHistory { get; set; } = 1000;

    /// <summary>0 = System default, 1 = Light, 2 = Dark.</summary>
    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    public string AppVersion
    {
        get
        {
            try
            {
                var v = Package.Current.Id.Version;
                return $"Notidesk {v.Major}.{v.Minor}.{v.Build}";
            }
            catch (System.Exception)
            {
                return "Notidesk";
            }
        }
    }

    partial void OnDefaultServerUrlChanged(string value)
    {
        App.Settings.DefaultServerUrl = string.IsNullOrWhiteSpace(value) ? "https://ntfy.sh" : value.Trim();
        Persist();
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        App.Settings.NotificationsEnabled = value;
        Persist();
    }

    partial void OnMinimizeToTrayOnCloseChanged(bool value)
    {
        App.Settings.MinimizeToTrayOnClose = value;
        Persist();
    }

    partial void OnMaxHistoryChanged(double value)
    {
        // NumberBox can briefly report NaN while the user is editing.
        var clamped = double.IsNaN(value) ? 50 : (int)value;
        if (clamped < 50)
        {
            clamped = 50;
        }
        App.Settings.MaxHistory = clamped;
        App.Subscriptions.UpdateMaxHistory(clamped);
        Persist();
    }

    /// <summary>0 = Newest on top (default), 1 = Oldest on top.</summary>
    [ObservableProperty]
    public partial int MessageOrderIndex { get; set; }

    partial void OnMessageOrderIndexChanged(int value)
    {
        if (_loading || value < 0)
        {
            return;
        }
        App.Settings.NewestFirst = value == 0;
        App.Main.ApplyMessageOrder();
        Persist();
    }

    partial void OnThemeIndexChanged(int value)
    {
        var theme = value switch
        {
            1 => "Light",
            2 => "Dark",
            _ => "Default",
        };
        App.Settings.Theme = theme;
        (App.Window as MainWindow)?.ApplyTheme(theme);
        Persist();
    }

    private void Persist()
    {
        if (_loading)
        {
            return;
        }
        _ = App.Persistence.SaveSettingsAsync(App.Settings);
    }
}
