using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.SavedRoutes.Domain;
using ODC.Modules.Documents.SavedRoutes.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The conditions of the stages of a route (scoped): checks those of a base route against its type, lets a document have only what
/// the base routes write, and gathers what the document says when it is sent.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="catalog">The shared catalogs (the tree of the units).</param>
internal sealed class RouteConditions(OrganizationDbContext db, Catalog catalog)
{
    /// <summary>
    /// The error code of a condition no base route has.
    /// </summary>
    public const string UnknownCode = "route_condition_unknown";

    /// <summary>
    /// The currency the amount of a condition is in.
    /// </summary>
    private const string Hryvnia = "UAH";

    /// <summary>
    /// Checks the conditions of a base route and gives them the names of what they ask of. The types it names stay until the end of the
    /// caller's transaction: a deletion of one waits, and then finds the route.
    /// </summary>
    /// <param name="stages">The stages as they were sent.</param>
    /// <param name="route">The route.</param>
    /// <param name="typeId">The type of documents it is written for, if any.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stages with their conditions named, or what is wrong.</returns>
    /// <exception cref="DomainException">A condition does not suit its field.</exception>
    public async Task<Result<List<RouteStage>>> ReadAsync(IReadOnlyList<RouteStage> stages, SavedRoute route, Guid? typeId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(route);
        var conditions = ConditionsOf(stages);
        if (!route.IsShared)
        {
            return conditions.Count == 0 ? stages.ToList() : Error.Validation(SavedRoute.OnlySharedMessage());
        }

        var types = db.DocumentTypes;
        var named = conditions.SelectMany(StageConditions.TypesOf).Concat(typeId is { } written ? [written] : []).Distinct().ToArray();
        if (named.Length > 0)
        {
            _ = await db.Database.ExecuteSqlAsync($"SELECT 1 FROM document_types WHERE id = ANY({named}) ORDER BY id FOR KEY SHARE", cancellationToken);
        }

        var type = typeId is null ? null : await types.AsNoTracking().FirstOrDefaultAsync(t => t.Id == typeId, cancellationToken);
        if (typeId is not null && type is null)
        {
            return Error.Validation(Texts.T("Виду документа, для якого цей маршрут, уже немає. Оберіть інший."));
        }

        if (conditions.Count == 0)
        {
            return stages.ToList();
        }

        var units = await NamesAsync(conditions, StageConditions.UnitField, db.OrganizationUnits.Select(static u => new Named(u.Id, u.Name)), cancellationToken);
        var kinds = await NamesAsync(conditions, StageConditions.TypeField, types.Select(static t => new Named(t.Id, t.Name)), cancellationToken);
        return stages.Select(stage => stage with { Conditions = stage.Conditions?.Select(c => Read(c, type, units, kinds)).ToList() }).ToList();
    }

    /// <summary>
    /// Checks the conditions of a document's route — each comes from a base route or stands on the document already — and decides
    /// them when the document is sent at once.
    /// </summary>
    /// <param name="stages">The stages as they were sent.</param>
    /// <param name="document">The document being changed, or <see langword="null"/> for a new one.</param>
    /// <param name="type">Its type from now on.</param>
    /// <param name="fields">The values of the type's own fields as they were sent.</param>
    /// <param name="unitId">Its unit from now on.</param>
    /// <param name="isSent">Whether the document is sent with this change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The route, or the refusal.</returns>
    public async Task<Result<PreparedRoute>> PrepareAsync(
        IReadOnlyList<RouteStage> stages,
        Document? document,
        DocumentType type,
        IReadOnlyList<DocumentFieldInput> fields,
        Guid unitId,
        bool isSent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(type);
        if (ConditionsOf(stages).Count == 0)
        {
            return new PreparedRoute(stages, new RouteDecision(stages, []));
        }

        var routes = db.SavedRoutes;
        var shared = await routes.AsNoTracking().Where(static r => r.IsShared).Select(static r => r.ConditionalStages).ToListAsync(cancellationToken);
        var known = shared.SelectMany(static s => s).Concat(document?.ConditionalStages ?? []).Select(static s => s.Conditions).ToList();
        var written = new List<RouteStage>(stages.Count);
        foreach (var stage in stages)
        {
            if (stage.Conditions is not { Count: > 0 } conditions)
            {
                written.Add(stage);
            }
            else if (known.Find(k => AreSame(k, conditions)) is { } found)
            {
                written.Add(stage with { Conditions = found });
            }
            else
            {
                return Error.Validation(Texts.T("Умову етапу змінено в базовому маршруті, або її там уже немає. Застосуйте маршрут ще раз або позначте етап «Завжди включати»."), UnknownCode);
            }
        }

        if (!isSent)
        {
            return new PreparedRoute(written, new RouteDecision(written, []));
        }

        return await DomainErrors.RunGuardedAsync<PreparedRoute>(async () =>
        {
            var facts = await GatherAsync(type, DocumentFields.Read(type.Fields, fields), unitId, document?.Id, cancellationToken);
            return new PreparedRoute(written, StageConditions.Decide(written, facts));
        });
    }

