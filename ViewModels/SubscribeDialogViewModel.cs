using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NtfyDesktop.Models;
using NtfyDesktop.Services;

namespace NtfyDesktop.ViewModels;

/// <summary>
/// Backs the "Subscribe to topic" dialog (also used to edit an existing
/// subscription). A single Server/Account picker lets the user choose ntfy.sh,
/// one of their saved accounts (server + auth), or "Use another server…" for a
/// custom server with manual authentication.
/// </summary>
public partial class SubscribeDialogViewModel : ObservableObject
{
    private const string PublicServer = "https://ntfy.sh";

    private static readonly System.Text.RegularExpressions.Regex ValidTopic =
        new("^[-_A-Za-z0-9]{1,64}$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private readonly SubscriptionManager _manager;
    private readonly Subscription? _editing;
    private readonly List<ServerCredential> _creds;

    public SubscribeDialogViewModel(Subscription? editing = null)
    {
        _manager = App.Subscriptions;
        _editing = editing;
        _creds = App.Settings?.Credentials?.ToList() ?? new List<ServerCredential>();

        // Picker: ntfy.sh, then each saved account, then "Use another server…".
        AccountOptions = new List<string> { "ntfy.sh" };
        foreach (var c in _creds)
        {
            AccountOptions.Add(c.DisplayName);
        }
        AccountOptions.Add(Loc.S("Subscribe_OtherServer"));

        IconChoices = new List<IconChoice> { new(null, null) };
        foreach (var (key, glyph) in TopicLook.Symbols)
        {
            IconChoices.Add(new IconChoice(key, glyph));
        }
        ColorChoices = new List<ColorChoice> { new(null) };
        foreach (var hex in TopicLook.Palette)
        {
            ColorChoices.Add(new ColorChoice(hex));
        }

        if (editing is not null)
        {
            Topic = editing.Topic;
            DisplayName = editing.Label ?? string.Empty;
            IsMuted = editing.IsMuted;
            SelectedIconIndex = Math.Max(0, IconChoices.FindIndex(c => c.Key == editing.Symbol));
            SelectedColorIndex = Math.Max(0, ColorChoices.FindIndex(c =>
                c.Hex is not null && string.Equals(c.Hex, editing.ColorHex, StringComparison.OrdinalIgnoreCase)));
            // Resolve which picker entry the existing subscription corresponds to.
            if (ServerCredential.SameServer(editing.ServerUrl, PublicServer) &&
                editing.AuthMode == AuthMode.None)
            {
                SelectedAccountIndex = 0;
            }
            else
            {
                var idx = _creds.FindIndex(c =>
                    ServerCredential.SameServer(c.ServerUrl, editing.ServerUrl));
                if (idx >= 0)
                {
                    SelectedAccountIndex = idx + 1;
                }
                else
                {
                    SelectedAccountIndex = OtherIndex;
                    ServerUrl = editing.ServerUrl;
                    AuthIndex = (int)editing.AuthMode;
                    Token = editing.Token;
                    Username = editing.Username;
                    Password = editing.Password;
                }
            }
        }
        else
        {
            // Default to the first saved account if there is one, else ntfy.sh.
            SelectedAccountIndex = _creds.Count > 0 ? 1 : 0;
        }
        UpdatePreview();
    }

    public bool IsEdit => _editing is not null;

    public string DialogTitle => Loc.S(IsEdit ? "Subscribe_EditTitle" : "Subscribe_Title");

    public string PrimaryButtonText => Loc.S(IsEdit ? "Common_Save" : "Subscribe_Button");

    // --- Name, mute and appearance ---

    /// <summary>Optional display name shown instead of the topic.</summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    /// <summary>The first letter, then each icon (<see cref="TopicLook.Symbols"/>).</summary>
    public List<IconChoice> IconChoices { get; }

    /// <summary>Automatic, then each palette colour.</summary>
    public List<ColorChoice> ColorChoices { get; }

    [ObservableProperty]
    public partial int SelectedIconIndex { get; set; }

    [ObservableProperty]
    public partial int SelectedColorIndex { get; set; }

    [ObservableProperty]
    public partial Microsoft.UI.Xaml.Media.Brush? PreviewBrush { get; set; }

    [ObservableProperty]
    public partial string PreviewLetter { get; set; } = "#";

    [ObservableProperty]
    public partial string PreviewGlyph { get; set; } = string.Empty;

    public bool ShowPreviewGlyph => PreviewGlyph.Length > 0;

    private string? SelectedSymbol =>
        SelectedIconIndex > 0 && SelectedIconIndex < IconChoices.Count ? IconChoices[SelectedIconIndex].Key : null;

    private string? SelectedColorHex =>
        SelectedColorIndex > 0 && SelectedColorIndex < ColorChoices.Count ? ColorChoices[SelectedColorIndex].Hex : null;

    partial void OnTopicChanged(string value) => UpdatePreview();

    partial void OnDisplayNameChanged(string value) => UpdatePreview();

    partial void OnSelectedIconIndexChanged(int value) => UpdatePreview();

    partial void OnSelectedColorIndexChanged(int value) => UpdatePreview();

    partial void OnPreviewGlyphChanged(string value) => OnPropertyChanged(nameof(ShowPreviewGlyph));

    /// <summary>Refreshes the avatar preview and the letter/automatic-colour choices.</summary>
    private void UpdatePreview()
    {
        if (IconChoices is null || ColorChoices is null)
        {
            return; // still constructing
        }
        var topic = (Topic ?? string.Empty).Trim();
        var name = string.IsNullOrWhiteSpace(DisplayName) ? topic : DisplayName.Trim();
        PreviewLetter = TopicLook.Letter(name);
        IconChoices[0].Letter = PreviewLetter;
        var autoHex = TopicLook.AutoHex(topic);
        ColorChoices[0].SetAuto(autoHex);
        PreviewGlyph = TopicLook.GlyphFor(SelectedSymbol) ?? string.Empty;
        PreviewBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(TopicLook.ParseHex(SelectedColorHex ?? autoHex));
    }

    /// <summary>Picker entries: "ntfy.sh", each saved account, "Use another server…".</summary>
    public List<string> AccountOptions { get; }

    /// <summary>Index of the "Use another server…" entry (last in the list).</summary>
    private int OtherIndex => _creds.Count + 1;

    [ObservableProperty]
    public partial string Topic { get; set; } = string.Empty;

    /// <summary>0 = ntfy.sh, 1..N = saved account, N+1 = use another server.</summary>
    [ObservableProperty]
    public partial int SelectedAccountIndex { get; set; }

    [ObservableProperty]
    public partial string ServerUrl { get; set; } = PublicServer;

    /// <summary>Manual auth mode (only for "Use another server…"): 0=None, 1=Token, 2=User/Pass.</summary>
    [ObservableProperty]
    public partial int AuthIndex { get; set; }

    [ObservableProperty]
    public partial string Token { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? ValidationError { get; set; }

    /// <summary>True only when "Use another server…" is selected.</summary>
    public bool IsOther => SelectedAccountIndex == OtherIndex;

    // The custom-server URL and manual auth fields only show for "Use another server…".
    public bool ShowServerField => IsOther;

    public bool ShowManualAuth => IsOther;

    public bool ShowTokenField => IsOther && AuthIndex == 1;

    public bool ShowUserPassFields => IsOther && AuthIndex == 2;

    public bool HasError => !string.IsNullOrWhiteSpace(ValidationError);

    partial void OnSelectedAccountIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsOther));
        OnPropertyChanged(nameof(ShowServerField));
        OnPropertyChanged(nameof(ShowManualAuth));
        OnPropertyChanged(nameof(ShowTokenField));
        OnPropertyChanged(nameof(ShowUserPassFields));
    }

    partial void OnAuthIndexChanged(int value)
    {
        OnPropertyChanged(nameof(ShowTokenField));
        OnPropertyChanged(nameof(ShowUserPassFields));
    }

    /// <summary>Fills the topic with a random, hard-to-guess name (like ntfy's GENERATE NAME).</summary>
    [RelayCommand]
    private void GenerateName()
    {
        const string alphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
        Span<char> chars = stackalloc char[12];
        for (var i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[Random.Shared.Next(alphabet.Length)];
        }
        Topic = new string(chars);
    }

    partial void OnValidationErrorChanged(string? value) => OnPropertyChanged(nameof(HasError));

    // Values resolved by Validate() and consumed by CommitAsync().
    private string _pendingServer = PublicServer;
    private string _pendingTopic = string.Empty;
    private AuthMode _pendingAuthMode;
    private string _pendingToken = string.Empty;
    private string _pendingUser = string.Empty;
    private string _pendingPass = string.Empty;

    /// <summary>
    /// Validates the form and prepares the values for <see cref="CommitAsync"/>.
    /// Returns true when valid (the dialog may close), false to keep it open. This
    /// is synchronous and does no sidebar/UI work while the dialog is on screen —
    /// the actual persistence/streaming runs in <see cref="CommitAsync"/> after close.
    /// </summary>
    public bool Validate()
    {
        var topic = (Topic ?? string.Empty).Trim();

        string server;
        var authMode = AuthMode.None;
        var token = string.Empty;
        var user = string.Empty;
        var pass = string.Empty;

        if (SelectedAccountIndex == 0)
        {
            server = PublicServer; // ntfy.sh, anonymous
        }
        else if (SelectedAccountIndex >= 1 && SelectedAccountIndex <= _creds.Count)
        {
            var cred = _creds[SelectedAccountIndex - 1];
            server = cred.ServerUrl.Trim();
            authMode = cred.AuthMode;
            token = cred.Token;
            user = cred.Username;
            pass = cred.Password;
        }
        else
        {
            server = (ServerUrl ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(server) ||
                (!server.StartsWith("http://") && !server.StartsWith("https://")))
            {
                ValidationError = Loc.S("Subscribe_ErrorServerUrl");
                return false;
            }
            authMode = (AuthMode)AuthIndex;
            token = Token ?? string.Empty;
            user = Username ?? string.Empty;
            pass = Password ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(topic))
        {
            ValidationError = Loc.S("Subscribe_ErrorTopicRequired");
            return false;
        }

        // ntfy only accepts these characters; anything else would leave the
        // subscription stuck in an error/reconnect loop.
        if (!ValidTopic.IsMatch(topic))
        {
            ValidationError = Loc.S("Subscribe_ErrorTopicChars");
            return false;
        }

        if (_manager.Subscriptions.Any(s =>
                s != _editing &&
                s.Topic == topic &&
                ServerCredential.SameServer(s.ServerUrl, server)))
        {
            ValidationError = Loc.S("Subscribe_ErrorDuplicate");
            return false;
        }

        _pendingServer = server;
        _pendingTopic = topic;
        _pendingAuthMode = authMode;
        _pendingToken = token;
        _pendingUser = user;
        _pendingPass = pass;
        return true;
    }

    /// <summary>
    /// Persists the subscription (or applies the edit) and starts streaming. Call
    /// only after <see cref="Validate"/> returned true AND the dialog has fully
    /// closed — mutating the sidebar while the dialog is dismissing crashes the
    /// compositor on software-rendered (GPU-less) machines.
    /// </summary>
    public async Task CommitAsync()
    {
        var label = (DisplayName ?? string.Empty).Trim();
        if (label.Length == 0 || label == _pendingTopic)
        {
            label = string.Empty;
        }

        if (_editing is { } existing)
        {
            var connectionChanged =
                existing.Topic != _pendingTopic ||
                !ServerCredential.SameServer(existing.ServerUrl, _pendingServer) ||
                existing.AuthMode != _pendingAuthMode ||
                existing.Token != _pendingToken ||
                existing.Username != _pendingUser ||
                existing.Password != _pendingPass;

            if (existing.Topic != _pendingTopic ||
                !ServerCredential.SameServer(existing.ServerUrl, _pendingServer))
            {
                // The resume marker belongs to the old topic/server.
                existing.LastMessageId = null;
                existing.LastMessageTime = 0;
            }
            existing.ServerUrl = _pendingServer;
            existing.Topic = _pendingTopic;
            existing.AuthMode = _pendingAuthMode;
            existing.Token = _pendingToken;
            existing.Username = _pendingUser;
            existing.Password = _pendingPass;
            existing.Label = label.Length == 0 ? null : label;
            existing.IsMuted = IsMuted;
            existing.Symbol = SelectedSymbol;
            existing.ColorHex = SelectedColorHex;

            // The feed's topic names and colours come from the subscription.
            App.Main.RefreshFeed();

            if (connectionChanged)
            {
                await _manager.ApplyEditAsync(existing);
            }
            else
            {
                // Name, mute and look don't affect the connection: keep streaming.
                await _manager.SaveSubscriptionsAsync();
            }
        }
        else
        {
            await _manager.AddSubscriptionAsync(new Subscription
            {
                ServerUrl = _pendingServer,
                Topic = _pendingTopic,
                AuthMode = _pendingAuthMode,
                Token = _pendingToken,
                Username = _pendingUser,
                Password = _pendingPass,
                Label = label.Length == 0 ? null : label,
                IsMuted = IsMuted,
                Symbol = SelectedSymbol,
                ColorHex = SelectedColorHex,
            });
        }
    }
}

