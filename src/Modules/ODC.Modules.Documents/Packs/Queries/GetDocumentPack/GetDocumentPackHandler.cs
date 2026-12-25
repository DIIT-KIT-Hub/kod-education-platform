using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// Shows the plan of a pack.
/// </summary>
/// <param name="planner">The plans of the packs.</param>
internal sealed class GetDocumentPackHandler(DocumentPackPlanner planner) : IRequestHandler<GetDocumentPackQuery, Result<DocumentPackPreviewDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentPackPreviewDto>> HandleAsync(GetDocumentPackQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (DocumentPacks.Find(request.Id, planner.Today) is not { } pack)
        {
            return DocumentPackPlanner.NotFound();
        }

        var plan = await planner.PlanAsync(pack, cancellationToken);
        var route = plan.Route;
        return new DocumentPackPreviewDto(
            pack.Id,
            DocumentPackTexts.Display(pack.Name),
            DocumentPackTexts.Display(pack.Description),
            Math.Max(0, DocumentType.MaxTypes - plan.ExistingTypes),
            plan.Types.Select(Describe).ToList(),
            new DocumentPackRouteDto(
                DocumentPackTexts.Display(route.Definition.Name),
                [.. route.Definition.Steps.Select(static s => DocumentPackTexts.Display(s.Position))],
                route.State));
    }

    /// <summary>
    /// Describes a type in the language of the interface.
    /// </summary>
    /// <param name="planned">The planned type.</param>
    /// <returns>What the preview shows.</returns>
    private static DocumentPackTypeDto Describe(PlannedPackType planned)
    {
        var type = planned.Definition;
        return new DocumentPackTypeDto(
            type.Code,
            DocumentPackTexts.Display(type.Name),
            DocumentPackTexts.Display(type.Description),
            type.NumberTemplate,
            type.NumberSuffix is not null,
            [.. type.Fields.Select(static f => DocumentPackTexts.Display(f.Label))],
            planned.State,
            planned.ExistingId);
    }
}