    /// <summary>
    /// Decides the conditions of a document that is sent as it is.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The decision, <see langword="null"/> when there is nothing to decide, or the refusal.</returns>
    public async Task<Result<RouteDecision?>> DecideAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!document.IsEditable || document.ConditionalStages.Count == 0)
        {
            return Result<RouteDecision?>.Success(null);
        }

        return await DomainErrors.RunGuardedAsync<RouteDecision?>(async () =>
        {
            var types = db.DocumentTypes;
            var type = await types.AsNoTracking().FirstAsync(t => t.Id == document.DocumentTypeId, cancellationToken);
            var facts = await GatherAsync(type, document.Fields, document.OrganizationUnitId, document.Id, cancellationToken);
            return StageConditions.Decide(document.WholeRoute(), facts);
        });
    }

    /// <summary>
    /// The conditions of all stages.
    /// </summary>
    /// <param name="stages">The stages.</param>
    /// <returns>The conditions.</returns>
    private static List<StageCondition> ConditionsOf(IReadOnlyList<RouteStage> stages) => [.. stages.SelectMany(static s => s.Conditions ?? [])];

    /// <summary>
    /// Whether two stages have the same conditions.
    /// </summary>
    /// <param name="known">The conditions of a base route or of the document.</param>
    /// <param name="given">The conditions as they were sent.</param>
    /// <returns><see langword="true"/> when they have.</returns>
    private static bool AreSame(IReadOnlyList<StageCondition> known, IReadOnlyList<StageCondition> given)
        => known.Count == given.Count && known.Zip(given).All(static pair => pair.First.Matches(pair.Second));

    /// <summary>
    /// Checks one condition of a base route and names what it asks of.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="type">The type the route is written for.</param>
    /// <param name="units">The names of the units the conditions ask of.</param>
    /// <param name="kinds">The names of the types they ask of.</param>
    /// <returns>The condition to keep.</returns>
    private static StageCondition Read(StageCondition condition, DocumentType? type, Dictionary<string, string> units, Dictionary<string, string> kinds)
    {
        switch (condition.Field)
        {
            case StageConditions.UnitField:
                return WithNames(StageConditions.Read(condition, DocumentFieldKind.Choice, Texts.T("Підрозділ")), units);
            case StageConditions.TypeField:
                return WithNames(StageConditions.Read(condition, DocumentFieldKind.Choice, Texts.T("Вид документа")), kinds);
        }

        if (type is null)
        {
            throw new DomainException(SavedRoute.NeedsTypeMessage());
        }

        if (condition.Field == StageConditions.AmountField)
        {
            return type.IsContract
                ? StageConditions.Read(condition, DocumentFieldKind.Number, Texts.T("Сума договору")) with { Label = string.Empty, Names = [] }
                : throw new DomainException(Texts.T("Сума договору є лише в документів, які є договорами. Оберіть такий вид або іншу умову."));
        }

        var field = type.Fields.FirstOrDefault(f => f.Key == condition.Field && StageConditions.OperatorsOf(f.Kind).Count > 0)
            ?? throw new DomainException(Texts.T("Умова етапу стосується поля, якого немає в обраному виді документа. Оберіть поле ще раз."));
        var read = StageConditions.Read(condition, field.Kind, field.Label);
        if (field.Kind == DocumentFieldKind.Choice && read.Values.Any(v => !field.Options.Contains(v, StringComparer.Ordinal)))
        {
            throw new DomainException(Texts.T("Оберіть значення поля «{0}» зі списку.", field.Label));
        }

        return read with { Label = field.Label, Names = [] };
    }

    /// <summary>
    /// Names the units or the types of a condition.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="names">The names by the identifiers as they are written.</param>
    /// <returns>The condition with the names.</returns>
    private static StageCondition WithNames(StageCondition condition, Dictionary<string, string> names)
    {
        if (condition.Values.Any(v => !names.ContainsKey(v)))
        {
            throw new DomainException(Texts.T("Підрозділу або виду документа з умови етапу вже немає. Оберіть інший."));
        }

        return condition with { Label = string.Empty, Names = [.. condition.Values.Select(v => names[v])] };
    }

    /// <summary>
    /// Reads the names of what the conditions on one field ask of.
    /// </summary>
    /// <param name="conditions">The conditions.</param>
    /// <param name="field">The field.</param>
    /// <param name="source">What there is.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names by the identifiers as they are written.</returns>
    private static async Task<Dictionary<string, string>> NamesAsync(List<StageCondition> conditions, string field, IQueryable<Named> source, CancellationToken cancellationToken)
    {
        var values = conditions.Where(c => c.Field == field).SelectMany(static c => c.Values).ToList();
        if (values.Count == 0)
        {
            return [];
        }

        var found = await source.ToListAsync(cancellationToken);
        return found.ToDictionary(static n => n.Id.ToString(), static n => n.Name, StringComparer.Ordinal);
    }

    /// <summary>
    /// Gathers what a document says.
    /// </summary>
    /// <param name="type">Its type.</param>
    /// <param name="fields">The values of the type's own fields.</param>
    /// <param name="unitId">Its unit.</param>
    /// <param name="documentId">The document, or <see langword="null"/> for one not saved yet, which has no card of a contract.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The facts.</returns>
    private async Task<RouteFacts> GatherAsync(DocumentType type, IReadOnlyList<DocumentFieldValue> fields, Guid unitId, Guid? documentId, CancellationToken cancellationToken)
    {
        var units = await UnitHierarchy.LoadAsync(db, catalog, cancellationToken);
        decimal? amount = null;
        if (type.IsContract && documentId is { } id)
        {
            var terms = db.ContractTerms;
            amount = await terms.AsNoTracking().Where(t => t.DocumentId == id && t.Currency == Hryvnia).Select(static t => t.Amount).FirstOrDefaultAsync(cancellationToken);
        }

        return new RouteFacts(type.Id, type.Name, type.Fields, fields, OrganizationTree.PathTo(units.Parents, unitId), units.Names.GetValueOrDefault(unitId) ?? string.Empty, amount);
    }

    /// <summary>
    /// A unit or a type with its name.
    /// </summary>
    /// <param name="Id">The identifier.</param>
    /// <param name="Name">The name.</param>
    private sealed record Named(Guid Id, string Name);
}
