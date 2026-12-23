using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// The indexes of the review of PostgreSQL practices of 2026-12-23 in an organization's database: one index of the
/// notifications by the item and the person takes the place of two; the platform's entries about an organization get an index of their own (its card reads them newest first), the index by
/// the person, which no query uses, goes, the delivered messages of the outbox are indexed without the waiting ones, and
/// the trigram indexes get the names the model gives them.
/// Nothing is read from the application's code (review R4-Q07).
/// </summary>
public partial class _20261223091021_PostgresPractices : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_outbox_messages_processed_at",
            table: "outbox_messages");

        migrationBuilder.DropIndex(
            name: "ix_notifications_entity_id",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_notifications_user_id_entity_id",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_audit_entries_user_id",
            table: "audit_entries");

        migrationBuilder.RenameIndex(
            name: "ix_documents_title",
            table: "documents",
            newName: "ix_documents_title_trgm");

        migrationBuilder.RenameIndex(
            name: "ix_documents_registration_number1",
            table: "documents",
            newName: "ix_documents_registration_number_trgm");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_user_name",
            table: "audit_entries",
            newName: "ix_audit_entries_user_name_trgm");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_ip_address",
            table: "audit_entries",
            newName: "ix_audit_entries_ip_address_trgm");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_details",
            table: "audit_entries",
            newName: "ix_audit_entries_details_trgm");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_processed_at",
            table: "outbox_messages",
            column: "processed_at",
            filter: "processed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_entity_id_user_id",
            table: "notifications",
            columns: new[] { "entity_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_organization",
            table: "audit_entries",
            columns: new[] { "entity_id", "occurred_at" },
            filter: "entity_type = 'Organization'");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_outbox_messages_processed_at",
            table: "outbox_messages");

        migrationBuilder.DropIndex(
            name: "ix_notifications_entity_id_user_id",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_audit_entries_organization",
            table: "audit_entries");

        migrationBuilder.RenameIndex(
            name: "ix_documents_title_trgm",
            table: "documents",
            newName: "ix_documents_title");

        migrationBuilder.RenameIndex(
            name: "ix_documents_registration_number_trgm",
            table: "documents",
            newName: "ix_documents_registration_number1");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_user_name_trgm",
            table: "audit_entries",
            newName: "ix_audit_entries_user_name");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_ip_address_trgm",
            table: "audit_entries",
            newName: "ix_audit_entries_ip_address");

        migrationBuilder.RenameIndex(
            name: "ix_audit_entries_details_trgm",
            table: "audit_entries",
            newName: "ix_audit_entries_details");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_processed_at",
            table: "outbox_messages",
            column: "processed_at");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_entity_id",
            table: "notifications",
            column: "entity_id");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_user_id_entity_id",
            table: "notifications",
            columns: new[] { "user_id", "entity_id" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_user_id",
            table: "audit_entries",
            column: "user_id");
    }
}
