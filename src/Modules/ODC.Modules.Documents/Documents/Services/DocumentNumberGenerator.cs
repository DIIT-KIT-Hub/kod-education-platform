using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Issues registration numbers by the template of the document's type. A type that shares the organization's counter takes the
/// next value of its PostgreSQL sequence; one that counts on its own moves its row of the Kyiv year in the caller's
/// transaction, so parallel registrations of the type wait for each other and a refused one leaves no gap.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class DocumentNumberGenerator(OrganizationDbContext db, TimeProvider timeProvider) : IDocumentNumberGenerator
{
    /// <summary>
    /// How many times a number another document has is passed over. Each time the counter goes past every number of the
    /// same form at once.
    /// </summary>
    private const int Attempts = 5;

    /// <summary>
    /// How far the organization's counter goes at once.
    /// </summary>
    private const long LongestStep = 100_000;

    /// <inheritdoc />
    public async Task<string> GetNextAsync(DocumentType type, string unitCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), KyivTime.Zone).DateTime);
        var (prefix, suffix) = NumberTemplates.Around(type.NumberTemplate, type.Code, unitCode, today);
        if (prefix.Length + NumberTemplates.CounterDigits + suffix.Length > Document.RegistrationNumberMaxLength)
        {
            throw new DomainException(Texts.T("Номер за шаблоном цього виду документа виходить довшим за {0} символів. Зверніться до адміністратора, щоб він скоротив шаблон.", Document.RegistrationNumberMaxLength));
        }

        var next = type.HasOwnNumbers
            ? await TakeOwnAsync(type.Id, today.Year, 0, cancellationToken)
            : await TakeSharedAsync(1, cancellationToken);
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var number = $"{prefix}{NumberTemplates.Write(next)}{suffix}";
            if (!await db.Documents.AnyAsync(d => d.RegistrationNumber == number, cancellationToken)
                && !await db.DestroyedDocuments.AnyAsync(d => d.RegistrationNumber == number, cancellationToken))
            {
                return number;
            }

            // The numbering of the type changed, or another type had this template before: its documents keep their numbers.
            var last = await FindLastAsync(prefix, suffix, cancellationToken);
            next = type.HasOwnNumbers
                ? await TakeOwnAsync(type.Id, today.Year, last, cancellationToken)
                : await TakeSharedAsync(Math.Clamp(last - next + 1, 1, LongestStep), cancellationToken);
        }

        throw new DomainException(Texts.T("Не вдалося підібрати вільний номер документа. Зверніться до адміністратора, щоб він змінив шаблон номера."));
    }

    /// <summary>
    /// Takes the next number of a type that counts on its own.
    /// </summary>
    /// <param name="typeId">The type.</param>
    /// <param name="year">The Kyiv year.</param>
    /// <param name="after">The number it must be greater than.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    private async Task<long> TakeOwnAsync(Guid typeId, int year, long after, CancellationToken cancellationToken)
    {
        var taken = await db.Database
            .SqlQuery<long>($"""
                INSERT INTO document_type_counters (type_id, year, last_number) VALUES ({typeId}, {year}, {after} + 1)
                ON CONFLICT (type_id, year) DO UPDATE SET last_number = GREATEST(document_type_counters.last_number, {after}) + 1
                RETURNING last_number AS "Value"
                """)
            .ToListAsync(cancellationToken);
        return taken[0];
    }

    /// <summary>
    /// Takes the next number of the organization's counter.
    /// </summary>
    /// <param name="step">How far it goes: one, or past the numbers other documents have.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number.</returns>
    private async Task<long> TakeSharedAsync(long step, CancellationToken cancellationToken)
    {
        var taken = await db.Database
            .SqlQuery<long>($"""
                SELECT max(step.number) AS "Value" FROM (SELECT nextval({DocumentConfiguration.NumberSequence}::regclass) AS number FROM generate_series(1, {step})) AS step
                """)
            .ToListAsync(cancellationToken);
        return taken[0];
    }

    /// <summary>
    /// Finds the greatest number of the documents, the destroyed ones too, whose numbers have the same text around it.
    /// </summary>
    /// <param name="prefix">The text before it.</param>
    /// <param name="suffix">The text after it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number, or 0.</returns>
    private async Task<long> FindLastAsync(string prefix, string suffix, CancellationToken cancellationToken)
    {
        var found = await db.Database
            .SqlQuery<long>($$"""
                SELECT COALESCE(max(CASE WHEN found.number ~ '^[0-9]{6,18}$' THEN found.number::bigint END), 0) AS "Value"
                FROM (
                    SELECT substr(registration_number, {{prefix.Length + 1}}, GREATEST(length(registration_number) - {{prefix.Length + suffix.Length}}, 0)) AS number
                    FROM (SELECT registration_number FROM documents UNION ALL SELECT registration_number FROM destroyed_documents) AS every
                    WHERE starts_with(registration_number, {{prefix}}) AND right(registration_number, {{suffix.Length}}) = {{suffix}}
                ) AS found
                """)
            .ToListAsync(cancellationToken);
        return found[0];
    }
}
