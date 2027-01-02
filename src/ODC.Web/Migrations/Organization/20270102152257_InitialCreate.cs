using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// An organization's database: its structure and members, documents with their signatures and saved routes, chats, notifications,
/// the outbox and its audit trail, append-only by a trigger (<c>audit_entries_append_only</c>): a deletion only by a
/// member of the table owner's role (<c>&lt;database&gt;_owner</c>) and only of the rows an archiving entry of the same
/// transaction covers.
/// The trail's chain (<c>audit_links</c>, <c>audit_checkpoints</c>, <c>audit_links_quarantine</c>) is held the same way: a link
/// takes only the next number, and only the owner's role writes the boundary of an archive or an acceptance.
/// </summary>
public partial class _20270102152257_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:citext", ",,")
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

        migrationBuilder.CreateSequence(
            name: "document_number_seq");

        migrationBuilder.CreateTable(
            name: "appeal_topics",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_topics", x => x.id);
                table.CheckConstraint("ck_appeal_topics_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_appeal_topics_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "audit_checkpoints",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                hash = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                key_id = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, collation: "C"),
                seal = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_checkpoints", x => x.id);
                table.CheckConstraint("ck_audit_checkpoints_hash", "octet_length(hash) = 32");
                table.CheckConstraint("ck_audit_checkpoints_kind", "\"kind\" IN ('Genesis', 'Periodic', 'Archive', 'Accepted')");
                table.CheckConstraint("ck_audit_checkpoints_seal", "octet_length(seal) = 32");
                table.CheckConstraint("ck_audit_checkpoints_sequence", "sequence >= 0 AND sequence < 4611686018427387904");
            });

        migrationBuilder.CreateTable(
            name: "audit_entries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C"),
                user_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The account (users of the master) that acted; no foreign key: an organization's trail lives in another database, and an entry outlives its account."),
                user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                entity_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                entity_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                details = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                trace_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true, collation: "C"),
                user_agent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                changes = table.Column<string>(type: "jsonb", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_entries", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "audit_links",
            columns: table => new
            {
                sequence = table.Column<long>(type: "bigint", nullable: false),
                entry_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The entry (audit_entries.id); no foreign key: a link outlives an entry removed past the trigger, and the verification names the removal."),
                hash = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_links", x => x.sequence);
                table.CheckConstraint("ck_audit_links_hash", "octet_length(hash) = 32");
                table.CheckConstraint("ck_audit_links_sequence", "sequence > 0 AND sequence < 4611686018427387904");
            });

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
            name: "chats",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                title = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                direct_key = table.Column<string>(type: "character varying(65)", maxLength: 65, nullable: true),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                deal_room_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The deal room of the module Documents; no foreign key: the modules know no tables of each other."),
                is_closed = table.Column<bool>(type: "boolean", nullable: false),
                last_sequence = table.Column<long>(type: "bigint", nullable: false),
                last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chats", x => x.id);
                table.CheckConstraint("ck_chats_kind", "\"kind\" IN ('Direct', 'Group')");
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "counterparties",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 300, nullable: false),
                short_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                edrpou = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                tax_number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                search_text = table.Column<string>(type: "character varying(410)", maxLength: 410, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_counterparties", x => x.id);
                table.CheckConstraint("ck_counterparties_code", "(kind = 'LegalEntity' AND edrpou IS NOT NULL AND tax_number IS NULL) OR (kind = 'Entrepreneur' AND edrpou IS NULL AND tax_number IS NOT NULL) OR (kind = 'Individual' AND edrpou IS NULL)");
                table.CheckConstraint("ck_counterparties_edrpou", "edrpou ~ '^[0-9]{8}$'");
                table.CheckConstraint("ck_counterparties_kind", "\"kind\" IN ('LegalEntity', 'Entrepreneur', 'Individual')");
                table.CheckConstraint("ck_counterparties_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_counterparties_name_length", "char_length(\"name\") <= 300");
                table.CheckConstraint("ck_counterparties_tax_number", "tax_number ~ '^[0-9]{10}$'");
            });

        migrationBuilder.CreateTable(
            name: "external_proofs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                invitation_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "An invitation (no foreign key: the evidence outlives it)."),
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A document (no foreign key: the evidence outlives it)."),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                statement_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                proven_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_proofs", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "inbox_messages",
            columns: table => new
            {
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.handler });
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "letterheads",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                layout = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                higher_body = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                full_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                short_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                uses_document_unit = table.Column<bool>(type: "boolean", nullable: false),
                unit = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                kind_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                phone = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                email = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                website = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_letterheads", x => x.id);
                table.CheckConstraint("ck_letterheads_kind", "\"kind\" IN ('General', 'Letter', 'Specific')");
                table.CheckConstraint("ck_letterheads_kind_name", "(kind = 'Specific') = (kind_name IS NOT NULL)");
                table.CheckConstraint("ck_letterheads_layout", "\"layout\" IN ('Centered', 'Cornered')");
                table.CheckConstraint("ck_letterheads_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_letterheads_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "members",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email = table.Column<string>(type: "citext", maxLength: 256, nullable: false),
                last_name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                first_name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                middle_name = table.Column<string>(type: "citext", maxLength: 64, nullable: true),
                phone_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                photo_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                awaits_activation = table.Column<bool>(type: "boolean", nullable: false),
                last_sign_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                left_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_members", x => x.id);
                table.CheckConstraint("ck_members_email_length", "char_length(\"email\") <= 256");
                table.CheckConstraint("ck_members_first_name_length", "char_length(\"first_name\") <= 64");
                table.CheckConstraint("ck_members_last_name_length", "char_length(\"last_name\") <= 64");
                table.CheckConstraint("ck_members_middle_name_length", "char_length(\"middle_name\") <= 64");
            });

        migrationBuilder.CreateTable(
            name: "non_working_days",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_non_working_days", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "organization_units",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 256, nullable: false),
                short_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                edrpou = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                type_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A unit type of the catalog (unit_types of the master database); no foreign key across databases."),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_organization_units", x => x.id);
                table.CheckConstraint("ck_organization_units_code_length", "char_length(\"code\") <= 32");
                table.CheckConstraint("ck_organization_units_edrpou", "edrpou ~ '^[0-9]{8}$'");
                table.CheckConstraint("ck_organization_units_name_length", "char_length(\"name\") <= 256");
                table.ForeignKey(
                    name: "fk_organization_units_organization_units_parent_id",
                    column: x => x.parent_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "outbox_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                batch = table.Column<Guid>(type: "uuid", nullable: false),
                goes_first = table.Column<bool>(type: "boolean", nullable: false),
                trace_parent = table.Column<string>(type: "character varying(55)", maxLength: 55, nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                dead_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_outbox_messages", x => x.id);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "registration_journals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 16, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                flow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                index_template = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                is_built_in = table.Column<bool>(type: "boolean", nullable: false),
                is_for_appeals = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journals", x => x.id);
                table.CheckConstraint("ck_registration_journals_code", "code ~ '^[A-Za-z0-9_-]+$'");
                table.CheckConstraint("ck_registration_journals_code_length", "char_length(\"code\") <= 16");
                table.CheckConstraint("ck_registration_journals_flow", "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");
                table.CheckConstraint("ck_registration_journals_index_template", "position('{n}' in index_template) > 0");
                table.CheckConstraint("ck_registration_journals_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_registration_journals_name_length", "char_length(\"name\") <= 150");
            });

        migrationBuilder.CreateTable(
            name: "signer_groups",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signer_groups", x => x.id);
                table.CheckConstraint("ck_signer_groups_name_length", "char_length(\"name\") <= 100");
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
                table.CheckConstraint("ck_storage_reservations_area", "\"area\" IN ('Chats', 'Documents', 'Requests', 'Jobs')");
                table.CheckConstraint("ck_storage_reservations_size", "size > 0");
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "storage_sweeps",
            columns: table => new
            {
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                last_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_storage_sweeps", x => x.kind);
            });

        migrationBuilder.CreateTable(
            name: "webhook_subscriptions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                secret = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                events = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The account that set it up; no foreign key: the webhook is the organization's and outlives the person's copy in members."),
                consecutive_failures = table.Column<int>(type: "integer", nullable: false),
                disabled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                disabled_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_webhook_subscriptions", x => x.id);
                table.CheckConstraint("ck_webhook_subscriptions_disabled", "(disabled_at IS NULL) = (disabled_reason IS NULL)");
                table.CheckConstraint("ck_webhook_subscriptions_disabled_reason", "\"disabled_reason\" IN ('TooManyFailures', 'Gone')");
                table.CheckConstraint("ck_webhook_subscriptions_name_length", "char_length(\"name\") <= 64");
                table.CheckConstraint("ck_webhook_subscriptions_url", "url LIKE 'https://%'");
            });

        migrationBuilder.CreateTable(
            name: "counterparty_contacts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                counterparty_id = table.Column<Guid>(type: "uuid", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                job_title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_counterparty_contacts", x => x.id);
                table.CheckConstraint("ck_counterparty_contacts_order", "\"order\" >= 1");
                table.ForeignKey(
                    name: "fk_counterparty_contacts_counterparties_counterparty_id",
                    column: x => x.counterparty_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "background_jobs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                direction = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                lane = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                kind = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                requested_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                parameters_version = table.Column<int>(type: "integer", nullable: false),
                parameters = table.Column<string>(type: "text", nullable: false, comment: "Encrypted with Data Protection; empty once the job ended"),
                request_key = table.Column<Guid>(type: "uuid", nullable: true),
                request_seal = table.Column<string>(type: "text", nullable: true, comment: "What the request with this key asked for: a digest sealed with Data Protection"),
                order_seal = table.Column<string>(type: "text", nullable: false, comment: "Who ordered what, sealed with Data Protection: the row alone runs nothing"),
                confirmation_seal = table.Column<string>(type: "text", nullable: true),
                result_seal = table.Column<string>(type: "text", nullable: true),
                attempts = table.Column<int>(type: "integer", nullable: false),
                postponed = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lease_token = table.Column<Guid>(type: "uuid", nullable: true),
                leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cancel_requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                source_storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                source_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                source_size = table.Column<long>(type: "bigint", nullable: true),
                source_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                result_storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                result_name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: true),
                result_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                result_size = table.Column<long>(type: "bigint", nullable: true),
                report = table.Column<string>(type: "text", nullable: true, comment: "Encrypted with Data Protection: it names people"),
                problem_count = table.Column<int>(type: "integer", nullable: false),
                error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_background_jobs", x => x.id);
                table.CheckConstraint("ck_background_jobs_confirmation", "direction = 'Import' OR (confirmed_at IS NULL AND confirmation_seal IS NULL AND state <> 'AwaitingConfirmation')");
                table.CheckConstraint("ck_background_jobs_direction", "\"direction\" IN ('Export', 'Import')");
                table.CheckConstraint("ck_background_jobs_lane", "\"lane\" IN ('Exports', 'Imports', 'LargeExports')");
                table.CheckConstraint("ck_background_jobs_lanes", "(direction = 'Import') = (lane = 'Imports')");
                table.CheckConstraint("ck_background_jobs_lease", "(state = 'Running') = (lease_token IS NOT NULL) AND (lease_token IS NULL) = (leased_until IS NULL)");
                table.CheckConstraint("ck_background_jobs_result", "result_storage_key IS NULL OR (direction = 'Export' AND result_name IS NOT NULL AND result_type IS NOT NULL AND result_size IS NOT NULL)");
                table.CheckConstraint("ck_background_jobs_source", "source_storage_key IS NULL OR (direction = 'Import' AND source_name IS NOT NULL AND source_size IS NOT NULL AND source_sha256 IS NOT NULL)");
                table.CheckConstraint("ck_background_jobs_state", "\"state\" IN ('Queued', 'Running', 'AwaitingConfirmation', 'Succeeded', 'Failed', 'Cancelled', 'Expired')");
                table.ForeignKey(
                    name: "fk_background_jobs_members_requested_by_id",
                    column: x => x.requested_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "chat_members",
            columns: table => new
            {
                chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_read_sequence = table.Column<long>(type: "bigint", nullable: false),
                cleared_sequence = table.Column<long>(type: "bigint", nullable: false),
                left_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_members", x => new { x.chat_id, x.user_id });
                table.CheckConstraint("ck_chat_members_role", "\"role\" IN ('Member', 'Owner')");
                table.ForeignKey(
                    name: "fk_chat_members_chats_chat_id",
                    column: x => x.chat_id,
                    principalTable: "chats",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chat_members_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "chat_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<long>(type: "bigint", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                forwarded_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                client_id = table.Column<Guid>(type: "uuid", nullable: true),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                @event = table.Column<string>(name: "event", type: "character varying(32)", maxLength: 32, nullable: true),
                body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                text = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_messages", x => x.id);
                table.UniqueConstraint("ak_chat_messages_id_chat_id", x => new { x.id, x.chat_id });
                table.CheckConstraint("ck_chat_messages_event", "\"event\" IN ('Created', 'Renamed', 'MembersAdded', 'MemberRemoved', 'MemberLeft')");
                table.CheckConstraint("ck_chat_messages_kind", "\"kind\" IN ('Text', 'System')");
                table.ForeignKey(
                    name: "fk_chat_messages_chats_chat_id",
                    column: x => x.chat_id,
                    principalTable: "chats",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chat_messages_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_chat_messages_members_forwarded_from_id",
                    column: x => x.forwarded_from_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destruction_acts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                prepared_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                prepared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expert_id = table.Column<Guid>(type: "uuid", nullable: true),
                expert_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                head_id = table.Column<Guid>(type: "uuid", nullable: true),
                head_approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                refusal_reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                executed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                execution_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                executed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destruction_acts", x => x.id);
                table.CheckConstraint("ck_destruction_acts_approved", "state NOT IN ('Approved', 'Executing', 'Executed') OR (expert_id IS NOT NULL AND head_id IS NOT NULL AND approved_at IS NOT NULL)");
                table.CheckConstraint("ck_destruction_acts_number", "number >= 1");
                table.CheckConstraint("ck_destruction_acts_people", "expert_id <> prepared_by_id AND head_id <> prepared_by_id AND expert_id <> head_id");
                table.CheckConstraint("ck_destruction_acts_state", "\"state\" IN ('Pending', 'Approved', 'Refused', 'Cancelled', 'Executing', 'Executed')");
                table.ForeignKey(
                    name: "fk_destruction_acts_members_ended_by_id",
                    column: x => x.ended_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_executed_by_id",
                    column: x => x.executed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_expert_id",
                    column: x => x.expert_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_head_id",
                    column: x => x.head_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_acts_members_prepared_by_id",
                    column: x => x.prepared_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "installed_document_packs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                pack_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                pack_version = table.Column<int>(type: "integer", nullable: false),
                types = table.Column<string>(type: "jsonb", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "saved_routes.id, not a foreign key: the route may be deleted later"),
                installed_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                installed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_installed_document_packs", x => x.id);
                table.CheckConstraint("ck_installed_document_packs_types", "jsonb_typeof(types) = 'array'");
                table.CheckConstraint("ck_installed_document_packs_version", "pack_version > 0");
                table.ForeignKey(
                    name: "fk_installed_document_packs_members_installed_by_id",
                    column: x => x.installed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "member_absences",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                substitute_id = table.Column<Guid>(type: "uuid", nullable: false),
                starts_on = table.Column<DateOnly>(type: "date", nullable: false),
                ends_on = table.Column<DateOnly>(type: "date", nullable: false),
                note = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                announced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                settled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_member_absences", x => x.id);
                table.CheckConstraint("ck_member_absences_days", "ends_on >= starts_on");
                table.CheckConstraint("ck_member_absences_substitute", "substitute_id <> member_id");
                table.ForeignKey(
                    name: "fk_member_absences_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_member_absences_members_substitute_id",
                    column: x => x.substitute_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notifications",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                preview = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                link = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                count = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                read_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                origin_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The chat message (this database) or the comment under the news (the master) the preview quotes; no foreign key.")
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notifications", x => x.id);
                table.CheckConstraint("ck_notifications_count", "count >= 1");
                table.CheckConstraint("ck_notifications_kind", "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved', 'DocumentTaskDone', 'DocumentStepUnfilled', 'DocumentToAcquaint', 'AcquaintanceOverdue', 'ResolutionAssigned', 'ResolutionReported', 'ResolutionReturned', 'ResolutionDone', 'ResolutionDueSoon', 'ResolutionOverdue', 'ResolutionOverdueForAuthor', 'ResolutionDueMoved', 'DocumentToSeal', 'ContractExpiring', 'ContractNoticeDeadline', 'ContractExpired', 'AbsenceRecorded', 'SubstituteAppointed', 'AppealAssigned', 'AppealDueSoon', 'AppealOverdue', 'AppealToReturn', 'AppealFirstReview', 'AppealExtensionNotice', 'DocumentAnnulled', 'ExportReady', 'ExportFailed', 'ImportReady', 'ImportFinished', 'ImportFailed', 'DealJoined', 'DealDocumentAdded', 'DealOfferMade', 'DealOfferAccepted', 'DealOfferDeclined')");
                table.ForeignKey(
                    name: "fk_notifications_members_actor_id",
                    column: x => x.actor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_notifications_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "permission_overrides",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                claim_value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_permission_overrides", x => x.id);
                table.ForeignKey(
                    name: "fk_permission_overrides_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "saved_routes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_shared = table.Column<bool>(type: "boolean", nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                for_type_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The type of documents the route is written for; no foreign key: document_types.default_route_id points here already."),
                conditional_stages = table.Column<string>(type: "jsonb", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_routes", x => x.id);
                table.CheckConstraint("ck_saved_routes_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'");
                table.CheckConstraint("ck_saved_routes_name_length", "char_length(\"name\") <= 100");
                table.CheckConstraint("ck_saved_routes_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_saved_routes_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.ForeignKey(
                    name: "fk_saved_routes_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "signed_file_reservations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_file_reservations", x => x.id);
                table.ForeignKey(
                    name: "fk_signed_file_reservations_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "signed_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                title = table.Column<string>(type: "citext", maxLength: 500, nullable: false),
                file_count = table.Column<int>(type: "integer", nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                check = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                unverified = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                total_size = table.Column<long>(type: "bigint", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                remove_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_files", x => x.id);
                table.CheckConstraint("ck_signed_files_check", "\"check\" IN ('Server', 'Library')");
                table.CheckConstraint("ck_signed_files_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_signed_files_packaging", "\"packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_signed_files_title_length", "char_length(\"title\") <= 500");
                table.ForeignKey(
                    name: "fk_signed_files_members_owner_id",
                    column: x => x.owner_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "deal_rooms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The chat of the module Communication; no foreign key: the modules know no tables of each other."),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_rooms", x => x.id);
                table.CheckConstraint("ck_deal_rooms_closed", "(state = 'Open') = (closed_at IS NULL)");
                table.CheckConstraint("ck_deal_rooms_state", "\"state\" IN ('Open', 'Closed', 'Archived')");
                table.ForeignKey(
                    name: "fk_deal_rooms_members_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_deal_rooms_organization_units_organization_unit_id",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "staff_positions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A role of the catalog (roles of the master database); no foreign key across databases."),
                title = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                is_primary = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_staff_positions", x => x.id);
                table.ForeignKey(
                    name: "fk_staff_positions_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_staff_positions_organization_units_organization_unit_id",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_registrations",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "documents.id; no foreign key: the line of the journal outlives a document destroyed by an act (destroyed_documents.id then)."),
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                flow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                number = table.Column<long>(type: "bigint", nullable: false),
                registration_index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                registered_on = table.Column<DateOnly>(type: "date", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                registered_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                correspondent_id = table.Column<Guid>(type: "uuid", nullable: true),
                correspondent_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                correspondent_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                correspondent_number = table.Column<string>(type: "citext", maxLength: 100, nullable: true),
                correspondent_date = table.Column<DateOnly>(type: "date", nullable: true),
                way = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                sheet_count = table.Column<int>(type: "integer", nullable: true),
                annex_count = table.Column<int>(type: "integer", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_registrations", x => x.document_id);
                table.CheckConstraint("ck_document_registrations_correspondent", "flow <> 'Incoming' OR (correspondent_name IS NOT NULL AND correspondent_key IS NOT NULL)");
                table.CheckConstraint("ck_document_registrations_correspondent_number_length", "char_length(\"correspondent_number\") <= 100");
                table.CheckConstraint("ck_document_registrations_counts", "sheet_count >= 0 AND annex_count >= 0");
                table.CheckConstraint("ck_document_registrations_flow", "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");
                table.CheckConstraint("ck_document_registrations_number", "number >= 1");
                table.CheckConstraint("ck_document_registrations_way", "\"way\" IN ('Email', 'Post', 'Courier', 'InPerson', 'ElectronicSystem', 'Other')");
                table.ForeignKey(
                    name: "fk_document_registrations_counterparties_correspondent_id",
                    column: x => x.correspondent_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_registrations_members_registered_by_id",
                    column: x => x.registered_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_registrations_registration_journals_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "registration_journal_counters",
            columns: table => new
            {
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                last_number = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journal_counters", x => new { x.journal_id, x.year });
                table.CheckConstraint("ck_registration_journal_counters_last_number", "last_number >= 0");
                table.ForeignKey(
                    name: "fk_registration_journal_counters_registration_journals_journal",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "registration_journal_units",
            columns: table => new
            {
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                unit_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registration_journal_units", x => new { x.journal_id, x.unit_id });
                table.ForeignKey(
                    name: "fk_registration_journal_units_organization_units_unit_id",
                    column: x => x.unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_registration_journal_units_registration_journals_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "signer_group_members",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                group_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signer_group_members", x => x.id);
                table.ForeignKey(
                    name: "fk_signer_group_members_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_signer_group_members_signer_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "signer_groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "webhook_deliveries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                subscription_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_id = table.Column<Guid>(type: "uuid", nullable: false),
                event_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                payload = table.Column<string>(type: "jsonb", nullable: false),
                status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_status_code = table.Column<int>(type: "integer", nullable: true),
                last_failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_webhook_deliveries", x => x.id);
                table.CheckConstraint("ck_webhook_deliveries_last_failure", "\"last_failure\" IN ('Status', 'Timeout', 'Connection', 'AddressRefused', 'SecretUnreadable')");
                table.CheckConstraint("ck_webhook_deliveries_status", "\"status\" IN ('Pending', 'Delivered', 'Dead')");
                table.ForeignKey(
                    name: "fk_webhook_deliveries_webhook_subscriptions_subscription_id",
                    column: x => x.subscription_id,
                    principalTable: "webhook_subscriptions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "chat_attachments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                content_type = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                storage_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                thumbnail_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                width = table.Column<int>(type: "integer", nullable: true),
                height = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_attachments", x => x.id);
                table.CheckConstraint("ck_chat_attachments_kind", "\"kind\" IN ('File', 'Image')");
                table.ForeignKey(
                    name: "fk_chat_attachments_chat_messages_message_id_chat_id",
                    columns: x => new { x.message_id, x.chat_id },
                    principalTable: "chat_messages",
                    principalColumns: new[] { "id", "chat_id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "chat_hidden_messages",
            columns: table => new
            {
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<Guid>(type: "uuid", nullable: false),
                hidden_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_hidden_messages", x => new { x.message_id, x.user_id });
                table.ForeignKey(
                    name: "fk_chat_hidden_messages_chat_messages_message_id_chat_id",
                    columns: x => new { x.message_id, x.chat_id },
                    principalTable: "chat_messages",
                    principalColumns: new[] { "id", "chat_id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chat_hidden_messages_chats_chat_id",
                    column: x => x.chat_id,
                    principalTable: "chats",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chat_hidden_messages_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "chat_reactions",
            columns: table => new
            {
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_chat_reactions", x => new { x.message_id, x.user_id });
                table.CheckConstraint("ck_chat_reactions_kind", "\"kind\" IN ('Like', 'Dislike', 'Love', 'Clap', 'Celebrate', 'Laugh', 'Wow', 'Thinking', 'Sad', 'Angry')");
                table.ForeignKey(
                    name: "fk_chat_reactions_chat_messages_message_id",
                    column: x => x.message_id,
                    principalTable: "chat_messages",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_chat_reactions_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "case_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                index = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                retention_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                retention_years = table.Column<int>(type: "integer", nullable: true),
                schedule_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                document_count = table.Column<int>(type: "integer", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                retain_until = table.Column<DateOnly>(type: "date", nullable: true),
                transferred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                transferred_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                destruction_act_id = table.Column<Guid>(type: "uuid", nullable: true),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                held_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_files", x => x.id);
                table.CheckConstraint("ck_case_files_act", "state NOT IN ('Destroying', 'Destroyed') OR destruction_act_id IS NOT NULL");
                table.CheckConstraint("ck_case_files_closed", "(state = 'Open') = (closed_at IS NULL)");
                table.CheckConstraint("ck_case_files_document_count", "document_count >= 0");
                table.CheckConstraint("ck_case_files_index_length", "char_length(\"index\") <= 32");
                table.CheckConstraint("ck_case_files_permanent", "retention_kind <> 'Permanent' OR (retain_until IS NULL AND destruction_act_id IS NULL AND state NOT IN ('Destroying', 'Destroyed'))");
                table.CheckConstraint("ck_case_files_retention", "(retention_kind = 'Years') = (retention_years IS NOT NULL) AND retention_years BETWEEN 1 AND 75");
                table.CheckConstraint("ck_case_files_retention_kind", "\"retention_kind\" IN ('Years', 'Permanent', 'UntilNoLongerNeeded')");
                table.CheckConstraint("ck_case_files_state", "\"state\" IN ('Open', 'Closed', 'Transferred', 'Destroying', 'Destroyed')");
                table.CheckConstraint("ck_case_files_year", "year BETWEEN 1990 AND 2100");
                table.ForeignKey(
                    name: "fk_case_files_destruction_act_destruction_act_id",
                    column: x => x.destruction_act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_members_transferred_by_id",
                    column: x => x.transferred_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_case_files_organization_units_organization_unit_id",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_files", x => x.id);
                table.ForeignKey(
                    name: "fk_destroyed_files_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notification_deliveries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                notification_id = table.Column<Guid>(type: "uuid", nullable: false),
                channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_deliveries", x => x.id);
                table.CheckConstraint("ck_notification_deliveries_channel", "\"channel\" IN ('Email', 'Push', 'Telegram')");
                table.CheckConstraint("ck_notification_deliveries_state", "\"state\" IN ('Waiting', 'Sent', 'Deferred')");
                table.ForeignKey(
                    name: "fk_notification_deliveries_notification_notification_id",
                    column: x => x.notification_id,
                    principalTable: "notifications",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "document_types",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                is_built_in = table.Column<bool>(type: "boolean", nullable: false),
                number_template = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                has_own_numbers = table.Column<bool>(type: "boolean", nullable: false),
                default_route_id = table.Column<Guid>(type: "uuid", nullable: true),
                fields = table.Column<string>(type: "jsonb", nullable: false),
                numbered_at = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "OnCreation"),
                journal_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_contract = table.Column<bool>(type: "boolean", nullable: false),
                letterhead_id = table.Column<Guid>(type: "uuid", nullable: true),
                letterhead_requisites = table.Column<string>(type: "jsonb", nullable: true),
                requires_signed_resolutions = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                signs = table.Column<string>(type: "jsonb", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_types", x => x.id);
                table.CheckConstraint("ck_document_types_code", "code ~ '^[A-Za-z0-9_-]+$'");
                table.CheckConstraint("ck_document_types_code_length", "char_length(\"code\") <= 32");
                table.CheckConstraint("ck_document_types_fields", "jsonb_typeof(fields) = 'array'");
                table.CheckConstraint("ck_document_types_letterhead", "(letterhead_id IS NULL) = (letterhead_requisites IS NULL)");
                table.CheckConstraint("ck_document_types_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_document_types_name_length", "char_length(\"name\") <= 100");
                table.CheckConstraint("ck_document_types_number_template", "position('{n}' in number_template) > 0");
                table.CheckConstraint("ck_document_types_numbered_at", "\"numbered_at\" IN ('OnCreation', 'OnRegistration')");
                table.CheckConstraint("ck_document_types_signs", "jsonb_typeof(signs) = 'array'");
                table.ForeignKey(
                    name: "fk_document_types_letterhead_letterhead_id",
                    column: x => x.letterhead_id,
                    principalTable: "letterheads",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_types_registration_journal_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_types_saved_route_default_route_id",
                    column: x => x.default_route_id,
                    principalTable: "saved_routes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "saved_route_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The participant's account; no foreign key: a person of another organization may have no copy in members yet."),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                source_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Person"),
                source_id = table.Column<Guid>(type: "uuid", nullable: true),
                role_id = table.Column<Guid>(type: "uuid", nullable: true),
                source_name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_route_signers", x => x.id);
                table.CheckConstraint("ck_saved_route_signers_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_saved_route_signers_role", "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");
                table.CheckConstraint("ck_saved_route_signers_source", "(source_kind = 'Person' AND source_id IS NULL AND role_id IS NULL) OR (source_kind = 'Position' AND source_id IS NOT NULL AND role_id IS NOT NULL) OR (source_kind = 'Group' AND source_id IS NOT NULL AND role_id IS NULL)");
                table.CheckConstraint("ck_saved_route_signers_source_kind", "\"source_kind\" IN ('Person', 'Position', 'Group')");
                table.CheckConstraint("ck_saved_route_signers_stage", "stage >= 1");
                table.ForeignKey(
                    name: "fk_saved_route_signers_saved_routes_route_id",
                    column: x => x.route_id,
                    principalTable: "saved_routes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "signed_file_originals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                signed_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_signed_file_originals", x => x.id);
                table.ForeignKey(
                    name: "fk_signed_file_originals_signed_files_signed_file_id",
                    column: x => x.signed_file_id,
                    principalTable: "signed_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "deal_room_counterparties",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                counterparty_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_room_counterparties", x => x.id);
                table.ForeignKey(
                    name: "fk_deal_room_counterparties_counterparties_counterparty_id",
                    column: x => x.counterparty_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_deal_room_counterparties_deal_rooms_room_id",
                    column: x => x.room_id,
                    principalTable: "deal_rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "deal_room_members",
            columns: table => new
            {
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                admitted_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                left_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_room_members", x => new { x.room_id, x.user_id });
                table.CheckConstraint("ck_deal_room_members_left", "left_at IS NULL OR left_at >= joined_at");
                table.CheckConstraint("ck_deal_room_members_role", "\"role\" IN ('Member', 'Lead')");
                table.ForeignKey(
                    name: "fk_deal_room_members_deal_rooms_room_id",
                    column: x => x.room_id,
                    principalTable: "deal_rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_deal_room_members_members_admitted_by_id",
                    column: x => x.admitted_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_deal_room_members_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "case_evidence",
            columns: table => new
            {
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                record = table.Column<byte[]>(type: "bytea", nullable: true),
                inventory = table.Column<byte[]>(type: "bytea", nullable: true),
                digest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                file_count = table.Column<int>(type: "integer", nullable: false),
                first_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                authority_valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                renewal_count = table.Column<int>(type: "integer", nullable: false),
                renew_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_evidence", x => x.case_file_id);
                table.CheckConstraint("ck_case_evidence_counts", "file_count >= 0 AND renewal_count >= 0 AND failed_attempts >= 0");
                table.CheckConstraint("ck_case_evidence_digest", "\"digest\" IN ('Sha256', 'Sha384', 'Sha512')");
                table.CheckConstraint("ck_case_evidence_failure", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
                table.CheckConstraint("ck_case_evidence_record", "num_nulls(record, inventory, digest, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
                table.ForeignKey(
                    name: "fk_case_evidence_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                registration_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                type_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                is_built_in_type = table.Column<bool>(type: "boolean", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id, no foreign key: the record outlives the unit"),
                package_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "the main document or its record, no foreign key"),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                signature_count = table.Column<int>(type: "integer", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_documents", x => x.id);
                table.ForeignKey(
                    name: "fk_destroyed_documents_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destroyed_documents_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destruction_act_cases",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                act_id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                retention_kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                retention_years = table.Column<int>(type: "integer", nullable: true),
                schedule_reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                retain_until = table.Column<DateOnly>(type: "date", nullable: false),
                document_count = table.Column<int>(type: "integer", nullable: false),
                destroyed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destruction_act_cases", x => x.id);
                table.CheckConstraint("ck_destruction_act_cases_retention_kind", "\"retention_kind\" IN ('Years', 'Permanent', 'UntilNoLongerNeeded')");
                table.ForeignKey(
                    name: "fk_destruction_act_cases_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_destruction_act_cases_destruction_acts_act_id",
                    column: x => x.act_id,
                    principalTable: "destruction_acts",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_templates",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 150, nullable: false),
                placeholders = table.Column<string>(type: "jsonb", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                uploaded_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                uploaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_templates", x => x.id);
                table.CheckConstraint("ck_document_templates_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_document_templates_name_length", "char_length(\"name\") <= 150");
                table.CheckConstraint("ck_document_templates_placeholders", "jsonb_typeof(placeholders) = 'array'");
                table.ForeignKey(
                    name: "fk_document_templates_document_types_document_type_id",
                    column: x => x.document_type_id,
                    principalTable: "document_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_templates_members_uploaded_by_id",
                    column: x => x.uploaded_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_type_counters",
            columns: table => new
            {
                type_id = table.Column<Guid>(type: "uuid", nullable: false),
                year = table.Column<int>(type: "integer", nullable: false),
                last_number = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_type_counters", x => new { x.type_id, x.year });
                table.CheckConstraint("ck_document_type_counters_last_number", "last_number >= 0");
                table.ForeignKey(
                    name: "fk_document_type_counters_document_types_type_id",
                    column: x => x.type_id,
                    principalTable: "document_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "case_evidence_files",
            columns: table => new
            {
                case_file_id = table.Column<Guid>(type: "uuid", nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "documents.id, no foreign key: the row goes with the case, not with the document"),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                digest = table.Column<byte[]>(type: "bytea", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_case_evidence_files", x => new { x.case_file_id, x.storage_key });
                table.CheckConstraint("ck_case_evidence_files_kind", "\"kind\" IN ('Document', 'Signature', 'Received')");
                table.ForeignKey(
                    name: "fk_case_evidence_files_case_evidence_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_evidence",
                    principalColumn: "case_file_id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                annulment_act_id = table.Column<Guid>(type: "uuid", nullable: true),
                annulled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                annuls_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                annulment_grounds = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                filed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                filed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                conditional_stages = table.Column<string>(type: "jsonb", nullable: false),
                registration_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                revision = table.Column<int>(type: "integer", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                fields = table.Column<string>(type: "jsonb", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false, defaultValue: "XL-CSK"),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                archived_from = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                signing_turn_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                signing_turn_started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                signing_turn_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Created"),
                package_id = table.Column<Guid>(type: "uuid", nullable: true),
                package_order = table.Column<int>(type: "integer", nullable: true),
                annex_count = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                waits_for_package = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                flow = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Internal"),
                registered_on = table.Column<DateOnly>(type: "date", nullable: true),
                template_id = table.Column<Guid>(type: "uuid", nullable: true),
                body_html = table.Column<string>(type: "character varying(204800)", maxLength: 204800, nullable: true),
                awaits_file = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                composed_from = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_documents", x => x.id);
                table.CheckConstraint("ck_documents_annulled", "(status = 'Annulled' OR (status = 'Archived' AND archived_from IS NOT DISTINCT FROM 'Annulled')) = (annulled_at IS NOT NULL)");
                table.CheckConstraint("ck_documents_annulment_act", "(annuls_document_id IS NULL OR annulment_grounds IS NOT NULL) AND (annulment_grounds IS NULL OR (annulment_act_id IS NULL AND annulled_at IS NULL AND package_id IS NULL AND annex_count = 0))");
                table.CheckConstraint("ck_documents_archived_from", "\"archived_from\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved', 'Annulled')");
                table.CheckConstraint("ck_documents_case_file", "(case_file_id IS NULL) = (filed_at IS NULL) AND (case_file_id IS NULL) = (filed_by_id IS NULL)");
                table.CheckConstraint("ck_documents_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'");
                table.CheckConstraint("ck_documents_fields", "jsonb_typeof(fields) = 'array'");
                table.CheckConstraint("ck_documents_flow", "\"flow\" IN ('Internal', 'Incoming', 'Outgoing')");
                table.CheckConstraint("ck_documents_imported", "origin <> 'Imported' OR (status IN ('Signed', 'Archived') AND submitted_at IS NULL)");
                table.CheckConstraint("ck_documents_origin", "\"origin\" IN ('Created', 'Imported')");
                table.CheckConstraint("ck_documents_package", "(package_id IS NULL) = (package_order IS NULL) AND package_id <> id AND package_order >= 1 AND annex_count BETWEEN 0 AND 20 AND (package_id IS NULL OR annex_count = 0)");
                table.CheckConstraint("ck_documents_registered_on", "registered_on IS NULL OR registration_number IS NOT NULL");
                table.CheckConstraint("ck_documents_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_documents_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_documents_source", "(template_id IS NULL OR body_html IS NULL) AND (NOT awaits_file OR template_id IS NOT NULL OR body_html IS NOT NULL)");
                table.CheckConstraint("ck_documents_status", "\"status\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived', 'Approved', 'Annulled')");
                table.ForeignKey(
                    name: "fk_documents_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_document_template_template_id",
                    column: x => x.template_id,
                    principalTable: "document_templates",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_document_type_document_type_id",
                    column: x => x.document_type_id,
                    principalTable: "document_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_documents_annulment_act_id",
                    column: x => x.annulment_act_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_documents_documents_annuls_document_id",
                    column: x => x.annuls_document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_documents_documents_package_id",
                    column: x => x.package_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_members_filed_by_id",
                    column: x => x.filed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_documents_organization_units_organization_unit_id",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_rounds",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                requires_signature = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                batches = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_rounds", x => x.id);
                table.CheckConstraint("ck_acquaintance_rounds_closed", "(state = 'Closed') = (closed_at IS NOT NULL) AND (closed_at IS NULL) = (closed_by_id IS NULL)");
                table.CheckConstraint("ck_acquaintance_rounds_state", "\"state\" IN ('Open', 'Closed')");
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_rounds_members_started_by_id",
                    column: x => x.started_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "annulled_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                acted_for_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                check = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Signature"),
                organization_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                organization_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                annulled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                signed_file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                signed_file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                signed_file_size = table.Column<long>(type: "bigint", nullable: false),
                signed_file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_annulled_signatures", x => x.id);
                table.CheckConstraint("ck_annulled_signatures_check", "\"check\" IN ('Server', 'Library')");
                table.CheckConstraint("ck_annulled_signatures_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_annulled_signatures_kind", "\"kind\" IN ('Signature', 'Seal')");
                table.CheckConstraint("ck_annulled_signatures_packaging", "\"packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_annulled_signatures_reason", "\"reason\" IN ('FileReplaced', 'RouteChanged', 'FormatChanged')");
                table.CheckConstraint("ck_annulled_signatures_seal", "(kind = 'Seal' AND organization_code ~ '^[0-9]{8}$' AND organization_name IS NOT NULL) OR (kind = 'Signature' AND organization_code IS NULL AND organization_name IS NULL)");
                table.CheckConstraint("ck_annulled_signatures_signer", "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");
                table.ForeignKey(
                    name: "fk_annulled_signatures_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_annulled_signatures_members_acted_for_user_id",
                    column: x => x.acted_for_user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_annulled_signatures_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_collective = table.Column<bool>(type: "boolean", nullable: false),
                is_repeated = table.Column<bool>(type: "boolean", nullable: false),
                is_anonymous = table.Column<bool>(type: "boolean", nullable: false),
                is_simple = table.Column<bool>(type: "boolean", nullable: false),
                is_urgent = table.Column<bool>(type: "boolean", nullable: false),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                applicant_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                applicant_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                applicant_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                applicant_phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                applicant_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                social_category = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                way = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                forwarded_by = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                forwarded_number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                received_on = table.Column<DateOnly>(type: "date", nullable: false),
                received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                journal_id = table.Column<Guid>(type: "uuid", nullable: false),
                registration_index = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                registered_on = table.Column<DateOnly>(type: "date", nullable: false),
                registered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                registered_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                topic_id = table.Column<Guid>(type: "uuid", nullable: true),
                previous_appeal_id = table.Column<Guid>(type: "uuid", nullable: true),
                registration_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                responsible_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                executor_id = table.Column<Guid>(type: "uuid", nullable: true),
                assigned_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                informed_on = table.Column<DateOnly>(type: "date", nullable: true),
                extension_notice_by = table.Column<DateOnly>(type: "date", nullable: true),
                extension_ground = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                extension_decided_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                return_planned = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                return_reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                returned_on = table.Column<DateOnly>(type: "date", nullable: true),
                redirected_to = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                redirected_on = table.Column<DateOnly>(type: "date", nullable: true),
                redirect_informed_on = table.Column<DateOnly>(type: "date", nullable: true),
                set_aside_reason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                set_aside_decided_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                set_aside_decided_on = table.Column<DateOnly>(type: "date", nullable: true),
                set_aside_informed_on = table.Column<DateOnly>(type: "date", nullable: true),
                answer_document_id = table.Column<Guid>(type: "uuid", nullable: true),
                answered_on = table.Column<DateOnly>(type: "date", nullable: true),
                fulfilled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                finish_by = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                erased_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeals", x => x.id);
                table.CheckConstraint("ck_appeals_applicant", "is_anonymous OR erased_at IS NOT NULL OR applicant_name IS NOT NULL");
                table.CheckConstraint("ck_appeals_closed", "(state IN ('Redirected', 'NotConsidered', 'Closed', 'Returned')) = (closed_at IS NOT NULL)");
                table.CheckConstraint("ck_appeals_erased", "erased_at IS NULL OR (closed_at IS NOT NULL AND applicant_name IS NULL AND applicant_key IS NULL AND applicant_address IS NULL AND applicant_phone IS NULL AND applicant_email IS NULL AND social_category IS NULL AND summary IS NULL)");
                table.CheckConstraint("ck_appeals_extension_ground", "\"extension_ground\" IN ('LargeVolume', 'SearchInManyData')");
                table.CheckConstraint("ck_appeals_kind", "\"kind\" IN ('Proposal', 'Statement', 'Complaint', 'InformationRequest')");
                table.CheckConstraint("ck_appeals_outcome", "\"outcome\" IN ('Satisfied', 'Explained', 'Refused', 'Redirected', 'Other', 'Returned')");
                table.CheckConstraint("ck_appeals_return_planned", "\"return_planned\" IN ('Improper', 'MissingData')");
                table.CheckConstraint("ck_appeals_return_reason", "\"return_reason\" IN ('Improper', 'MissingData')");
                table.CheckConstraint("ck_appeals_returned", "(state = 'Returned') = (returned_on IS NOT NULL AND return_reason IS NOT NULL)");
                table.CheckConstraint("ck_appeals_set_aside_reason", "\"set_aside_reason\" IN ('Anonymous', 'Repeated', 'LateComplaint')");
                table.CheckConstraint("ck_appeals_state", "\"state\" IN ('Registered', 'InWork', 'Extended', 'Redirected', 'Answered', 'NotConsidered', 'Closed', 'Returned')");
                table.CheckConstraint("ck_appeals_way", "\"way\" IN ('InPerson', 'Post', 'Email', 'Phone', 'Electronic', 'Forwarded')");
                table.ForeignKey(
                    name: "fk_appeals_appeal_topic_topic_id",
                    column: x => x.topic_id,
                    principalTable: "appeal_topics",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_appeals_previous_appeal_id",
                    column: x => x.previous_appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_document_answer_document_id",
                    column: x => x.answer_document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_appeals_members_assigned_by_id",
                    column: x => x.assigned_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_members_executor_id",
                    column: x => x.executor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_members_registered_by_id",
                    column: x => x.registered_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_organization_units_registration_unit_id",
                    column: x => x.registration_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_organization_units_responsible_unit_id",
                    column: x => x.responsible_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_appeals_registration_journal_journal_id",
                    column: x => x.journal_id,
                    principalTable: "registration_journals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "contract_term_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                field = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                before = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                after = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                basis_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_term_changes", x => x.id);
                table.CheckConstraint("ck_contract_term_changes_field", "\"field\" IN ('Number', 'SignedOn', 'Subject', 'Amount', 'Currency', 'Vat', 'StartsOn', 'EndsOn', 'Prolongation', 'ProlongationMonths', 'NoticeDays', 'Responsible', 'Unit', 'Notes', 'DisagreementNote')");
                table.ForeignKey(
                    name: "fk_contract_term_changes_document_basis_id",
                    column: x => x.basis_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_contract_term_changes_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_contract_term_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "contract_terms",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                signed_on = table.Column<DateOnly>(type: "date", nullable: true),
                subject = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                includes_vat = table.Column<bool>(type: "boolean", nullable: false),
                starts_on = table.Column<DateOnly>(type: "date", nullable: true),
                ends_on = table.Column<DateOnly>(type: "date", nullable: true),
                prolongation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                prolongation_months = table.Column<int>(type: "integer", nullable: true),
                notice_days = table.Column<int>(type: "integer", nullable: true),
                notice_on = table.Column<DateOnly>(type: "date", nullable: true),
                responsible_id = table.Column<Guid>(type: "uuid", nullable: true),
                unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                disagreement_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                closure = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                closed_on = table.Column<DateOnly>(type: "date", nullable: true),
                close_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_terms", x => x.id);
                table.CheckConstraint("ck_contract_terms_amount", "amount >= 0 AND (amount IS NULL) = (currency IS NULL)");
                table.CheckConstraint("ck_contract_terms_closed", "(closure IS NULL) = (closed_on IS NULL) AND (closure IS NULL) = (closed_at IS NULL)");
                table.CheckConstraint("ck_contract_terms_closure", "\"closure\" IN ('Terminated', 'Completed')");
                table.CheckConstraint("ck_contract_terms_currency_code", "currency ~ '^[A-Z]{3}$'");
                table.CheckConstraint("ck_contract_terms_days", "ends_on >= starts_on");
                table.CheckConstraint("ck_contract_terms_prolongation", "\"prolongation\" IN ('None', 'Automatic')");
                table.CheckConstraint("ck_contract_terms_prolonged", "prolongation <> 'Automatic' OR (ends_on IS NOT NULL AND prolongation_months >= 1 AND notice_days >= 1 AND notice_on IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_contract_terms_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_contract_terms_members_closed_by_id",
                    column: x => x.closed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_contract_terms_members_responsible_id",
                    column: x => x.responsible_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_contract_terms_organization_units_unit_id",
                    column: x => x.unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "deal_room_documents",
            columns: table => new
            {
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                added_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
                shows_draft = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_room_documents", x => new { x.room_id, x.document_id });
                table.ForeignKey(
                    name: "fk_deal_room_documents_deal_rooms_room_id",
                    column: x => x.room_id,
                    principalTable: "deal_rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_deal_room_documents_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_deal_room_documents_members_added_by_id",
                    column: x => x.added_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "deal_room_events",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                moment = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                person_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: true),
                subject = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_room_events", x => x.id);
                table.CheckConstraint("ck_deal_room_events_kind", "\"kind\" IN ('Created', 'MemberAdded', 'MemberRemoved', 'MemberLeft', 'DocumentAdded', 'DocumentRemoved', 'OfferMade', 'OfferAccepted', 'OfferDeclined', 'OfferExpired', 'Closed', 'Reopened', 'Archived')");
                table.ForeignKey(
                    name: "fk_deal_room_events_deal_rooms_room_id",
                    column: x => x.room_id,
                    principalTable: "deal_rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_deal_room_events_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_deal_room_events_members_actor_id",
                    column: x => x.actor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_deal_room_events_members_person_id",
                    column: x => x.person_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "deal_room_offers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                room_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                size = table.Column<long>(type: "bigint", nullable: false),
                sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                submitted_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                deciding_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_deal_room_offers", x => x.id);
                table.CheckConstraint("ck_deal_room_offers_file", "(state = 'Pending') = (storage_key IS NOT NULL)");
                table.CheckConstraint("ck_deal_room_offers_state", "\"state\" IN ('Pending', 'Accepted', 'Declined')");
                table.ForeignKey(
                    name: "fk_deal_room_offers_deal_rooms_room_id",
                    column: x => x.room_id,
                    principalTable: "deal_rooms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_deal_room_offers_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_deal_room_offers_members_decided_by_id",
                    column: x => x.decided_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_deal_room_offers_members_submitted_by_id",
                    column: x => x.submitted_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "destroyed_document_links",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                destroyed_document_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_incoming = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_destroyed_document_links", x => x.id);
                table.CheckConstraint("ck_destroyed_document_links_kind", "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'DisagreementsTo', 'SettlementTo', 'Annuls')");
                table.ForeignKey(
                    name: "fk_destroyed_document_links_destroyed_documents_destroyed_docu",
                    column: x => x.destroyed_document_id,
                    principalTable: "destroyed_documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_destroyed_document_links_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_comments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_comments", x => x.id);
                table.CheckConstraint("ck_document_comments_body", "(body = '') = (deleted_at IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_document_comments_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_comments_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_counterparties",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                counterparty_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_counterparties", x => x.id);
                table.ForeignKey(
                    name: "fk_document_counterparties_counterparties_counterparty_id",
                    column: x => x.counterparty_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_counterparties_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_deadline_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                previous_due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_deadline_changes", x => x.id);
                table.CheckConstraint("ck_document_deadline_changes_stage", "stage >= 1");
                table.ForeignKey(
                    name: "fk_document_deadline_changes_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_deadline_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_imports",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                container_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                imported_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                document_date = table.Column<DateOnly>(type: "date", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_imports", x => x.id);
                table.CheckConstraint("ck_document_imports_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.ForeignKey(
                    name: "fk_document_imports_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_imports_members_imported_by_id",
                    column: x => x.imported_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_integrity_checks",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                verifiable_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_integrity_checks", x => x.document_id);
                table.CheckConstraint("ck_document_integrity_checks_failure", "\"failure\" IN ('FileMissing', 'FileChanged', 'SignatureMissing', 'SignatureChanged')");
                table.CheckConstraint("ck_document_integrity_checks_failure_pair", "(failure IS NULL) = (failed_at IS NULL)");
                table.ForeignKey(
                    name: "fk_document_integrity_checks_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_integrity_checks_members_acknowledged_by_id",
                    column: x => x.acknowledged_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_invited_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                tax_number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                edrpou = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                waiting_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_invited_signers", x => x.id);
                table.CheckConstraint("ck_document_invited_signers_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_invited_signers_edrpou", "edrpou ~ '^[0-9]{8}$'");
                table.CheckConstraint("ck_document_invited_signers_identity", "tax_number IS NOT NULL OR edrpou IS NOT NULL");
                table.CheckConstraint("ck_document_invited_signers_stage", "stage >= 1");
                table.CheckConstraint("ck_document_invited_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.CheckConstraint("ck_document_invited_signers_tax_number", "tax_number ~ '^[0-9]{10}$'");
                table.ForeignKey(
                    name: "fk_document_invited_signers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_links",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                from_id = table.Column<Guid>(type: "uuid", nullable: false),
                to_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_links", x => x.id);
                table.CheckConstraint("ck_document_links_kind", "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo', 'SupplementTo', 'ActTo', 'DisagreementsTo', 'SettlementTo', 'Annuls')");
                table.CheckConstraint("ck_document_links_self", "from_id <> to_id");
                table.ForeignKey(
                    name: "fk_document_links_document_from_id",
                    column: x => x.from_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_links_document_to_id",
                    column: x => x.to_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_refusals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                acted_for_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                refused_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_refusals", x => x.id);
                table.CheckConstraint("ck_document_refusals_signer", "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");
                table.ForeignKey(
                    name: "fk_document_refusals_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_refusals_members_acted_for_user_id",
                    column: x => x.acted_for_user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_refusals_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_route_addresses",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                source_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The unit of the position or the group; no foreign key: the step keeps its name when either is gone."),
                role_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "A role of the master database (no foreign key across databases)."),
                name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                resolved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                unfilled_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_route_addresses", x => x.id);
                table.CheckConstraint("ck_document_route_addresses_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_route_addresses_kind", "\"kind\" IN ('Person', 'Position', 'Group')");
                table.CheckConstraint("ck_document_route_addresses_role", "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");
                table.CheckConstraint("ck_document_route_addresses_source", "(kind = 'Position' AND role_id IS NOT NULL) OR (kind = 'Group' AND role_id IS NULL)");
                table.CheckConstraint("ck_document_route_addresses_stage", "stage >= 1");
                table.ForeignKey(
                    name: "fk_document_route_addresses_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_versions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                fields = table.Column<string>(type: "jsonb", nullable: false),
                conditional_stages = table.Column<string>(type: "jsonb", nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_versions", x => x.id);
                table.CheckConstraint("ck_document_sent_versions_conditional_stages", "jsonb_typeof(conditional_stages) = 'array'");
                table.CheckConstraint("ck_document_sent_versions_fields", "jsonb_typeof(fields) = 'array'");
                table.CheckConstraint("ck_document_sent_versions_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_document_sent_versions_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.ForeignKey(
                    name: "fk_document_sent_versions_document_type_document_type_id",
                    column: x => x.document_type_id,
                    principalTable: "document_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_sent_versions_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_sent_versions_organization_units_organization_unit",
                    column: x => x.organization_unit_id,
                    principalTable: "organization_units",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                base_signature_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: true),
                invited_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                acted_for_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                key_media = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                check = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                signed_file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Signature"),
                organization_code = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                organization_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_content_type = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                file_size = table.Column<long>(type: "bigint", nullable: false),
                file_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_signatures", x => x.id);
                table.CheckConstraint("ck_document_signatures_check", "\"check\" IN ('Server', 'Library')");
                table.CheckConstraint("ck_document_signatures_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_document_signatures_key_media", "\"key_media\" IN ('File', 'Cloud')");
                table.CheckConstraint("ck_document_signatures_kind", "\"kind\" IN ('Signature', 'Seal')");
                table.CheckConstraint("ck_document_signatures_packaging", "\"packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_document_signatures_seal", "(kind = 'Seal' AND organization_code ~ '^[0-9]{8}$' AND organization_name IS NOT NULL) OR (kind = 'Signature' AND organization_code IS NULL AND organization_name IS NULL)");
                table.CheckConstraint("ck_document_signatures_signer", "(user_id IS NULL) <> (invited_signer_id IS NULL) AND (invited_signer_id IS NULL) = (invited_name IS NULL)");
                table.ForeignKey(
                    name: "fk_document_signatures_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_signatures_members_acted_for_user_id",
                    column: x => x.acted_for_user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_signatures_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                admitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                waiting_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                address_id = table.Column<Guid>(type: "uuid", nullable: true),
                acted_by_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_signers", x => x.id);
                table.CheckConstraint("ck_document_signers_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_signers_role", "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");
                table.CheckConstraint("ck_document_signers_stage", "stage >= 1");
                table.CheckConstraint("ck_document_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.ForeignKey(
                    name: "fk_document_signers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_signers_members_acted_by_id",
                    column: x => x.acted_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_signers_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_tags",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                tag = table.Column<string>(type: "citext", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_tags", x => x.id);
                table.CheckConstraint("ck_document_tags_tag", "btrim(tag::text) <> ''");
                table.CheckConstraint("ck_document_tags_tag_length", "char_length(\"tag\") <= 40");
                table.ForeignKey(
                    name: "fk_document_tags_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_texts",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                failure_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                text = table.Column<string>(type: "text", nullable: true),
                source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Extracted"),
                is_truncated = table.Column<bool>(type: "boolean", nullable: false),
                extracted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                extractor_version = table.Column<int>(type: "integer", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                recognize_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                recognition_attempts = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                recognized_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                recognized_pages = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                content = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "to_tsvector('simple'::regconfig, translate(lower(coalesce(text, '')), '._-–—/\\@:;,+*~&?!=%#<>|^$\"''’‘ʼ`«»“”„()[]{}abcehikmoptxyґҐ', '                                          авсенікмортхугг'))", stored: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_texts", x => new { x.document_id, x.file_sha256 });
                table.CheckConstraint("ck_document_texts_source", "\"source\" IN ('Extracted', 'Recognized')");
                table.CheckConstraint("ck_document_texts_state", "\"state\" IN ('Indexed', 'NoText', 'Unsupported', 'Failed')");
                table.ForeignKey(
                    name: "fk_document_texts_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_verification_codes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                code_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                encrypted_code = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                revoked_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_verification_codes", x => x.id);
                table.CheckConstraint("ck_document_verification_codes_revoked", "(revoked_at IS NULL) = (revoked_by_id IS NULL)");
                table.ForeignKey(
                    name: "fk_document_verification_codes_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_verification_codes_members_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_verification_codes_members_revoked_by_id",
                    column: x => x.revoked_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_views",
            columns: table => new
            {
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                first_viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                view_count = table.Column<int>(type: "integer", nullable: false),
                last_downloaded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                download_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_views", x => new { x.document_id, x.member_id });
                table.CheckConstraint("ck_document_views_counts", "view_count >= 0 AND download_count >= 0");
                table.ForeignKey(
                    name: "fk_document_views_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_views_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "external_invitations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A step of the document's route (no foreign key: the invitation outlives the step)."),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                invited_by_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The document's author (no foreign key: the document has one)."),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                code_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                pending_code = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                letter_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                letter_day = table.Column<DateOnly>(type: "date", nullable: false),
                letters_of_day = table.Column<int>(type: "integer", nullable: false),
                failed_proofs = table.Column<int>(type: "integer", nullable: false),
                identified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_invitations", x => x.id);
                table.CheckConstraint("ck_external_invitations_ended_at", "(state IN ('Pending', 'Identified')) = (ended_at IS NULL)");
                table.CheckConstraint("ck_external_invitations_failed_proofs", "failed_proofs >= 0");
                table.CheckConstraint("ck_external_invitations_letters_of_day", "letters_of_day >= 1");
                table.CheckConstraint("ck_external_invitations_state", "\"state\" IN ('Pending', 'Identified', 'Signed', 'Refused', 'Revoked', 'Expired')");
                table.ForeignKey(
                    name: "fk_external_invitations_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "legal_holds",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                case_file_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: true),
                reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                placed_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                placed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                lifted_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                lifted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_legal_holds", x => x.id);
                table.CheckConstraint("ck_legal_holds_lifted", "(lifted_at IS NULL) = (lifted_by_id IS NULL)");
                table.CheckConstraint("ck_legal_holds_target", "(case_file_id IS NULL) <> (document_id IS NULL)");
                table.ForeignKey(
                    name: "fk_legal_holds_case_files_case_file_id",
                    column: x => x.case_file_id,
                    principalTable: "case_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_legal_holds_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_legal_holds_members_placed_by_id",
                    column: x => x.placed_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "resolutions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                depth = table.Column<int>(type: "integer", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: true),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                executed_on = table.Column<DateOnly>(type: "date", nullable: true),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                closed_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                cancel_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                revision = table.Column<int>(type: "integer", nullable: false),
                requires_signature = table.Column<bool>(type: "boolean", nullable: false),
                wording = table.Column<int>(type: "integer", nullable: false),
                signed_wording = table.Column<int>(type: "integer", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolutions", x => x.id);
                table.CheckConstraint("ck_resolutions_closed", "(state IN ('Active', 'Draft')) = (closed_at IS NULL)");
                table.CheckConstraint("ck_resolutions_depth", "depth BETWEEN 1 AND 5 AND (depth = 1) = (parent_id IS NULL)");
                table.CheckConstraint("ck_resolutions_draft", "state <> 'Draft' OR (requires_signature AND signed_wording IS NULL)");
                table.CheckConstraint("ck_resolutions_signed_wording", "signed_wording IS NULL OR signed_wording BETWEEN 0 AND wording");
                table.CheckConstraint("ck_resolutions_state", "\"state\" IN ('Active', 'Done', 'Cancelled', 'Draft')");
                table.ForeignKey(
                    name: "fk_resolutions_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_resolutions_members_author_id",
                    column: x => x.author_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolutions_resolutions_parent_id",
                    column: x => x.parent_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_entries",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                member_id = table.Column<Guid>(type: "uuid", nullable: false),
                unit_id = table.Column<Guid>(type: "uuid", nullable: true),
                unit_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                position = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                batch = table.Column<int>(type: "integer", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_entries", x => x.id);
                table.CheckConstraint("ck_acquaintance_entries_acknowledged", "(state = 'Acknowledged') = (acknowledged_at IS NOT NULL) AND (acknowledged_at IS NULL) = (file_sha256 IS NULL)");
                table.CheckConstraint("ck_acquaintance_entries_state", "\"state\" IN ('Pending', 'Acknowledged')");
                table.ForeignKey(
                    name: "fk_acquaintance_entries_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_entries_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_acquaintance_entries_members_member_id",
                    column: x => x.member_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_notices", x => x.id);
                table.CheckConstraint("ck_acquaintance_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue', 'Requested')");
                table.ForeignKey(
                    name: "fk_acquaintance_notices_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_sources",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                round_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                target_id = table.Column<Guid>(type: "uuid", nullable: false),
                role_id = table.Column<Guid>(type: "uuid", nullable: true),
                with_sub_units = table.Column<bool>(type: "boolean", nullable: false),
                name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_sources", x => x.id);
                table.CheckConstraint("ck_acquaintance_sources_kind", "\"kind\" IN ('Unit', 'Position', 'Group', 'Person')");
                table.CheckConstraint("ck_acquaintance_sources_role", "(kind = 'Position') = (role_id IS NOT NULL)");
                table.ForeignKey(
                    name: "fk_acquaintance_sources_acquaintance_rounds_round_id",
                    column: x => x.round_id,
                    principalTable: "acquaintance_rounds",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "appeal_actions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                day = table.Column<DateOnly>(type: "date", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_actions", x => x.id);
                table.CheckConstraint("ck_appeal_actions_kind", "\"kind\" IN ('Registered', 'Assigned', 'Extended', 'Redirected', 'AnswerLinked', 'AnswerUnlinked', 'Answered', 'Closed', 'Reopened', 'FileLinked', 'FileUnlinked', 'Erased', 'ReturnPlanned', 'ReturnUnplanned', 'Returned', 'Shortened', 'SetAside')");
                table.ForeignKey(
                    name: "fk_appeal_actions_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_actions_members_actor_id",
                    column: x => x.actor_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                linked_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_files", x => x.id);
                table.ForeignKey(
                    name: "fk_appeal_files_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_files_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_appeal_files_members_linked_by_id",
                    column: x => x.linked_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "appeal_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                appeal_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Answer"),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_appeal_notices", x => x.id);
                table.CheckConstraint("ck_appeal_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.CheckConstraint("ck_appeal_notices_subject", "\"subject\" IN ('Answer', 'Return', 'FirstReview', 'ExtensionNotice')");
                table.ForeignKey(
                    name: "fk_appeal_notices_appeals_appeal_id",
                    column: x => x.appeal_id,
                    principalTable: "appeals",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "contract_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                contract_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                days = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_contract_notices", x => x.id);
                table.CheckConstraint("ck_contract_notices_kind", "\"kind\" IN ('Expiring', 'NoticeDeadline', 'Expired')");
                table.ForeignKey(
                    name: "fk_contract_notices_contract_terms_contract_id",
                    column: x => x.contract_id,
                    principalTable: "contract_terms",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_imported_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                import_id = table.Column<Guid>(type: "uuid", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                is_seal = table.Column<bool>(type: "boolean", nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                time_source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                verdict = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                cert_issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_serial = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                cert_subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                cert_organization = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                cert_tax_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                cert_valid_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                cert_valid_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_imported_signatures", x => x.id);
                table.CheckConstraint("ck_document_imported_signatures_order", "\"order\" BETWEEN 1 AND 100");
                table.CheckConstraint("ck_document_imported_signatures_reason", "\"reason\" IN ('None', 'NotInForce', 'UnknownIssuer', 'Revoked', 'StatusUnknown', 'NotConfirmed', 'NotQualified', 'NotForSigning', 'ChangedLater', 'DoesNotMatch')");
                table.CheckConstraint("ck_document_imported_signatures_tax_id", "cert_tax_id LIKE '******%' AND length(cert_tax_id) <= 10");
                table.CheckConstraint("ck_document_imported_signatures_time_source", "\"time_source\" IN ('None', 'TimeStamp', 'SignatureAttribute')");
                table.CheckConstraint("ck_document_imported_signatures_verdict", "\"verdict\" IN ('Valid', 'ValidNoTimeProof', 'Indeterminate', 'Invalid')");
                table.ForeignKey(
                    name: "fk_document_imported_signatures_document_imports_import_id",
                    column: x => x.import_id,
                    principalTable: "document_imports",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "external_deadline_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_external_deadline_notices", x => x.id);
                table.CheckConstraint("ck_external_deadline_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_external_deadline_notices_invited_signer_invited_signer_id",
                    column: x => x.invited_signer_id,
                    principalTable: "document_invited_signers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_counterparties",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                counterparty_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_counterparties", x => x.id);
                table.ForeignKey(
                    name: "fk_document_sent_version_counterparties_counterparties_counter",
                    column: x => x.counterparty_id,
                    principalTable: "counterparties",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_sent_version_counterparties_sent_version_sent_vers",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_invited",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                invited_signer_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "A step of the document's route (no foreign key: the author may take the person off it meanwhile)."),
                name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_invited", x => x.id);
                table.CheckConstraint("ck_document_sent_version_invited_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_sent_version_invited_stage", "stage >= 1");
                table.CheckConstraint("ck_document_sent_version_invited_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.ForeignKey(
                    name: "fk_document_sent_version_invited_document_sent_versions_sent_v",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                stage = table.Column<int>(type: "integer", nullable: false),
                order = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                days_limit = table.Column<int>(type: "integer", nullable: true),
                acted_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                address_name = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_signers", x => x.id);
                table.CheckConstraint("ck_document_sent_version_signers_days_limit", "days_limit BETWEEN 1 AND 365");
                table.CheckConstraint("ck_document_sent_version_signers_role", "\"role\" IN ('Sign', 'Approve', 'Acknowledge', 'Inform', 'Seal')");
                table.CheckConstraint("ck_document_sent_version_signers_stage", "stage >= 1");
                table.CheckConstraint("ck_document_sent_version_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected', 'Approved', 'Acknowledged', 'Informed', 'Superseded')");
                table.ForeignKey(
                    name: "fk_document_sent_version_signers_document_sent_versions_sent_v",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_sent_version_signers_members_acted_by_id",
                    column: x => x.acted_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_document_sent_version_signers_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "document_sent_version_tags",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                sent_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                tag = table.Column<string>(type: "citext", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_sent_version_tags", x => x.id);
                table.CheckConstraint("ck_document_sent_version_tags_tag_length", "char_length(\"tag\") <= 40");
                table.ForeignKey(
                    name: "fk_document_sent_version_tags_document_sent_versions_sent_vers",
                    column: x => x.sent_version_id,
                    principalTable: "document_sent_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "long_term_copies",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                signature_id = table.Column<Guid>(type: "uuid", nullable: false),
                source_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                form = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                size = table.Column<long>(type: "bigint", nullable: true),
                previous_storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                previous_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                previous_size = table.Column<long>(type: "bigint", nullable: true),
                stamp_count = table.Column<int>(type: "integer", nullable: false),
                first_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                authority_valid_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                renew_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                pending_validation_data = table.Column<byte[]>(type: "bytea", nullable: true),
                failure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                damaged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_long_term_copies", x => x.id);
                table.CheckConstraint("ck_long_term_copies_attempts", "num_nulls(failure, failed_at, next_attempt_at) IN (0, 3)");
                table.CheckConstraint("ck_long_term_copies_counts", "stamp_count >= 0 AND failed_attempts >= 0");
                table.CheckConstraint("ck_long_term_copies_failure", "\"failure\" IN ('AuthorityUnavailable', 'AuthorityNotAllowed', 'AuthorityRefused', 'StampInvalid', 'AuthorityUntrusted', 'StatusUnknown', 'CertificateRevoked', 'DataMissing', 'Lapsed', 'OriginalDamaged', 'Unreadable', 'Encrypted', 'TooLarge', 'LimitReached', 'CheckFailed', 'NotNeeded')");
                table.CheckConstraint("ck_long_term_copies_file", "num_nulls(storage_key, sha256, size, first_stamped_at, last_stamped_at, authority, authority_valid_until, renew_at) IN (0, 8)");
                table.CheckConstraint("ck_long_term_copies_form", "\"form\" IN ('PadesDocumentTimeStamp', 'CadesArchiveV3', 'XadesArchiveTimeStamp', 'AsicXadesArchiveTimeStamp', 'AsicCadesArchiveV3')");
                table.CheckConstraint("ck_long_term_copies_format", "\"format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_long_term_copies_previous", "num_nulls(previous_storage_key, previous_sha256, previous_size) IN (0, 3)");
                table.ForeignKey(
                    name: "fk_long_term_copies_document_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_long_term_copies_document_signature_signature_id",
                    column: x => x.signature_id,
                    principalTable: "document_signatures",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "document_deadline_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                signer_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_deadline_notices", x => x.id);
                table.CheckConstraint("ck_document_deadline_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_document_deadline_notices_document_signer_signer_id",
                    column: x => x.signer_id,
                    principalTable: "document_signers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_assignees",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                part = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: true),
                assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                report_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                reported_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                decided_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                return_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_assignees", x => x.id);
                table.CheckConstraint("ck_resolution_assignees_part", "\"part\" IN ('Responsible', 'CoExecutor', 'ForInformation')");
                table.CheckConstraint("ck_resolution_assignees_state", "\"state\" IN ('Pending', 'Reported', 'Accepted', 'Returned')");
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_decided_by_id",
                    column: x => x.decided_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_reported_by_id",
                    column: x => x.reported_by_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_assignees_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_control_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                is_controlled = table.Column<bool>(type: "boolean", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_control_changes", x => x.id);
                table.CheckConstraint("ck_resolution_control_changes_reason", "is_controlled OR reason IS NOT NULL");
                table.ForeignKey(
                    name: "fk_resolution_control_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_control_changes_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_due_changes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                previous_due_on = table.Column<DateOnly>(type: "date", nullable: true),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_due_changes", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_due_changes_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_resolution_due_changes_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                resolution_id = table.Column<Guid>(type: "uuid", nullable: false),
                wording = table.Column<int>(type: "integer", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_signatures_resolutions_resolution_id",
                    column: x => x.resolution_id,
                    principalTable: "resolutions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "acquaintance_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_acquaintance_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_acquaintance_signatures_acquaintance_entries_entry_id",
                    column: x => x.entry_id,
                    principalTable: "acquaintance_entries",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "long_term_copy_stamps",
            columns: table => new
            {
                copy_id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false),
                stamped_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                authority = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                authority_serial = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                digest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                source_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                result_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_long_term_copy_stamps", x => new { x.copy_id, x.number });
                table.CheckConstraint("ck_long_term_copy_stamps_digest", "\"digest\" IN ('Sha256', 'Sha384', 'Sha512')");
                table.CheckConstraint("ck_long_term_copy_stamps_number", "number > 0");
                table.ForeignKey(
                    name: "fk_long_term_copy_stamps_long_term_copies_copy_id",
                    column: x => x.copy_id,
                    principalTable: "long_term_copies",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_answers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_answers", x => x.id);
                table.ForeignKey(
                    name: "fk_resolution_answers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_resolution_answers_resolution_assignees_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "resolution_assignees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "resolution_notices",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: false),
                due_on = table.Column<DateOnly>(type: "date", nullable: false),
                day = table.Column<DateOnly>(type: "date", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_resolution_notices", x => x.id);
                table.CheckConstraint("ck_resolution_notices_kind", "\"kind\" IN ('Ahead', 'DueDay', 'Overdue')");
                table.ForeignKey(
                    name: "fk_resolution_notices_resolution_assignees_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "resolution_assignees",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "document_types",
            columns: new[] { "id", "code", "default_route_id", "description", "fields", "has_own_numbers", "is_active", "is_built_in", "is_contract", "journal_id", "letterhead_id", "letterhead_requisites", "name", "number_template", "signs", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70000-0000-7000-8000-000000000001"), "Order", null, null, "[]", false, true, true, false, null, null, null, "Наказ", "{yyyy}/{n}", null, 10 },
                { new Guid("d0c70000-0000-7000-8000-000000000002"), "Directive", null, null, "[]", false, true, true, false, null, null, null, "Розпорядження", "{yyyy}/{n}", null, 20 },
                { new Guid("d0c70000-0000-7000-8000-000000000003"), "Memo", null, null, "[]", false, true, true, false, null, null, null, "Службова записка", "{yyyy}/{n}", null, 30 },
                { new Guid("d0c70000-0000-7000-8000-000000000004"), "Application", null, null, "[]", false, true, true, false, null, null, null, "Заява", "{yyyy}/{n}", null, 40 },
                { new Guid("d0c70000-0000-7000-8000-000000000005"), "Report", null, null, "[]", false, true, true, false, null, null, null, "Звіт", "{yyyy}/{n}", null, 50 },
                { new Guid("d0c70000-0000-7000-8000-000000000006"), "Minutes", null, null, "[]", false, true, true, false, null, null, null, "Протокол", "{yyyy}/{n}", null, 60 },
                { new Guid("d0c70000-0000-7000-8000-000000000007"), "Contract", null, null, "[]", false, true, true, true, null, null, null, "Договір", "{yyyy}/{n}", null, 70 },
                { new Guid("d0c70000-0000-7000-8000-000000000008"), "Certificate", null, null, "[]", false, true, true, false, null, null, null, "Довідка", "{yyyy}/{n}", null, 80 },
                { new Guid("d0c70000-0000-7000-8000-000000000009"), "Regulation", null, null, "[]", false, true, true, false, null, null, null, "Положення / інструкція", "{yyyy}/{n}", null, 90 },
                { new Guid("d0c70000-0000-7000-8000-00000000000a"), "Letter", null, null, "[]", false, true, true, false, null, null, null, "Лист", "{yyyy}/{n}", null, 100 },
                { new Guid("d0c70000-0000-7000-8000-00000000000b"), "Act", null, null, "[]", false, true, true, false, null, null, null, "Акт", "{yyyy}/{n}", null, 110 },
                { new Guid("d0c70000-0000-7000-8000-000000000063"), "Other", null, null, "[]", false, true, true, false, null, null, null, "Інший документ", "{yyyy}/{n}", null, 990 }
            });

        migrationBuilder.InsertData(
            table: "registration_journals",
            columns: new[] { "id", "code", "flow", "index_template", "is_active", "is_built_in", "name", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70001-0000-7000-8000-000000000001"), "IN", "Incoming", "ВХ-{yyyy}/{n}", true, true, "Вхідні документи", 10 },
                { new Guid("d0c70001-0000-7000-8000-000000000002"), "OUT", "Outgoing", "ВИХ-{yyyy}/{n}", true, true, "Вихідні документи", 20 },
                { new Guid("d0c70001-0000-7000-8000-000000000003"), "INT", "Internal", "ВН-{yyyy}/{n}", true, true, "Внутрішні документи", 30 }
            });

        migrationBuilder.InsertData(
            table: "registration_journals",
            columns: new[] { "id", "code", "flow", "index_template", "is_active", "is_built_in", "is_for_appeals", "name", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70001-0000-7000-8000-000000000004"), "AP-PRO", "Incoming", "ПР-{yyyy}/{n}", true, true, true, "Пропозиції громадян", 110 },
                { new Guid("d0c70001-0000-7000-8000-000000000005"), "AP-STM", "Incoming", "ЗА-{yyyy}/{n}", true, true, true, "Заяви громадян", 120 },
                { new Guid("d0c70001-0000-7000-8000-000000000006"), "AP-CMP", "Incoming", "СК-{yyyy}/{n}", true, true, true, "Скарги громадян", 130 },
                { new Guid("d0c70001-0000-7000-8000-000000000007"), "AP-INF", "Incoming", "ЗІ-{yyyy}/{n}", true, true, true, "Запити на публічну інформацію", 140 }
            });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_document_id",
            table: "acquaintance_entries",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_member_id_document_id",
            table: "acquaintance_entries",
            columns: new[] { "member_id", "document_id" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_round_id_member_id",
            table: "acquaintance_entries",
            columns: new[] { "round_id", "member_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_entries_round_id_state_member_id",
            table: "acquaintance_entries",
            columns: new[] { "round_id", "state", "member_id" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_notices_round_id_day",
            table: "acquaintance_notices",
            columns: new[] { "round_id", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_closed_by_id",
            table: "acquaintance_rounds",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_document_id_started_at",
            table: "acquaintance_rounds",
            columns: new[] { "document_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_due_at",
            table: "acquaintance_rounds",
            column: "due_at",
            filter: "state = 'Open' AND completed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_rounds_started_by_id",
            table: "acquaintance_rounds",
            column: "started_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_signatures_entry_id",
            table: "acquaintance_signatures",
            column: "entry_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_acquaintance_sources_round_id",
            table: "acquaintance_sources",
            column: "round_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_acted_for_user_id",
            table: "annulled_signatures",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_document_id",
            table: "annulled_signatures",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_seal_uses",
            table: "annulled_signatures",
            column: "signed_at",
            filter: "kind = 'Seal'");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_user_id",
            table: "annulled_signatures",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_actions_actor_id",
            table: "appeal_actions",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_actions_appeal_id_at",
            table: "appeal_actions",
            columns: new[] { "appeal_id", "at" });

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_appeal_id_document_id",
            table: "appeal_files",
            columns: new[] { "appeal_id", "document_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_document_id",
            table: "appeal_files",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_files_linked_by_id",
            table: "appeal_files",
            column: "linked_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeal_notices_appeal_id_subject_due_on_day",
            table: "appeal_notices",
            columns: new[] { "appeal_id", "subject", "due_on", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeal_topics_name",
            table: "appeal_topics",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeals_answer_document_id",
            table: "appeals",
            column: "answer_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_applicant_key_registered_on",
            table: "appeals",
            columns: new[] { "applicant_key", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_applicant_name_trgm",
            table: "appeals",
            column: "applicant_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_assigned_by_id",
            table: "appeals",
            column: "assigned_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_closed_at",
            table: "appeals",
            column: "closed_at",
            filter: "erased_at IS NULL AND closed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_executor_id_state",
            table: "appeals",
            columns: new[] { "executor_id", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_journal_id",
            table: "appeals",
            column: "journal_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_previous_appeal_id",
            table: "appeals",
            column: "previous_appeal_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registered_by_id",
            table: "appeals",
            column: "registered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registered_on",
            table: "appeals",
            column: "registered_on");

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_index",
            table: "appeals",
            column: "registration_index",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_index_trgm",
            table: "appeals",
            column: "registration_index")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_registration_unit_id_registered_on",
            table: "appeals",
            columns: new[] { "registration_unit_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_responsible_unit_id_registered_on",
            table: "appeals",
            columns: new[] { "responsible_unit_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_state_due_at",
            table: "appeals",
            columns: new[] { "state", "due_at" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_subject_trgm",
            table: "appeals",
            column: "subject")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_appeals_topic_id",
            table: "appeals",
            column: "topic_id");

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_kind_sequence",
            table: "audit_checkpoints",
            columns: new[] { "kind", "sequence" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_action",
            table: "audit_entries",
            column: "action");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_details_trgm",
            table: "audit_entries",
            column: "details")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_document",
            table: "audit_entries",
            columns: new[] { "entity_id", "occurred_at" },
            filter: "entity_type = 'Document'");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_ip_address_trgm",
            table: "audit_entries",
            column: "ip_address")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_occurred_at",
            table: "audit_entries",
            column: "occurred_at");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_organization",
            table: "audit_entries",
            columns: new[] { "entity_id", "occurred_at" },
            filter: "entity_type = 'Organization'");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_trace_id",
            table: "audit_entries",
            column: "trace_id",
            filter: "trace_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_audit_entries_user_name_trgm",
            table: "audit_entries",
            column: "user_name")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_audit_links_entry_id",
            table: "audit_links",
            column: "entry_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_audit_links_quarantine_sequence",
            table: "audit_links_quarantine",
            column: "sequence");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_due",
            table: "background_jobs",
            columns: new[] { "lane", "next_attempt_at", "id" },
            filter: "state = 'Queued'");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_expiry",
            table: "background_jobs",
            column: "expires_at",
            filter: "expires_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_request",
            table: "background_jobs",
            columns: new[] { "requested_by_id", "request_key" },
            unique: true,
            filter: "request_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_requested_by_id_created_at",
            table: "background_jobs",
            columns: new[] { "requested_by_id", "created_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_background_jobs_running",
            table: "background_jobs",
            column: "lane",
            unique: true,
            filter: "state = 'Running'");

        migrationBuilder.CreateIndex(
            name: "ix_case_evidence_renew_at",
            table: "case_evidence",
            column: "renew_at");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_closed_by_id",
            table: "case_files",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_destruction_act_id",
            table: "case_files",
            column: "destruction_act_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_organization_unit_id",
            table: "case_files",
            column: "organization_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_state_retain_until",
            table: "case_files",
            columns: new[] { "state", "retain_until" });

        migrationBuilder.CreateIndex(
            name: "ix_case_files_transferred_by_id",
            table: "case_files",
            column: "transferred_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_case_files_year_index",
            table: "case_files",
            columns: new[] { "year", "index" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chat_attachments_chat_id",
            table: "chat_attachments",
            column: "chat_id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_attachments_message_id_chat_id",
            table: "chat_attachments",
            columns: new[] { "message_id", "chat_id" });

        migrationBuilder.CreateIndex(
            name: "ix_chat_attachments_storage_key",
            table: "chat_attachments",
            column: "storage_key")
            .Annotation("Npgsql:IndexInclude", new[] { "size" });

        migrationBuilder.CreateIndex(
            name: "ix_chat_hidden_messages_chat_id",
            table: "chat_hidden_messages",
            column: "chat_id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_hidden_messages_message_id_chat_id",
            table: "chat_hidden_messages",
            columns: new[] { "message_id", "chat_id" });

        migrationBuilder.CreateIndex(
            name: "ix_chat_hidden_messages_user_id_chat_id",
            table: "chat_hidden_messages",
            columns: new[] { "user_id", "chat_id" });

        migrationBuilder.CreateIndex(
            name: "ix_chat_members_user_id",
            table: "chat_members",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_messages_author_id",
            table: "chat_messages",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_messages_chat_id_author_id_client_id",
            table: "chat_messages",
            columns: new[] { "chat_id", "author_id", "client_id" },
            unique: true,
            filter: "client_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_chat_messages_chat_id_sequence",
            table: "chat_messages",
            columns: new[] { "chat_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_chat_messages_forwarded_from_id",
            table: "chat_messages",
            column: "forwarded_from_id");

        migrationBuilder.CreateIndex(
            name: "ix_chat_reactions_user_id",
            table: "chat_reactions",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_chats_deal_room_id",
            table: "chats",
            column: "deal_room_id",
            unique: true,
            filter: "deal_room_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_chats_direct_key",
            table: "chats",
            column: "direct_key",
            unique: true,
            filter: "direct_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_notices_contract_id_kind_day_days",
            table: "contract_notices",
            columns: new[] { "contract_id", "kind", "day", "days" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_basis_id",
            table: "contract_term_changes",
            column: "basis_id",
            filter: "basis_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_document_id_changed_at",
            table: "contract_term_changes",
            columns: new[] { "document_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_contract_term_changes_user_id",
            table: "contract_term_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_closed_by_id",
            table: "contract_terms",
            column: "closed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_document_id",
            table: "contract_terms",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_ends_on_open",
            table: "contract_terms",
            column: "ends_on",
            filter: "closure IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_notice_on_open",
            table: "contract_terms",
            column: "notice_on",
            filter: "closure IS NULL AND notice_on IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_responsible_id",
            table: "contract_terms",
            column: "responsible_id");

        migrationBuilder.CreateIndex(
            name: "ix_contract_terms_unit_id",
            table: "contract_terms",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_counterparties_edrpou",
            table: "counterparties",
            column: "edrpou",
            unique: true,
            filter: "edrpou IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_counterparties_name",
            table: "counterparties",
            column: "name");

        migrationBuilder.CreateIndex(
            name: "ix_counterparties_search_text_trgm",
            table: "counterparties",
            column: "search_text")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_counterparties_tax_number",
            table: "counterparties",
            column: "tax_number",
            unique: true,
            filter: "tax_number IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_counterparty_contacts_counterparty_id_order",
            table: "counterparty_contacts",
            columns: new[] { "counterparty_id", "order" });

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_counterparties_counterparty_id",
            table: "deal_room_counterparties",
            column: "counterparty_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_counterparties_room_id_counterparty_id",
            table: "deal_room_counterparties",
            columns: new[] { "room_id", "counterparty_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_documents_added_by_id",
            table: "deal_room_documents",
            column: "added_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_documents_document_id",
            table: "deal_room_documents",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_events_actor_id",
            table: "deal_room_events",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_events_document_id",
            table: "deal_room_events",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_events_person_id",
            table: "deal_room_events",
            column: "person_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_events_room_id_moment",
            table: "deal_room_events",
            columns: new[] { "room_id", "moment" });

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_members_admitted_by_id",
            table: "deal_room_members",
            column: "admitted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_members_user_id_room_id",
            table: "deal_room_members",
            columns: new[] { "user_id", "room_id" },
            filter: "left_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_decided_by_id",
            table: "deal_room_offers",
            column: "decided_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_document_id",
            table: "deal_room_offers",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_expires_at",
            table: "deal_room_offers",
            column: "expires_at",
            filter: "state = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_room_id_state",
            table: "deal_room_offers",
            columns: new[] { "room_id", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_storage_key",
            table: "deal_room_offers",
            column: "storage_key",
            unique: true,
            filter: "storage_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_deal_room_offers_submitted_by_id",
            table: "deal_room_offers",
            column: "submitted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_rooms_created_by_id",
            table: "deal_rooms",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_deal_rooms_organization_unit_id_state",
            table: "deal_rooms",
            columns: new[] { "organization_unit_id", "state" });

        migrationBuilder.CreateIndex(
            name: "ix_deal_rooms_state",
            table: "deal_rooms",
            column: "state");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_document_links_destroyed_document_id",
            table: "destroyed_document_links",
            column: "destroyed_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_document_links_document_id",
            table: "destroyed_document_links",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_act_id",
            table: "destroyed_documents",
            column: "act_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_case_file_id",
            table: "destroyed_documents",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_documents_registration_number",
            table: "destroyed_documents",
            column: "registration_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_files_act_id_case_file_id",
            table: "destroyed_files",
            columns: new[] { "act_id", "case_file_id" });

        migrationBuilder.CreateIndex(
            name: "ix_destroyed_files_storage_key",
            table: "destroyed_files",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destruction_act_cases_act_id_case_file_id",
            table: "destruction_act_cases",
            columns: new[] { "act_id", "case_file_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_destruction_act_cases_case_file_id",
            table: "destruction_act_cases",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_ended_by_id",
            table: "destruction_acts",
            column: "ended_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_executed_by_id",
            table: "destruction_acts",
            column: "executed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_expert_id",
            table: "destruction_acts",
            column: "expert_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_head_id",
            table: "destruction_acts",
            column: "head_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_prepared_by_id",
            table: "destruction_acts",
            column: "prepared_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_state",
            table: "destruction_acts",
            column: "state");

        migrationBuilder.CreateIndex(
            name: "ix_destruction_acts_year_number",
            table: "destruction_acts",
            columns: new[] { "year", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_comments_author_id",
            table: "document_comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_comments_document_id_created_at",
            table: "document_comments",
            columns: new[] { "document_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_document_counterparties_counterparty_id",
            table: "document_counterparties",
            column: "counterparty_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_counterparties_document_id_counterparty_id",
            table: "document_counterparties",
            columns: new[] { "document_id", "counterparty_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_deadline_changes_document_id_changed_at",
            table: "document_deadline_changes",
            columns: new[] { "document_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_document_deadline_changes_user_id",
            table: "document_deadline_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_deadline_notices_signer_id_due_at_day",
            table: "document_deadline_notices",
            columns: new[] { "signer_id", "due_at", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imported_signatures_import_id_order",
            table: "document_imported_signatures",
            columns: new[] { "import_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_container_sha256",
            table: "document_imports",
            column: "container_sha256",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_document_id",
            table: "document_imports",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_imports_imported_by_id",
            table: "document_imports",
            column: "imported_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_acknowledged_by_id",
            table: "document_integrity_checks",
            column: "acknowledged_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_checked_at",
            table: "document_integrity_checks",
            column: "checked_at");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_failed_at",
            table: "document_integrity_checks",
            column: "failed_at",
            filter: "failure IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_integrity_checks_verifiable_until",
            table: "document_integrity_checks",
            column: "verifiable_until");

        migrationBuilder.CreateIndex(
            name: "ix_document_invited_signers_document_id_order",
            table: "document_invited_signers",
            columns: new[] { "document_id", "order" });

        migrationBuilder.CreateIndex(
            name: "ix_document_invited_signers_due_at_pending",
            table: "document_invited_signers",
            column: "due_at",
            filter: "status = 'Pending' AND due_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_links_from_id_to_id_kind",
            table: "document_links",
            columns: new[] { "from_id", "to_id", "kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_links_to_id",
            table: "document_links",
            column: "to_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_acted_for_user_id",
            table: "document_refusals",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_document_id",
            table: "document_refusals",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_user_id",
            table: "document_refusals",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_correspondent_document",
            table: "document_registrations",
            columns: new[] { "correspondent_id", "correspondent_number", "correspondent_date" },
            unique: true,
            filter: "flow = 'Incoming' AND correspondent_id IS NOT NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_journal_id_registered_on",
            table: "document_registrations",
            columns: new[] { "journal_id", "registered_on" });

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_named_document",
            table: "document_registrations",
            columns: new[] { "correspondent_key", "correspondent_number", "correspondent_date" },
            unique: true,
            filter: "flow = 'Incoming' AND correspondent_id IS NULL AND correspondent_number IS NOT NULL AND correspondent_date IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_number",
            table: "document_registrations",
            columns: new[] { "journal_id", "year", "number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_registrations_registered_by_id",
            table: "document_registrations",
            column: "registered_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_route_addresses_document_id_order",
            table: "document_route_addresses",
            columns: new[] { "document_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_route_addresses_source_id_unresolved",
            table: "document_route_addresses",
            column: "source_id",
            filter: "resolved_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_counterparties_counterparty_id",
            table: "document_sent_version_counterparties",
            column: "counterparty_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_counterparties_sent_version_id_counte",
            table: "document_sent_version_counterparties",
            columns: new[] { "sent_version_id", "counterparty_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_invited_sent_version_id_order",
            table: "document_sent_version_invited",
            columns: new[] { "sent_version_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_acted_by_id",
            table: "document_sent_version_signers",
            column: "acted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_sent_version_id_order",
            table: "document_sent_version_signers",
            columns: new[] { "sent_version_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_signers_user_id",
            table: "document_sent_version_signers",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_tags_sent_version_id_tag",
            table: "document_sent_version_tags",
            columns: new[] { "sent_version_id", "tag" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_document_id",
            table: "document_sent_versions",
            column: "document_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_document_type_id",
            table: "document_sent_versions",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_organization_unit_id",
            table: "document_sent_versions",
            column: "organization_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_acted_for_user_id",
            table: "document_signatures",
            column: "acted_for_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_document_id",
            table: "document_signatures",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_seal_uses",
            table: "document_signatures",
            column: "signed_at",
            filter: "kind = 'Seal'");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_user_id",
            table: "document_signatures",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_acted_by_id",
            table: "document_signers",
            column: "acted_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_document_id_order",
            table: "document_signers",
            columns: new[] { "document_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_due_at_pending",
            table: "document_signers",
            column: "due_at",
            filter: "status = 'Pending' AND due_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_user_id_status",
            table: "document_signers",
            columns: new[] { "user_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_document_tags_document_id_tag",
            table: "document_tags",
            columns: new[] { "document_id", "tag" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_tags_tag",
            table: "document_tags",
            column: "tag");

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_document_type_id",
            table: "document_templates",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_name",
            table: "document_templates",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_templates_uploaded_by_id",
            table: "document_templates",
            column: "uploaded_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_texts_content",
            table: "document_texts",
            column: "content")
            .Annotation("Npgsql:IndexMethod", "gin");

        migrationBuilder.CreateIndex(
            name: "ix_document_texts_recognize_at",
            table: "document_texts",
            column: "recognize_at",
            filter: "recognize_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_texts_recognized_at",
            table: "document_texts",
            column: "recognized_at",
            filter: "recognized_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_code",
            table: "document_types",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_types_default_route_id",
            table: "document_types",
            column: "default_route_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_journal_id",
            table: "document_types",
            column: "journal_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_letterhead_id",
            table: "document_types",
            column: "letterhead_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_types_name",
            table: "document_types",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_verification_codes_code_hash",
            table: "document_verification_codes",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_verification_codes_created_by_id",
            table: "document_verification_codes",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_verification_codes_document_id_in_force",
            table: "document_verification_codes",
            column: "document_id",
            unique: true,
            filter: "revoked_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_verification_codes_revoked_by_id",
            table: "document_verification_codes",
            column: "revoked_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_views_member_id",
            table: "document_views",
            column: "member_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_annulment_act_id",
            table: "documents",
            column: "annulment_act_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_documents_annuls_document_id",
            table: "documents",
            column: "annuls_document_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_author_id_created_at",
            table: "documents",
            columns: new[] { "author_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_case_file_id_filed_at",
            table: "documents",
            columns: new[] { "case_file_id", "filed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_completed_at",
            table: "documents",
            column: "completed_at");

        migrationBuilder.CreateIndex(
            name: "ix_documents_created_at",
            table: "documents",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_documents_document_type_id_created_at",
            table: "documents",
            columns: new[] { "document_type_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_filed_by_id",
            table: "documents",
            column: "filed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_organization_unit_id_created_at",
            table: "documents",
            columns: new[] { "organization_unit_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_package_id_package_order",
            table: "documents",
            columns: new[] { "package_id", "package_order" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_registration_number",
            table: "documents",
            column: "registration_number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_documents_registration_number_trgm",
            table: "documents",
            column: "registration_number")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_status_created_at",
            table: "documents",
            columns: new[] { "status", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_template_id",
            table: "documents",
            column: "template_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_title_trgm",
            table: "documents",
            column: "title")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_external_deadline_notices_invited_signer_id_day",
            table: "external_deadline_notices",
            columns: new[] { "invited_signer_id", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_code_hash",
            table: "external_invitations",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_document_id",
            table: "external_invitations",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_expires_at_live",
            table: "external_invitations",
            column: "expires_at",
            filter: "state IN ('Pending', 'Identified')");

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_invited_signer_id_sent_at",
            table: "external_invitations",
            columns: new[] { "invited_signer_id", "sent_at" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_external_invitations_letter_day",
            table: "external_invitations",
            column: "letter_day");

        migrationBuilder.CreateIndex(
            name: "ix_external_proofs_invitation_id",
            table: "external_proofs",
            column: "invitation_id");

        migrationBuilder.CreateIndex(
            name: "ix_external_proofs_statement_hash",
            table: "external_proofs",
            column: "statement_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_messages_processed_at",
            table: "inbox_messages",
            column: "processed_at");

        migrationBuilder.CreateIndex(
            name: "ix_installed_document_packs_installed_by_id",
            table: "installed_document_packs",
            column: "installed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_installed_document_packs_pack_id_installed_at",
            table: "installed_document_packs",
            columns: new[] { "pack_id", "installed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_case_file_id",
            table: "legal_holds",
            column: "case_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_document_id",
            table: "legal_holds",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_legal_holds_placed_by_id",
            table: "legal_holds",
            column: "placed_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_letterheads_name",
            table: "letterheads",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_document_id",
            table: "long_term_copies",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_renew_at",
            table: "long_term_copies",
            column: "renew_at");

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copies_signature_id",
            table: "long_term_copies",
            column: "signature_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_long_term_copy_stamps_stamped_at",
            table: "long_term_copy_stamps",
            column: "stamped_at");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_member_id_ends_on_open",
            table: "member_absences",
            columns: new[] { "member_id", "ends_on" },
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_starts_on_unsettled",
            table: "member_absences",
            column: "starts_on",
            filter: "settled_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_member_absences_substitute_id_ends_on_open",
            table: "member_absences",
            columns: new[] { "substitute_id", "ends_on" },
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_members_email",
            table: "members",
            column: "email");

        migrationBuilder.CreateIndex(
            name: "ix_members_last_name_first_name",
            table: "members",
            columns: new[] { "last_name", "first_name" });

        migrationBuilder.CreateIndex(
            name: "ix_non_working_days_day",
            table: "non_working_days",
            column: "day",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_notification_deliveries_created_at_waiting",
            table: "notification_deliveries",
            column: "created_at",
            filter: "state = 'Waiting'");

        migrationBuilder.CreateIndex(
            name: "ix_notification_deliveries_notification_id_channel",
            table: "notification_deliveries",
            columns: new[] { "notification_id", "channel" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_notifications_actor_id",
            table: "notifications",
            column: "actor_id");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_created_at_unread",
            table: "notifications",
            column: "created_at",
            filter: "read_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_entity_id_user_id",
            table: "notifications",
            columns: new[] { "entity_id", "user_id" });

        migrationBuilder.CreateIndex(
            name: "ix_notifications_origin_id_user_id_kind",
            table: "notifications",
            columns: new[] { "origin_id", "user_id", "kind" },
            unique: true,
            filter: "origin_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_read_at",
            table: "notifications",
            column: "read_at",
            filter: "read_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_source_id",
            table: "notifications",
            column: "source_id",
            filter: "source_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_notifications_user_id_created_at",
            table: "notifications",
            columns: new[] { "user_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_notifications_user_id_unread",
            table: "notifications",
            column: "user_id",
            filter: "read_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_organization_units_code",
            table: "organization_units",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_organization_units_parent_id",
            table: "organization_units",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_organization_units_type_id",
            table: "organization_units",
            column: "type_id");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_batch",
            table: "outbox_messages",
            column: "batch",
            filter: "goes_first AND processed_at IS NULL AND dead_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_dead_at",
            table: "outbox_messages",
            column: "dead_at",
            filter: "dead_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_next_attempt_at",
            table: "outbox_messages",
            column: "next_attempt_at",
            filter: "processed_at IS NULL AND dead_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_outbox_messages_processed_at",
            table: "outbox_messages",
            column: "processed_at",
            filter: "processed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_permission_overrides_user_id_claim_type_claim_value",
            table: "permission_overrides",
            columns: new[] { "user_id", "claim_type", "claim_value" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_registration_journal_units_unit_id",
            table: "registration_journal_units",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_registration_journals_code",
            table: "registration_journals",
            columns: new[] { "code", "is_for_appeals" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_registration_journals_name",
            table: "registration_journals",
            columns: new[] { "name", "is_for_appeals" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_answers_assignee_id_document_id",
            table: "resolution_answers",
            columns: new[] { "assignee_id", "document_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_answers_document_id",
            table: "resolution_answers",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_decided_by_id",
            table: "resolution_assignees",
            column: "decided_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_reported_by_id",
            table: "resolution_assignees",
            column: "reported_by_id",
            filter: "reported_by_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_resolution_id_user_id",
            table: "resolution_assignees",
            columns: new[] { "resolution_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_assignees_user_id_state_due_on",
            table: "resolution_assignees",
            columns: new[] { "user_id", "state", "due_on" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_changed_at",
            table: "resolution_control_changes",
            column: "changed_at",
            filter: "NOT is_controlled");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_resolution_id_changed_at",
            table: "resolution_control_changes",
            columns: new[] { "resolution_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_control_changes_user_id",
            table: "resolution_control_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_due_changes_resolution_id_changed_at",
            table: "resolution_due_changes",
            columns: new[] { "resolution_id", "changed_at" });

        migrationBuilder.CreateIndex(
            name: "ix_resolution_due_changes_user_id",
            table: "resolution_due_changes",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolution_notices_assignee_id_due_on_day",
            table: "resolution_notices",
            columns: new[] { "assignee_id", "due_on", "day" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolution_signatures_resolution_id_wording",
            table: "resolution_signatures",
            columns: new[] { "resolution_id", "wording" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_author_id_state_due_on",
            table: "resolutions",
            columns: new[] { "author_id", "state", "due_on" });

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_document_id",
            table: "resolutions",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_parent_id",
            table: "resolutions",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_resolutions_state_due_on",
            table: "resolutions",
            columns: new[] { "state", "due_on" });

        migrationBuilder.CreateIndex(
            name: "ix_saved_route_signers_route_id_order",
            table: "saved_route_signers",
            columns: new[] { "route_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_saved_route_signers_source_id",
            table: "saved_route_signers",
            column: "source_id",
            filter: "source_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_saved_routes_name_shared",
            table: "saved_routes",
            column: "name",
            unique: true,
            filter: "is_shared");

        migrationBuilder.CreateIndex(
            name: "ix_saved_routes_owner_id_name_personal",
            table: "saved_routes",
            columns: new[] { "owner_id", "name" },
            unique: true,
            filter: "NOT is_shared");

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_originals_signed_file_id",
            table: "signed_file_originals",
            column: "signed_file_id");

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_reservations_expires_at",
            table: "signed_file_reservations",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_signed_file_reservations_owner_id",
            table: "signed_file_reservations",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_owner_id_created_at",
            table: "signed_files",
            columns: new[] { "owner_id", "created_at" })
            .Annotation("Npgsql:IndexInclude", new[] { "total_size" });

        migrationBuilder.CreateIndex(
            name: "ix_signed_files_remove_after",
            table: "signed_files",
            column: "remove_after",
            filter: "remove_after IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_signer_group_members_group_id_user_id",
            table: "signer_group_members",
            columns: new[] { "group_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_signer_group_members_user_id",
            table: "signer_group_members",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_signer_groups_name",
            table: "signer_groups",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_staff_positions_organization_unit_id",
            table: "staff_positions",
            column: "organization_unit_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_positions_role_id",
            table: "staff_positions",
            column: "role_id");

        migrationBuilder.CreateIndex(
            name: "ix_staff_positions_user_id_organization_unit_id_role_id",
            table: "staff_positions",
            columns: new[] { "user_id", "organization_unit_id", "role_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_area_owner_id",
            table: "storage_reservations",
            columns: new[] { "area", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_expires_at",
            table: "storage_reservations",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_finished_at",
            table: "webhook_deliveries",
            column: "finished_at",
            filter: "finished_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_next_attempt_at",
            table: "webhook_deliveries",
            column: "next_attempt_at",
            filter: "status = 'Pending'");

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_subscription_id_created_at",
            table: "webhook_deliveries",
            columns: new[] { "subscription_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_webhook_deliveries_subscription_id_event_id_event_type",
            table: "webhook_deliveries",
            columns: new[] { "subscription_id", "event_id", "event_type" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_webhook_subscriptions_name",
            table: "webhook_subscriptions",
            column: "name",
            unique: true);

        // Every trigger of the trail and its chain, as AuditArchives.AppendOnlySql has it when this migration is made (review
        // R4-Q07: a migration never reads the application's code, whose constant a later migration may change).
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
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS audit_links_quarantine_no_truncate ON audit_links_quarantine;
            DROP TRIGGER IF EXISTS audit_links_quarantine_append_only ON audit_links_quarantine;
            DROP TRIGGER IF EXISTS audit_checkpoints_boundary ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_checkpoints_no_truncate ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_checkpoints_append_only ON audit_checkpoints;
            DROP TRIGGER IF EXISTS audit_links_next_number ON audit_links;
            DROP TRIGGER IF EXISTS audit_links_no_truncate ON audit_links;
            DROP TRIGGER IF EXISTS audit_links_append_only ON audit_links;
            DROP TRIGGER IF EXISTS audit_entries_no_truncate ON audit_entries;
            DROP TRIGGER IF EXISTS audit_entries_append_only ON audit_entries;
            DROP FUNCTION IF EXISTS audit_checkpoints_boundary();
            DROP FUNCTION IF EXISTS audit_checkpoints_append_only();
            DROP FUNCTION IF EXISTS audit_links_next_number();
            DROP FUNCTION IF EXISTS audit_links_append_only();
            DROP FUNCTION IF EXISTS audit_entries_append_only();
            """);

        migrationBuilder.DropTable(
            name: "acquaintance_notices");

        migrationBuilder.DropTable(
            name: "acquaintance_signatures");

        migrationBuilder.DropTable(
            name: "acquaintance_sources");

        migrationBuilder.DropTable(
            name: "annulled_signatures");

        migrationBuilder.DropTable(
            name: "appeal_actions");

        migrationBuilder.DropTable(
            name: "appeal_files");

        migrationBuilder.DropTable(
            name: "appeal_notices");

        migrationBuilder.DropTable(
            name: "audit_checkpoints");

        migrationBuilder.DropTable(
            name: "audit_entries");

        migrationBuilder.DropTable(
            name: "audit_links");

        migrationBuilder.DropTable(
            name: "audit_links_quarantine");

        migrationBuilder.DropTable(
            name: "background_jobs");

        migrationBuilder.DropTable(
            name: "case_evidence_files");

        migrationBuilder.DropTable(
            name: "chat_attachments");

        migrationBuilder.DropTable(
            name: "chat_hidden_messages");

        migrationBuilder.DropTable(
            name: "chat_members");

        migrationBuilder.DropTable(
            name: "chat_reactions");

        migrationBuilder.DropTable(
            name: "contract_notices");

        migrationBuilder.DropTable(
            name: "contract_term_changes");

        migrationBuilder.DropTable(
            name: "counterparty_contacts");

        migrationBuilder.DropTable(
            name: "deal_room_counterparties");

        migrationBuilder.DropTable(
            name: "deal_room_documents");

        migrationBuilder.DropTable(
            name: "deal_room_events");

        migrationBuilder.DropTable(
            name: "deal_room_members");

        migrationBuilder.DropTable(
            name: "deal_room_offers");

        migrationBuilder.DropTable(
            name: "destroyed_document_links");

        migrationBuilder.DropTable(
            name: "destroyed_files");

        migrationBuilder.DropTable(
            name: "destruction_act_cases");

        migrationBuilder.DropTable(
            name: "document_comments");

        migrationBuilder.DropTable(
            name: "document_counterparties");

        migrationBuilder.DropTable(
            name: "document_deadline_changes");

        migrationBuilder.DropTable(
            name: "document_deadline_notices");

        migrationBuilder.DropTable(
            name: "document_imported_signatures");

        migrationBuilder.DropTable(
            name: "document_integrity_checks");

        migrationBuilder.DropTable(
            name: "document_links");

        migrationBuilder.DropTable(
            name: "document_refusals");

        migrationBuilder.DropTable(
            name: "document_registrations");

        migrationBuilder.DropTable(
            name: "document_route_addresses");

        migrationBuilder.DropTable(
            name: "document_sent_version_counterparties");

        migrationBuilder.DropTable(
            name: "document_sent_version_invited");

        migrationBuilder.DropTable(
            name: "document_sent_version_signers");

        migrationBuilder.DropTable(
            name: "document_sent_version_tags");

        migrationBuilder.DropTable(
            name: "document_tags");

        migrationBuilder.DropTable(
            name: "document_texts");

        migrationBuilder.DropTable(
            name: "document_type_counters");

        migrationBuilder.DropTable(
            name: "document_verification_codes");

        migrationBuilder.DropTable(
            name: "document_views");

        migrationBuilder.DropTable(
            name: "external_deadline_notices");

        migrationBuilder.DropTable(
            name: "external_invitations");

        migrationBuilder.DropTable(
            name: "external_proofs");

        migrationBuilder.DropTable(
            name: "inbox_messages");

        migrationBuilder.DropTable(
            name: "installed_document_packs");

        migrationBuilder.DropTable(
            name: "legal_holds");

        migrationBuilder.DropTable(
            name: "long_term_copy_stamps");

        migrationBuilder.DropTable(
            name: "member_absences");

        migrationBuilder.DropTable(
            name: "non_working_days");

        migrationBuilder.DropTable(
            name: "notification_deliveries");

        migrationBuilder.DropTable(
            name: "outbox_messages");

        migrationBuilder.DropTable(
            name: "permission_overrides");

        migrationBuilder.DropTable(
            name: "registration_journal_counters");

        migrationBuilder.DropTable(
            name: "registration_journal_units");

        migrationBuilder.DropTable(
            name: "resolution_answers");

        migrationBuilder.DropTable(
            name: "resolution_control_changes");

        migrationBuilder.DropTable(
            name: "resolution_due_changes");

        migrationBuilder.DropTable(
            name: "resolution_notices");

        migrationBuilder.DropTable(
            name: "resolution_signatures");

        migrationBuilder.DropTable(
            name: "saved_route_signers");

        migrationBuilder.DropTable(
            name: "signed_file_originals");

        migrationBuilder.DropTable(
            name: "signed_file_reservations");

        migrationBuilder.DropTable(
            name: "signer_group_members");

        migrationBuilder.DropTable(
            name: "staff_positions");

        migrationBuilder.DropTable(
            name: "storage_reservations");

        migrationBuilder.DropTable(
            name: "storage_sweeps");

        migrationBuilder.DropTable(
            name: "webhook_deliveries");

        migrationBuilder.DropTable(
            name: "acquaintance_entries");

        migrationBuilder.DropTable(
            name: "appeals");

        migrationBuilder.DropTable(
            name: "case_evidence");

        migrationBuilder.DropTable(
            name: "chat_messages");

        migrationBuilder.DropTable(
            name: "contract_terms");

        migrationBuilder.DropTable(
            name: "deal_rooms");

        migrationBuilder.DropTable(
            name: "destroyed_documents");

        migrationBuilder.DropTable(
            name: "document_signers");

        migrationBuilder.DropTable(
            name: "document_imports");

        migrationBuilder.DropTable(
            name: "counterparties");

        migrationBuilder.DropTable(
            name: "document_sent_versions");

        migrationBuilder.DropTable(
            name: "document_invited_signers");

        migrationBuilder.DropTable(
            name: "long_term_copies");

        migrationBuilder.DropTable(
            name: "notifications");

        migrationBuilder.DropTable(
            name: "resolution_assignees");

        migrationBuilder.DropTable(
            name: "signed_files");

        migrationBuilder.DropTable(
            name: "signer_groups");

        migrationBuilder.DropTable(
            name: "webhook_subscriptions");

        migrationBuilder.DropTable(
            name: "acquaintance_rounds");

        migrationBuilder.DropTable(
            name: "appeal_topics");

        migrationBuilder.DropTable(
            name: "chats");

        migrationBuilder.DropTable(
            name: "document_signatures");

        migrationBuilder.DropTable(
            name: "resolutions");

        migrationBuilder.DropTable(
            name: "documents");

        migrationBuilder.DropTable(
            name: "case_files");

        migrationBuilder.DropTable(
            name: "document_templates");

        migrationBuilder.DropTable(
            name: "destruction_acts");

        migrationBuilder.DropTable(
            name: "organization_units");

        migrationBuilder.DropTable(
            name: "document_types");

        migrationBuilder.DropTable(
            name: "letterheads");

        migrationBuilder.DropTable(
            name: "registration_journals");

        migrationBuilder.DropTable(
            name: "saved_routes");

        migrationBuilder.DropTable(
            name: "members");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:citext", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

        migrationBuilder.DropSequence(
            name: "document_number_seq");
    }
}
