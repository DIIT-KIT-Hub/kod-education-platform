using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Security;

namespace ODC.Platform.UnitTests.Messaging;

/// <summary>
/// The registration of the pipeline refuses a request that states neither its permission nor why it needs none (audit
/// OPS-10): the pipeline would let anybody through.
/// </summary>
public sealed class RequiredPermissionsTests
{
    [Fact]
    public void A_request_without_an_attribute_stops_the_start_and_is_named()
    {
        var failure = Assert.Throws<InvalidOperationException>(static () => RequiredPermissions.EnsureStated(typeof(Silent)));
        Assert.Contains(nameof(Silent), failure.Message, StringComparison.Ordinal);

        RequiredPermissions.EnsureStated(typeof(Guarded));
        RequiredPermissions.EnsureStated(typeof(Open));
    }

    /// <summary>
    /// A request that states nothing.
    /// </summary>
    private sealed record Silent;

    /// <summary>
    /// A request with a permission.
    /// </summary>
    [RequirePermission(Permissions.Documents.View)]
    private sealed record Guarded;

    /// <summary>
    /// A request that needs none.
    /// </summary>
    [NoPermission("A test.")]
    private sealed record Open;
}
