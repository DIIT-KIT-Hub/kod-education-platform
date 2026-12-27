using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Identity.Profile.Queries.GetColors;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.Auth.Queries.GetAuthContext;

/// <summary>
/// <c>GET /api/v1/auth/context</c>.
/// </summary>
internal sealed class GetAuthContextEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("context", HandleAsync)
            .AllowAnonymous()
            .WorksDuringMaintenance("who is signed in: every page begins with it, the sign-in and the page of the maintenance too");

    /// <summary>
    /// Gets the start context of the application: language, antiforgery token, the signed-in user and their
    /// organizations.
    /// </summary>
    /// <param name="antiforgery">Issues antiforgery tokens.</param>
    /// <param name="organization">The organization of the request.</param>
    /// <param name="workplaces">The organizations of people.</param>
    /// <param name="scopes">Asks the modules in the organization of the request.</param>
    /// <param name="colors">Reads the colours the user chose.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The context.</returns>
    private static async Task<Ok<AuthContextResponseDto>> HandleAsync(
        IAntiforgery antiforgery,
        OrganizationContext organization,
        Workplaces workplaces,
        OrganizationScopes scopes,
        IRequestHandler<GetColorsQuery, Result<InterfaceColorsDto>> colors,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var principal = context.User;
        var user = principal.UserId is { } id
            ? new CurrentUserResponseDto(
                id,
                principal.FindFirstValue(AppClaimTypes.Email) ?? string.Empty,
                principal.FullName,
                principal.ShortName,
                principal.PhotoId,
                [.. principal.FindAll(AppClaimTypes.Permission).Select(static c => c.Value)],
                await colors.HandleAsync(new GetColorsQuery(), cancellationToken) is { IsSuccess: true, Value: { } chosenColors } ? chosenColors : new InterfaceColorsDto(null, null))
            : null;

        List<OrganizationSummaryDto> organizations = [];
        if (user is not null)
        {
            var platform = principal.HasPermission(Permissions.Administration.AllOrganizations);
            foreach (var place in await workplaces.GetWorkplacesAsync(user.Id, platform, cancellationToken))
            {
                organizations.Add(Summary(place.Organization, place.Access));
            }
        }

        var current = user is not null && organization.Current is { } chosen ? Summary(chosen, organization.Access) : null;
        return TypedResults.Ok(new AuthContextResponseDto(
            Languages.Current,
            antiforgery.GetAndStoreTokens(context).RequestToken ?? string.Empty,
            user,
            current,
            organizations,
            user is null ? [] : await GetDutiesAsync(organization, scopes, cancellationToken)));
    }

    /// <summary>
    /// Asks the modules what work the user has where they work. An organization whose database does not answer names none:
    /// the cabinet starts without it.
    /// </summary>
    /// <param name="organization">The organization of the request.</param>
    /// <param name="scopes">Runs the questions in a scope of their own.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The codes of the work.</returns>
    private static async Task<IReadOnlyList<string>> GetDutiesAsync(OrganizationContext organization, OrganizationScopes scopes, CancellationToken cancellationToken)
    {
        if (organization.Current is not { } current || organization.Access != OrganizationAccess.Member)
        {
            return [];
        }

        var (_, duties) = await scopes.TryRunAsync(
            current,
            async services =>
            {
                List<string> codes = [];
                foreach (var duty in services.GetServices<IPersonalDuties>())
                {
                    if (await duty.HasAnyAsync(cancellationToken))
                    {
                        codes.Add(duty.Code);
                    }
                }

                return codes;
            },
            cancellationToken);
        return duties ?? [];
    }

    /// <summary>
    /// Describes an organization for the client.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="access">Why the user may act there.</param>
    /// <returns>The summary.</returns>
    private static OrganizationSummaryDto Summary(ODC.Platform.Shared.Domain.Tenancy.Organization organization, OrganizationAccess access)
        => new(organization.Id, organization.Code, organization.Name, organization.ShortName, access);
}
