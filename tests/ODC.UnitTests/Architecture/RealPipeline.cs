using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using ODC.Web.Endpoints;
using ODC.Web.Features;
using ODC.Web.Hosting;
using ODC.Web.Infrastructure;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The real host without a database connection: the same service registration and the same pipeline as <c>Program</c>
/// (<c>UseWebPipeline</c> in Development with a client folder, so the OpenAPI document, the hub and the client's page
/// are mapped too). Its endpoints are what the cabinet answers.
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
    public RealPipeline()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(IEndpoint).Assembly.GetName().Name,
            EnvironmentName = Environments.Development,
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = "Host=localhost;Database=odc_never_opened",
            ["Spa:Root"] = _client,
        });
        File.WriteAllText(Path.Combine(_client, "index.html"), "<!doctype html>");
        builder.Services
            .AddApplication()
            .AddInfrastructure(builder.Configuration, builder.Environment)
            .AddWebServices(builder.Configuration);

        App = builder.Build();
        App.UseWebPipeline();
    }

    /// <summary>
    /// Gets the host.
    /// </summary>
    public WebApplication App { get; }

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
