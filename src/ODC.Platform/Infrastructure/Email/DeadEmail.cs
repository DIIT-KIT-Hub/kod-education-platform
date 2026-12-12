namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// A dead e-mail as the operator sees it (<see cref="EmailAdministration"/>): never its address, subject or body (it
/// may hold an activation code), only the domain it goes to.
/// </summary>
/// <param name="Id">The message (also its <c>Message-ID</c>).</param>
/// <param name="CreatedAt">When it was queued.</param>
/// <param name="Attempts">The failed attempts.</param>
/// <param name="DeadAt">When it died.</param>
/// <param name="Error">The kind of the last failure (the reply and enhanced status codes of a refusal).</param>
/// <param name="RecipientDomain">The domain of the recipient, or <see langword="null"/> when the message cannot be
/// read (the keys were replaced).</param>
public sealed record DeadEmail(Guid Id, DateTimeOffset CreatedAt, int Attempts, DateTimeOffset? DeadAt, string? Error, string? RecipientDomain);
