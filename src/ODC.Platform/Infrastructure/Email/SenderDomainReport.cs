namespace ODC.Platform.Infrastructure.Email;

/// <summary>
/// What protects the domain of the cabinet's letters from forgery.
/// </summary>
/// <param name="Domain">The domain of the sender's address.</param>
/// <param name="Protected">Whether nobody else can write in its name unnoticed: SPF and DMARC are there and valid.</param>
/// <param name="Findings">What was found, a line each.</param>
public sealed record SenderDomainReport(string Domain, bool Protected, IReadOnlyList<string> Findings);
