using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;

/// <summary>
/// Handles <see cref="GetExternalDocumentQuery"/>; the first opening is kept in the audit trail.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Checks the invitation.</param>
/// <param name="organization">The organization that invited.</param>
/// <param name="invitations">Writes the audit entry.</param>
/// <param name="options">How long a signed document stays available.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class GetExternalDocumentHandler(
    OrganizationDbContext db,
    ExternalDesk desk,
    OrganizationContext organization,
    ExternalInvitations invitations,
    IOptions<ExternalSigningOptions> options,
    IAuditLogger audit,
    TimeProvider time) : IRequestHandler<GetExternalDocumentQuery, Result<ExternalDocumentDto>>
{
    /// <inheritdoc />
    public async Task<Result<ExternalDocumentDto>> HandleAsync(GetExternalDocumentQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindAsync(proven: true, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var (invitation, _, signer) = found.Value;
        var document = found.Value.Document;
        var author = await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.Id == document.AuthorId, cancellationToken);
        var answer = new ExternalDocumentDto(
            organization.Require().Name,
            author?.FullName ?? string.Empty,
            signer.Name,
            document.RegistrationNumber,
            document.Title,
            document.SubmittedAt,
            document.File.FileName,
            document.File.Size,
            document.File.Sha256,
            document.File.ContentType,
            SignatureProfileDto.Of(document),
            document.Signatures.Count,
            document.IsAwaiting(signer.Id, ParticipantRole.Sign),
            invitation.IsLive ? invitation.ExpiresAt : null,
            invitation.IsLive ? null : invitation.EndedAt,
            invitation.IsLive ? null : invitation.EndedAt?.AddDays(options.Value.AccessAfterDecisionDays),
            signer.IsEuropean);
        if (invitation.Open(time.GetUtcNow()))
        {
            invitations.Record(AuditActions.ExternalOpened, document, signer.Id);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                // Opened twice at once, or changed just now: the next request decides anew.
                db.DiscardChanges();
                audit.Discard();
            }
        }

        return answer;
    }
}
