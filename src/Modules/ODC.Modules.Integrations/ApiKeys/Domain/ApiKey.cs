using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Integrations.ApiKeys.Domain;

/// <summary>
/// A personal API key: another program works with the cabinet in the name of its owner, in one organization, with the
/// chosen scopes of what the owner may do there at that moment. Only the SHA-256 of its secret is kept (256 random bits need
/// no slow hash), so nobody reads a key from the database.
/// </summary>
public sealed class ApiKey : Entity
{
    /// <summary>The longest name.</summary>
    public const int NameMaxLength = 64;

    /// <summary>The longest list of scopes (their codes with spaces between them).</summary>
    public const int ScopesMaxLength = 512;

    /// <summary>The length of the SHA-256 of a secret, in bytes.</summary>
    public const int HashLength = 32;

    /// <summary>The longest fingerprint of a security stamp.</summary>
    public const int StampMaxLength = 64;

    /// <summary>The longest address of a client (IPv6 with an IPv4 part).</summary>
    public const int AddressMaxLength = 45;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiKey"/> class.
    /// </summary>
    /// <param name="id">The identifier (a part of the key, random: its first characters tell the keys apart).</param>
    /// <param name="userId">The owner.</param>
    /// <param name="organizationId">The organization the key works in.</param>
    /// <param name="name">The name the owner gives it.</param>
    /// <param name="secretHash">The SHA-256 of the secret.</param>
    /// <param name="scopes">The permissions it may use.</param>
    /// <param name="securityStamp">The fingerprint of the account's security stamp: the key ends when the account gets another.</param>
    /// <param name="createdAt">The current moment.</param>
    /// <param name="expiresAt">The end of the key.</param>
    public ApiKey(
        Guid id,
        Guid userId,
        Guid organizationId,
        string name,
        byte[] secretHash,
        IReadOnlyCollection<string> scopes,
        string securityStamp,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(secretHash);
        ArgumentNullException.ThrowIfNull(scopes);
        Id = id;
        UserId = userId;
        OrganizationId = organizationId;
        Name = Guard.Text(name, NameMaxLength, "Назва ключа API");
        SecretHash = secretHash;
        Scopes = string.Join(' ', scopes);
        SecurityStamp = securityStamp;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiKey"/> class for EF Core.
    /// </summary>
    private ApiKey()
    {
    }

    /// <summary>Gets the owner.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Gets the organization the key works in.</summary>
    public Guid OrganizationId { get; private set; }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the SHA-256 of the secret.</summary>
    [AuditMask]
    public byte[] SecretHash { get; private set; } = [];

    /// <summary>Gets the codes of the permissions the key may use, with spaces between them.</summary>
    public string Scopes { get; private set; } = string.Empty;

    /// <summary>Gets the fingerprint of the account's security stamp at the creation.</summary>
    [AuditMask]
    public string SecurityStamp { get; private set; } = string.Empty;

    /// <summary>Gets the moment of the creation.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the moment the key stops working by itself.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Gets the last use (written at most once in a few minutes), or <see langword="null"/> before the first.</summary>
    [AuditIgnore]
    public DateTimeOffset? LastUsedAt { get; private set; }

    /// <summary>Gets the address of the last use.</summary>
    [AuditIgnore]
    public string? LastUsedAddress { get; private set; }

    /// <summary>Gets the moment the key was ended, or <see langword="null"/> while nobody ended it.</summary>
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>Gets why the key ended.</summary>
    public ApiKeyEnd? EndReason { get; private set; }

    /// <summary>
    /// Lists the permissions the key may use.
    /// </summary>
    /// <returns>The codes.</returns>
    public IReadOnlyList<string> ListScopes() => Scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Ends the key for good.
    /// </summary>
    /// <param name="reason">Why.</param>
    /// <param name="now">The current moment.</param>
    /// <returns><see langword="false"/> when it was ended before.</returns>
    public bool End(ApiKeyEnd reason, DateTimeOffset now)
    {
        if (EndedAt is not null)
        {
            return false;
        }

        EndedAt = now;
        EndReason = reason;
        return true;
    }
}
