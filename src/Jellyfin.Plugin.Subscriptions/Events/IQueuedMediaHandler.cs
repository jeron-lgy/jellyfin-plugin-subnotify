namespace Jellyfin.Plugin.Subscriptions.Events;

/// <summary>Handles an event after the metadata delay.</summary>
public interface IQueuedMediaHandler
{
    /// <summary>Resolves, authorizes, matches, aggregates and persists future deliveries.</summary>
    Task<MediaEventHandlingResult> HandleAsync(QueuedMediaEvent mediaEvent, CancellationToken cancellationToken);
}

/// <summary>A safe result used to drive durable event completion or retry.</summary>
public sealed record MediaEventHandlingResult(string OutcomeCode, bool Retryable = false)
{
    /// <summary>Creates a terminal event result.</summary>
    public static MediaEventHandlingResult Completed(string outcomeCode) => new(outcomeCode);

    /// <summary>Creates a retryable event result.</summary>
    public static MediaEventHandlingResult Retry(string outcomeCode) => new(outcomeCode, true);
}
