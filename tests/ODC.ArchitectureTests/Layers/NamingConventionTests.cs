using System.Reflection;
using Microsoft.AspNetCore.Http.Metadata;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The names and folders of CQRS: a request is a <c>…Command</c> in <c>Commands/&lt;UseCase&gt;/</c> or a <c>…Query</c> in
/// <c>Queries/&lt;UseCase&gt;/</c>, its handler a <c>…Handler</c> beside it, and every type the API reads or writes ends
/// with <c>Dto</c> (the requests themselves excepted: they are the bodies of some endpoints).
/// </summary>
public sealed class NamingConventionTests : IAsyncDisposable
{
    /// <summary>
    /// The types the API writes under another name, each with its reason.
    /// </summary>
    private static readonly Dictionary<string, string> WithoutDto = new(StringComparer.Ordinal)
    {
        ["ODC.Platform.Infrastructure.Jobs.ImportOutcome"] = "What an import job returns to the platform, stored sealed with the job and shown as it is inside JobDto.",
        ["ODC.Platform.Infrastructure.Jobs.ImportProblem"] = "A line of that outcome.",
    };

    /// <summary>
    /// The host.
    /// </summary>
    private readonly RealPipeline _pipeline = new();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _pipeline.DisposeAsync();

    [Fact]
    public void Commands_and_queries_are_named_by_their_kind_and_live_in_a_folder_of_their_use_case()
    {
        var offenders = Requests()
            .Where(static item => !item.Type.Name.EndsWith(item.Kind, StringComparison.Ordinal)
                || (!IsContract(item.Type) && FolderOf(item.Type.Namespace) != FolderOf(item.Kind)))
            .Select(static item => $"{item.Type.FullName} ({item.Kind})")
            .ToList();

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Request_handlers_are_named_after_their_request_and_live_beside_it()
    {
        var offenders = ServerAssemblies.Types()
            .Where(static type => type is { IsClass: true, IsAbstract: false } && !type.IsGenericTypeDefinition)
            .SelectMany(static type => type.GetInterfaces()
                .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>))
                .Select(i => (Handler: type, Request: i.GetGenericArguments()[0])))
            .Where(static pair => KindOf(pair.Request) is { } kind
                && (pair.Handler.Name != pair.Request.Name[..^kind.Length] + "Handler"
                    || pair.Handler.Namespace != (IsContract(pair.Request)
                        ? pair.Handler.Namespace![..pair.Handler.Namespace!.LastIndexOf('.')] + "." + pair.Request.Name[..^kind.Length]
                        : pair.Request.Namespace)
                    || (IsContract(pair.Request) && FolderOf(pair.Handler.Namespace) != FolderOf(kind))))
            .Select(static pair => $"{pair.Handler.FullName} handles {pair.Request.FullName}")
            .ToList();

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_method_that_returns_a_task_ends_with_async()
    {
        const BindingFlags declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var offenders = ServerAssemblies.Types()
            .Where(static type => !type.Name.Contains('<', StringComparison.Ordinal) && !IsHub(type))
            .SelectMany(static type => type.GetMethods(declared).Select(method => (Type: type, Method: method)))
            .Where(static item => !item.Method.IsSpecialName
                && !item.Method.Name.Contains('<', StringComparison.Ordinal)
                && item.Method.Name != "Main"
                && item.Method.GetBaseDefinition().DeclaringType?.Assembly == item.Type.Assembly
                && IsTask(item.Method.ReturnType)
                && !item.Method.Name.EndsWith("Async", StringComparison.Ordinal))
            .Select(static item => $"{item.Type.FullName}.{item.Method.Name}")
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_type_the_api_reads_or_writes_ends_with_dto()
    {
        var seen = new HashSet<Type>();
        foreach (var endpoint in _pipeline.Endpoints())
        {
            foreach (var produced in endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>())
            {
                Collect(produced.Type, seen);
            }

            // A form of several parts is no contract of its own: its fields are.
            if (endpoint.Metadata.GetMetadata<IAcceptsMetadata>() is not null)
            {
                foreach (var parameter in EndpointParameters.FromRequest(endpoint, _pipeline.App.Services))
                {
                    Collect(parameter.ParameterType, seen);
                }
            }
        }

        var offenders = seen
            .Where(static type => !type.Name.EndsWith("Dto", StringComparison.Ordinal) && KindOf(type) is null)
            .Select(static type => type.FullName!)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(seen);

        // An exception the API no longer writes leaves the list.
        Assert.Empty(WithoutDto.Keys.Except(offenders, StringComparer.Ordinal));
        var unexplained = offenders.Except(WithoutDto.Keys, StringComparer.Ordinal).ToList();
        Assert.True(unexplained.Count == 0, string.Join(Environment.NewLine, unexplained));
    }

    /// <summary>
    /// Every command and query of the server with its kind.
    /// </summary>
    /// <returns>The requests.</returns>
    private static IEnumerable<(Type Type, string Kind)> Requests() =>
        ServerAssemblies.Types()
            .Where(static type => type is { IsClass: true, IsAbstract: false } && !type.IsGenericTypeDefinition)
            .Select(static type => (Type: type, Kind: KindOf(type)!))
            .Where(static item => item.Kind is not null);

    /// <summary>
    /// Whether a type is a task (<see cref="Task"/>, <see cref="ValueTask"/> or one of their generic forms).
    /// </summary>
    /// <param name="type">The return type.</param>
    /// <returns>True for a task.</returns>
    private static bool IsTask(Type type) =>
        type == typeof(Task)
        || type == typeof(ValueTask)
        || (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(Task<>) || type.GetGenericTypeDefinition() == typeof(ValueTask<>)));

