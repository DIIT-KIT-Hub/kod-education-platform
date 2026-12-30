using ODC.Modules.People.Users.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.Users.Queries.ExportUsers;

/// <summary>
/// Only a platform administrator filters by a taxpayer number: anyone else is refused before anything is ordered.
/// </summary>
/// <param name="directory">The user administration rules.</param>
internal sealed class ExportUsersCheck(UserDirectory directory) : IReportOrderCheck<ExportUsersQuery>
{
    /// <inheritdoc />
    public Task<Error?> CheckAsync(ExportUsersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Task.FromResult(directory.CheckTaxNumberFilter(query.TaxNumber));
    }
}
