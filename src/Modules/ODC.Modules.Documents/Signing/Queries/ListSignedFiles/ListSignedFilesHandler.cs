using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// Lists the current user's signed files of this organization.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="options">The signing settings.</param>
internal sealed class ListSignedFilesHandler(OrganizationDbContext db, ICurrentUser currentUser, IOptions<SigningOptions> options)
    : IRequestHandler<ListSignedFilesQuery, Result<SignedFilesDto>>
{
    /// <inheritdoc />
    public async Task<Result<SignedFilesDto>> HandleAsync(ListSignedFilesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var mine = db.SignedFiles.AsNoTracking().Where(f => f.OwnerId == me);
        var used = await mine.SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        if (request.Search is { } search)
        {
            var term = search;
            mine = mine.Where(f => f.Title.Contains(term));
        }

        var page = await (request.SortBy switch
            {
                "title" => mine.OrderByDirection(static f => f.Title, request.IsDescending),
                "size" => mine.OrderByDirection(static f => f.TotalSize, request.IsDescending),
                "created" => mine.OrderByDirection(static f => f.CreatedAt, request.IsDescending),
                _ => mine.OrderByDescending(static f => f.CreatedAt),
            })
            .ThenById()
            .Select(static f => new SignedFileDto(
                f.Id,
                f.Title,
                f.FileCount,
                f.Format,
                f.Packaging,
                f.Level,
                f.Signature.FileName,
                f.TotalSize,
                f.CreatedAt,
                f.SignedAt,
                f.Check,
                f.Unverified,
                f.Certificate == null ? null : f.Certificate.SubjectFullName,
                f.Certificate == null ? null : f.Certificate.IssuerName,
                f.Originals.OrderBy(static o => o.File.FileName).Select(static o => new SignedFileOriginalDto(o.Id, o.File.FileName, o.File.Size)).ToList()))
            .ToPagedResultAsync(request, cancellationToken);
        return new SignedFilesDto(page, used, options.Value.SignedFiles.PersonQuota());
    }
}
