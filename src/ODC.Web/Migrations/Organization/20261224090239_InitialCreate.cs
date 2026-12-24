using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <summary>
/// An organization's database: its structure and members, documents with their signatures and saved routes, chats, notifications,
/// the outbox and its audit trail, append-only by a trigger (<c>audit_entries_append_only</c>): a deletion only by a
/// member of the table owner's role (<c>&lt;database&gt;_owner</c>) and only of the rows an archiving entry of the same
/// transaction covers.
/// The trail's chain (<c>audit_links</c>, <c>audit_checkpoints</c>, <c>audit_links_quarantine</c>) is held the same way: a link
/// takes only the next number, and only the owner's role writes the boundary of an archive or an acceptance.
/// </summary>
public partial class _20261224090239_InitialCreate : Migration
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
            name: "organization_units",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 256, nullable: false),
                short_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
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
                table.CheckConstraint("ck_notifications_kind", "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned')");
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
                signing_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signature_format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signature_level = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_routes", x => x.id);
                table.CheckConstraint("ck_saved_routes_name_length", "char_length(\"name\") <= 100");
                table.CheckConstraint("ck_saved_routes_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_saved_routes_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_saved_routes_signing_mode", "\"signing_mode\" IN ('Parallel', 'Sequential')");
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
            name: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                registration_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                description = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signing_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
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
                table.CheckConstraint("ck_documents_archived_from", "\"archived_from\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived')");
                table.CheckConstraint("ck_documents_kind", "\"kind\" IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other')");
                table.CheckConstraint("ck_documents_signature_format", "\"signature_format\" IN ('CAdES', 'XAdES', 'PAdES', 'AsicS', 'AsicE')");
                table.CheckConstraint("ck_documents_signature_packaging", "\"signature_packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_documents_signing_mode", "\"signing_mode\" IN ('Parallel', 'Sequential')");
                table.CheckConstraint("ck_documents_status", "\"status\" IN ('Draft', 'InSigning', 'Signed', 'Rejected', 'Archived')");
                table.ForeignKey(
                    name: "fk_documents_members_author_id",
                    column: x => x.author_id,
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
            name: "saved_route_signers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The signer's account; no foreign key: a person of another organization may have no copy in members yet."),
                order = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_saved_route_signers", x => x.id);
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
            name: "annulled_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                check = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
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
                table.CheckConstraint("ck_annulled_signatures_packaging", "\"packaging\" IN ('Detached', 'Enveloped')");
                table.CheckConstraint("ck_annulled_signatures_reason", "\"reason\" IN ('FileReplaced', 'RouteChanged', 'FormatChanged')");
                table.ForeignKey(
                    name: "fk_annulled_signatures_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_annulled_signatures_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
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
            name: "document_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                base_signature_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                packaging = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                level = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                key_media = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                check = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                signed_file_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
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
                table.CheckConstraint("ck_document_signatures_packaging", "\"packaging\" IN ('Detached', 'Enveloped')");
                table.ForeignKey(
                    name: "fk_document_signatures_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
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
                order = table.Column<int>(type: "integer", nullable: false),
                admitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                comment = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_signers", x => x.id);
                table.CheckConstraint("ck_document_signers_status", "\"status\" IN ('Pending', 'Signed', 'Rejected')");
                table.ForeignKey(
                    name: "fk_document_signers_documents_document_id",
                    column: x => x.document_id,
                    principalTable: "documents",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_document_signers_members_user_id",
                    column: x => x.user_id,
                    principalTable: "members",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_document_id",
            table: "annulled_signatures",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_annulled_signatures_user_id",
            table: "annulled_signatures",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_audit_checkpoints_sequence",
            table: "audit_checkpoints",
            column: "sequence");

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
            name: "ix_chats_direct_key",
            table: "chats",
            column: "direct_key",
            unique: true,
            filter: "direct_key IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_document_id",
            table: "document_refusals",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_refusals_user_id",
            table: "document_refusals",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_document_id",
            table: "document_signatures",
            column: "document_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signatures_user_id",
            table: "document_signatures",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_document_id_order",
            table: "document_signers",
            columns: new[] { "document_id", "order" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_user_id_status",
            table: "document_signers",
            columns: new[] { "user_id", "status" });

        migrationBuilder.CreateIndex(
            name: "ix_documents_author_id",
            table: "documents",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_documents_organization_unit_id",
            table: "documents",
            column: "organization_unit_id");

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
            name: "ix_documents_title_trgm",
            table: "documents",
            column: "title")
            .Annotation("Npgsql:IndexMethod", "gin")
            .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_inbox_messages_processed_at",
            table: "inbox_messages",
            column: "processed_at");

        migrationBuilder.CreateIndex(
            name: "ix_members_email",
            table: "members",
            column: "email");

        migrationBuilder.CreateIndex(
            name: "ix_members_last_name_first_name",
            table: "members",
            columns: new[] { "last_name", "first_name" });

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
            name: "ix_saved_route_signers_route_id_order",
            table: "saved_route_signers",
            columns: new[] { "route_id", "order" },
            unique: true);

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
            name: "annulled_signatures");

        migrationBuilder.DropTable(
            name: "audit_checkpoints");

        migrationBuilder.DropTable(
            name: "audit_entries");

        migrationBuilder.DropTable(
            name: "audit_links");

        migrationBuilder.DropTable(
            name: "audit_links_quarantine");

        migrationBuilder.DropTable(
            name: "chat_attachments");

        migrationBuilder.DropTable(
            name: "chat_hidden_messages");

        migrationBuilder.DropTable(
            name: "chat_members");

        migrationBuilder.DropTable(
            name: "chat_reactions");

        migrationBuilder.DropTable(
            name: "document_refusals");

        migrationBuilder.DropTable(
            name: "document_signatures");

        migrationBuilder.DropTable(
            name: "document_signers");

        migrationBuilder.DropTable(
            name: "inbox_messages");

        migrationBuilder.DropTable(
            name: "notifications");

        migrationBuilder.DropTable(
            name: "outbox_messages");

        migrationBuilder.DropTable(
            name: "permission_overrides");

        migrationBuilder.DropTable(
            name: "saved_route_signers");

        migrationBuilder.DropTable(
            name: "signed_file_originals");

        migrationBuilder.DropTable(
            name: "signed_file_reservations");

        migrationBuilder.DropTable(
            name: "staff_positions");

        migrationBuilder.DropTable(
            name: "storage_reservations");

        migrationBuilder.DropTable(
            name: "chat_messages");

        migrationBuilder.DropTable(
            name: "documents");

        migrationBuilder.DropTable(
            name: "saved_routes");

        migrationBuilder.DropTable(
            name: "signed_files");

        migrationBuilder.DropTable(
            name: "chats");

        migrationBuilder.DropTable(
            name: "organization_units");

        migrationBuilder.DropTable(
            name: "members");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:citext", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

        migrationBuilder.DropSequence(
            name: "document_number_seq");
    }
}
