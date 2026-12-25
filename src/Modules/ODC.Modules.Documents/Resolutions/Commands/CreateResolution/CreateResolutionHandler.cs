using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Commands.CreateResolution;

/// <summary>
/// Writes a resolution on a main document that is with its participants, signed or approved.
/// </summary>
/// <param name="desk">The rules of the resolutions.</param>
internal sealed class CreateResolutionHandler(ResolutionDesk desk) : IRequestHandler<CreateResolutionCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(CreateResolutionCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.OpenAsync(request.DocumentId, cancellationToken) is not { } view)
        {
            return DocumentService.NotFound();
        }

        if (!await desk.MayWriteAsync(view.Document, cancellationToken))
        {
            return Error.Forbidden(Texts.T("У Вас немає права давати доручення до цього документа."));
        }

        if (view.Document.PackageId is not null)
        {
            return Error.Conflict(Texts.T("Доручення дають до основного документа, а не до його додатка."), ResolutionDesk.OnMainErrorCode);
        }

        if (!ResolutionDesk.TakesResolutions(view.Document))
        {
            return Error.Conflict(Texts.T("Доручення можна дати лише до надісланого, підписаного або погодженого документа."), ResolutionDesk.ClosedErrorCode);
        }

        return await desk.AddAsync(view, null, request.Draft, AuditActions.ResolutionCreated, cancellationToken);
    }
}
