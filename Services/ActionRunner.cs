using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading.Tasks;
using NtfyDesktop.Models;
using Windows.ApplicationModel.DataTransfer;

namespace NtfyDesktop.Services;

/// <summary>
/// Runs a message's ntfy action buttons ("view", "http", "copy"), whether clicked on a
/// toast or on a message card. "broadcast" is Android-only and ignored.
/// </summary>
public static class ActionRunner
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static string? Kind(NtfyAction action) => action.Action?.Trim().ToLowerInvariant();

    /// <summary>
    /// Runs <paramref name="action"/> of <paramref name="message"/>. Call on the UI thread
    /// (the clipboard needs it). With <c>clear</c> set, a successful action also removes
    /// the message's toast from Action Center, as ntfy's Android app does.
    /// </summary>
    public static async Task RunAsync(NtfyMessage? message, NtfyAction action)
    {
        bool ok;
        switch (Kind(action))
        {
            case "view":
                ok = UrlLauncher.ToSafeUri(action.Url) is not null;
                UrlLauncher.Open(action.Url);
                break;
            case "http":
                ok = await SendHttpAsync(action);
                break;
            case "copy":
                ok = CopyToClipboard(action.Value);
                break;
            default:
                return;
        }

        if (ok && action.Clear && !string.IsNullOrEmpty(message?.Id))
        {
            await App.Notifications.RemoveAsync(message!.Id);
        }
    }

    private static async Task<bool> SendHttpAsync(NtfyAction action)
    {
        var label = string.IsNullOrWhiteSpace(action.Label) ? Loc.S("Action_DefaultLabel") : action.Label!;
        if (!Uri.TryCreate(action.Url?.Trim(), UriKind.Absolute, out var uri) || !UrlLauncher.IsWeb(uri))
        {
            App.Notifications.ShowInfo(Loc.F("Action_Failed", label), Loc.S("Action_NoUrl"));
            return false;
        }

        try
        {
            // ntfy's default method for http actions is POST.
            var method = string.IsNullOrWhiteSpace(action.Method) ? "POST" : action.Method!.Trim().ToUpperInvariant();
            using var request = new HttpRequestMessage(new HttpMethod(method), uri);
            if (!string.IsNullOrEmpty(action.Body))
            {
                request.Content = new StringContent(action.Body);
            }

            // Headers may carry e.g. Authorization for the target API.
            if (action.Headers is not null)
            {
                foreach (var (name, value) in action.Headers)
                {
                    if (!request.Headers.TryAddWithoutValidation(name, value))
                    {
                        // Content headers (Content-Type, ...) belong on the content.
                        request.Content ??= new StringContent(string.Empty);
                        request.Content.Headers.Remove(name);
                        request.Content.Headers.TryAddWithoutValidation(name, value);
                    }
                }
            }

            using var response = await Client.SendAsync(request);
            Debug.WriteLine($"HTTP action '{label}' -> {(int)response.StatusCode}");
            if (!response.IsSuccessStatusCode)
            {
                App.Notifications.ShowInfo(
                    Loc.F("Action_Failed", label),
                    Loc.F("Action_HttpStatus", uri.Host, (int)response.StatusCode, response.ReasonPhrase));
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"HTTP action failed: {ex.Message}");
            App.Notifications.ShowInfo(Loc.F("Action_Failed", label), ex.Message);
            return false;
        }
    }

    private static bool CopyToClipboard(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }
        try
        {
            var data = new DataPackage();
            data.SetText(text);
            Clipboard.SetContent(data);
            // Keep the text available after Notidesk exits.
            Clipboard.Flush();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Clipboard copy failed: {ex.Message}");
            return false;
        }
    }
}
