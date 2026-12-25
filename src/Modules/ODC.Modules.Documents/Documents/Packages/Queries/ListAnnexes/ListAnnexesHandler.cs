using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.Modules.Documents.Documents.Persistence;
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
/// <param name="acting">Whose step the user may take: their own, or that of an absent colleague.</param>
internal sealed class ListAnnexesHandler(OrganizationDbContext db, ICurrentUser currentUser, DocumentService desk, DocumentVisibility visibility, RouteActing acting)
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

        var visible = await visibility.FilterVisibleAsync(db.Documents.AsNoTracking().Where(d => d.PackageId == request.DocumentId), cancellationToken);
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

        var maySign = currentUser.Has(Permissions.Documents.Sign);
        var rows = new List<AnnexDto>(annexes.Count);
        foreach (var annex in annexes)
        {
            var sent = await visibility.FindShownVersionAsync(annex, cancellationToken);
            var canSign = maySign && await acting.FindAsync(annex, me, ParticipantRole.Sign, cancellationToken) is not null;
            rows.Add(Describe(annex, sent, canSign));
        }

        return Result<IReadOnlyList<AnnexDto>>.Success(rows);
    }

    /// <summary>
    /// Describes an annex.
    /// </summary>
    /// <param name="annex">The annex.</param>
    /// <param name="sent">The version it is shown from, or <see langword="null"/> for the document as it is.</param>
    /// <param name="canSign">Whether it waits for the signature of the current user, their own or in another's place.</param>
    /// <returns>The description.</returns>
    private static AnnexDto Describe(Document annex, SentVersion? sent, bool canSign)
    {
        var file = sent?.File ?? annex.File;
        var type = sent?.DocumentType ?? annex.DocumentType!;

        // The members of a group another one signed for are asked for nothing any more.
        var signers = sent is null
            ? annex.Signers.Where(static s => s.Role == ParticipantRole.Sign && s.Status != SignerStatus.Superseded).Select(static s => s.Status).ToList()
            : sent.Signers.Where(static s => s.Role == ParticipantRole.Sign && s.Status != SignerStatus.Superseded).Select(static s => s.Status).ToList();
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
            canSign,
            combined,
            annex.CanBeDeleted);
    }
}
