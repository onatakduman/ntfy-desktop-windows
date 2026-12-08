using System;
using System.Linq;
using Microsoft.UI.Xaml.Media;
using NtfyDesktop.Models;
using Windows.UI;

namespace NtfyDesktop.Services;

/// <summary>
/// A topic's avatar: an optional icon (else the first letter of its name) on its
/// colour (chosen, else derived from the topic name). Same choices as the Mac app.
/// </summary>
public static class TopicLook
{
    /// <summary>The colours offered for a topic; also the pool automatic colours come from.</summary>
    public static readonly string[] Palette =
    {
        "#E5634D", "#E59A3F", "#4F9D69", "#3F7FE5", "#8A5CD1",
        "#D14F9D", "#3FB6C2", "#C2A33F", "#6C7BD1", "#4FB07A",
    };

    /// <summary>Colour of the "All notifications" avatar.</summary>
    public const string AllColor = "#33A474";

    /// <summary>
    /// Icons offered for a topic: the stored key (the Mac app's symbol name, so both
    /// apps describe a topic the same way) and its Segoe Fluent Icons glyph.
    /// </summary>
    public static readonly (string Key, string Glyph)[] Symbols =
    {
        ("bell.fill", ""),
        ("exclamationmark.triangle.fill", ""),
        ("server.rack", ""),
        ("externaldrive.fill", ""),
        ("cpu", ""),
        ("network", ""),
        ("lock.fill", ""),
        ("house.fill", ""),
        ("cart.fill", ""),
        ("envelope.fill", ""),
        ("calendar", ""),
        ("chart.bar.fill", ""),
        ("hammer.fill", ""),
        ("gearshape.fill", ""),
        ("bolt.fill", ""),
        ("leaf.fill", ""),
        ("heart.fill", ""),
        ("star.fill", ""),
        ("camera.fill", ""),
        ("doc.text.fill", ""),
        ("terminal.fill", ""),
        ("cloud.fill", ""),
        ("dollarsign.circle.fill", ""),
        ("person.fill", ""),
    };

    /// <summary>The glyph for a stored icon key, or null (show the first letter).</summary>
    public static string? GlyphFor(string? key) =>
        string.IsNullOrEmpty(key) ? null : Symbols.FirstOrDefault(s => s.Key == key).Glyph;

    /// <summary>First letter of a name, upper-cased, for letter avatars.</summary>
    public static string Letter(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed)
            ? "#"
            : char.ConvertFromUtf32(char.ConvertToUtf32(trimmed, 0)).ToUpperInvariant();
    }

    /// <summary>The colour derived from a topic name when none is chosen.</summary>
    public static string AutoHex(string? topic)
    {
        if (string.IsNullOrEmpty(topic))
        {
            return AllColor;
        }
        var hash = 0;
        foreach (var c in topic)
        {
            hash = unchecked(c + ((hash << 5) - hash));
        }
        return Palette[(int)(Math.Abs((long)hash) % Palette.Length)];
    }

    public static string HexFor(Subscription sub) =>
        IsValidHex(sub.ColorHex) ? sub.ColorHex! : AutoHex(sub.Topic);

    public static Brush BrushFor(Subscription? sub) =>
        new SolidColorBrush(ParseHex(sub is null ? AllColor : HexFor(sub)));

    public static bool IsValidHex(string? hex) =>
        hex is { Length: 7 } && hex[0] == '#' && hex.Skip(1).All(Uri.IsHexDigit);

    public static Color ParseHex(string hex)
    {
        if (!IsValidHex(hex))
        {
            hex = AllColor;
        }
        return Color.FromArgb(
            255,
            Convert.ToByte(hex.Substring(1, 2), 16),
            Convert.ToByte(hex.Substring(3, 2), 16),
            Convert.ToByte(hex.Substring(5, 2), 16));
    }

    /// <summary>The subscription a message belongs to, if still subscribed.</summary>
    public static Subscription? Find(string serverUrl, string topic) =>
        App.Subscriptions.Subscriptions.FirstOrDefault(s =>
            s.Topic == topic && ServerCredential.SameServer(s.ServerUrl, serverUrl));
}
