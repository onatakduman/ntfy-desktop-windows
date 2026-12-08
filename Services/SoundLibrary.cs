using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NtfyDesktop.Models;
using Windows.Storage;

namespace NtfyDesktop.Services;

/// <summary>
/// Imports and stores custom notification sounds in LocalState\Sounds. Toasts of a
/// packaged app can play audio from there through an ms-appdata URI, as long as it
/// is a format Windows plays and at most 30 seconds long.
/// </summary>
public static class SoundLibrary
{
    public const double MaxSeconds = 30;

    /// <summary>Audio formats Windows toasts can play.</summary>
    public static readonly string[] Extensions = { ".wav", ".mp3", ".m4a", ".aac", ".wma", ".flac" };

    private const string FolderName = "Sounds";

    public static string FolderPath => Path.Combine(ApplicationData.Current.LocalFolder.Path, FolderName);

    public static string FilePath(CustomSound sound) => Path.Combine(FolderPath, sound.FileName);

    /// <summary>The URI a toast uses to play the sound.</summary>
    public static Uri AudioUri(CustomSound sound) =>
        new($"ms-appdata:///local/{FolderName}/{Uri.EscapeDataString(sound.FileName)}");

    public static CustomSound? Find(string? key) =>
        key is not null && key.StartsWith(CustomSound.CustomSoundPrefix, StringComparison.Ordinal)
            ? App.Settings.CustomSounds.FirstOrDefault(s => s.Key == key)
            : null;

    /// <summary>
    /// Copies an audio file into the app's sound folder. Throws
    /// <see cref="SoundImportException"/> with a message for the user when the file
    /// isn't a supported audio file or is longer than 30 seconds.
    /// </summary>
    public static async Task<CustomSound> ImportAsync(StorageFile file)
    {
        var ext = Path.GetExtension(file.Name).ToLowerInvariant();
        if (!Extensions.Contains(ext))
        {
            throw new SoundImportException(Loc.S("Sound_ErrorUnreadable"));
        }

        TimeSpan duration;
        try
        {
            duration = (await file.Properties.GetMusicPropertiesAsync()).Duration;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Reading the sound's length failed: {ex.Message}");
            throw new SoundImportException(Loc.S("Sound_ErrorUnreadable"));
        }
        if (duration.TotalSeconds > MaxSeconds)
        {
            throw new SoundImportException(Loc.F("Sound_ErrorTooLong", (int)Math.Round(duration.TotalSeconds)));
        }

        var folder = await ApplicationData.Current.LocalFolder.CreateFolderAsync(
            FolderName, CreationCollisionOption.OpenIfExists);
        var sound = new CustomSound
        {
            Name = Path.GetFileNameWithoutExtension(file.Name),
        };
        sound.FileName = $"Notidesk-{sound.Id}{ext}";
        await file.CopyAsync(folder, sound.FileName, NameCollisionOption.ReplaceExisting);
        return sound;
    }

    public static void Delete(CustomSound sound)
    {
        try
        {
            var path = FilePath(sound);
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Deleting the sound failed: {ex.Message}");
        }
    }
}

public sealed class SoundImportException : Exception
{
    public SoundImportException(string message) : base(message)
    {
    }
}
