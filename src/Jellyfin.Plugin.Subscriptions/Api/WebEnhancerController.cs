using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Subscriptions.Api;

/// <summary>Serves the same-origin browser enhancer embedded in the plugin assembly.</summary>
[ApiController]
[AllowAnonymous]
[Route("Subscriptions")]
public sealed class WebEnhancerController : ControllerBase
{
    private const string ResourceName = "Jellyfin.Plugin.Subscriptions.Web.enhancer.js";

    /// <summary>Gets the immutable enhancer script.</summary>
    [HttpGet("Enhancer.js")]
    [Produces("text/javascript")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetScript()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName);
        return stream is null
            ? NotFound()
            : File(stream, "text/javascript; charset=utf-8");
    }
}
