using Microsoft.AspNetCore.SignalR;

#pragma warning disable RS0030 // Banned API (src/BannedSymbols.txt): the hub filter chooses the organization of a hub call

namespace ODC.Platform.Infrastructure.Tenancy.Routing;

/// <summary>
/// Gives every hub call the organization of its connection: SignalR runs each call in a scope of its own, outside the
/// request pipeline, so <see cref="OrganizationMiddleware"/> leaves its choice on the connection's request
/// (<see cref="OrganizationMiddleware.ContextItem"/>) and this filter enters it into the call's scope. Hubs resolve
/// services that use the organization's database inside their methods, not in their constructors: the hub is created
/// before the filters run. It also hands the connection's request to <see cref="IHttpContextAccessor"/> when the call runs
/// outside it (the transports other than WebSockets), so the current user is the connection's.
/// </summary>
public sealed class OrganizationHubFilter : IHubFilter
{
    /// <inheritdoc />
    public ValueTask<object?> InvokeMethodAsync(HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
    {
        ArgumentNullException.ThrowIfNull(invocationContext);
        ArgumentNullException.ThrowIfNull(next);
        Enter(invocationContext.Context, invocationContext.ServiceProvider);
        return next(invocationContext);
    }

    /// <inheritdoc />
    public Task OnConnectedAsync(HubLifetimeContext context, Func<HubLifetimeContext, Task> next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        Enter(context.Context, context.ServiceProvider);
        return next(context);
    }

    /// <inheritdoc />
    public Task OnDisconnectedAsync(HubLifetimeContext context, Exception? exception, Func<HubLifetimeContext, Exception?, Task> next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        Enter(context.Context, context.ServiceProvider);
        return next(context, exception);
    }

    /// <summary>
    /// Enters the organization of the connection's request into the scope of a call.
    /// </summary>
    /// <param name="caller">The connection.</param>
    /// <param name="services">The services of the call.</param>
    private static void Enter(HubCallerContext caller, IServiceProvider services)
    {
        // Over WebSockets the calls run inside the connection's request and the accessor finds it; over server-sent
        // events and long polling they run on SignalR's own loop, where the accessor is empty and the current user
        // would be nobody (a typing signal would fail the permission check of the handler it asks).
        if (services.GetService<IHttpContextAccessor>() is { HttpContext: null } accessor && caller.GetHttpContext() is { } connection)
        {
            accessor.HttpContext = connection;
        }

        if (caller.GetHttpContext()?.Items[OrganizationMiddleware.ContextItem] is OrganizationContext { Current: { } organization } chosen)
        {
            services.GetRequiredService<OrganizationContext>().Enter(organization, chosen.Access);
        }
    }
}
