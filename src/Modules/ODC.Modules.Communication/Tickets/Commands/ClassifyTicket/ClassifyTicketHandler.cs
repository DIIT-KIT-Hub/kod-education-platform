using Microsoft.EntityFrameworkCore;
using ODC.Modules.Communication.Tickets.Persistence;
using ODC.Modules.Communication.Tickets.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Communication.Tickets.Commands.ClassifyTicket;

/// <summary>
/// Saves the classification when it changed.
/// </summary>
/// <param name="db">The database context.</param>
internal sealed class ClassifyTicketHandler(MasterDbContext db) : IRequestHandler<ClassifyTicketCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(ClassifyTicketCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticket = await db.Tickets.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);
        if (ticket is null)
        {
            return TicketService.NotFound();
        }

        try
        {
            if (ticket.Classify(request.Category, request.Priority))
            {
                await db.SaveChangesAsync(cancellationToken);
            }

            return Result.Success();
        }
        catch (DomainException exception)
        {
            return Error.Validation(exception.Message);
        }
    }
}
