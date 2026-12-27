using ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;
using ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.CancelDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.CloseCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.CreateCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.FileDocument;
using ODC.Modules.Documents.CaseFiles.Commands.LiftLegalHold;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;
using ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.RollOverCaseFiles;
using ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;
using ODC.Modules.Documents.CaseFiles.Commands.UpdateCaseFile;
using ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.DownloadLongTermCopy;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;
using ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;
using ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;
using ODC.Modules.Documents.CaseFiles.Queries.GetCaseFile;
using ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;
using ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;
using ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;
using ODC.Modules.Documents.CaseFiles.Queries.ListCaseFiles;
using ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileUnits;
using ODC.Modules.Documents.CaseFiles.Queries.ListCaseFileYears;
using ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;
using ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.CaseFiles.Endpoints;

/// <summary>
/// The nomenclature of cases, filing, the acts of destruction and the report of long-term keeping.
/// </summary>
internal static class CaseFilesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/case-files</c>, <c>/api/v1/legal-holds</c>, <c>/api/v1/destruction-acts</c>,
    /// <c>/api/v1/document-integrity</c> and what a document has of them.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapCaseFiles(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/case-files")
            .WithTags("CaseFiles")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ListCaseFilesEndpoint>()
            .MapEndpoint<ListCaseFileYearsEndpoint>()
            .MapEndpoint<ListCaseFileUnitsEndpoint>()
            .MapEndpoint<GetCaseFileEndpoint>()
            .MapEndpoint<GetCaseInventoryEndpoint>()
            .MapEndpoint<DownloadCaseArchiveEndpoint>()
            .MapEndpoint<GetCaseEvidenceEndpoint>()
            .MapEndpoint<VerifyCaseEvidenceEndpoint>()
            .MapEndpoint<CreateCaseFileEndpoint>()
            .MapEndpoint<RollOverCaseFilesEndpoint>()
            .MapEndpoint<UpdateCaseFileEndpoint>()
            .MapEndpoint<CloseCaseFileEndpoint>()
            .MapEndpoint<TransferCaseFileEndpoint>()
            .MapEndpoint<PlaceCaseFileHoldEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("CaseFiles")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentCaseFileEndpoint>()
            .MapEndpoint<FileDocumentEndpoint>()
            .MapEndpoint<PlaceDocumentHoldEndpoint>()
            .MapEndpoint<GetLongTermCopiesEndpoint>()
            .MapEndpoint<DownloadLongTermCopyEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/legal-holds")
            .WithTags("CaseFiles")
            .RequirePermission(Permissions.Documents.Destroy)
            .MapEndpoint<LiftLegalHoldEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/destruction-acts")
            .WithTags("CaseFiles")
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .MapEndpoint<ListDestructionActsEndpoint>()
            .MapEndpoint<GetDestructionActEndpoint>()
            .MapEndpoint<PrepareDestructionActEndpoint>()
            .MapEndpoint<ApproveDestructionActEndpoint>()
            .MapEndpoint<RefuseDestructionActEndpoint>()
            .MapEndpoint<CancelDestructionActEndpoint>()
            .MapEndpoint<ExecuteDestructionActEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/document-integrity")
            .WithTags("CaseFiles")
            .RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)
            .MapEndpoint<ListIntegrityChecksEndpoint>()
            .MapEndpoint<AcknowledgeIntegrityFailureEndpoint>();
    }
}
