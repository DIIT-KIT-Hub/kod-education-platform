using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ODC.Platform.Endpoints;

/// <summary>
/// The base of every controller of the cabinet. A controller is the HTTP side of one feature: its class names the address
/// and the permission all of its actions need, an action names the method, the rest of the address and what else it needs,
/// turns the request into a command or a query and hands it to its handler (a parameter of the action, from the services).
/// Rules live in the handlers, never here, and so do the constants: a controller declares none (the names of the rate limits
/// are in <see cref="Security.RateLimitPolicies"/>, the limits of uploads in <see cref="Shared.Files.UploadRequestLimits"/>,
/// the caching in <see cref="CachePolicies"/>, the API's address in <see cref="ApiRoutes"/>).
/// <para>
/// Secure by default: signed-in users only (an anonymous action says <c>[AllowAnonymous]</c>), and
/// <see cref="ApiControllers.MapApiControllers"/> adds the antiforgery token and the checks of every request.
/// </para>
/// </summary>
[ApiController]
[Authorize]
public abstract class ApiControllerBase : ControllerBase;
