namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// How long the sign-in of this browser still lasts.
/// </summary>
/// <param name="SecondsLeft">The seconds until it ends when the person does nothing more.</param>
/// <param name="CanExtend">Whether activity moves that end; not once it is the end of the longest time after a sign-in.</param>
public sealed record SessionDto(int SecondsLeft, bool CanExtend);
