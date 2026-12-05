using ODC.Web.Modules.Documents.Contracts;
using ODC.Web.Modules.Organizations.Contracts;

namespace ODC.Web.Modules.Documents;

/// <summary>
/// Documents with signing routes and qualified electronic signatures: the documents, their verification on the
/// server, the file signing tool with its relay and trust list, and the home page.
/// </summary>
public sealed class DocumentsModule : IModule
{
    /// <inheritdoc />
    public string Name => "Documents";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services)
    {
        services.AddScoped<DocumentDesk>();
        services.AddScoped<DocumentFacts>();
        services.AddScoped<IDocumentFacts>(static provider => provider.GetRequiredService<DocumentFacts>());
        services.AddScoped<IOrganizationContent>(static provider => provider.GetRequiredService<DocumentFacts>());
    }
}
