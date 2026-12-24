namespace ODC.Modules.Identity.Auth.Commands.RenewSession;

/// <summary>
/// What the browser is told of a sign-in that goes on.
/// </summary>
/// <param name="IsRenewed">Whether it was renewed; else the browser has to answer the challenge first.</param>
/// <param name="SignInId">The sign-in.</param>
/// <param name="Challenge">The challenge its next proof answers.</param>
public sealed record RenewalAnswer(bool IsRenewed, Guid SignInId, string Challenge);
