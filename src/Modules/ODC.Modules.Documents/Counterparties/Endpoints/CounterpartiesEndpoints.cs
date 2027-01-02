using ODC.Modules.Documents.Counterparties.Commands.CreateCounterparty;
using ODC.Modules.Documents.Counterparties.Commands.DeleteCounterparty;
using ODC.Modules.Documents.Counterparties.Commands.SetCounterpartyStatus;
using ODC.Modules.Documents.Counterparties.Commands.UpdateCounterparty;
using ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;
using ODC.Modules.Documents.Counterparties.Queries.GetCounterparty;
using ODC.Modules.Documents.Counterparties.Queries.GetCounterpartyImportTemplate;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterparties;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyContacts;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyDocuments;
using ODC.Modules.Documents.Counterparties.Queries.ListCounterpartyOptions;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Counterparties.Endpoints;

/// <summary>
/// The directory of counterparties of the organization. A file of an import goes to the loading service
/// (<c>POST /api/v1/imports/documents.counterparties</c>).
/// </summary>
internal static class CounterpartiesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/counterparties</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapCounterparties(this IEndpointRouteBuilder endpoints)
    {
        // Whoever registers correspondence picks a correspondent without reading the rest of the directory, and so does
        // whoever names the other sides of a deal.
        endpoints.MapGroup($"{ApiRoutes.Root}/counterparties")
            .WithTags("Counterparties")
            .RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage, Permissions.Documents.Register, Permissions.Deals.Manage)
            .MapEndpoint<ListCounterpartyOptionsEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/counterparties")
            .WithTags("Counterparties")
            .RequirePermission(Permissions.Documents.Create, Permissions.Counterparties.Manage)
            .MapEndpoint<ListCounterpartiesEndpoint>()
            .MapEndpoint<ListCounterpartyContactsEndpoint>()
            .MapEndpoint<ExportCounterpartiesEndpoint>()
            .MapEndpoint<GetCounterpartyImportTemplateEndpoint>()
            .MapEndpoint<GetCounterpartyEndpoint>()
            .MapEndpoint<ListCounterpartyDocumentsEndpoint>()
            .MapEndpoint<CreateCounterpartyEndpoint>()
            .MapEndpoint<UpdateCounterpartyEndpoint>()
            .MapEndpoint<SetCounterpartyStatusEndpoint>()
            .MapEndpoint<DeleteCounterpartyEndpoint>();
    }
}
