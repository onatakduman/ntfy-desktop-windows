using System;
using System.Globalization;
using System.Linq;
using System.Text;
using NtfyDesktop.Models;

namespace NtfyDesktop.Services;

/// <summary>
/// Message search: every typed word must appear somewhere in the title, body, tags or
/// topic name (or its display name), ignoring case and accents ("ozet" finds "Özet").
/// </summary>
public static class MessageSearch
{
    public static string[] Terms(string? query) =>
        string.IsNullOrWhiteSpace(query)
            ? Array.Empty<string>()
            : query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(Fold)
                .Where(t => t.Length > 0)
                .ToArray();

    public static bool Matches(NtfyMessage message, string[] terms, string? topicLabel)
    {
        var haystack = Fold(string.Join('\n',
            message.Title ?? string.Empty,
            message.Message ?? string.Empty,
            message.Tags is null ? string.Empty : string.Join(' ', message.Tags),
            message.Topic,
            topicLabel ?? string.Empty));
        return terms.All(t => haystack.Contains(t, StringComparison.Ordinal));
    }

    /// <summary>Lower-cases and strips accents; also folds Turkish dotless/dotted i.</summary>
    private static string Fold(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            sb.Append(c switch
            {
                'ı' or 'I' or 'İ' => 'i',
                _ => char.ToLowerInvariant(c),
            });
        }
        return sb.ToString();
    }
}
