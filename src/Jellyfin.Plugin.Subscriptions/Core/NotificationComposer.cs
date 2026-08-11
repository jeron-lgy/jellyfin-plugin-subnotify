using System.Globalization;
using System.Text;
using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Central privacy-aware notification composer.</summary>
public sealed class NotificationComposer : INotificationComposer
{
    private const int MaximumListItems = 8;
    private const int MaximumTitleLength = 96;

    /// <summary>The only content permitted in a provider test notification.</summary>
    public const string SafeTestMessage = "Jellyfin SubNotify 测试成功。本消息不包含媒体信息。";

    /// <inheritdoc />
    public ComposedNotification Compose(
        LogicalNotification notification,
        PrivacyLevel privacyLevel,
        string notificationSourceName)
    {
        ArgumentNullException.ThrowIfNull(notification);
        var normalizedSourceName = NotificationSource.NormalizeOrDefault(notificationSourceName);
        return privacyLevel switch
        {
            PrivacyLevel.Full => ComposeStandard(notification, normalizedSourceName),
            PrivacyLevel.Private or PrivacyLevel.HighlyPrivate => ComposePrivate(notification, normalizedSourceName),
            _ => throw new ArgumentOutOfRangeException(nameof(privacyLevel))
        };
    }

    /// <summary>Composes a notification using the default Jellyfin source name.</summary>
    public ComposedNotification Compose(LogicalNotification notification, PrivacyLevel privacyLevel) =>
        Compose(notification, privacyLevel, NotificationSource.DefaultName);

    private static ComposedNotification ComposeStandard(LogicalNotification notification, string sourceName)
    {
        var media = notification.Media;
        var primaryType = PrimaryMatchType(notification.MatchedSubscriptions);
        var targetNames = MatchedTargetNames(notification.MatchedSubscriptions, primaryType);
        var displayTitle = NormalizeAndTruncate(CreateDisplayTitle(media), MaximumTitleLength);
        var body = primaryType switch
        {
            SubscriptionTargetType.Actor => $"{targetNames ?? "你订阅的演员"}上架了《{displayTitle}》",
            SubscriptionTargetType.Tag => $"“{targetNames ?? "你订阅的"}”标签新增了《{displayTitle}》",
            SubscriptionTargetType.Library => $"{targetNames ?? "你订阅的"} 媒体库新增了《{displayTitle}》",
            _ => $"新增了《{displayTitle}》"
        };
        if (primaryType is not SubscriptionTargetType.Actor)
        {
            var actors = JoinValues(media.ActorNames);
            if (actors is not null)
            {
                body += $"\n演员：{actors}";
            }
        }

        return new ComposedNotification(
            $"{sourceName} {SubscriptionTypeLabel(primaryType)}订阅",
            body,
            null,
            media.DetailsUrl);
    }

    private static ComposedNotification ComposePrivate(LogicalNotification notification, string sourceName)
    {
        var primaryType = PrimaryMatchType(notification.MatchedSubscriptions);
        var body = primaryType switch
        {
            SubscriptionTargetType.Actor => "你订阅的演员有新内容上架",
            SubscriptionTargetType.Tag => "你订阅的标签有新内容",
            SubscriptionTargetType.Library => "你订阅的媒体库有新内容",
            _ => "有新的订阅内容"
        };
        return new ComposedNotification(
            $"{sourceName} {SubscriptionTypeLabel(primaryType)}订阅",
            body,
            null,
            null);
    }

    private static string CreateDisplayTitle(ResolvedMedia media)
    {
        if (media.Kind != SupportedMediaKind.Episode)
        {
            return media.Title;
        }

        var values = new List<string>();
        if (!string.IsNullOrWhiteSpace(media.SeriesName))
        {
            values.Add(media.SeriesName.Trim());
        }

        var episodeCode = FormatEpisodeCode(media.SeasonNumber, media.EpisodeNumber);
        if (episodeCode is not null)
        {
            values.Add(episodeCode);
        }

        if (!string.IsNullOrWhiteSpace(media.Title)
            && !values.Contains(media.Title, StringComparer.OrdinalIgnoreCase))
        {
            values.Add(media.Title.Trim());
        }

        return string.Join(" · ", values);
    }

    private static string? FormatEpisodeCode(int? seasonNumber, int? episodeNumber)
    {
        if (!seasonNumber.HasValue && !episodeNumber.HasValue)
        {
            return null;
        }

        var builder = new StringBuilder();
        if (seasonNumber.HasValue)
        {
            builder.Append('S').Append(seasonNumber.Value.ToString("00", CultureInfo.InvariantCulture));
        }

        if (episodeNumber.HasValue)
        {
            builder.Append('E').Append(episodeNumber.Value.ToString("00", CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static string? JoinValues(IEnumerable<string> values)
    {
        var normalized = values
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumListItems)
            .ToArray();
        return normalized.Length == 0 ? null : string.Join("、", normalized);
    }

    private static string NormalizeAndTruncate(string value, int maximumLength)
    {
        var normalized = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= maximumLength
            ? normalized
            : string.Concat(normalized.AsSpan(0, maximumLength - 1), "…");
    }

    private static SubscriptionTargetType? PrimaryMatchType(IReadOnlyList<Subscription> subscriptions)
    {
        if (subscriptions.Any(subscription => subscription.TargetType == SubscriptionTargetType.Actor))
        {
            return SubscriptionTargetType.Actor;
        }

        if (subscriptions.Any(subscription => subscription.TargetType == SubscriptionTargetType.Tag))
        {
            return SubscriptionTargetType.Tag;
        }

        return subscriptions.Any(subscription => subscription.TargetType == SubscriptionTargetType.Library)
            ? SubscriptionTargetType.Library
            : null;
    }

    private static string? MatchedTargetNames(
        IReadOnlyList<Subscription> subscriptions,
        SubscriptionTargetType? targetType) =>
        targetType.HasValue
            ? JoinValues(subscriptions
                .Where(subscription => subscription.TargetType == targetType.Value)
                .Select(subscription => subscription.TargetName))
            : null;

    private static string SubscriptionTypeLabel(SubscriptionTargetType? targetType) => targetType switch
    {
        SubscriptionTargetType.Actor => "演员",
        SubscriptionTargetType.Library => "媒体库",
        SubscriptionTargetType.Tag => "标签",
        _ => ""
    };
}
