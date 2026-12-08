using System;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using NtfyDesktop.Services;
using Windows.Storage.Streams;

namespace NtfyDesktop.Views;

/// <summary>
/// Static helpers for <c>x:Bind</c> function bindings, avoiding IValueConverter
/// per the project's XAML conventions.
/// </summary>
public static class XamlHelpers
{
    public static Visibility BoolToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility InvertBoolToVisibility(bool value) =>
        value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility StringToVisibility(string? value) =>
        string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;

    public static bool Negate(bool value) => !value;

    public static bool StringToBool(string? value) => !string.IsNullOrWhiteSpace(value);

    public static Visibility CountToVisibility(int count) =>
        count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility CountToInvertVisibility(int count) =>
        count > 0 ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Visible only when there are no subscriptions at all.</summary>
    public static Visibility NoSubsVisibility(bool hasSubscriptions) =>
        hasSubscriptions ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Visible when subscriptions exist but the selected topic has no messages.</summary>
    public static Visibility EmptyTopicVisibility(bool hasSubscriptions, bool hasMessages) =>
        hasSubscriptions && !hasMessages ? Visibility.Visible : Visibility.Collapsed;

    //  = Mute glyph,  = Volume glyph (Segoe Fluent Icons).
    public static string MuteGlyph(bool isMuted) => isMuted ? "" : "";

    // Muting only silences toasts; the topic keeps streaming and recording history.
    public static string MuteTooltip(bool isMuted) =>
        isMuted ? "Unmute notifications" : "Mute notifications";

    public static InfoBarSeverity ErrorToSeverity(bool isError) =>
        isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    /// <summary>
    /// Image source for a message's attachment or icon (null-safe). Images on the
    /// message's own server are downloaded with the subscription's credentials, so
    /// previews work on protected servers; anything else loads without credentials.
    /// </summary>
    public static BitmapImage? MessageImage(string serverUrl, string topic, Uri? uri)
    {
        if (uri is null)
        {
            return null;
        }

        var auth = App.Subscriptions.GetImageAuthorization(serverUrl, topic, uri);
        if (auth is null)
        {
            return new BitmapImage(uri);
        }

        var image = new BitmapImage();
        _ = LoadWithAuthAsync(image, uri, auth);
        return image;
    }

    private const long MaxPreviewBytes = 15 * 1024 * 1024;

    private static async Task LoadWithAuthAsync(BitmapImage image, Uri uri, string auth)
    {
        try
        {
            var bytes = await ImageLoader.DownloadAsync(uri, auth, MaxPreviewBytes);
            if (bytes is null)
            {
                return;
            }
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            await image.SetSourceAsync(stream);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Image preview failed: {ex.Message}");
        }
    }
}
