using ODC.Web.Realtime;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// A backplane of the live messages that is always connected: a cabinet of several processes does not start without one,
/// and the tests that use it look at nothing it carries.
/// </summary>
internal sealed class ConnectedBackplane : IBackplaneConnection
{
    /// <inheritdoc />
    public Task<bool> IsConnectedAsync(CancellationToken cancellationToken) => Task.FromResult(true);
}
