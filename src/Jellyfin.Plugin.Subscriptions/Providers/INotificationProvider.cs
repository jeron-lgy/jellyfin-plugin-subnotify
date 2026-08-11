using Jellyfin.Plugin.Subscriptions.Domain;

namespace Jellyfin.Plugin.Subscriptions.Providers;

/// <summary>An outbound notification provider.</summary>
public interface INotificationProvider
{
    /// <summary>Gets the stable provider key.</summary>
    string Key { get; }

    /// <summary>Validates provider-owned channel configuration before it is protected.</summary>
    bool TryValidateConfiguration(
        IReadOnlyDictionary<string, string> configuration,
        out string? error)
    {
        error = null;
        return true;
    }

    /// <summary>Creates a nonsecret destination hint for channel listings.</summary>
    string? CreateConfigHint(IReadOnlyDictionary<string, string> configuration) => null;

    /// <summary>Sends an already privacy-filtered message.</summary>
    Task SendAsync(
        ComposedNotification notification,
        IReadOnlyDictionary<string, string> protectedConfiguration,
        CancellationToken cancellationToken);
}

/// <summary>Reports whether an administrator-managed provider integration is ready for users.</summary>
public interface IProviderAvailabilityProbe
{
    /// <summary>Gets the stable provider key.</summary>
    string Key { get; }

    /// <summary>Gets whether the provider's shared administrator configuration is usable.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);
}

/// <summary>Describes provider availability without exposing secrets.</summary>
public sealed record NotificationProviderDescriptor(
    string Key,
    string DisplayName,
    bool Implemented,
    bool SupportsMarkdown,
    bool SupportsImages,
    bool Available = false,
    string SetupKind = "form",
    IReadOnlyList<NotificationProviderFieldDescriptor>? ConfigurationFields = null,
    string? HelpUrl = null,
    bool RequiresAdminConfiguration = false,
    string? AvailabilityReason = null);

/// <summary>Describes one nonsecret provider configuration field for dynamic clients.</summary>
public sealed record NotificationProviderFieldDescriptor(
    string Key,
    string Label,
    string InputType,
    bool Required,
    bool Secret,
    string? Placeholder = null,
    string? HelpText = null);

/// <summary>An outbound failure with a safe classification for the retry policy.</summary>
public sealed class NotificationProviderException : Exception
{
    /// <summary>Initializes a provider failure without response bodies or secret configuration.</summary>
    public NotificationProviderException(string code, bool retryable, Exception? innerException = null)
        : base(code, innerException)
    {
        Code = code;
        Retryable = retryable;
    }

    /// <summary>Gets the redacted diagnostic code.</summary>
    public string Code { get; }

    /// <summary>Gets whether another bounded attempt can be useful.</summary>
    public bool Retryable { get; }
}
