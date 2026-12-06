using ODC.Platform.Infrastructure.Auditing;
using ODC.SharedKernel.Messaging;

namespace ODC.Platform.Messaging;

/// <summary>
/// Marks the scope of a command for the audit (<see cref="PendingAudit.Command"/>): while it runs — its handler and the
/// reactions to its events — every save that changes data leaves an audit entry with what it changed, whether or not
/// the handler added an entry of its own (<see cref="PendingAuditInterceptor"/>). Queries and nested commands pass
/// through: the outermost command names the scope.
/// </summary>
/// <typeparam name="TRequest">The request type.</typeparam>
/// <typeparam name="TResponse">The response type.</typeparam>
/// <param name="inner">The next step of the pipeline.</param>
/// <param name="audit">The audit of the scope (absent where the infrastructure is not registered).</param>
internal sealed class AuditScopeDecorator<TRequest, TResponse>(IRequestHandler<TRequest, TResponse> inner, PendingAudit? audit = null)
    : IRequestHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>
    /// The name of the command written into an entry the handler did not add itself (null for a query).
    /// </summary>
    private static readonly string? CommandName = IsCommand() ? RequestNames.Of(typeof(TRequest)) : null;

    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        if (audit is null || CommandName is null || audit.Command is not null)
        {
            return await inner.HandleAsync(request, cancellationToken);
        }

        audit.Begin(CommandName);
        try
        {
            return await inner.HandleAsync(request, cancellationToken);
        }
        finally
        {
            audit.End();
        }
    }

    /// <summary>
    /// Whether the request changes something (a command).
    /// </summary>
    /// <returns>True for a command.</returns>
    private static bool IsCommand() =>
        typeof(TRequest).GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>));
}
