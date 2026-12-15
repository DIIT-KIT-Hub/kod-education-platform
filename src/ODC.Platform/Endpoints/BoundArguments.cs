using System.IO.Pipelines;
using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.Metadata;

namespace ODC.Platform.Endpoints;

/// <summary>
/// Tells the arguments of an endpoint that come from the request apart from services and the request's own objects, for
/// the filters that check what a request holds (<see cref="NulCharacters"/>, <see cref="RequestContracts"/>).
/// </summary>
internal static class BoundArguments
{
    /// <summary>
    /// The types an endpoint receives from the framework, never from the request's values.
    /// </summary>
    private static readonly HashSet<Type> FrameworkTypes =
        [typeof(CancellationToken), typeof(HttpContext), typeof(HttpRequest), typeof(HttpResponse), typeof(ClaimsPrincipal), typeof(Stream), typeof(PipeReader)];

    /// <summary>
    /// The endpoint filter that refuses a request one of whose arguments a check refuses, or the next filter itself when
    /// the endpoint binds nothing from the request.
    /// </summary>
    /// <param name="context">The endpoint.</param>
    /// <param name="next">The next filter.</param>
    /// <param name="check">Checks an argument: the problem to answer, or <see langword="null"/>.</param>
    /// <returns>The filter.</returns>
    public static EndpointFilterDelegate Check(EndpointFilterFactoryContext context, EndpointFilterDelegate next, Func<object?, IResult?> check)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(check);
        var services = context.ApplicationServices.GetService<IServiceProviderIsService>();
        var bound = context.MethodInfo.GetParameters().Where(p => IsBound(p, services)).Select(static p => p.Position).ToArray();
        if (bound.Length == 0)
        {
            return next;
        }

        return invocation =>
        {
            foreach (var index in bound)
            {
                if (index < invocation.Arguments.Count && check(invocation.Arguments[index]) is { } problem)
                {
                    return ValueTask.FromResult<object?>(problem);
                }
            }

            return next(invocation);
        };
    }

    /// <summary>
    /// Whether a type is a contract of this application (a record or a class of request values of its assemblies), whose
    /// properties the checks walk.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The result.</returns>
    public static bool IsContract(Type type)
        => !type.IsPrimitive && !type.IsEnum && type.Assembly.GetName().Name?.StartsWith("ODC.", StringComparison.Ordinal) == true;

    /// <summary>
    /// The public instance properties of a type that can be read without arguments (streams are skipped).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The properties.</returns>
    public static PropertyInfo[] Readable(Type type)
        => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.CanRead && p.GetIndexParameters().Length == 0 && !typeof(Stream).IsAssignableFrom(p.PropertyType))
            .ToArray();

    /// <summary>
    /// Whether a parameter is bound from the request (not a service, not an object of the framework).
    /// </summary>
    /// <param name="parameter">The parameter.</param>
    /// <param name="services">Tells services apart.</param>
    /// <returns>The result.</returns>
    private static bool IsBound(ParameterInfo parameter, IServiceProviderIsService? services)
    {
        var type = parameter.ParameterType;
        if (FrameworkTypes.Contains(type) || parameter.GetCustomAttributes().Any(static a => a is IFromServiceMetadata or FromKeyedServicesAttribute))
        {
            return false;
        }

        return services is null || !services.IsService(type);
    }
}
