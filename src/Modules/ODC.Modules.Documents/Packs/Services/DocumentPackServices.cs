namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// The services of the packs of document types.
/// </summary>
internal static class DocumentPackServices
{
    /// <summary>
    /// Registers the services.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentPacks(this IServiceCollection services) => services.AddScoped<DocumentPackPlanner>();
}
