namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// A downloaded trust list held for the operator's approval.
/// </summary>
/// <param name="Tag">The SHA-256 of both its files (the operator names it to approve this very list).</param>
/// <param name="ObtainedAt">When it was downloaded.</param>
/// <param name="Authorities">The CA certificates it brings that are not trusted yet.</param>
/// <param name="Servers">The servers of providers it brings that are not trusted yet (DNS names the relay and the
/// signing library would contact).</param>
public sealed record PendingTrustListDto(string Tag, DateTimeOffset ObtainedAt, IReadOnlyList<NewAuthorityDto> Authorities, IReadOnlyList<string> Servers);
