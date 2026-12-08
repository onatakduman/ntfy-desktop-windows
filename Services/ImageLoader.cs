using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace NtfyDesktop.Services;

/// <summary>
/// Downloads message images (attachments, icons) that live on a protected ntfy server
/// and so need the subscription's Authorization header. Images anywhere else are
/// loaded by XAML / Windows directly, without credentials.
/// </summary>
public static class ImageLoader
{
    // Redirects are followed, but .NET drops the Authorization header when it does, so
    // credentials never reach a host the server redirects to (e.g. S3 attachment storage).
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(20) };

    private const int MaxCachedImages = 32;
    private static readonly ConcurrentDictionary<string, byte[]> Cache = new();

    /// <summary>Downloads <paramref name="url"/> with <paramref name="authorization"/>; null on failure or if larger than <paramref name="maxBytes"/>.</summary>
    public static async Task<byte[]?> DownloadAsync(Uri url, string authorization, long maxBytes, CancellationToken token = default)
    {
        var key = url.AbsoluteUri;
        if (Cache.TryGetValue(key, out var cached))
        {
            return cached.LongLength <= maxBytes ? cached : null;
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
            using var response = await Client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                {
                    return null;
                }
            }

            var bytes = buffer.ToArray();
            if (Cache.Count >= MaxCachedImages)
            {
                Cache.Clear();
            }
            Cache[key] = bytes;
            return bytes;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Image download failed ({url.Host}): {ex.Message}");
            return null;
        }
    }
}
