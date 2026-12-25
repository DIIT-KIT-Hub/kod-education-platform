using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.GetResolutionSignature;

/// <summary>
/// Reads a signed statement for whoever reads the resolution.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who reads the resolution.</param>
internal sealed class GetResolutionSignatureHandler(OrganizationDbContext db, ResolutionDesk desk)
    : IRequestHandler<GetResolutionSignatureQuery, Result<ResolutionSignatureDetailsDto>>
{
    /// <inheritdoc />
    public async Task<Result<ResolutionSignatureDetailsDto>> HandleAsync(GetResolutionSignatureQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (_, var resolution))
        {
            return ResolutionDesk.NotFound();
        }

        var signature = await db.ResolutionSignatures.AsNoTracking()
            .Where(s => s.Id == request.SignatureId && s.ResolutionId == request.Id)
            .Select(static s => new { s.Id, s.Statement, s.SignedAt, s.CertificateIssuer, s.CertificateSerialNumber, s.Wording })
            .FirstOrDefaultAsync(cancellationToken);
        if (signature is null)
        {
            return ResolutionDesk.NotFound();
        }

        return new ResolutionSignatureDetailsDto(
            signature.Id,
            Encoding.UTF8.GetString(signature.Statement),
            signature.SignedAt,
            signature.CertificateIssuer,
            signature.CertificateSerialNumber,
            signature.Wording == resolution.Wording);
    }
}
