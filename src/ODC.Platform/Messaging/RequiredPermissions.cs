using System.Collections.Concurrent;
using System.Reflection;
using ODC.SharedKernel.Security;

namespace ODC.Platform.Messaging;

/// <summary>
/// What the attributes of request types ask of the person, read once per type.
/// </summary>
internal static class RequiredPermissions
{
    /// <summary>
    /// The attributes read so far.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<string>[]> Cache = new();

    /// <summary>
    /// The request types that need a fresh confirmation with a second factor, asked so far.
    /// </summary>
    private static readonly ConcurrentDictionary<Type, bool> StepUps = new();

    /// <summary>
    /// Returns the permission sets of a request type (each set: any one of its permissions is enough).
    /// </summary>
    /// <param name="type">The request type.</param>
    /// <returns>The sets; empty when the request needs no permission.</returns>
    public static IReadOnlyList<string>[] Of(Type type)
        => Cache.GetOrAdd(type, static t => [.. t.GetCustomAttributes<RequirePermissionAttribute>(inherit: true).Select(static a => a.Permissions)]);

    /// <summary>
    /// Whether a request type runs only after a fresh confirmation with a second factor (<see cref="RequiresStepUpAttribute"/>).
    /// </summary>
    /// <param name="type">The request type.</param>
    /// <returns>The result.</returns>
    public static bool NeedsStepUp(Type type) => StepUps.GetOrAdd(type, static t => t.IsDefined(typeof(RequiresStepUpAttribute), inherit: true));

    /// <summary>
    /// Refuses a request type that states neither its permission nor why it needs none: the pipeline would let anybody
    /// through (<see cref="Of"/> is empty for both), so the start stops instead (audit OPS-10).
    /// </summary>
    /// <param name="type">The request type.</param>
    /// <exception cref="InvalidOperationException">The type has neither attribute.</exception>
    public static void EnsureStated(Type type)
    {
        if (Of(type).Length == 0 && type.GetCustomAttribute<NoPermissionAttribute>(inherit: true) is null)
        {
            throw new InvalidOperationException($"{type.FullName} names neither the permission it needs ([RequirePermission]) nor why it needs none ([NoPermission]).");
        }
    }
}
