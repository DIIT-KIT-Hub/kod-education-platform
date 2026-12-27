using ODC.Modules.Documents.Documents.Capture.Queries.ReadIncomingFile;
using ODC.Modules.Documents.Registration.Commands.CreateRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.DeleteRegistrationJournal;
using ODC.Modules.Documents.Registration.Commands.RegisterDocument;
using ODC.Modules.Documents.Registration.Commands.RegisterIncomingDocument;
using ODC.Modules.Documents.Registration.Commands.UpdateDocumentRegistration;
using ODC.Modules.Documents.Registration.Commands.UpdateRegistrationJournal;
using ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;
using ODC.Modules.Documents.Registration.Queries.ExportJournal;
using ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;
using ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;
using ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;
using ODC.Modules.Documents.Registration.Queries.ListJournalEntries;
using ODC.Modules.Documents.Registration.Queries.ListJournalUnits;
using ODC.Modules.Documents.Registration.Queries.ListRegistrationJournals;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Registration.Endpoints;

/// <summary>
/// The registration journals, the registration of documents and the incoming ones.
/// </summary>
internal static class RegistrationEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/registration-journals</c>, <c>/api/v1/incoming-documents</c> and the registration of a document.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapRegistration(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/registration-journals")
            .WithTags("RegistrationJournals")
            .RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage, Permissions.Documents.ManageJournals, Permissions.Documents.ManageTypes)
            .MapEndpoint<ListRegistrationJournalsEndpoint>()
            .MapEndpoint<ListJournalUnitsEndpoint>()
            .MapEndpoint<ListAwaitingRegistrationEndpoint>()
            .MapEndpoint<ListJournalEntriesEndpoint>()
            .MapEndpoint<ExportJournalEndpoint>()
            .MapEndpoint<CreateRegistrationJournalEndpoint>()
            .MapEndpoint<UpdateRegistrationJournalEndpoint>()
            .MapEndpoint<DeleteRegistrationJournalEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/incoming-documents")
            .WithTags("IncomingDocuments")
            .RequirePermission(Permissions.Documents.Register)
            .MapEndpoint<GetIncomingOptionsEndpoint>()
            .MapEndpoint<CheckIncomingDuplicateEndpoint>()
            .MapEndpoint<ReadIncomingFileEndpoint>()
            .MapEndpoint<RegisterIncomingDocumentEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentRegistrationEndpoint>()
            .MapEndpoint<RegisterDocumentEndpoint>()
            .MapEndpoint<UpdateDocumentRegistrationEndpoint>();
    }
}
