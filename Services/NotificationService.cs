using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using NtfyDesktop.Models;

namespace NtfyDesktop.Services;

/// <summary>
/// Raises native Windows toast notifications (Windows App SDK
/// <see cref="AppNotificationManager"/>) for incoming ntfy messages, applies the
/// configured toast sound, renders icon/image/action buttons, and routes
/// notification activation (clicking a toast or its action buttons).
/// </summary>
public sealed class NotificationService
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);

    private const uint SND_ASYNC = 0x0001;
    private const uint SND_FILENAME = 0x00020000;
    private const uint SND_NODEFAULT = 0x0002;

    private const string ActionArg = "action";
    private const string MessageArg = "msg";

    private bool _registered;

    /// <summary>
    /// The selectable toast sounds: key -&gt; (display label, ms-winsoundevent,
    /// looping, preview .wav filename under %WINDIR%\Media). Order matters for
    /// the Settings dropdown.
    /// </summary>
    public static readonly IReadOnlyList<(string Key, string Label, string? SoundEvent, bool Loop, string? Wav)> Sounds =
        new List<(string, string, string?, bool, string?)>
        {
            ("Default", "Default", "ms-winsoundevent:Notification.Default", false, "Windows Notify System Generic.wav"),
            ("IM", "Instant message", "ms-winsoundevent:Notification.IM", false, "Windows Notify Messaging.wav"),
            ("Mail", "Mail", "ms-winsoundevent:Notification.Mail", false, "Windows Notify Email.wav"),
            ("Reminder", "Reminder", "ms-winsoundevent:Notification.Reminder", false, "Windows Notify Calendar.wav"),
            ("SMS", "SMS", "ms-winsoundevent:Notification.SMS", false, "Windows Notify Messaging.wav"),
            ("Alarm", "Alarm (looping)", "ms-winsoundevent:Notification.Looping.Alarm", true, "Alarm01.wav"),
            ("Call", "Call (looping)", "ms-winsoundevent:Notification.Looping.Call", true, "Ring01.wav"),
            ("Silent", "Silent", null, false, null),
        };

    /// <summary>
    /// Registers the notification manager and wires activation handling. Call
    /// once during app startup before any toast is shown.
    /// </summary>
    public void Register()
    {
        if (_registered)
        {
            return;
        }

        try
        {
            var manager = AppNotificationManager.Default;
            manager.NotificationInvoked += OnNotificationInvoked;
            manager.Register();
            _registered = true;
        }
        catch (Exception ex)
        {
            // Don't let a notification-platform hiccup crash startup; toasts will
            // simply be unavailable for this session.
            Debug.WriteLine($"AppNotification registration failed: {ex.Message}");
        }
    }

    /// <summary>True if the notification manager registered successfully.</summary>
    public bool IsRegistered => _registered;

    public void Unregister()
    {
        if (_registered)
        {
            AppNotificationManager.Default.Unregister();
            _registered = false;
        }
    }

    /// <summary>
    /// Builds and shows a toast for the given message, applying the configured
    /// sound, priority emphasis, icon/image, and action buttons.
    /// </summary>
    public async Task ShowAsync(NtfyMessage message)
    {
        if (!_registered)
        {
            return;
        }

        try
        {
            var title = message.GetEmojiPrefix() + message.DisplayTitle;

            var builder = new AppNotificationBuilder()
                .AddText(title)
                .AddText(string.IsNullOrWhiteSpace(message.DisplayBody)
                    ? message.Topic
                    : message.DisplayBody);

            if (message.HasTags)
            {
                builder.AddText(message.TagsDisplay);
            }

            // Icon as the app-logo override; image attachments as an inline image.
            // Only web images: these URLs come from whoever published the message.
            if (await ToastImageAsync(message, message.IconUri) is { } icon)
            {
                builder.SetAppLogoOverride(icon, AppNotificationImageCrop.Circle);
            }
            if (message.HasImageAttachment && await ToastImageAsync(message, message.AttachmentUri) is { } image)
            {
                builder.SetInlineImage(image);
            }

            // Action buttons. "view" opens its URL straight from the toast; "http" and
            // "copy" come back to the app (OnNotificationInvoked) with the message ID and
            // action index, and run there. ntfy allows at most 3 actions per message.
            var count = 0;
            if (message.HasActions)
            {
                for (var i = 0; i < message.Actions!.Count && count < 3; i++)
                {
                    var action = message.Actions[i];
                    var label = string.IsNullOrWhiteSpace(action.Label) ? "Open" : action.Label!;
                    switch (action.Action?.Trim().ToLowerInvariant())
                    {
                        case "view" when UrlLauncher.ToSafeUri(action.Url) is { } aUri:
                            builder.AddButton(new AppNotificationButton(label).SetInvokeUri(aUri));
                            count++;
                            break;
                        case "http" or "copy" when !string.IsNullOrEmpty(message.Id):
                            builder.AddButton(new AppNotificationButton(label)
                                .AddArgument(ActionArg, i.ToString(CultureInfo.InvariantCulture))
                                .AddArgument(MessageArg, message.Id));
                            count++;
                            break;
                    }
                }
            }

            ApplyUrgency(builder, message.Priority, hasButtons: count > 0);

            ApplyAudio(builder, App.Settings.SoundKeyForPriority(message.Priority));

            if (message.HasClick)
            {
                builder.AddArgument("click", message.Click);
            }
            builder.AddArgument("topic", message.Topic);

            var notification = builder.BuildNotification();

            // Lets an action with "clear" remove this toast from Action Center.
            if (!string.IsNullOrEmpty(message.Id) && message.Id.Length <= 64)
            {
                notification.Tag = message.Id;
            }

            if (message.Priority <= 2)
            {
                notification.Expiration = DateTimeOffset.Now.AddHours(8);
            }
            else if (message.Priority >= 4)
            {
                // High and max priority: shown ahead of other toasts in Action Center.
                notification.Priority = AppNotificationPriority.High;
            }

            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Show notification failed: {ex.Message}");
        }
    }

    /// <summary>Largest image Windows shows in a toast.</summary>
    private const long MaxToastImageBytes = 3 * 1024 * 1024;

    private const string ToastImageFolder = "ToastImages";

    /// <summary>
    /// The image URI to put in a toast, or null. Public images are fetched by Windows
    /// itself (needs the internetClient capability). Images on the message's own
    /// protected server are downloaded here with the subscription's credentials, which
    /// Windows can't send, and handed over as a local file.
    /// </summary>
    private static async Task<Uri?> ToastImageAsync(NtfyMessage message, Uri? uri)
    {
        if (uri is null || !UrlLauncher.IsWeb(uri))
        {
            return null;
        }

        var auth = App.Subscriptions.GetImageAuthorization(message.ServerUrl, message.Topic, uri);
        if (auth is null)
        {
            return uri;
        }

        try
        {
            // Don't hold the toast back long for a slow image.
            using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
            var bytes = await ImageLoader.DownloadAsync(uri, auth, MaxToastImageBytes, timeout.Token);
            if (bytes is null)
            {
                return null;
            }

            var folder = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, ToastImageFolder);
            Directory.CreateDirectory(folder);
            DeleteOldToastImages(folder);

            var hash = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(uri.AbsoluteUri)))[..32];
            var ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp"))
            {
                ext = ".png"; // Windows reads the actual format from the content
            }
            var name = hash + ext;
            await File.WriteAllBytesAsync(Path.Combine(folder, name), bytes);
            return new Uri($"ms-appdata:///local/{ToastImageFolder}/{name}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Toast image failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>Toast images are only needed while the toast is around; drop day-old ones.</summary>
    private static void DeleteOldToastImages(string folder)
    {
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (File.GetLastWriteTimeUtc(file) < cutoff)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Cleaning toast images failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Max priority (5) uses the urgent scenario, which breaks through Do Not Disturb.
    /// Windows only supports it on newer builds and throws on older ones, which used to
    /// lose the whole toast; there it falls back to a reminder (stays on screen until
    /// dismissed, but only when the toast has a button to dismiss it with) or a normal
    /// toast.
    /// </summary>
    private static void ApplyUrgency(AppNotificationBuilder builder, int priority, bool hasButtons)
    {
        if (priority < 5)
        {
            return;
        }

        var urgentSupported = false;
        try
        {
            urgentSupported = AppNotificationBuilder.IsUrgentScenarioSupported();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"IsUrgentScenarioSupported failed: {ex.Message}");
        }

        if (urgentSupported)
        {
            builder.SetScenario(AppNotificationScenario.Urgent);
        }
        else if (hasButtons)
        {
            builder.SetScenario(AppNotificationScenario.Reminder);
        }
    }

    /// <summary>
    /// Whether Windows lets this app show toasts. Turned off per app or globally in
    /// Settings → System → Notifications, or by group policy; messages still arrive
    /// but toasts are silently dropped.
    /// </summary>
    public static AppNotificationSetting GetSetting()
    {
        try
        {
            return AppNotificationManager.Default.Setting;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Reading the notification setting failed: {ex.Message}");
            return AppNotificationSetting.Enabled; // unknown: don't show a false warning
        }
    }

    /// <summary>A user-facing explanation when toasts are blocked, or null when they're allowed.</summary>
    public static string? GetBlockedReason() => GetSetting() switch
    {
        AppNotificationSetting.Enabled => null,
        AppNotificationSetting.DisabledForApplication =>
            "Notifications for Notidesk are turned off in Windows Settings. Messages still arrive here, but no toasts appear.",
        AppNotificationSetting.DisabledForUser =>
            "All notifications are turned off in Windows Settings. Messages still arrive here, but no toasts appear.",
        AppNotificationSetting.DisabledByGroupPolicy =>
            "Notifications are turned off by your organization's policy. Messages still arrive here, but no toasts appear.",
        _ => "Windows can't show notifications for Notidesk right now. Messages still arrive here.",
    };

    /// <summary>
    /// Every sound the pickers offer, in order: the built-in Windows sounds, then the
    /// user's custom sounds.
    /// </summary>
    public static List<(string Key, string Label)> SoundOptions()
    {
        var list = Sounds.Select(x => (x.Key, Loc.S("Sound_" + x.Key))).ToList();
        foreach (var custom in App.Settings.CustomSounds)
        {
            list.Add((custom.Key, custom.Name));
        }
        return list;
    }

    private static void ApplyAudio(AppNotificationBuilder builder, string? soundKey)
    {
        if (SoundLibrary.Find(soundKey) is { } custom && File.Exists(SoundLibrary.FilePath(custom)))
        {
            try
            {
                builder.SetAudioUri(SoundLibrary.AudioUri(custom), AppNotificationAudioLooping.None);
                return;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"SetAudio (custom) failed: {ex.Message}");
            }
        }

        var entry = Sounds.FirstOrDefaultByKey(soundKey);
        if (entry.SoundEvent is null)
        {
            builder.MuteAudio();
            return;
        }
        try
        {
            builder.SetAudioUri(
                new Uri(entry.SoundEvent),
                entry.Loop ? AppNotificationAudioLooping.Loop : AppNotificationAudioLooping.None);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"SetAudio failed: {ex.Message}");
        }
    }

    private Windows.Media.Playback.MediaPlayer? _previewPlayer;

    /// <summary>Plays a sound key once (used by the Settings ▶ buttons).</summary>
    public void PreviewSound(string? soundKey)
    {
        if (SoundLibrary.Find(soundKey) is { } custom)
        {
            try
            {
                var path = SoundLibrary.FilePath(custom);
                if (File.Exists(path))
                {
                    _previewPlayer ??= new Windows.Media.Playback.MediaPlayer();
                    _previewPlayer.Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(path));
                    _previewPlayer.Play();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"PreviewSound (custom) failed: {ex.Message}");
            }
            return;
        }

        var entry = Sounds.FirstOrDefaultByKey(soundKey);
        if (string.IsNullOrEmpty(entry.Wav))
        {
            return;
        }
        try
        {
            var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var path = Path.Combine(windir, "Media", entry.Wav);
            if (File.Exists(path))
            {
                PlaySound(path, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"PreviewSound failed: {ex.Message}");
        }
    }

    private void OnNotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) =>
        HandleActivation(args);

    /// <summary>True when the toast activation came from an "http"/"copy" button (no window needed).</summary>
    public static bool IsActionButton(AppNotificationActivatedEventArgs args) =>
        args.Arguments.ContainsKey(ActionArg) && args.Arguments.ContainsKey(MessageArg);

    /// <summary>
    /// Handles a click on one of our toasts: a body click brings the window to the
    /// front and opens the message's click URL; an "http"/"copy" button runs that
    /// action without showing the window. Called for clicks while the app is running
    /// (<see cref="AppNotificationManager.NotificationInvoked"/>) and, from
    /// <c>App.OnLaunched</c>, when the click is what started the app.
    /// </summary>
    public void HandleActivation(AppNotificationActivatedEventArgs args)
    {
        if (IsActionButton(args))
        {
            var messageId = args.Arguments[MessageArg];
            var index = args.Arguments[ActionArg];
            App.DispatcherQueue?.TryEnqueue(() => RunToastAction(messageId, index));
            return;
        }

        // Bring the app to the foreground on any toast body click.
        App.DispatcherQueue?.TryEnqueue(() => App.ShowMainWindow());

        if (args.Arguments.TryGetValue("click", out var url) && !string.IsNullOrWhiteSpace(url))
        {
            UrlLauncher.Open(url);
        }
    }

    /// <summary>Runs a toast's "http"/"copy" button. UI thread.</summary>
    private static async void RunToastAction(string messageId, string index)
    {
        try
        {
            // The action's details (URL, headers, body) are looked up in history rather
            // than carried in the toast, so header secrets never land in Action Center.
            var message = App.Subscriptions.Messages.FirstOrDefault(m => m.Id == messageId);
            if (message?.Actions is not { } actions ||
                !int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ||
                i < 0 || i >= actions.Count)
            {
                Debug.WriteLine($"Toast action {index} of message {messageId} not found");
                return;
            }
            await ActionRunner.RunAsync(message, actions[i]);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Toast action failed: {ex.Message}");
        }
    }

    /// <summary>Removes a message's toast from Action Center (ntfy "clear").</summary>
    public async Task RemoveAsync(string messageId)
    {
        if (!_registered || string.IsNullOrEmpty(messageId))
        {
            return;
        }
        try
        {
            await AppNotificationManager.Default.RemoveByTagAsync(messageId);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Removing toast failed: {ex.Message}");
        }
    }

    /// <summary>A plain, silent informational toast (e.g. an action that failed).</summary>
    public void ShowInfo(string title, string text)
    {
        if (!_registered)
        {
            return;
        }
        try
        {
            var notification = new AppNotificationBuilder()
                .AddText(title)
                .AddText(text)
                .MuteAudio()
                .BuildNotification();
            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Show info toast failed: {ex.Message}");
        }
    }
}

internal static class SoundExtensions
{
    public static (string Key, string Label, string? SoundEvent, bool Loop, string? Wav) FirstOrDefaultByKey(
        this IReadOnlyList<(string Key, string Label, string? SoundEvent, bool Loop, string? Wav)> sounds, string? key)
    {
        foreach (var s in sounds)
        {
            if (string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return s;
            }
        }
        return sounds[0]; // Default
    }
}
