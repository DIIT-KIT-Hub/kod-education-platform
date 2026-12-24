namespace ODC.Modules.Integrations.Webhooks.Services;

/// <summary>
/// A name resolved to no public address, so the cabinet did not connect.
/// </summary>
internal sealed class AddressRefusedException() : HttpRequestException("The host has no public address.");
