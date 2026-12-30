using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Counterparties.Persistence;
using ODC.Modules.Documents.Counterparties.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Counterparties.Commands.ImportCounterparties;

/// <summary>
/// Reads the workbook, applies every row to the counterparties it names and saves them all at once. A trial run and a file
/// with a wrong row take the very same way and are thrown away before the save, so both report what the import would.
/// </summary>
/// <remarks>
/// The loading service runs it in the background (<see cref="CounterpartyImportJob"/>), for the file was looked at for malware as
/// it was taken, and twice when a process died: what was saved is found unchanged then.
/// </remarks>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the directory.</param>
/// <param name="reader">Reads the uploaded tables.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class ImportCounterpartiesHandler(OrganizationDbContext db, CounterpartyDesk desk, ITableReader reader, IAuditLogger audit)
    : IRequestHandler<ImportCounterpartiesCommand, Result<CounterpartyImportReportDto>>
{
    /// <summary>
    /// The largest workbook (5 MB).
    /// </summary>
    public const long MaxImportSize = 5L * 1024 * 1024;

    /// <inheritdoc />
    public async Task<Result<CounterpartyImportReportDto>> HandleAsync(ImportCounterpartiesCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var file = request.File;
        if (file.Length > MaxImportSize)
        {
            return Error.Validation(Texts.T("Файл імпорту не може бути більшим за 5 МБ."));
        }

        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation(Texts.T("Підтримуються лише файли .xlsx."));
        }

        var table = await reader.ReadAsync(file.Content, file.Length, TableFormat.Xlsx, CounterpartySheet.MaxRows + 1, CounterpartySheet.MaxColumns, cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        var read = CounterpartySheet.Map(table.Value);
        if (!read.IsSuccess)
        {
            return read.Error;
        }

        var rows = read.Value;
        if (rows.Count == 0)
        {
            return Error.Validation(Texts.T("Файл не містить жодного рядка з даними."));
        }

        var errors = new List<CounterpartyImportErrorDto>();
        var plans = Plan(rows, errors);
        return await DomainErrors.RunGuardedAsync<CounterpartyImportReportDto>(async () =>
        {
            var (created, updated, unchanged) = await ApplyAsync(plans, errors, cancellationToken);
            var report = new CounterpartyImportReportDto(rows.Count, created, updated, unchanged, Applied: false, [.. errors.OrderBy(static e => e.Row)]);
            if (request.DryRun || errors.Count > 0)
            {
                db.DiscardChanges();
                return report;
            }

            if (created + updated == 0)
            {
                return report with { Applied = true };
            }

            audit.Add(AuditActions.CounterpartiesImported, details: $"Імпорт контрагентів: додано {created}, оновлено {updated}, без змін {unchanged}");
            var saved = await desk.SaveAsync(cancellationToken);
            return saved.IsSuccess ? report with { Applied = true } : saved.Error;
        });
    }

    /// <summary>
    /// Gathers the rows of each counterparty: those with one code, or, for a person without a code, with one name.
    /// </summary>
    /// <param name="rows">The rows of the file.</param>
    /// <param name="errors">Where the wrong rows go.</param>
    /// <returns>The counterparties in the order of the file.</returns>
    private static List<CounterpartyImportPlan> Plan(List<CounterpartySheetRow> rows, List<CounterpartyImportErrorDto> errors)
    {
        var plans = new Dictionary<string, CounterpartyImportPlan>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            if (CounterpartySheet.FindKind(row.Kind) is not { } kind)
            {
                errors.Add(new CounterpartyImportErrorDto(row.RowNumber, row.Name, Texts.T("Вкажіть вид: «Юридична особа», «ФОП» або «Фізична особа».")));
                continue;
            }

            try
            {
                // The counterparty of the row alone checks its name and code by the rules of the directory.
                var typed = new Counterparty(kind, row.Name, WholeCode(kind, row.Code));
                var key = (typed.Edrpou, typed.TaxNumber) switch
                {
                    ({ } edrpou, _) => $"edrpou {edrpou}",
                    (_, { } taxNumber) => $"person {taxNumber}",
                    _ => $"name {typed.Name}",
                };
                if (!plans.TryGetValue(key, out var plan))
                {
                    plan = new CounterpartyImportPlan(row, kind, typed.Edrpou, typed.TaxNumber);
                    plans.Add(key, plan);
                }
                else if (plan.Kind != kind || !string.Equals(plan.Head.Name, row.Name, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(new CounterpartyImportErrorDto(row.RowNumber, row.Name, Texts.T("Рядок {0} має той самий код, але інший вид або назву контрагента.", plan.Head.RowNumber)));
                    continue;
                }

                if (row.HasContact)
                {
                    plan.Contacts.Add((row.RowNumber, CounterpartyContact.Read(new CounterpartyContactData(row.ContactName, row.Position, row.Email, row.Phone, null))));
                }
            }
            catch (DomainException exception)
            {
                errors.Add(new CounterpartyImportErrorDto(row.RowNumber, row.Name, exception.Message));
            }
        }

        return [.. plans.Values];
    }

    /// <summary>
    /// A code with the zeros a spreadsheet drops from the beginning of a number.
    /// </summary>
    /// <param name="kind">Who the counterparty is.</param>
    /// <param name="code">The text of the cell.</param>
    /// <returns>The code to check.</returns>
    private static string? WholeCode(CounterpartyKind kind, string? code)
        => code?.PadLeft(kind == CounterpartyKind.LegalEntity ? EdrpouCode.Length : TaxNumber.Length, '0');

    /// <summary>
    /// The contacts of a counterparty with those of the file: one with the same address or name is updated, where an empty
    /// cell keeps what was known, and another one is added.
    /// </summary>
    /// <param name="known">The contacts so far.</param>
    /// <param name="imported">The contacts of the file.</param>
    /// <returns>All of them.</returns>
    private static List<CounterpartyContactData> Merge(List<CounterpartyContactData> known, IEnumerable<CounterpartyContactData> imported)
    {
        foreach (var contact in imported)
        {
            var index = known.FindIndex(k => contact.Email is not null && string.Equals(k.Email, contact.Email, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                // Two people of one name are told apart by their addresses.
                index = known.FindIndex(k => string.Equals(k.FullName, contact.FullName, StringComparison.OrdinalIgnoreCase) && (k.Email is null || contact.Email is null));
            }

            if (index < 0)
            {
                known.Add(contact);
                continue;
            }

            var before = known[index];
            known[index] = new CounterpartyContactData(contact.FullName, contact.Position ?? before.Position, contact.Email ?? before.Email, contact.Phone ?? before.Phone, before.Note);
        }

        return known;
    }

    /// <summary>
    /// What an import may change of a counterparty.
    /// </summary>
    /// <param name="counterparty">The counterparty.</param>
    /// <returns>Its own values and its contacts in their order.</returns>
    private static ((CounterpartyKind Kind, string Name, string? ShortName, string? Address) Head, List<CounterpartyContactData> Contacts) StateOf(Counterparty counterparty)
        => ((counterparty.Kind, counterparty.Name, counterparty.ShortName, counterparty.Address), [.. counterparty.Contacts.OrderBy(static c => c.Order).Select(static c => c.ToData())]);

    /// <summary>
    /// Writes the plans into the tracked counterparties, without saving.
    /// </summary>
    /// <param name="plans">The counterparties of the file.</param>
    /// <param name="errors">Where the wrong rows go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many are new, how many are updated and how many are the same already.</returns>
    private async Task<(int Created, int Updated, int Unchanged)> ApplyAsync(List<CounterpartyImportPlan> plans, List<CounterpartyImportErrorDto> errors, CancellationToken cancellationToken)
    {
        var existing = await FindExistingAsync(plans, cancellationToken);
        var created = 0;
        var updated = 0;
        var unchanged = 0;
        foreach (var plan in plans)
        {
            var head = plan.Head;
            var matches = existing.FindFor(plan).ToList();
            if (matches.Count > 1)
            {
                errors.Add(new CounterpartyImportErrorDto(head.RowNumber, head.Name, Texts.T("У довіднику кілька людей із таким іменем. Вкажіть РНОКПП або змініть потрібну людину в довіднику.")));
                continue;
            }

            var code = plan.Edrpou ?? plan.TaxNumber;
            try
            {
                if (matches.Count == 0)
                {
                    var counterparty = new Counterparty(plan.Kind, head.Name, code);
                    desk.Apply(counterparty, new CounterpartyData(plan.Kind, counterparty.Name, head.ShortName, code, head.Address, null, Merge([], plan.Contacts.Select(static c => c.Contact))));
                    db.Counterparties.Add(counterparty);
                    created++;
                }
                else
                {
                    var known = matches[0];
                    var contacts = known.Contacts.OrderBy(static c => c.Order).Select(static c => c.ToData()).ToList();
                    var before = StateOf(known);
                    desk.Apply(known, new CounterpartyData(plan.Kind, head.Name ?? known.Name, head.ShortName ?? known.ShortName, code, head.Address ?? known.Address, known.Note, Merge(contacts, plan.Contacts.Select(static c => c.Contact))));
                    var after = StateOf(known);
                    if (after.Head == before.Head && after.Contacts.SequenceEqual(before.Contacts))
                    {
                        unchanged++;
                    }
                    else
                    {
                        updated++;
                    }
                }
            }
            catch (DomainException exception)
            {
                errors.Add(new CounterpartyImportErrorDto(head.RowNumber, head.Name, exception.Message));
            }
        }

        return (created, updated, unchanged);
    }

    /// <summary>
    /// Reads the counterparties of the directory the plans name.
    /// </summary>
    /// <param name="plans">The counterparties of the file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The counterparties by their codes and names.</returns>
    private async Task<KnownCounterparties> FindExistingAsync(List<CounterpartyImportPlan> plans, CancellationToken cancellationToken)
    {
        var codes = plans.Where(static p => p.Edrpou is not null).Select(static p => p.Edrpou!).ToList();
        var numbers = plans.Where(static p => p.TaxNumber is not null).Select(static p => p.TaxNumber!).ToList();
        var names = plans.Where(static p => p.Edrpou is null && p.TaxNumber is null).Select(static p => p.Head.Name!.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<Guid> nameless = [];
        if (names.Count > 0)
        {
            var people = await db.Counterparties.AsNoTracking()
                .Where(static c => c.Kind == CounterpartyKind.Individual && c.TaxNumber == null)
                .Select(static c => new { c.Id, c.Name })
                .ToListAsync(cancellationToken);
            nameless = [.. people.Where(p => names.Contains(p.Name)).Select(static p => p.Id)];
        }

        var found = await db.Counterparties
            .Include(static c => c.Contacts)
            .Where(c => codes.Contains(c.Edrpou!) || numbers.Contains(c.TaxNumber!) || nameless.Contains(c.Id))
            .ToListAsync(cancellationToken);
        return new KnownCounterparties(found);
    }
}
