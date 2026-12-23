using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <summary>
/// The fixes of the security audit of 2026-12-22 in the master database: the last activity of a sign-in, its last
/// confirmation with a second factor and the report of a copied token (JWT-03, AUTH-01, JWT-04), a reset authenticator and
/// the notice of wrong codes (AUTH-02, AUTH-03), the previous key of an organization's files (DB-12), the decision to delete an organization (DB-01), the urgency of an e-mail (RATE-10), the
/// space reserved by uploads (RATE-01), the order of the replies under the news (RATE-05), and the audit trail's chain, whose
/// links take only the next number and whose archive boundaries only the owner writes (DB-08, DB-14).
/// The SQL is written out as it is when this migration is made (review R4-Q07).
/// </summary>
public partial class _20261223070031_SecurityAudit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_news_comments_article_id_root_id",
            table: "news_comments");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "authenticator_reset_at",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "second_factor_notice_sent_at",
            table: "users",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "anomaly_reported_at",
            table: "refresh_token_families",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "confirmed_at",
            table: "refresh_token_families",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "last_activity_at",
            table: "refresh_token_families",
            type: "timestamp with time zone",
            nullable: true);

        // A sign-in made before counts as active when its token was last used.
        migrationBuilder.Sql("UPDATE refresh_token_families SET last_activity_at = last_used_at; ALTER TABLE refresh_token_families ALTER COLUMN last_activity_at SET NOT NULL;");

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "delete_after",
            table: "organizations",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "deletion_ticket",
            table: "organizations",
            type: "character varying(1024)",
            maxLength: 1024,
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "file_key_changed_at",
            table: "organizations",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "previous_file_key",
            table: "organizations",
            type: "character varying(1024)",
            maxLength: 1024,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "priority",
            table: "email_outbox",
            type: "integer",
            nullable: false,
            defaultValue: 0,
            comment: "0: codes and security notices, 1: invitations, 2: other notices (EmailPriority).");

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
            name: "ix_news_comments_article_id_root_id_created_at_id",
            table: "news_comments",
            columns: new[] { "article_id", "root_id", "created_at", "id" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_email_outbox_priority",
            table: "email_outbox",
            sql: "priority BETWEEN 0 AND 2");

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
            name: "storage_reservations");

        migrationBuilder.DropIndex(
            name: "ix_news_comments_article_id_root_id_created_at_id",
            table: "news_comments");

        migrationBuilder.DropCheckConstraint(
            name: "ck_email_outbox_priority",
            table: "email_outbox");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_links_sequence",
            table: "audit_links");

        migrationBuilder.DropCheckConstraint(
            name: "ck_audit_checkpoints_sequence",
            table: "audit_checkpoints");

        migrationBuilder.DropColumn(
            name: "authenticator_reset_at",
            table: "users");

        migrationBuilder.DropColumn(
            name: "second_factor_notice_sent_at",
            table: "users");

        migrationBuilder.DropColumn(
            name: "anomaly_reported_at",
            table: "refresh_token_families");

        migrationBuilder.DropColumn(
            name: "confirmed_at",
            table: "refresh_token_families");

        migrationBuilder.DropColumn(
            name: "last_activity_at",
            table: "refresh_token_families");

        migrationBuilder.DropColumn(
            name: "delete_after",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "deletion_ticket",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "file_key_changed_at",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "previous_file_key",
            table: "organizations");

        migrationBuilder.DropColumn(
            name: "priority",
            table: "email_outbox");

        migrationBuilder.CreateIndex(
            name: "ix_news_comments_article_id_root_id",
            table: "news_comments",
            columns: new[] { "article_id", "root_id" });
    }
}