/// <summary>An avatar icon choice: <see cref="Key"/> null is the first letter.</summary>
public partial class IconChoice : ObservableObject
{
    public IconChoice(string? key, string? glyph)
    {
        Key = key;
        Glyph = glyph ?? string.Empty;
    }

    public string? Key { get; }

    public string Glyph { get; }

    public bool IsLetter => Key is null;

    [ObservableProperty]
    public partial string Letter { get; set; } = "#";

    public string Name => Key is null ? Loc.S("Appearance_FirstLetter") : Key;
}

/// <summary>An avatar colour choice: <see cref="Hex"/> null is automatic.</summary>
public partial class ColorChoice : ObservableObject
{
    public ColorChoice(string? hex)
    {
        Hex = hex;
        Brush = new Microsoft.UI.Xaml.Media.SolidColorBrush(TopicLook.ParseHex(hex ?? TopicLook.AllColor));
    }

    public string? Hex { get; }

    public bool IsAuto => Hex is null;

    [ObservableProperty]
    public partial Microsoft.UI.Xaml.Media.Brush Brush { get; set; }

    public string Name => Hex is null ? Loc.S("Appearance_AutomaticColor") : Hex;

    public void SetAuto(string hex)
    {
        if (IsAuto)
        {
            Brush = new Microsoft.UI.Xaml.Media.SolidColorBrush(TopicLook.ParseHex(hex));
        }
    }
}
