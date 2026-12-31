using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Packages.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Seals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;

/// <summary>
/// Reads the annexes the user sees, each by the rule of every document and, while the author corrects the package, as it
/// was sent (<see cref="DocumentVisibility.FindShownVersionAsync"/>).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who sees a document.</param>
/// <param name="visibility">Which version of a document the user sees.</param>
/// <param name="steps">Which step the user may take with a key: their own, or that of an absent colleague.</param>
/// <param name="rules">Tells which annexes stay as they were received.</param>
internal sealed class ListAnnexesHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility, SigningSteps steps, DocumentAnnexes rules)
    : IRequestHandler<ListAnnexesQuery, Result<IReadOnlyList<AnnexDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AnnexDto>>> HandleAsync(ListAnnexesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        if (!await desk.IsVisibleAsync(request.DocumentId, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var visible = await visibility.FindAnnexesAsync(request.DocumentId, cancellationToken);
        var annexes = await ModelRules.InSnapshotAsync(
            db,
            ct => visible
                .Include(static d => d.Signers)
                .Include(static d => d.Signatures)
                .Include(static d => d.AnnulledSignatures)
                .Include(static d => d.DocumentType)
                .Include(static d => d.SentVersion!.DocumentType)
                .Include(static d => d.SentVersion!.Signers)
                .AsSplitQuery()
                .OrderBy(static d => d.PackageOrder)
                .ThenBy(static d => d.Id)
                .ToListAsync(ct),
            cancellationToken);

        var main = await db.Documents.AsNoTracking().IgnoreAutoIncludes().SingleAsync(d => d.Id == request.DocumentId, cancellationToken);
        var received = await rules.FindReceivedAsync(main, annexes, cancellationToken);
        var rows = new List<AnnexDto>(annexes.Count);
        foreach (var annex in annexes)
        {
            var sent = await visibility.FindShownVersionAsync(annex, cancellationToken);
            var mayChange = annex.AuthorId == me && annex.IsEditable && currentUser.Has(Permissions.Documents.Create);
            rows.Add(Describe(annex, sent, await steps.FindAsync(annex, me, cancellationToken), mayChange, received.Contains(annex.Id)));
        }

        return Result<IReadOnlyList<AnnexDto>>.Success(rows);
    }

    /// <summary>
    /// Describes an annex.
    /// </summary>
    /// <param name="annex">The annex.</param>
    /// <param name="sent">The version it is shown from, or <see langword="null"/> for the document as it is.</param>
    /// <param name="step">What it waits for from the current user, their own step or another's, if anything.</param>
    /// <param name="mayChange">Whether the current user may change it now.</param>
    /// <param name="isReceived">Whether it stays as it was received.</param>
    /// <returns>The description.</returns>
    private static AnnexDto Describe(Document annex, SentVersion? sent, SigningStep? step, bool mayChange, bool isReceived)
    {
        var file = sent?.File ?? annex.File;
        var type = sent?.DocumentType ?? annex.DocumentType!;

        // The members of a group another one signed for are asked for nothing any more.
        var signers = sent is null
            ? annex.Signers.Where(static s => RouteRules.ActsWithKey(s.Role) && s.Status != SignerStatus.Superseded).Select(static s => s.Status).ToList()
            : sent.Signers.Where(static s => RouteRules.ActsWithKey(s.Role) && s.Status != SignerStatus.Superseded).Select(static s => s.Status).ToList();
        var combined = annex.FirstSignature is { } first && SignatureChain.IsCumulative(first.Format) ? annex.LatestSignature?.Id : null;
        return new AnnexDto(
            annex.Id,
            annex.RegistrationNumber,
            sent?.Title ?? annex.Title,
            sent is null ? annex.Description : sent.Description,
            new DocumentTypeRefDto(type.Id, DocumentTypeNames.Display(type.Name, type.IsBuiltIn)),
            new DocumentFileInfoDto(file.FileName, file.ContentType, file.Size, file.Sha256, file.IsPdf),
            DocumentFieldValueDto.Of(sent?.Fields ?? annex.Fields),
            annex.Status,
            sent is null ? SignatureProfileDto.Of(annex) : SignatureProfileDto.Of(sent),
            signers.Count(static s => s == SignerStatus.Signed),
            signers.Count,
            step is { IsSeal: false },
            combined,
            annex.CanBeDeleted,
            mayChange ? annex.Revision : null,
            step is { IsSeal: true },
            isReceived);
    }
}
