using System;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace NtfyDesktop.Services;

/// <summary>
/// Localized strings for code (XAML uses <c>x:Uid</c>). Strings live in
/// <c>Strings/&lt;language&gt;/Resources.resw</c>; English is the fallback.
/// </summary>
public static class Loc
{
    private static ResourceLoader? _loader;
    private static bool _failed;

    /// <summary>The string for <paramref name="key"/>, or the key itself if it's missing.</summary>
    public static string S(string key)
    {
        if (!_failed)
        {
            try
            {
                _loader ??= new ResourceLoader();
                var value = _loader.GetString(key);
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }
            catch (Exception ex)
            {
                _failed = true;
                Debug.WriteLine($"Loading string resources failed: {ex.Message}");
            }
        }
        return key;
    }

    /// <summary><see cref="S"/> used as a composite format string ({0}, {1}...).</summary>
    public static string F(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, S(key), args);
}
