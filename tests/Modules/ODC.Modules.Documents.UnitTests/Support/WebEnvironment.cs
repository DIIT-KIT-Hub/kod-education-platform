using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// A web host environment on a test folder: the content root is the folder, the web root its <c>wwwroot</c>.
/// </summary>
/// <param name="root">The content root.</param>
internal sealed class WebEnvironment(string root) : IWebHostEnvironment
{
    /// <inheritdoc />
    public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");

    /// <inheritdoc />
    public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

    /// <inheritdoc />
    public string ApplicationName { get; set; } = "ODC.Web";

    /// <inheritdoc />
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

    /// <inheritdoc />
    public string ContentRootPath { get; set; } = root;

    /// <inheritdoc />
    public string EnvironmentName { get; set; } = "Development";
}
