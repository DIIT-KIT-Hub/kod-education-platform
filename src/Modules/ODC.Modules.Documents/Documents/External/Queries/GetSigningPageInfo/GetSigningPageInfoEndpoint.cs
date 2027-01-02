using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.Platform.Shared.Email;

namespace ODC.Modules.Documents.Documents.External.Queries.GetSigningPageInfo;

/// <summary>
/// <c>GET /api/v1/external-signing/info</c>: settings alone, so there is no query behind it.
/// </summary>
internal sealed class GetSigningPageInfoEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("info", Handle).AllowAnonymous().WithMetadata(new WithoutSignInAttribute());

    /// <summary>
    /// Tells what the letters of this cabinet look like.
    /// </summary>
    /// <param name="email">The settings of the letters.</param>
    /// <param name="options">The settings of the signing without an account.</param>
    /// <param name="signing">The settings of the signing in the browser.</param>
    /// <returns>The facts.</returns>
    private static Ok<SigningPageInfoDto> Handle(IOptions<EmailOptions> email, IOptions<ExternalSigningOptions> options, IOptions<SigningOptions> signing)
    {
        var settings = email.Value;
        var sender = settings.IsConfigured ? settings.FromAddress : null;
        var domain = sender is null ? null : sender[(sender.LastIndexOf('@') + 1)..].Trim();
        return TypedResults.Ok(new SigningPageInfoDto(settings.SiteUrl.TrimEnd('/'), string.IsNullOrEmpty(domain) ? null : domain, options.Value.Enabled, signing.Value.PublicTool.Enabled, options.Value is { Enabled: true, European.Enabled: true }));
    }
}
