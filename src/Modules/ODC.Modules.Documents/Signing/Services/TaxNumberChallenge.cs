namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// What a challenge to confirm a taxpayer number carries (<see cref="TaxNumberChallenges"/>).
/// </summary>
/// <param name="UserId">The account the number is bound to.</param>
/// <param name="TaxNumber">The number the account held when the challenge was issued.</param>
/// <param name="Email">The account's e-mail when the challenge was issued: the statement names the account by it.</param>
/// <param name="SiteUrl">The public address of the cabinet when the challenge was issued (no slash at its end): the statement names it.</param>
/// <param name="Nonce">The one-time code (32 random bytes).</param>
/// <param name="IssuedAt">When it was issued (whole seconds).</param>
internal sealed record TaxNumberChallenge(Guid UserId, string TaxNumber, string Email, string SiteUrl, byte[] Nonce, DateTimeOffset IssuedAt);
