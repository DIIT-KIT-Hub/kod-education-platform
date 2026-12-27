using Microsoft.AspNetCore.Mvc;
using ODC.Platform.Modules;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Maps the addresses of the modules and holds the conventions they share.
/// </summary>
public static class ApiEndpoints
{
    /// <summary>
    /// The code of a request that cannot be read: a broken body, a value that is no number, a missing file.
    /// </summary>
    public const string UnreadableCode = "bad_request";

    /// <summary>
    /// The code of a request whose media type the address does not take.
    /// </summary>
    public const string UnsupportedMediaTypeCode = "unsupported_media_type";

    /// <param name="app">The host.</param>
    extension(IEndpointRouteBuilder app)
    {
        /// <summary>
        /// Maps the addresses of the modules this process answers: those of the cabinet, those of the authentication server,
        /// or both. They are secure by default: a signed-in person only (an anonymous address opts
        /// out with <c>AllowAnonymous</c>), the antiforgery token for every state-changing request, no value holding U+0000
        /// (<see cref="NulCharacters"/>) or breaking the annotations of its contract (<see cref="RequestContracts"/>), and a
        /// body that cannot be read is refused with a code (<see cref="RequestBodies"/>).
        /// </summary>
        /// <param name="modules">The modules.</param>
        /// <param name="role">What this process does.</param>
        public void MapModules(IReadOnlyList<IModule> modules, IProcessRole role)
        {
            ArgumentNullException.ThrowIfNull(modules);
            ArgumentNullException.ThrowIfNull(role);

            var secure = app.MapGroup(string.Empty)
                .RequireAuthorization()
                .RequireAntiforgeryToken()
                .AddEndpointFilterFactory(NulCharacters.Filter)
                .AddEndpointFilterFactory(RequestContracts.Filter);
            ((IEndpointConventionBuilder)secure).Finally(RequestBodies.Finish);

            foreach (var module in modules)
            {
                if (role.ServesRequests)
                {
                    module.MapEndpoints(secure);
                }

                if (role.IssuesTokens)
                {
                    module.MapAuthEndpoints(secure);
                }
            }

            if (role is { ServesRequests: true, IssuesTokens: false })
            {
                app.MapMisroutedAddresses();
            }
        }
    }

    /// <summary>
    /// The error of a request that cannot be read.
    /// </summary>
    /// <param name="status">The status of the refusal (415 has a code of its own).</param>
    /// <returns>The error.</returns>
    public static Error UnreadableRequest(int status = StatusCodes.Status400BadRequest)
        => Error.Validation(
            Texts.T("Запит некоректний. Оновіть сторінку та спробуйте ще раз."),
            status == StatusCodes.Status415UnsupportedMediaType ? UnsupportedMediaTypeCode : UnreadableCode);

    /// <summary>
    /// Maps the endpoint of a slice into the group of its feature.
    /// </summary>
    /// <typeparam name="TEndpoint">The endpoint.</typeparam>
    /// <param name="group">The group.</param>
    /// <returns>The same group, for chaining.</returns>
    public static RouteGroupBuilder MapEndpoint<TEndpoint>(this RouteGroupBuilder group)
        where TEndpoint : IEndpoint
    {
        TEndpoint.Map(group);
        return group;
    }

    /// <summary>
    /// Requires one of the permissions (the same policy as <see cref="RequirePermissionAttribute"/>), on top of what the group
    /// requires.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="permissions">The permissions; any one of them is enough.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder
        => builder.RequireAuthorization(new RequirePermissionAttribute(permissions));

    /// <summary>
    /// Sets the largest request of an address that takes files or a signature; the others keep the host's limit (1 MB).
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="bytes">The largest request, in bytes.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder LimitRequestSize<TBuilder>(this TBuilder builder, long bytes)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new RequestSizeLimitAttribute(bytes));

    /// <summary>
    /// Leaves an address whose answer takes as long as the person's connection needs out of their requests under way at once
    /// (<see cref="LongAnswerAttribute"/>).
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder WithLongAnswer<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new LongAnswerAttribute());

    /// <summary>
    /// Lets a change go on working while the cabinet is read-only for maintenance (ADR 0011): it changes nothing of the
    /// cabinet's content. Once the cabinet is closed it is refused like the rest.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="reason">Why it may: what it is, if not a change of content.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder WorksWhileReadOnly<TBuilder>(this TBuilder builder, string reason)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new DuringMaintenanceAttribute(MaintenanceReach.ReadOnly, reason));

    /// <summary>
    /// Lets an address answer during every maintenance, also while the cabinet is closed (ADR 0011): the sign-in, the
    /// state of the maintenance and what manages it.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <param name="reason">Why it must answer then.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static TBuilder WorksDuringMaintenance<TBuilder>(this TBuilder builder, string reason)
        where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(new DuringMaintenanceAttribute(MaintenanceReach.Always, reason));

    /// <summary>
    /// Requires the antiforgery token (the <c>X-CSRF-TOKEN</c> header) for every state-changing request. Replaces the
    /// framework's form check, which would ask for the token in the form instead of the header.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint or group builder.</typeparam>
    /// <param name="builder">The builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    internal static TBuilder RequireAntiforgeryToken<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder
        => builder
            .AddEndpointFilter<TBuilder, AntiforgeryEndpointFilter>()
            .WithMetadata(AntiforgeryTokenRequired.Instance)
            .DisableAntiforgery();
}
