using ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;
using ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;
using ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;
using ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;
using ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContractTotals;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContractUnits;
using ODC.Modules.Documents.Documents.Contracts.Queries.SearchContractPeople;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Contracts.Endpoints;

/// <summary>
/// The contracts: the card of a document and the register.
/// </summary>
internal static class ContractEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/documents/{id}/contract</c> and <c>/api/v1/contracts</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapContracts(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Contracts")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetContractEndpoint>()
            .MapEndpoint<SetContractTermsEndpoint>()
            .MapEndpoint<NoteDisagreementsEndpoint>()
            .MapEndpoint<TerminateContractEndpoint>()
            .MapEndpoint<CompleteContractEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/contracts")
            .WithTags("Contracts")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListContractsEndpoint>()
            .MapEndpoint<GetContractTotalsEndpoint>()
            .MapEndpoint<ExportContractsEndpoint>()
            .MapEndpoint<SearchContractPeopleEndpoint>()
            .MapEndpoint<ListContractUnitsEndpoint>();
    }
}
