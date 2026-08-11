using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Core;

/// <summary>Matches enabled subscription rules against resolved media.</summary>
public interface IRuleMatcher
{
    /// <summary>Returns every distinct matching subscription.</summary>
    IReadOnlyList<Subscription> Match(IReadOnlyList<Subscription> subscriptions, ResolvedMedia media);
}
