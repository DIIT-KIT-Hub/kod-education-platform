using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// The fixes of the security audit of 2026-12-22 in an organization's database: the file each signature was verified against
/// and the start of a signing turn (SIG-01), the refusals a document had (OBJ-10), what a notification quotes (OBJ-07), the
/// space reserved by uploads (RATE-01), and the audit trail's chain, whose links take only the next number and whose archive
/// boundaries only the owner writes (DB-08, DB-14).
/// The SQL is written out as it is when this migration is made (review R4-Q07).
/// </summary>
public partial class _20261223070038_SecurityAudit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "source_id",
            table: "notifications",
            type: "uuid",
            nullable: true,
            comment: "The chat message (this database) or the comment under the news (the master) the preview quotes; no foreign key.");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "signing_turn_started_at",
            table: "documents",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "signed_file_sha256",
            table: "document_signatures",
            type: "character(64)",
            fixedLength: true,
            maxLength: 64,
            nullable: true);

        // The file of a document never changed under its signatures (replacing it removes them), so it is the one they signed.
        migrationBuilder.Sql("UPDATE document_signatures s SET signed_file_sha256 = d.file_sha256 FROM documents d WHERE d.id = s.document_id; ALTER TABLE document_signatures ALTER COLUMN signed_file_sha256 SET NOT NULL;");

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "chat_messages",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.CreateTable(
            name: "audit_links_quarantine",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                hash = table.Column<byte[]>(type: "bytea", nullable: false),
                quarantined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_links_quarantine", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "document_refusals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                refused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_refusals", x => x.id);
                table.ForeignKey(
                    name: "fk_document_refusals_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_refusals_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "storage_reservations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                area = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The person who uploads: a member (an organization's database) or an account (the master); no foreign key, the row lives for the upload only."),
                size = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_storage_reservations", x => x.id);
                table.CheckConstraint("ck_storage_reservations_area", "\"area\" IN ('Chats', 'Documents', 'Requests')");
                table.CheckConstraint("ck_storage_reservations_size", "size > 0");
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateIndex(
            name: "ix_notifications_source_id",
            table: "notifications",
            column: "source_id",
            filter: "source_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_chat_attachments_storage_key",
            table: "chat_attachments",
            column: "storage_key")
            .Annotation("Npgsql:IndexInclude", new[] { "size" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_links_sequence",
            table: "audit_links",
            sql: "sequence > 0 AND sequence < 4611686018427387904");

        migrationBuilder.AddCheckConstraint(
            name: "ck_audit_checkpoints_sequence",
            table: "audit_checkpoints",
            sql: "sequence >= 0 AND sequence < 4611686018427387904");

        migrationBuilder.CreateIndex(
            name: "ix_audit_links_quarantine_sequence",
            table: "audit_links_quarantine",
            column: "sequence");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_document_id",
            table: "document_refusals",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_user_id",
            table: "document_refusals",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_area_owner_id",
            table: "storage_reservations",
            columns: new[] { "area", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_expires_at",
            table: "storage_reservations",
            column: "expires_at");

        // Every trigger of the trail and its chain, as AuditArchives.AppendOnlySql has it when this migration is made.
        migrationBuilder.Sql(
            """
            CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
            BEGIN
                IF TG_OP = 'DELETE'
                   -- Only the owner's role deletes: an archiving entry any writer of the trail may insert is no proof.
                   AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
                   AND EXISTS (
                    SELECT 1 FROM public.audit_entries archived
                    WHERE archived.action = 'audit.archived'
                      AND archived.xmin = pg_current_xact_id()::xid
                      -- CASE keeps the cast to the archiving entries whatever plan the server picks.
                      AND OLD.occurred_at < CASE WHEN archived.action = 'audit.archived' THEN archived.entity_id::timestamptz END) THEN
                    RETURN OLD;
                END IF;
                RAISE EXCEPTION 'audit_entries is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;
            DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;
            CREATE TRIGGER audit_entries_append_only BEFORE UPDATE OR DELETE ON audit_entries
                FOR EACH ROW EXECUTE FUNCTION audit_entries_append_only();
            CREATE TRIGGER audit_entries_no_truncate BEFORE TRUNCATE ON audit_entries
                FOR EACH STATEMENT EXECUTE FUNCTION audit_entries_append_only();
            CREATE OR REPLACE FUNCTION audit_links_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
            BEGIN
                IF TG_OP = 'DELETE'
                   AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
                   AND (EXISTS (
                        SELECT 1 FROM public.audit_checkpoints archived
                        WHERE archived.kind = 'Archive'
                          AND archived.xmin = pg_current_xact_id()::xid
                          AND OLD.sequence <= archived.sequence)
                    OR EXISTS (
                        SELECT 1 FROM public.audit_links_quarantine moved
                        WHERE moved.sequence = OLD.sequence
                          AND moved.entry_id = OLD.entry_id
                          AND moved.hash = OLD.hash
                          AND moved.xmin = pg_current_xact_id()::xid)) THEN
                    RETURN OLD;
                END IF;
                RAISE EXCEPTION 'audit_links is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            CREATE OR REPLACE FUNCTION audit_links_next_number() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
            DECLARE
                last_number bigint := (SELECT max(sequence) FROM public.audit_links);
            BEGIN
                IF NEW.sequence = last_number + 1
                   OR (last_number IS NULL
                       AND (NEW.sequence = 1
                            OR EXISTS (
                                SELECT 1 FROM public.audit_checkpoints boundary
                                WHERE boundary.kind IN ('Archive', 'Accepted')
                                  AND boundary.sequence = NEW.sequence - 1))) THEN
                    RETURN NEW;
                END IF;
                RAISE EXCEPTION 'audit_links takes only the number after its last one' USING ERRCODE = 'check_violation';
            END
            $$;
            CREATE OR REPLACE FUNCTION audit_checkpoints_append_only() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
            BEGIN
                RAISE EXCEPTION '% is append-only', TG_TABLE_NAME USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            CREATE OR REPLACE FUNCTION audit_checkpoints_boundary() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
            BEGIN
                IF pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER') THEN
                    RETURN NEW;
                END IF;
                RAISE EXCEPTION 'only the owner of audit_checkpoints writes an Archive or Accepted checkpoint' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            DROP TRIGGER IF EXISTS audit_links_append_only ON audit_links;
            DROP TRIGGER IF EXISTS audit_links_no_truncate ON audit_links;
            DROP TRIGGER IF EXISTS audit_checkpoints_append_only ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_checkpoints_no_truncate ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_links_next_number ON audit_links;
            DROP TRIGGER IF EXISTS audit_checkpoints_boundary ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_links_quarantine_append_only ON audit_links_quarantine;
            DROP TRIGGER IF EXISTS audit_links_quarantine_no_truncate ON audit_links_quarantine;
            CREATE TRIGGER audit_links_append_only BEFORE UPDATE OR DELETE ON audit_links
                FOR EACH ROW EXECUTE FUNCTION audit_links_append_only();
            CREATE TRIGGER audit_links_no_truncate BEFORE TRUNCATE ON audit_links
                FOR EACH STATEMENT EXECUTE FUNCTION audit_links_append_only();
            CREATE TRIGGER audit_checkpoints_append_only BEFORE UPDATE OR DELETE ON audit_checkpoints
                FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_append_only();
            CREATE TRIGGER audit_checkpoints_no_truncate BEFORE TRUNCATE ON audit_checkpoints
                FOR EACH STATEMENT EXECUTE FUNCTION audit_checkpoints_append_only();
            CREATE TRIGGER audit_links_next_number BEFORE INSERT ON audit_links
                FOR EACH ROW EXECUTE FUNCTION audit_links_next_number();
            CREATE TRIGGER audit_checkpoints_boundary BEFORE INSERT ON audit_checkpoints
                FOR EACH ROW WHEN (NEW.kind IN ('Archive', 'Accepted')) EXECUTE FUNCTION audit_checkpoints_boundary();
            CREATE TRIGGER audit_links_quarantine_append_only BEFORE UPDATE OR DELETE ON audit_links_quarantine
                FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_append_only();
            CREATE TRIGGER audit_links_quarantine_no_truncate BEFORE TRUNCATE ON audit_links_quarantine
                FOR EACH STATEMENT EXECUTE FUNCTION audit_checkpoints_append_only();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The triggers as the migration before this one made them.
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS audit_links_next_number ON audit_links;
            DROP TRIGGER IF EXISTS audit_checkpoints_boundary ON audit_checkpoints;
            DROP FUNCTION IF EXISTS audit_links_next_number();
            DROP FUNCTION IF EXISTS audit_checkpoints_boundary();
            CREATE OR REPLACE FUNCTION audit_entries_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE'
                   -- Only the owner's role deletes: an archiving entry any writer of the trail may insert is no proof.
                   AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
                   AND EXISTS (
                    SELECT 1 FROM audit_entries archived
                    WHERE archived.action = 'audit.archived'
                      AND archived.xmin = pg_current_xact_id()::xid
                      -- CASE keeps the cast to the archiving entries whatever plan the server picks.
                      AND OLD.occurred_at < CASE WHEN archived.action = 'audit.archived' THEN archived.entity_id::timestamptz END) THEN
                    RETURN OLD;
                END IF;
                RAISE EXCEPTION 'audit_entries is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;
            DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;
            CREATE TRIGGER audit_entries_append_only BEFORE UPDATE OR DELETE ON audit_entries
                FOR EACH ROW EXECUTE FUNCTION audit_entries_append_only();
            CREATE TRIGGER audit_entries_no_truncate BEFORE TRUNCATE ON audit_entries
                FOR EACH STATEMENT EXECUTE FUNCTION audit_entries_append_only();
            CREATE OR REPLACE FUNCTION audit_links_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF TG_OP = 'DELETE'
                   AND pg_has_role(current_user, (SELECT relowner FROM pg_class WHERE oid = TG_RELID), 'MEMBER')
                   AND EXISTS (
                    SELECT 1 FROM audit_checkpoints archived
                    WHERE archived.kind = 'Archive'
                      AND archived.xmin = pg_current_xact_id()::xid
                      AND OLD.sequence <= archived.sequence) THEN
                    RETURN OLD;
                END IF;
                RAISE EXCEPTION 'audit_links is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            CREATE OR REPLACE FUNCTION audit_checkpoints_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'audit_checkpoints is append-only' USING ERRCODE = 'insufficient_privilege';
            END
            $$;
            DROP TRIGGER IF EXISTS audit_links_append_only ON audit_links;
            DROP TRIGGER IF EXISTS audit_links_no_truncate ON audit_links;
            DROP TRIGGER IF EXISTS audit_checkpoints_append_only ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_checkpoints_no_truncate ON audit_checkpoints;
            CREATE TRIGGER audit_links_append_only BEFORE UPDATE OR DELETE ON audit_links
                FOR EACH ROW EXECUTE FUNCTION audit_links_append_only();
            CREATE TRIGGER audit_links_no_truncate BEFORE TRUNCATE ON audit_links
                FOR EACH STATEMENT EXECUTE FUNCTION audit_links_append_only();
            CREATE TRIGGER audit_checkpoints_append_only BEFORE UPDATE OR DELETE ON audit_checkpoints
                FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_append_only();
            CREATE TRIGGER audit_checkpoints_no_truncate BEFORE TRUNCATE ON audit_checkpoints
                FOR EACH STATEMENT EXECUTE FUNCTION audit_checkpoints_append_only();
            """);

        migrationBuilder.DropTable(
            name: "audit_links_quarantine");

        migrationBuilder.DropTable(
            name: "document_refusals");

        migrationBuilder.DropTable(
            name: "storage_reservations");

        migrationBuilder.DropIndex(
            name: "ix_notifications_source_id",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_chat_attachments_storage_key",
            table: "chat_attachments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_links_sequence",
            table: "audit_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_checkpoints_sequence",
            table: "audit_checkpoints");

        migrationBuilder.DropColumn(
            name: "source_id",
            table: "notifications");

        migrationBuilder.DropColumn(
            name: "signing_turn_started_at",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "signed_file_sha256",
            table: "document_signatures");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "chat_messages");
    }
}
