using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.IssueResolutionStatement;

/// <summary>
/// Checks that the person may sign the resolution as it was shown to them and writes the statement; nothing is stored. Like
/// a signature of a document it needs a taxpayer number the person confirmed, told before any key is read.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The rules of the resolutions.</param>
/// <param name="taxNumbers">The taxpayer numbers of the accounts.</param>
/// <param name="statements">Writes the statements.</param>
internal sealed class IssueResolutionStatementHandler(OrganizationDbContext db, ResolutionDesk desk, SignerTaxNumbers taxNumbers, ResolutionStatements statements)
    : IRequestHandler<IssueResolutionStatementCommand, Result<ResolutionStatementDto>>
{
    /// <inheritdoc />
    public async Task<Result<ResolutionStatementDto>> HandleAsync(IssueResolutionStatementCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (var view, var resolution))
        {
            return ResolutionDesk.NotFound();
        }

        if (await desk.CheckSignerAsync(view, resolution, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (resolution.Revision != request.Revision)
        {
            return Error.Concurrency();
        }

        return await DomainErrors.RunGuardedAsync<ResolutionStatementDto>(async () =>
        {
            resolution.EnsureSignable(view.Moment, view.Tree.Find(resolution.ParentId));
            var number = await taxNumbers.RequireConfirmedAsync(view.UserId, cancellationToken);
            if (!number.IsSuccess)
            {
                return number.Error;
            }

            var people = resolution.Assignees.Select(static a => a.UserId).Append(resolution.AuthorId).ToList();
            var names = await db.Members.AsNoTracking()
                .Where(m => people.Contains(m.Id))
                .Select(static m => new { m.Id, Name = m.LastName + " " + m.FirstName + (m.MiddleName != null ? " " + m.MiddleName : string.Empty) })
                .ToDictionaryAsync(static m => m.Id, static m => m.Name, cancellationToken);
            var (token, statement) = statements.Issue(resolution, view.Document, names);
            return new ResolutionStatementDto(token, Convert.ToBase64String(statement.Text), statement.IssuedAt + ResolutionStatements.Lifetime);
        });
    }
}
