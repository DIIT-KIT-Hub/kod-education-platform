using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Contracts.Services;

/// <summary>
/// What a contract opens to the person responsible for it. Only <see cref="DocumentVisibility"/> decides with it, which never
/// asks it for a guest.
/// </summary>
internal static class ContractGround
{
    /// <summary>
    /// The completed contracts a person is responsible for, the closed and the archived ones too: whoever is reminded of a
    /// contract can open it. A draft that names them opens nothing.
    /// </summary>
    /// <param name="db">The organization's database.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The cards.</returns>
    public static IQueryable<ContractTerms> KeptBy(OrganizationDbContext db, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.ContractTerms.Where(t => t.ResponsibleId == userId
            && t.Document!.DocumentType!.IsContract
            && (t.Document.Status == DocumentStatus.Signed
                || t.Document.Status == DocumentStatus.Approved
                || t.Document.ArchivedFrom == DocumentStatus.Signed
                || t.Document.ArchivedFrom == DocumentStatus.Approved));
    }
}
