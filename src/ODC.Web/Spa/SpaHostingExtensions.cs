using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.Web.Spa;

/// <summary>
/// Serves the single-page application at the root of the site, from the same origin as the API, in development and in
/// production alike: its static files (hashed bundles cached for a year, everything else revalidated) and
/// <c>index.html</c> for every client-side route.
/// </summary>
internal static partial class SpaHostingExtensions
{
    /// <summary>
    /// The path under which the client lived during the migration from the server-rendered pages; old links and
    /// bookmarks still work.
    /// </summary>
    private const string FormerBasePath = "/app";

    /// <summary>
    /// Why the client's page answers during a maintenance.
    /// </summary>
    private const string ClientReason = "the client's page shows the maintenance";

    /// <summary>
    /// The MIME types of the client's files: the known ones and those the PDF viewer reads (<c>assets/pdf</c>: character
    /// maps and Type 1 fonts). A file of an unknown type is not served at all.
    /// </summary>
    private static readonly FileExtensionContentTypeProvider ContentTypes = new()
    {
        Mappings =
        {
            [".bcmap"] = "application/octet-stream",
            [".pfb"] = "application/octet-stream",
        },
    };

    /// <param name="app">The web application.</param>
    extension(WebApplication app)
    {
        /// <summary>
        /// Adds the static file middleware of the application folder.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication UseSpaFiles()
        {
            if (app.SpaFiles() is { } files)
            {
                app.UseStaticFiles(new StaticFileOptions
                {
                    FileProvider = files,
                    ContentTypeProvider = ContentTypes,
                    OnPrepareResponse = static context => SetCacheHeaders(context.Context.Response, context.Context.Request.Path),
                });
            }

            return app;
        }

        /// <summary>
        /// Maps <c>index.html</c> as the fallback of every client-side route. Unknown API addresses stay 404 problem
        /// details, and the former <c>/app/…</c> addresses redirect to the same page at the root. Any other address
        /// nothing answers at (a file that does not exist) is 404 for everybody: no token is read for it (review PIPE-03),
        /// so without an endpoint of its own the fallback policy would challenge it, signed in or not. During a maintenance
        /// all of it answers but the unknown API addresses: a 404 there would tell a program that the address is gone.
        /// </summary>
        /// <returns>The web application.</returns>
        public WebApplication MapSpaFallback()
        {
            app.Map("/api/{**path}", static () => Results.Problem(statusCode: StatusCodes.Status404NotFound))
                .AllowAnonymous()
                .WithMetadata(new WithoutSignInAttribute())
                .ExcludeFromDescription();
            app.MapGet(FormerBasePath, FormerPage).AllowAnonymous().WithMetadata(new WithoutSignInAttribute()).WorksDuringMaintenance(ClientReason).ExcludeFromDescription();
            app.MapGet($"{FormerBasePath}/{{**path}}", FormerPage).AllowAnonymous().WithMetadata(new WithoutSignInAttribute()).WorksDuringMaintenance(ClientReason).ExcludeFromDescription();

            app.MapFallback("{**path}", static () => Results.StatusCode(StatusCodes.Status404NotFound))
                .AllowAnonymous()
                .WithMetadata(new WithoutSignInAttribute())
                .WorksDuringMaintenance("a file that does not exist: nothing of the cabinet is read")
                .ExcludeFromDescription();

            if (app.SpaFiles() is { } files)
            {
                app.MapFallbackToFile("{*path:nonfile}", "index.html", new StaticFileOptions
                {
                    FileProvider = files,
                    OnPrepareResponse = static context => context.Context.Response.Headers.CacheControl = "no-cache",
                })
                .AllowAnonymous()
                .WithMetadata(new WithoutSignInAttribute())
                .WorksDuringMaintenance(ClientReason);
            }

            return app;
        }

        /// <summary>
        /// Opens the folder of the built application.
        /// </summary>
        /// <returns>The file provider, or <see langword="null"/> when the client is not built.</returns>
        private PhysicalFileProvider? SpaFiles()
        {
            var options = app.Services.GetRequiredService<IOptions<SpaOptions>>().Value;
            var root = Path.GetFullPath(options.Root, app.Environment.ContentRootPath);
            if (Directory.Exists(root))
            {
                return new PhysicalFileProvider(root);
            }

            LogSpaMissing(app.Logger, root);
            return null;
        }
    }

    /// <summary>
    /// Sets the cache headers of a client file: hashed bundles never change, the rest is revalidated.
    /// </summary>
    /// <param name="response">The response.</param>
    /// <param name="path">The request path.</param>
    private static void SetCacheHeaders(HttpResponse response, PathString path)
        => response.Headers.CacheControl = path.StartsWithSegments("/assets", StringComparison.OrdinalIgnoreCase)
            ? "public, max-age=31536000, immutable"
            : CacheControlHeaderValue.NoCacheString;

    /// <summary>
    /// Redirects a former <c>/app/…</c> address to the same page at the root, with its query string.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>The redirect.</returns>
    private static IResult FormerPage(HttpContext context)
    {
        // "/app//evil.example" would leave the site, and LocalRedirect throws for it as for a control character ("/app/%0a"),
        // which let anybody fill the log with errors (review PIPE-02): such an address goes to the root. The path is decoded,
        // so it is encoded again: a header takes only ASCII.
        var path = context.Request.Path.Value![FormerBasePath.Length..] is { Length: > 0 } rest ? rest : "/";
        var query = context.Request.QueryString.ToUriComponent();
        var local = path.StartsWith('/')
            && !path.StartsWith("//", StringComparison.Ordinal)
            && !path.StartsWith("/\\", StringComparison.Ordinal)
            && !path.Any(char.IsControl)
            && query.All(static character => char.IsBetween(character, ' ', '~'));
        return Results.LocalRedirect(local ? $"{new PathString(path).ToUriComponent()}{query}" : "/");
    }

    /// <summary>
    /// Logs that the client application is missing.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="root">The expected folder.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The client application is not built ({Root}); run `pnpm dev` or `pnpm build` in src/ODC.Client")]
    private static partial void LogSpaMissing(ILogger logger, string root);
}
