using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Registration.Domain;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;

/// <summary>
/// Adds a received document. It opens the document with its annexes to the executor, so only somebody who reads it whole
/// themselves may add it.
/// </summary>
/// <param name="desk">The rules of the appeals.</param>
/// <param name="access">Which documents the user reads.</param>
internal sealed class LinkAppealFileHandler(AppealDesk desk, DocumentAccess access) : IRequestHandler<LinkAppealFileCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(LinkAppealFileCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return desk.ManageAsync(
            request.Id,
            request.Revision,
            AuditActions.AppealFileLinked,
            async change =>
            {
                if (await access.FindAsync(request.DocumentId, cancellationToken) is not { IsWhole: true } reading)
                {
                    return Error.NotFound(Texts.T("Документ не знайдено."));
                }

                var document = reading.Document;
                if (document.Flow != DocumentFlow.Incoming || document.RegistrationNumber is null || document.PackageId is not null)
                {
                    return Error.Validation(Texts.T("Додати можна лише зареєстрований вхідний документ."));
                }

                change.Appeal.LinkFile(document.Id, change.UserId, change.Moment);
                return null;
            },
            cancellationToken);
    }
}
