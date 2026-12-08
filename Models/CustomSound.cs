using System;
using System.Text.Json.Serialization;

namespace NtfyDesktop.Models;

/// <summary>A sound the user added (Settings › Notifications › Add sound…).</summary>
public sealed class CustomSound
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Shown in the sound pickers: the original file name without extension.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>File name in the app's LocalState\Sounds folder.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Settings key used by the sound pickers.</summary>
    [JsonIgnore]
    public string Key => CustomSoundPrefix + Id;

    public const string CustomSoundPrefix = "custom:";
}
