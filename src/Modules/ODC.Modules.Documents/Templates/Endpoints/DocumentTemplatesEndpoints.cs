using ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;
using ODC.Modules.Documents.Templates.Commands.DeleteDocumentTemplate;
using ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;
using ODC.Modules.Documents.Templates.Queries.DownloadDocumentTemplate;
using ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;
using ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;
using ODC.Modules.Documents.Templates.Queries.ListTemplateFields;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Templates.Endpoints;

/// <summary>
/// The templates documents are made from.
/// </summary>
internal static class DocumentTemplatesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/document-templates</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentTemplates(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/document-templates")
            .WithTags("DocumentTemplates")
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.ManageTypes)
            .MapEndpoint<ListDocumentTemplatesEndpoint>()
            .MapEndpoint<ListManagedDocumentTemplatesEndpoint>()
            .MapEndpoint<ListTemplateFieldsEndpoint>()
            .MapEndpoint<DownloadDocumentTemplateEndpoint>()
            .MapEndpoint<CreateDocumentTemplateEndpoint>()
            .MapEndpoint<UpdateDocumentTemplateEndpoint>()
            .MapEndpoint<DeleteDocumentTemplateEndpoint>();
}
