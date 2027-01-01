namespace ODC.Testing.Tools;

/// <summary>
/// What a browser brought to <see cref="FakeSamlProvider"/>.
/// </summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="AcsUrl">Where the answer goes.</param>
/// <param name="ServiceId">The entity ID of the cabinet.</param>
/// <param name="RelayState">The state that goes back with the answer.</param>
/// <param name="NameIdFormat">The format of the name that is asked for, if one is.</param>
public sealed record SamlAsked(string RequestId, string AcsUrl, string ServiceId, string RelayState, string? NameIdFormat);
