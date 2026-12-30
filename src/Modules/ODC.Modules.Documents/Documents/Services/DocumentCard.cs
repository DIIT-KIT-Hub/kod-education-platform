using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Comments.Services;
using ODC.Modules.Documents.Documents.Links.Services;
using ODC.Modules.Documents.Documents.Options;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintSignatureSheet;
using ODC.Modules.Documents.Documents.PrintedForms.Queries.PrintVerificationProtocol;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.Documents.Register.Services;
using ODC.Modules.Documents.Documents.Views.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The services of the document register and of the card's sections: its history, views and comments.
/// </summary>
internal static class DocumentCard
{
    /// <summary>
    /// Registers the services and the rate limits.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static void AddDocumentCard(this IServiceCollection services)
    {
        services.AddScoped<DocumentRegister>();
        services.AddScoped<DocumentAccess>();
        services.AddScoped<DocumentActivity>();
        services.AddScoped<DocumentCommentDesk>();
        services.AddScoped<DocumentLinkDesk>();
        services.AddScoped<DocumentPackages>();
        services.AddScoped<DocumentAnnexes>();
        services.AddReportJob<ExportDocumentsQuery>("documents.register");
        services.AddReportJob<PrintSignatureSheetQuery>("documents.signature-sheet");
        services.AddReportJob<PrintVerificationProtocolQuery>("documents.verification-protocol");
        services.AddScoped<IReportOrderCheck<PrintSignatureSheetQuery>, PrintSignatureSheetCheck>();
        services.AddScoped<IReportOrderCheck<PrintVerificationProtocolQuery>, PrintVerificationProtocolCheck>();

        services.AddOptions<DocumentCardRateLimitOptions>().BindConfiguration(RateLimitOptions.SectionName).ValidateDataAnnotations().ValidateOnStart();
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<DocumentCardRateLimitOptions>>(static (options, settings) =>
        {
            var limits = settings.Value;
            options.AddPolicy(DocumentCardRateLimitPolicies.DocumentComments, context => PersonRateLimits.Within(
                context,
                DocumentCardRateLimitPolicies.DocumentComments,
                (limits.DocumentComments, TimeSpan.FromMinutes(1)),
                (limits.DocumentCommentsPerHour, TimeSpan.FromHours(1))));
            options.AddPolicy(DocumentCardRateLimitPolicies.DocumentViews, context => PersonRateLimits.Within(
                context,
                DocumentCardRateLimitPolicies.DocumentViews,
                limits.DocumentViews,
                TimeSpan.FromMinutes(1)));
            options.AddPolicy(DocumentCardRateLimitPolicies.DocumentLinks, context => PersonRateLimits.Within(
                context,
                DocumentCardRateLimitPolicies.DocumentLinks,
                limits.DocumentLinks,
                TimeSpan.FromMinutes(1)));
            options.AddPolicy(DocumentCardRateLimitPolicies.DocumentTypes, context => PersonRateLimits.Within(
                context,
                DocumentCardRateLimitPolicies.DocumentTypes,
                limits.DocumentTypes,
                TimeSpan.FromMinutes(1)));
            options.AddPolicy(DocumentCardRateLimitPolicies.DocumentAnnexes, context => PersonRateLimits.Within(
                context,
                DocumentCardRateLimitPolicies.DocumentAnnexes,
                limits.DocumentAnnexes,
                TimeSpan.FromMinutes(1)));
        });
    }
}
