namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// What the operator's <c>grant-administrator</c> did or would do (<see cref="AdministratorGrants"/>).
/// </summary>
/// <param name="Refusal">Why the account cannot be made an administrator, or <see langword="null"/>.</param>
/// <param name="Steps">What is done, or would be, a sentence each; empty when nothing has to change.</param>
/// <param name="Note">What is left for the owner of the account to do, or <see langword="null"/>.</param>
public sealed record AdministratorGrant(string? Refusal, IReadOnlyList<string> Steps, string? Note);
