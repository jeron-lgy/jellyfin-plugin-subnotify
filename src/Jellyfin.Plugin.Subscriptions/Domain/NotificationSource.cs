namespace Jellyfin.Plugin.Subscriptions.Domain;

/// <summary>Validates the user-selected source name shown at the start of notification titles.</summary>
public static class NotificationSource
{
    /// <summary>The source name used by existing channels and new channels by default.</summary>
    public const string DefaultName = "Jellyfin";

    /// <summary>The maximum normalized source-name length.</summary>
    public const int MaximumLength = 32;

    /// <summary>Normalizes a source name while rejecting empty, oversized or control-character input.</summary>
    public static bool TryNormalize(string? value, out string normalized)
    {
        normalized = string.Join(
            ' ',
            (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length is > 0 and <= MaximumLength
            && !normalized.Any(char.IsControl);
    }

    /// <summary>Returns a normalized source name, falling back to the stable default.</summary>
    public static string NormalizeOrDefault(string? value) =>
        TryNormalize(value, out var normalized) ? normalized : DefaultName;
}
