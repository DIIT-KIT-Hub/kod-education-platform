namespace ODC.Platform.Infrastructure.Net;

/// <summary>
/// A host the server was asked to call has no public address (<see cref="PublicAddresses"/>): nothing was connected.
/// </summary>
/// <param name="host">The host.</param>
public sealed class AddressRefusedException(string host) : HttpRequestException($"The host {host} has no public address.");
