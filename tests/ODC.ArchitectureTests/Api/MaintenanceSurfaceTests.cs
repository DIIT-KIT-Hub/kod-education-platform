using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ODC.Platform.Security;

namespace ODC.ArchitectureTests.Api;

/// <summary>
/// What still answers during a maintenance of the cabinet (ADR 0011), held against the endpoints of the real host. An
/// address without a mark is closed: a change while the cabinet is read-only, everything while it is closed. Opening one is
/// a decision, so it is written here too.
/// </summary>
public sealed class MaintenanceSurfaceTests : IAsyncDisposable
{
    /// <summary>
    /// The static files of <c>wwwroot</c> (fingerprinted names change with the content), which are not listed one by one.
    /// </summary>
    private const string PublicFiles = "/lib/eusign/";

    /// <summary>
    /// The marked addresses, as <see cref="EndpointSecurityTests"/> names them; <c>*</c> stands for every method.
    /// </summary>
    private static readonly Dictionary<string, MaintenanceReach> Open = new(StringComparer.Ordinal)
    {
        // The process, the client's page and its reports.
        ["* /health/live"] = MaintenanceReach.Always,
        ["* /health/ready"] = MaintenanceReach.Always,
        ["GET /app"] = MaintenanceReach.Always,
        ["GET /app/{**path}"] = MaintenanceReach.Always,
        ["GET /{*path:nonfile}"] = MaintenanceReach.Always,
        ["HEAD /{*path:nonfile}"] = MaintenanceReach.Always,
        ["* /{**path}"] = MaintenanceReach.Always,
        ["POST /csp-reports"] = MaintenanceReach.Always,

        // The maintenance itself.
        ["GET /api/v1/maintenance"] = MaintenanceReach.Always,
        ["GET /api/v1/maintenance/limits"] = MaintenanceReach.Always,
        ["GET /api/v1/maintenance/windows"] = MaintenanceReach.Always,
        ["POST /api/v1/maintenance/windows"] = MaintenanceReach.Always,
        ["PUT /api/v1/maintenance/windows/{id:guid}"] = MaintenanceReach.Always,
        ["POST /api/v1/maintenance/windows/{id:guid}/end"] = MaintenanceReach.Always,
        ["PUT /api/v1/maintenance/bypass"] = MaintenanceReach.Always,
        ["DELETE /api/v1/maintenance/bypass"] = MaintenanceReach.Always,

        // The sign-in: an administrator comes in and ends the maintenance, and nobody's sign-in ends because of it.
        ["GET /api/v1/auth/context"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/passkey/options"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/passkey"] = MaintenanceReach.Always,
        ["GET /api/v1/auth/login/pending"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/two-factor"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/recovery"] = MaintenanceReach.Always,
        ["GET /api/v1/auth/login/authenticator"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/authenticator"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/authenticator/email-code"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/login/authenticator/email-code/confirmation"] = MaintenanceReach.Always,
        ["GET /api/v1/auth/sso/providers"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/sso/{id:guid}/start"] = MaintenanceReach.Always,
        ["GET /api/v1/auth/sso/callback"] = MaintenanceReach.Always,
        ["GET /api/v1/auth/session"] = MaintenanceReach.Always,
        ["PUT /api/v1/auth/session/activity"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/session/binding"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/session/renewal"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/step-up"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/step-up/passkey/options"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/step-up/passkey"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/logout"] = MaintenanceReach.Always,
        ["PUT /api/v1/auth/language"] = MaintenanceReach.Always,
        ["POST /api/v1/auth/language"] = MaintenanceReach.Always,

        // The live connection.
        ["* /api/v1/live"] = MaintenanceReach.ReadOnly,
        ["* /api/v1/live/negotiate"] = MaintenanceReach.ReadOnly,

        // Marks of what a person has read.
        ["PUT /api/v1/chats/{id:guid}/read"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/documents/{id:guid}/views"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/news/{id:guid}/views"] = MaintenanceReach.ReadOnly,
        ["PUT /api/v1/notifications/read"] = MaintenanceReach.ReadOnly,
        ["PUT /api/v1/notifications/{id:guid}/read"] = MaintenanceReach.ReadOnly,

        // Reads and checks sent as another method than GET.
        ["POST /api/v1/appeals/duplicate-searches"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/appeals/report-exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/appeals/searches"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/case-files/{id:guid}/evidence/verification"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/contracts/exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/document-exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/documents/readings"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/documents/seal-uses/exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/documents/{id:guid}/acquaintance/recipient-counts"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/documents/{id:guid}/acquaintance/rounds/{roundId:guid}/exports"] = MaintenanceReach.ReadOnly,
        ["GET /api/v1/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["GET /api/v1/public-signing/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/public-signing/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["GET /api/v1/external-signing/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/external-signing/eusign/proxy"] = MaintenanceReach.ReadOnly,
        ["DELETE /api/v1/external-signing/session"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/incoming-documents/duplicate-checks"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/incoming-documents/readings"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/letterheads/preview"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/mcp"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/registration-journals/{id:guid}/exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/resolutions/exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/user-exports"] = MaintenanceReach.ReadOnly,
        ["POST /api/v1/users/searches"] = MaintenanceReach.ReadOnly,
    };

    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void Only_the_listed_addresses_answer_during_a_maintenance()
    {
        var marked = Marked().Where(static e => !IsPublicFile(e.Route)).Select(static e => Line(e.Name, e.Mark.Reach)).ToHashSet(StringComparer.Ordinal);
        var listed = Open.Select(static o => Line(o.Key, o.Value)).ToHashSet(StringComparer.Ordinal);
        var differences = marked.Except(listed, StringComparer.Ordinal).Select(static line => $"add:    {line}")
            .Concat(listed.Except(marked, StringComparer.Ordinal).Select(static line => $"remove: {line}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(differences.Count == 0, $"The marks of the endpoints differ from the list of this test:{Environment.NewLine}{string.Join(Environment.NewLine, differences)}");
    }

    [Fact]
    public void Every_mark_says_why()
        => Assert.Empty(Marked().Where(static e => string.IsNullOrWhiteSpace(e.Mark.Reason)).Select(static e => e.Name));

    [Fact]
    public void The_public_files_answer_during_every_maintenance()
    {
        var files = Endpoints().Where(static e => IsPublicFile(e.Route)).ToList();

        Assert.NotEmpty(files);
        Assert.Empty(files.Where(static e => e.Mark?.Reach != MaintenanceReach.Always).Select(static e => e.Name));
    }

    [Fact]
    public void No_address_that_only_reads_is_marked_for_the_read_only_mode()
        => Assert.Empty(_pipeline.Endpoints()
            .Where(static e => MarkOf(e)?.Reach == MaintenanceReach.ReadOnly && MethodsOf(e).All(static m => HttpMethods.IsGet(m) || HttpMethods.IsHead(m) || HttpMethods.IsOptions(m)))
            .Select(RouteOf));

    [Theory]
    [InlineData("/api/v1/auth/activation")]
    [InlineData("/api/v1/profile")]
    public void The_activation_and_the_profile_stay_closed(string prefix)
    {
        var addresses = Endpoints().Where(e => e.Route == prefix || e.Route.StartsWith($"{prefix}/", StringComparison.Ordinal)).ToList();

        Assert.NotEmpty(addresses);
        Assert.Empty(addresses.Where(static e => e.Mark is not null).Select(static e => e.Name));
    }

    /// <summary>
    /// Writes an address as a line of <see cref="Open"/>.
    /// </summary>
    /// <param name="name">The method and the route.</param>
    /// <param name="reach">How far into a maintenance it answers.</param>
    /// <returns>The line.</returns>
    private static string Line(string name, MaintenanceReach reach) => $"[\"{name}\"] = MaintenanceReach.{reach},";

    /// <summary>
    /// Whether a route is one of the static files of <c>wwwroot</c>.
    /// </summary>
    /// <param name="route">The route.</param>
    /// <returns><see langword="true"/> for a file.</returns>
    private static bool IsPublicFile(string route) => route.StartsWith(PublicFiles, StringComparison.Ordinal);

    /// <summary>
    /// Reads the mark of an endpoint.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The mark, or <see langword="null"/>.</returns>
    private static DuringMaintenanceAttribute? MarkOf(RouteEndpoint endpoint) => endpoint.Metadata.GetMetadata<DuringMaintenanceAttribute>();

    /// <summary>
    /// Reads the methods of an endpoint.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The methods; <c>*</c> for one mapped without any.</returns>
    private static IReadOnlyList<string> MethodsOf(RouteEndpoint endpoint) => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"];

    /// <summary>
    /// Reads the route of an endpoint.
    /// </summary>
    /// <param name="endpoint">The endpoint.</param>
    /// <returns>The route, beginning with a slash.</returns>
    private static string RouteOf(RouteEndpoint endpoint) => "/" + endpoint.RoutePattern.RawText!.Trim('/');

    /// <summary>
    /// Lists the marked endpoints, one entry per HTTP method.
    /// </summary>
    /// <returns>The endpoints with their names, routes and marks.</returns>
    private IEnumerable<(string Name, string Route, DuringMaintenanceAttribute Mark)> Marked()
        => Endpoints().Where(static e => e.Mark is not null).Select(static e => (e.Name, e.Route, e.Mark!));

    /// <summary>
    /// Lists the endpoints, one entry per HTTP method.
    /// </summary>
    /// <returns>The endpoints with their names ("METHOD /route"), routes and marks.</returns>
    private IEnumerable<(string Name, string Route, DuringMaintenanceAttribute? Mark)> Endpoints()
        => from endpoint in _pipeline.Endpoints()
           from method in MethodsOf(endpoint)
           let route = RouteOf(endpoint)
           select ($"{method} {route}", route, MarkOf(endpoint));
}
