using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// Something of a downloaded trust list the operator approved (review R3-T06): a CA certificate, a provider's server or
/// a whole provider list nobody trusted before. A list that brings anything not shipped with the application, not in the
/// current list and not approved is held until the operator approves it (the operator command <c>trust-list</c>). The
/// approvals live in the master database, so one decision holds for every server of the cabinet: each takes the list
/// at its next refresh. Rows are only added, never changed.
/// </summary>
public sealed class TrustApproval : Entity
{
    /// <summary>
    /// The longest value (a fingerprint or a hash is 64 characters, a DNS name at most 253).
    /// </summary>
    public const int ValueMaxLength = 256;

    /// <summary>
    /// The longest description.
    /// </summary>
    public const int DescriptionMaxLength = 1024;

    /// <summary>
    /// The length of the tag of a list (the SHA-256 of both its files, hex).
    /// </summary>
    public const int ListTagMaxLength = 64;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrustApproval"/> class.
    /// </summary>
    /// <param name="kind">What is approved.</param>
    /// <param name="value">The fingerprint, host or hash.</param>
    /// <param name="description">What it is (a certificate's subject), if anything.</param>
    /// <param name="listTag">The tag of the list the operator approved.</param>
    /// <param name="approvedAt">When.</param>
    public TrustApproval(TrustApprovalKind kind, string value, string? description, string listTag, DateTimeOffset approvedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(listTag);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Length, ValueMaxLength, nameof(value));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(listTag.Length, ListTagMaxLength, nameof(listTag));
        Kind = kind;
        Value = value;
        Description = description is { Length: > DescriptionMaxLength } ? description[..DescriptionMaxLength] : description;
        ListTag = listTag;
        ApprovedAt = approvedAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="TrustApproval"/> class for EF Core.
    /// </summary>
    private TrustApproval()
    {
        Value = string.Empty;
        ListTag = string.Empty;
    }

    /// <summary>
    /// Gets what is approved.
    /// </summary>
    public TrustApprovalKind Kind { get; private set; }

    /// <summary>
    /// Gets the approved value: a certificate's SHA-256 fingerprint (upper-case hex), a host (lower case) or the
    /// SHA-256 of a provider list (lower-case hex).
    /// </summary>
    public string Value { get; private set; }

    /// <summary>
    /// Gets what it is (a certificate's subject), if anything.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Gets the tag of the list the operator approved with it.
    /// </summary>
    public string ListTag { get; private set; }

    /// <summary>
    /// Gets when the operator approved it.
    /// </summary>
    public DateTimeOffset ApprovedAt { get; private set; }
}
