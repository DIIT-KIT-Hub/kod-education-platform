namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// What the operator's <c>anonymize-account</c> did or would do (<see cref="AccountAnonymization"/>).
/// </summary>
/// <param name="Refusal">Why the account is left as it is, or <see langword="null"/>.</param>
/// <param name="Steps">What is done, or would be, and what stays, a sentence each.</param>
public sealed record AccountAnonymized(string? Refusal, IReadOnlyList<string> Steps);
