using ODC.SharedKernel.Events;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Messaging;

/// <summary>
/// The innermost step of the pipeline: after the handler succeeded (its changes are saved), takes the domain events
/// raised meanwhile and delivers them; events raised by the reactions are delivered too. A failed result or an
/// exception drops the events, so nobody hears about a change that did not happen. Integration events
/// (<see cref="IIntegrationEvent"/>) go through the outbox: the saves wrote them already (those raised after the last
/// save are written now), and the outbox delivers the request's messages at once, each reaction in a scope of its own;
/// what fails there the outbox dispatcher delivers later.
/// </summary>
/// <remarks>
/// Only the outermost request of a scope delivers: a request a handler sends on its way (a nested one) leaves its events
/// waiting, because the outer handler may still fail and its changes not be saved. The delivery runs after the change is
/// saved, so it does not stop when the client goes away: it uses the application's stopping token with a time limit, not
/// the request's.
/// </remarks>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TResponse">The answer.</typeparam>
/// <param name="inner">The handler.</param>
/// <param name="dispatcher">Delivers the events and counts the requests under way in the scope.</param>
/// <param name="lifetime">The application's lifetime (none in tests without a host).</param>
internal sealed class DomainEventsDecorator<TRequest, TResponse>(
    IRequestHandler<TRequest, TResponse> inner,
    DomainEventDispatcher dispatcher,
    IHostApplicationLifetime? lifetime = null)
    : IRequestHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>
    /// The longest the reactions to one request may take.
    /// </summary>
    private static readonly TimeSpan DeliveryTimeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        // A nested request: the outermost one delivers (or drops) everything raised in the scope.
        if (dispatcher.Depth > 0)
        {
            return await inner.HandleAsync(request, cancellationToken);
        }

        TResponse response;
        dispatcher.Depth++;
        try
        {
            response = await inner.HandleAsync(request, cancellationToken);
        }
        catch
        {
            dispatcher.TakeRaised();
            throw;
        }
        finally
        {
            dispatcher.Depth--;
        }

        if (response is IOutcome { Error: not null })
        {
            dispatcher.TakeRaised();
            return response;
        }

        using var delivery = CancellationTokenSource.CreateLinkedTokenSource(lifetime?.ApplicationStopping ?? CancellationToken.None);
        delivery.CancelAfter(DeliveryTimeout);
        await dispatcher.DeliverRaisedAsync(delivery.Token);
        return response;
    }
}
