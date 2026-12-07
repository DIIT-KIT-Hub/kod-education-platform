namespace ODC.Platform.Shared.Signatures;

/// <summary>
/// A downloaded trust list held for the operator's approval.
/// </summary>
/// <param name="Tag">The SHA-256 of its certificate bundle (the operator names it to approve this very list).</param>
/// <param name="ObtainedAt">When it was downloaded.</param>
/// <param name="Authorities">The CA certificates it brings that are not trusted yet.</param>
public sealed record PendingTrustList(string Tag, DateTimeOffset ObtainedAt, IReadOnlyList<NewAuthority> Authorities);