    /// <summary>
    /// Whether a type is a SignalR hub: its methods are named by what the client calls.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>True for a hub.</returns>
    private static bool IsHub(Type type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.FullName == "Microsoft.AspNetCore.SignalR.Hub")
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a type is a module's contract (contracts are flat: no use case folders).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>True for a type of a contracts assembly.</returns>
    private static bool IsContract(Type type) => type.Assembly.GetName().Name!.EndsWith(".Contracts", StringComparison.Ordinal);

    /// <summary>
    /// The folder of a kind (<c>Commands</c>, <c>Queries</c>), or the one before the use case folder of a namespace.
    /// </summary>
    /// <param name="kindOrNamespace">A kind or a namespace.</param>
    /// <returns>The folder name.</returns>
    private static string? FolderOf(string? kindOrNamespace) => kindOrNamespace switch
    {
        "Command" => "Commands",
        "Query" => "Queries",
        null => null,
        _ => kindOrNamespace.Split('.') is { Length: > 1 } parts ? parts[^2] : null,
    };

    /// <summary>
    /// Whether a type is a command or a query.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><c>Command</c>, <c>Query</c> or null.</returns>
    private static string? KindOf(Type type)
    {
        var interfaces = type.GetInterfaces().Where(static i => i.IsGenericType).Select(static i => i.GetGenericTypeDefinition()).ToList();
        if (interfaces.Contains(typeof(ICommand<>)))
        {
            return "Command";
        }

        return interfaces.Contains(typeof(IQuery<>)) ? "Query" : null;
    }

    /// <summary>
    /// Adds a type of the cabinet that goes over the wire and, through its public properties, every type it carries.
    /// Enums, the paging envelope and framework types are passed through to what they carry.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="seen">The types found so far.</param>
    private static void Collect(Type? type, HashSet<Type> seen)
    {
        if (type is null || type.IsEnum || type.IsPrimitive)
        {
            return;
        }

        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type.IsArray)
        {
            Collect(type.GetElementType(), seen);
            return;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                Collect(argument, seen);
            }

            if (type.GetGenericTypeDefinition() != typeof(PagedResult<>))
            {
                return;
            }
        }

        if (type.Namespace?.StartsWith("ODC.", StringComparison.Ordinal) != true || type.IsEnum || !seen.Add(type))
        {
            return;
        }

        if (type.IsGenericType)
        {
            seen.Remove(type);
        }

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Collect(property.PropertyType, seen);
        }
    }
}
