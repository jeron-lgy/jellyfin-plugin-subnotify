using System.Security.Claims;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Reads the authenticated Jellyfin identity without accepting any client-supplied user ID.</summary>
internal static class JellyfinPrincipal
{
    // Matches Jellyfin.Api.Constants.InternalClaimTypes.UserId across the supported 10.9-10.11 ABI targets.
    private const string UserIdClaim = "Jellyfin-UserId";

    /// <summary>Tries to read a nonempty user ID from the authenticated Principal.</summary>
    internal static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId)
    {
        userId = Guid.Empty;
        if (principal.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var value = principal.Claims.FirstOrDefault(
            claim => claim.Type.Equals(UserIdClaim, StringComparison.OrdinalIgnoreCase))?.Value;
        return Guid.TryParse(value, out userId) && userId != Guid.Empty;
    }
}
