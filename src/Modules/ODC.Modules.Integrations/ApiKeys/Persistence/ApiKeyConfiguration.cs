using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Modules.Integrations.ApiKeys.Persistence;

/// <summary>
/// Maps the personal API keys (<c>api_keys</c> of the master database).
/// </summary>
internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ApiKey> builder)
    {
        builder.ToTable("api_keys", static table =>
        {
            table.HasCheckConstraint("ck_api_keys_secret_hash", $"octet_length(secret_hash) = {ApiKey.HashLength}");
            table.HasCheckConstraint("ck_api_keys_expires_at", "expires_at > created_at");
            table.HasCheckConstraint("ck_api_keys_end", "(ended_at IS NULL) = (end_reason IS NULL)");
        });
        builder.Property(static k => k.Name).HasMaxLength(ApiKey.NameMaxLength);
        builder.Property(static k => k.Scopes).HasMaxLength(ApiKey.ScopesMaxLength);
        builder.Property(static k => k.SecurityStamp).HasMaxLength(ApiKey.StampMaxLength);
        builder.Property(static k => k.LastUsedAddress).HasMaxLength(ApiKey.AddressMaxLength);

        // The list of a person, newest first, and the count of the keys in force.
        builder.HasIndex(static k => new { k.UserId, k.CreatedAt });

        // The keys of an organization its administrators see.
        builder.HasIndex(static k => new { k.OrganizationId, k.CreatedAt });

        // The keys that go away some time after their end.
        builder.HasIndex(static k => k.EndedAt).HasFilter("ended_at IS NOT NULL");
        builder.HasOne<User>().WithMany().HasForeignKey(static k => k.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Organization>().WithMany().HasForeignKey(static k => k.OrganizationId).OnDelete(DeleteBehavior.Cascade);
    }
}
