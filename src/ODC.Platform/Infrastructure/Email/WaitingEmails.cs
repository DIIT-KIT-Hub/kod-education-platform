namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// The e-mails that wait for a later attempt after a failure, as the operator sees them (<see cref="EmailAdministration"/>,
/// review R4-X05).
/// </summary>
/// <param name="Count">How many.</param>
/// <param name="Next">The earliest of their next attempts, or <see langword="null"/> when none waits.</param>
public sealed record WaitingEmails(int Count, DateTimeOffset? Next);
