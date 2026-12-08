using System.Collections.Generic;

namespace NtfyDesktop.Models;

/// <summary>
/// Application-wide settings persisted to disk.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Saved server credentials, used as fallback auth (Settings &gt; Authentication).</summary>
    public List<ServerCredential> Credentials { get; set; } = new();

    /// <summary>Default server pre-filled when adding a subscription or publishing.</summary>
    public string DefaultServerUrl { get; set; } = "https://ntfy.sh";

    /// <summary>Raise Windows toast notifications for incoming messages.</summary>
    public bool NotificationsEnabled { get; set; } = true;

    /// <summary>Hide to the system tray instead of exiting when the window is closed.</summary>
    public bool MinimizeToTrayOnClose { get; set; } = true;

    /// <summary>Maximum number of messages retained in local history.</summary>
    public int MaxHistory { get; set; } = 1000;

    /// <summary>App theme: "Default", "Light", or "Dark".</summary>
    public string Theme { get; set; } = "Default";

    /// <summary>
    /// Toast sound key (see <c>NotificationService.Sounds</c>): "Default", "IM",
    /// "Mail", "Reminder", "SMS", "Alarm", "Call", "Silent", or "custom:&lt;id&gt;".
    /// </summary>
    public string NotificationSound { get; set; } = "Default";

    /// <summary>
    /// Sound key for high and urgent priority messages (4-5); null or empty uses
    /// <see cref="NotificationSound"/> ("Same as above").
    /// </summary>
    public string? HighPrioritySound { get; set; }

    /// <summary>Sounds the user added; their keys are "custom:&lt;id&gt;".</summary>
    public List<CustomSound> CustomSounds { get; set; } = new();

    /// <summary>The sound key to use for a message of this priority.</summary>
    public string SoundKeyForPriority(int priority) =>
        priority >= 4 && !string.IsNullOrEmpty(HighPrioritySound) ? HighPrioritySound : NotificationSound;

    /// <summary>Only raise a toast for messages with priority &gt;= this value (1-5).</summary>
    public int MinNotificationPriority { get; set; } = 1;

    /// <summary>
    /// UI language: null follows Windows, otherwise "en-US" or "tr-TR". Applied at
    /// startup (see Program), so a change takes effect after a restart.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// Message feed order: newest on top (default, like ntfy's web and Android apps)
    /// or oldest on top (chat style). Settings files without it get the default.
    /// </summary>
    public bool NewestFirst { get; set; } = true;
}
