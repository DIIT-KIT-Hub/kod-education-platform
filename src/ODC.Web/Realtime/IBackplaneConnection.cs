namespace ODC.Web.Realtime;

/// <summary>
/// Whether this server is connected to the backplane.
/// </summary>
internal interface IBackplaneConnection
{
    /// <summary>
    /// Asks the connection for its state (connects first when nothing did yet).
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> while it is connected.</returns>
    Task<bool> IsConnectedAsync(CancellationToken cancellationToken);
}
