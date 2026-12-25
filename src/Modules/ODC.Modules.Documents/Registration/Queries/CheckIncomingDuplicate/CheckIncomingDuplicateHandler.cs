using ODC.Modules.Documents.Registration.Services;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;

/// <summary>
/// Looks for the registration.
/// </summary>
/// <param name="desk">Finds the correspondent and the registration.</param>
internal sealed class CheckIncomingDuplicateHandler(RegistrationDesk desk) : IRequestHandler<CheckIncomingDuplicateQuery, Result<IncomingDuplicateDto>>
{
    /// <inheritdoc />
    public async Task<Result<IncomingDuplicateDto>> HandleAsync(CheckIncomingDuplicateQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        // A guest holds the permission nowhere: they are told of no registration.
        if ((await desk.GetScopeAsync(cancellationToken)).Units is { Count: 0 })
        {
            return Error.Forbidden();
        }

        var completed = await desk.CompleteAsync(request.Facts, current: null, cancellationToken);
        return completed.IsSuccess ? new IncomingDuplicateDto(await desk.FindDuplicateAsync(completed.Value, except: null, cancellationToken)) : completed.Error;
    }
}
