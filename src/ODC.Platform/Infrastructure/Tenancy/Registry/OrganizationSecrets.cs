using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Registry;

/// <summary>
/// Encrypts the secrets of the registry with Data Protection, a purpose for every organization: the passwords of its
/// PostgreSQL roles and the key of its files. The Data Protection keys are protected outside the database (a certificate
/// or DPAPI), so a dump of the master database opens neither the organizations' databases nor their files.
/// </summary>
/// <param name="protection">Data Protection.</param>
public sealed class OrganizationSecrets(IDataProtectionProvider protection)
{
    /// <summary>
    /// The owner of the platform's files (requests to the support, images).
    /// </summary>
    public const string Platform = "platform";

    /// <summary>
    /// The owner name of an organization's files.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The owner name.</returns>
    public static string OwnerOf(Guid organizationId) => organizationId.ToString("N", CultureInfo.InvariantCulture);

    /// <summary>
    /// Encrypts the password of a role of an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="password">The password.</param>
    /// <returns>The encrypted password.</returns>
    public string ProtectPassword(Guid organizationId, string password) => Passwords(organizationId).Protect(password);

    /// <summary>
    /// Decrypts the password of a role of an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="protectedPassword">The encrypted password.</param>
    /// <returns>The password.</returns>
    public string UnprotectPassword(Guid organizationId, string protectedPassword) => Passwords(organizationId).Unprotect(protectedPassword);

    /// <summary>
    /// Encrypts the key of an owner's files.
    /// </summary>
    /// <param name="owner">The organization's identifier or <see cref="Platform"/>.</param>
    /// <param name="key">The key.</param>
    /// <returns>The encrypted key.</returns>
    public string ProtectFileKey(string owner, byte[] key) => Convert.ToBase64String(FileKeys(owner).Protect(key));

    /// <summary>
    /// Decrypts the key of an owner's files.
    /// </summary>
    /// <param name="owner">The organization's identifier or <see cref="Platform"/>.</param>
    /// <param name="protectedKey">The encrypted key.</param>
    /// <returns>The key.</returns>
    public byte[] UnprotectFileKey(string owner, string protectedKey) => FileKeys(owner).Unprotect(Convert.FromBase64String(protectedKey));

    /// <summary>
    /// Seals the decision to delete an organization (audit DB-01) for <see cref="Organization.DeletionTicket"/>.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <param name="decidedAt">When it is decided.</param>
    /// <param name="due">When it is carried out.</param>
    /// <returns>The sealed decision.</returns>
    public string SealDeletion(Organization organization, DateTimeOffset decidedAt, DateTimeOffset due)
    {
        ArgumentNullException.ThrowIfNull(organization);
        return Deletions(organization.Id).Protect(JsonSerializer.Serialize(new DeletionDecision(organization.Id, organization.DatabaseName, decidedAt, due)));
    }

    /// <summary>
    /// Reads the sealed decision to delete an organization.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The decision, or <see langword="null"/> when there is none for this organization and this very
    /// database: missing, changed, made for another one or sealed with keys this cabinet does not have.</returns>
    public DeletionDecision? ReadDeletion(Organization organization)
    {
        ArgumentNullException.ThrowIfNull(organization);
        if (string.IsNullOrEmpty(organization.DeletionTicket))
        {
            return null;
        }

        try
        {
            var decision = JsonSerializer.Deserialize<DeletionDecision>(Deletions(organization.Id).Unprotect(organization.DeletionTicket));
            return decision is not null && decision.Organization == organization.Id && string.Equals(decision.Database, organization.DatabaseName, StringComparison.Ordinal)
                ? decision
                : null;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The protector of the decisions to delete an organization.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The protector.</returns>
    private IDataProtector Deletions(Guid organizationId) => protection.CreateProtector("ODC.Organizations.Deletion", OwnerOf(organizationId));

    /// <summary>
    /// The protector of an organization's passwords.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The protector.</returns>
    private IDataProtector Passwords(Guid organizationId) => protection.CreateProtector("ODC.Organizations.Database", OwnerOf(organizationId));

    /// <summary>
    /// The protector of an owner's file key.
    /// </summary>
    /// <param name="owner">The owner.</param>
    /// <returns>The protector.</returns>
    private IDataProtector FileKeys(string owner) => protection.CreateProtector("ODC.Files", owner);
}
