using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ODC.Platform.Messaging;

/// <summary>
/// Registers the request handlers and the domain event handlers of an assembly. Our own replacement for MediatR
/// (commercial since July 2025): every <see cref="IRequestHandler{TRequest, TResponse}"/> implementation is found once at
/// startup and registered as a scoped service; the interface resolves to
/// <c>Logging(Authorization(AuditScope(DomainEvents(handler))))</c>. The factory of a decorator is
/// compiled once in the process, when its request is first sent: compiling those of every request took two seconds of each
/// start and of each container a test built (review R14-02).
/// </summary>
public static class MessagingServiceCollectionExtensions
{
    /// <summary>
    /// The pipeline steps from the innermost (closest to the handler) to the outermost.
    /// </summary>
    private static readonly Type[] Pipeline = [typeof(DomainEventsDecorator<,>), typeof(AuditScopeDecorator<,>), typeof(AuthorizationDecorator<,>), typeof(LoggingDecorator<,>)];

    /// <summary>
    /// The compiled factories of the pipeline steps, by the closed type of the step.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, ObjectFactory> Factories = new();

    /// <param name="services">The service collection.</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Adds every request handler of the assemblies wrapped in the pipeline, every domain event handler, and the
        /// delivery of domain events.
        /// </summary>
        /// <param name="assemblies">The assemblies with the handlers (the platform and the modules).</param>
        /// <returns>The service collection.</returns>
        /// <exception cref="InvalidOperationException">A request states neither its permission nor why it needs none.</exception>
        public IServiceCollection AddMessaging(params IReadOnlyList<Assembly> assemblies)
        {
            ArgumentNullException.ThrowIfNull(assemblies);

            services.AddScoped<DomainEvents>();
            services.AddScoped<IDomainEventSource>(static provider => provider.GetRequiredService<DomainEvents>());
            services.AddScoped<DomainEventDispatcher>();
            services.TryAddScoped<IIntegrationEventOutbox, InProcessOutbox>();

            // One catalog per container, however often assemblies are added: the outbox creates each reaction by its
            // class, in a scope of its own.
            if (services.FirstOrDefault(static d => d.ServiceType == typeof(EventHandlerCatalog))?.ImplementationInstance is not EventHandlerCatalog catalog)
            {
                catalog = new EventHandlerCatalog();
                services.AddSingleton(catalog);
            }

            foreach (var (handler, contract) in assemblies.SelectMany(FindEventHandlers))
            {
                services.AddScoped(contract, handler);
                services.TryAddScoped(handler);
                catalog.Add(contract, handler);
            }

            foreach (var (handler, contract) in assemblies.SelectMany(FindHandlers))
            {
                var arguments = contract.GetGenericArguments();
                RequiredPermissions.EnsureStated(arguments[0]);
                services.AddScoped(handler);
                var steps = Array.ConvertAll(Pipeline, step => step.MakeGenericType(arguments));

                services.AddScoped(contract, provider =>
                {
                    var current = provider.GetRequiredService(handler);
                    foreach (var step in steps)
                    {
                        var factory = Factories.GetOrAdd(step, static (type, wrapped) => ActivatorUtilities.CreateFactory(type, [wrapped]), contract);
                        current = factory(provider, [current]);
                    }

                    return current;
                });
            }

            return services;
        }
    }

    /// <summary>
    /// Finds the request handler classes and the handler interfaces they implement.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The pairs of handler class and closed <see cref="IRequestHandler{TRequest, TResponse}"/>.</returns>
    public static IEnumerable<(Type Handler, Type Contract)> FindHandlers(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return from type in assembly.GetTypes()
               where type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
                     && !Pipeline.Any(step => type.IsGenericType && type.GetGenericTypeDefinition() == step)
               from contract in type.GetInterfaces()
               where contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
               select (type, contract);
    }

    /// <summary>
    /// Finds the domain event handler classes and the handler interfaces they implement (a class may handle several
    /// events).
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The pairs of handler class and closed <see cref="IDomainEventHandler{TEvent}"/>.</returns>
    public static IEnumerable<(Type Handler, Type Contract)> FindEventHandlers(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return from type in assembly.GetTypes()
               where type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
               from contract in type.GetInterfaces()
               where contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>)
               select (type, contract);
    }
}
