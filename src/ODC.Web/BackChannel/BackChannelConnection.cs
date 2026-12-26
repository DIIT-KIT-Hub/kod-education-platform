namespace ODC.Web.BackChannel;

/// <summary>
/// Marks a connection that came to the listener of the back channel (<see cref="BackChannelListener"/>): a feature the
/// connection itself carries, so no header or address of a request can claim it.
/// </summary>
internal sealed class BackChannelConnection;
