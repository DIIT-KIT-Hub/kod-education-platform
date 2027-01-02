using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Import.Persistence;

/// <summary>
/// The sets of the imports.
/// </summary>
internal static class DocumentImportsData
{
    extension(OrganizationDbContext db)
    {
        /// <summary>
        /// Gets the imports of documents signed elsewhere.
        /// </summary>
        public DbSet<DocumentImport> DocumentImports => db.Set<DocumentImport>();

        /// <summary>
        /// Gets their signatures.
        /// </summary>
        public DbSet<ImportedSignature> ImportedSignatures => db.Set<ImportedSignature>();

        /// <summary>
        /// Gets the reports of their checks by the trusted lists of the EU.
        /// </summary>
        public DbSet<EuropeanReport> EuropeanReports => db.Set<EuropeanReport>();
    }
}
