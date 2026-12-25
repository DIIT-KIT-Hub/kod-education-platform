using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ODC.Platform.Infrastructure;
using ODC.Platform.Modules;
using ODC.Web.Hosting;

namespace ODC.Testing.Server;

/// <summary>
/// The real host without a database connection: the same service registration and the same pipeline as <c>Program</c>
/// (<c>UseHostPipeline</c>, by the setting <c>Hosting:Role</c>; in Development with a client folder, so the OpenAPI document,
/// the hub and the client's page are mapped too). Its endpoints are what the cabinet answers.
/// </summary>
internal sealed class RealPipeline : IAsyncDisposable
{
    /// <summary>
    /// The client folder (<c>Spa:Root</c>) with an empty page: with it the client's fallback page is mapped as in production.
    /// </summary>
    private readonly string _client = Directory.CreateTempSubdirectory("odc-spa-").FullName;

    /// <summary>
    /// Initializes a new instance of the <see cref="RealPipeline"/> class.
    /// </summary>
    /// <param name="settings">Settings added to the host's (e.g. the limits an endpoint is mapped with).</param>
    public RealPipeline(IReadOnlyDictionary<string, string?>? settings = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = ServerAssemblies.Host.GetName().Name,
            EnvironmentName = Environments.Development,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = "Host=localhost;Database=odc_never_opened",
            ["Spa:Root"] = _client,
        });
        if (settings is not null)
        {
            builder.Configuration.AddInMemoryCollection(settings);
        }

        File.WriteAllText(Path.Combine(_client, "index.html"), "<!doctype html>");
        builder.Services
            .AddProcessRole(ProcessRoles.Read(builder.Configuration))
            .AddApplication()
            .AddInfrastructure(builder.Configuration, builder.Environment)
            .AddHostServices(builder.Configuration);

        Registrations = [.. builder.Services];
        App = builder.Build();
        App.UseHostPipeline();
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public WebApplication App { get; }

    /// <summary>
    /// Gets what was registered, in its order.
    /// </summary>
    public IReadOnlyList<ServiceDescriptor> Registrations { get; }

    /// <summary>
    /// Lists the endpoints with routes.
    /// </summary>
    /// <returns>The endpoints.</returns>
    public IEnumerable<RouteEndpoint> Endpoints()
        => ((IEndpointRouteBuilder)App).DataSources.SelectMany(static s => s.Endpoints).OfType<RouteEndpoint>();

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        Directory.Delete(_client, recursive: true);
    }
}
