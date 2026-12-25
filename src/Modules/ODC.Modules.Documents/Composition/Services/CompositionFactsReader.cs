using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Text;

namespace ODC.Modules.Documents.Composition.Services;

/// <summary>
/// Gathers what a document tells of itself in the file made for it.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs.</param>
/// <param name="positions">The positions of people.</param>
internal sealed class CompositionFactsReader(OrganizationDbContext db, Catalog catalog, PositionDirectory positions)
{
    /// <summary>
    /// How the numbers of an official document are written.
    /// </summary>
    private static readonly NumberFormatInfo Numbers = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00a0" };

    /// <summary>
    /// Reads the facts of a document.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    public async Task<CompositionFacts> ReadAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        var type = await db.DocumentTypes.AsNoTracking().FirstAsync(t => t.Id == document.DocumentTypeId, cancellationToken);
        var units = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        var unit = units.Names[document.OrganizationUnitId];
        var organization = units.Names[units.OrganizationOf(document.OrganizationUnitId)];
        var signers = document.Signers
            .Where(static s => s.Role == ParticipantRole.Sign)
            .OrderBy(static s => s.Order)
            .Take(TemplateFields.MaxSigners)
            .Select(static s => s.UserId)
            .ToList();
        List<Guid> people = [document.AuthorId, .. signers];
        var names = (await db.Members.AsNoTracking().Where(m => people.Contains(m.Id)).ToListAsync(cancellationToken)).ToDictionary(static m => m.Id, static m => m.FullName);
        var held = await positions.GetPrimaryAsync(people, cancellationToken);

        // A document numbered at its registration is signed before it has a number: its file leaves both places empty.
        var number = document.RegistrationNumber ?? string.Empty;
        DateOnly? day = document.RegistrationNumber is null
            ? null
            : document.RegisteredOn ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(document.CreatedAt, KyivTime.Zone).DateTime);

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TemplateFields.Title] = document.Title,
            [TemplateFields.Number] = number,
            [TemplateFields.Date] = day is { } dated ? UkrainianDates.Short(dated) : string.Empty,
            [TemplateFields.DateLong] = day is { } written ? UkrainianDates.Long(written) : string.Empty,
            [TemplateFields.AuthorName] = names.GetValueOrDefault(document.AuthorId, string.Empty),
            [TemplateFields.AuthorPosition] = PositionOf(held, document.AuthorId),
            [TemplateFields.Unit] = unit,
            [TemplateFields.Organization] = organization,
        };
        for (var i = 0; i < TemplateFields.MaxSigners; i++)
        {
            var signer = i < signers.Count ? signers[i] : (Guid?)null;
            values[TemplateFields.SignerName(i + 1)] = signer is { } named ? names.GetValueOrDefault(named, string.Empty) : string.Empty;
            values[TemplateFields.SignerPosition(i + 1)] = signer is { } placed ? PositionOf(held, placed) : string.Empty;
        }

        // An own field wins over a common one; one left empty leaves nothing in its place.
        foreach (var field in type.Fields)
        {
            values[field.Key] = document.Fields.FirstOrDefault(f => f.Key == field.Key) is { } value ? Write(value) : string.Empty;
        }

        return new CompositionFacts(document.Title, number, day, organization, values);
    }

    /// <summary>
    /// The title of a person's position as it is kept, never translated.
    /// </summary>
    /// <param name="held">The positions.</param>
    /// <param name="person">The person.</param>
    /// <returns>The title, empty for someone without a position here.</returns>
    private static string PositionOf(Dictionary<Guid, HeldPosition> held, Guid person)
        => held.GetValueOrDefault(person) is { } position ? position.Title ?? position.RoleName : string.Empty;

    /// <summary>
    /// Writes the value of an own field.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The text.</returns>
    private static string Write(DocumentFieldValue value) => value.Kind switch
    {
        DocumentFieldKind.Flag => value.Value == "true" ? "Так" : "Ні",
        DocumentFieldKind.Date when DateOnly.TryParseExact(value.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) => UkrainianDates.Short(day),
        DocumentFieldKind.Number when decimal.TryParse(value.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number.ToString(Numbers),
        _ => value.Value,
    };
}
