using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ODC.Web.Migrations.Master;

/// <summary>
/// The master database: accounts and their sign-in state, the registry of organizations with memberships and
/// participations, the shared catalogs, images, the news with their discussions, requests to the support, the e-mail queue, the outbox, the operator's
/// approvals of the trust list and the platform's audit trail, append-only by a trigger (<c>audit_entries_append_only</c>):
/// a deletion only by a member of the table owner's role and only of the rows an archiving entry of the same transaction
/// covers. The application role (<c>&lt;master&gt;_app</c>) gets its privileges at every start, not here.
/// The trail's chain (<c>audit_links</c>, <c>audit_checkpoints</c>, <c>audit_links_quarantine</c>) is held the same way: a link
/// takes only the next number, and only the owner's role writes the boundary of an archive or an acceptance.
/// </summary>
public partial class _20270102152057_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:citext", ",,")
            .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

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
            name: "backup_runs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "organizations.id; no foreign key: the row outlives the organization. Null: the platform"),
                code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                requested_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account"),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                folder = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                size_bytes = table.Column<long>(type: "bigint", nullable: true),
                verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                problem = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_backup_runs", x => x.id);
                table.CheckConstraint("ck_backup_runs_outcome", "\"outcome\" IN ('Queued', 'Running', 'Succeeded', 'Failed', 'Interrupted')");
                table.CheckConstraint("ck_backup_runs_trigger", "\"trigger\" IN ('Scheduled', 'Operator', 'Administrator')");
            });

        migrationBuilder.CreateTable(
            name: "data_protection_keys",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                friendly_name = table.Column<string>(type: "text", nullable: true),
                xml = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_data_protection_keys", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "email_outbox",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                payload = table.Column<byte[]>(type: "bytea", nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false, comment: "0: codes and security notices, 1: invitations, 2: other notices (EmailPriority)."),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_error = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_email_outbox", x => x.id);
                table.CheckConstraint("ck_email_outbox_priority", "priority BETWEEN 0 AND 2");
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "identity_providers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "OpenIdConnect"),
                name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                issuer = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                client_identifier = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                secret = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                base_dn = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                mail_attribute = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                saml_sso_url = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                saml_certificates = table.Column<string>(type: "character varying(32772)", maxLength: 32772, nullable: true),
                saml_subject_attribute = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                saml_email_attribute = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_providers", x => x.id);
                table.CheckConstraint("ck_identity_providers_issuer", "(kind = 'OpenIdConnect' AND issuer LIKE 'https://%' AND base_dn IS NULL AND mail_attribute IS NULL AND saml_sso_url IS NULL AND saml_certificates IS NULL AND saml_subject_attribute IS NULL AND saml_email_attribute IS NULL) OR (kind = 'Directory' AND (issuer LIKE 'ldaps://%' OR issuer LIKE 'ldap://%') AND base_dn IS NOT NULL AND mail_attribute IS NOT NULL AND saml_sso_url IS NULL AND saml_certificates IS NULL AND saml_subject_attribute IS NULL AND saml_email_attribute IS NULL) OR (kind = 'Saml' AND base_dn IS NULL AND mail_attribute IS NULL AND saml_sso_url IS NOT NULL AND saml_sso_url LIKE 'https://%' AND saml_certificates IS NOT NULL AND saml_certificates <> '' AND (saml_subject_attribute IS NOT NULL OR saml_email_attribute IS NOT NULL))");
                table.CheckConstraint("ck_identity_providers_kind", "\"kind\" IN ('OpenIdConnect', 'Directory', 'Saml')");
                table.CheckConstraint("ck_identity_providers_mail_attribute", "\"mail_attribute\" IN ('Mail', 'UserPrincipalName')");
                table.CheckConstraint("ck_identity_providers_name_length", "char_length(\"name\") <= 64");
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
            name: "maintenance_windows",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                starts_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                announced_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ends_automatically = table.Column<bool>(type: "boolean", nullable: false),
                message_uk = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                message_en = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account. Null: the operator's command"),
                start_noted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_by_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "users.id; no foreign key: the row outlives the account. Null: the operator's command or the clock"),
                outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                is_open = table.Column<bool>(type: "boolean", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_maintenance_windows", x => x.id);
                table.CheckConstraint("ck_maintenance_windows_ended", "is_open = (ended_at IS NULL) AND is_open = (outcome IS NULL)");
                table.CheckConstraint("ck_maintenance_windows_mode", "\"mode\" IN ('ReadOnly', 'Full')");
                table.CheckConstraint("ck_maintenance_windows_outcome", "\"outcome\" IN ('Completed', 'Cancelled')");
                table.CheckConstraint("ck_maintenance_windows_times", "ends_at > starts_at AND announced_from <= starts_at");
            });

        migrationBuilder.CreateTable(
            name: "media_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                width = table.Column<int>(type: "integer", nullable: false),
                height = table.Column<int>(type: "integer", nullable: false),
                news_article_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The article (news_articles) using the image; no foreign key: the platform knows no module's table."),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_media_files", x => x.id);
                table.CheckConstraint("ck_media_files_purpose", "\"purpose\" IN ('Avatar', 'News', 'Chat')");
            });

        migrationBuilder.CreateTable(
            name: "news_categories",
            columns: table => new
            {
                id = table.Column<short>(type: "smallint", nullable: false),
                code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                sort_order = table.Column<short>(type: "smallint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_news_categories", x => x.id);
                table.CheckConstraint("ck_news_categories_code", "code ~ '^[a-z][a-z-]*$'");
                table.CheckConstraint("ck_news_categories_name", "btrim(name) <> ''");
                table.CheckConstraint("ck_news_categories_name_length", "char_length(\"name\") <= 64");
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
            name: "platform_secrets",
            columns: table => new
            {
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                value = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_platform_secrets", x => x.name);
            });

        migrationBuilder.CreateTable(
            name: "roles",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 128, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                is_system = table.Column<bool>(type: "boolean", nullable: false),
                is_leadership = table.Column<bool>(type: "boolean", nullable: false),
                normalized_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                concurrency_stamp = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_roles", x => x.id);
                table.CheckConstraint("ck_roles_name_length", "char_length(\"name\") <= 128");
            });

        migrationBuilder.CreateTable(
            name: "sign_in_guards",
            columns: table => new
            {
                key = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                failures = table.Column<int>(type: "integer", nullable: false),
                window_ends_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sign_in_guards", x => x.key);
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
            name: "telegram_bots",
            columns: table => new
            {
                bot_id = table.Column<long>(type: "bigint", nullable: false),
                next_update_id = table.Column<long>(type: "bigint", nullable: false),
                read_by = table.Column<Guid>(type: "uuid", nullable: false),
                read_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_bots", x => x.bot_id);
            });

        migrationBuilder.CreateTable(
            name: "trust_list_approvals",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                value = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                description = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                list_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_trust_list_approvals", x => x.id);
                table.CheckConstraint("ck_trust_list_approvals_kind", "\"kind\" IN ('Certificate', 'Host', 'Providers')");
            });

        migrationBuilder.CreateTable(
            name: "two_factor_redemptions",
            columns: table => new
            {
                token_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                held_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                redeemed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_two_factor_redemptions", x => x.token_id);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "unit_types",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "citext", maxLength: 128, nullable: false),
                description = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                icon = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_organization = table.Column<bool>(type: "boolean", nullable: false),
                sort_order = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_unit_types", x => x.id);
                table.CheckConstraint("ck_unit_types_code_length", "char_length(\"code\") <= 32");
                table.CheckConstraint("ck_unit_types_name_length", "char_length(\"name\") <= 128");
            });

        migrationBuilder.CreateTable(
            name: "identity_provider_domains",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                provider_id = table.Column<Guid>(type: "uuid", nullable: false),
                domain = table.Column<string>(type: "character varying(253)", maxLength: 253, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_identity_provider_domains", x => x.id);
                table.CheckConstraint("ck_identity_provider_domains_domain", "domain = lower(domain) AND domain LIKE '%_._%'");
                table.ForeignKey(
                    name: "fk_identity_provider_domains_identity_providers_provider_id",
                    column: x => x.provider_id,
                    principalTable: "identity_providers",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                last_name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                first_name = table.Column<string>(type: "citext", maxLength: 64, nullable: false),
                middle_name = table.Column<string>(type: "citext", maxLength: 64, nullable: true),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                last_sign_in_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                photo_id = table.Column<Guid>(type: "uuid", nullable: true),
                activation_failures = table.Column<int>(type: "integer", nullable: false),
                activation_paused_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                long_activation_codes = table.Column<bool>(type: "boolean", nullable: false),
                lockout_notice_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                second_factor_notice_sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                authenticator_reset_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                tax_number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                tax_number_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                normalized_user_name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email = table.Column<string>(type: "citext", maxLength: 256, nullable: true),
                normalized_email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                email_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                password_hash = table.Column<string>(type: "text", nullable: true),
                security_stamp = table.Column<string>(type: "text", nullable: true),
                concurrency_stamp = table.Column<string>(type: "text", nullable: true),
                phone_number = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                phone_number_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                two_factor_enabled = table.Column<bool>(type: "boolean", nullable: false),
                lockout_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                lockout_enabled = table.Column<bool>(type: "boolean", nullable: false),
                access_failed_count = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.CheckConstraint("ck_users_email_length", "char_length(\"email\") <= 256");
                table.CheckConstraint("ck_users_first_name_length", "char_length(\"first_name\") <= 64");
                table.CheckConstraint("ck_users_last_name_length", "char_length(\"last_name\") <= 64");
                table.CheckConstraint("ck_users_middle_name_length", "char_length(\"middle_name\") <= 64");
                table.CheckConstraint("ck_users_tax_number", "tax_number ~ '^[0-9]{10}$'");
                table.ForeignKey(
                    name: "fk_users_media_files_photo_id",
                    column: x => x.photo_id,
                    principalTable: "media_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 90);

        migrationBuilder.CreateTable(
            name: "role_claims",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                role_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                claim_value = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_role_claims", x => x.id);
                table.ForeignKey(
                    name: "fk_role_claims_roles_role_id",
                    column: x => x.role_id,
                    principalTable: "roles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "organizations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "citext", maxLength: 32, nullable: false),
                name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                short_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                database_name = table.Column<string>(type: "character varying(57)", maxLength: 57, nullable: false),
                state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                schema_version = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                migrated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                owner_password = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                app_password = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                pending_owner_password = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                pending_app_password = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                file_key = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                previous_file_key = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                file_key_changed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                root_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                root_sort_order = table.Column<int>(type: "integer", nullable: false),
                creation_step = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                requested_by = table.Column<Guid>(type: "uuid", nullable: true),
                deletion_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                deletion_failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deletion_ticket = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                delete_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_organizations", x => x.id);
                table.CheckConstraint("ck_organizations_code_length", "char_length(\"code\") <= 32");
                table.CheckConstraint("ck_organizations_creation_step", "\"creation_step\" IN ('Queued', 'Database', 'Schema', 'Structure')");
                table.CheckConstraint("ck_organizations_state", "\"state\" IN ('Creating', 'Active', 'Suspended', 'Deleting')");
                table.ForeignKey(
                    name: "fk_organizations_unit_types_root_type_id",
                    column: x => x.root_type_id,
                    principalTable: "unit_types",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "activation_challenges",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                email_hash = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                source = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                protected_code = table.Column<byte[]>(type: "bytea", maxLength: 512, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                for_other_browser = table.Column<bool>(type: "boolean", nullable: false),
                failed_attempts = table.Column<int>(type: "integer", nullable: false),
                verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                code_ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                verified_browser = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_activation_challenges", x => x.id);
                table.ForeignKey(
                    name: "fk_activation_challenges_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "news_articles",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                slug = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                title = table.Column<string>(type: "citext", maxLength: 200, nullable: false),
                summary = table.Column<string>(type: "citext", maxLength: 500, nullable: false),
                body = table.Column<string>(type: "character varying(200000)", maxLength: 200000, nullable: false),
                body_format = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                allow_comments = table.Column<bool>(type: "boolean", nullable: false),
                category_id = table.Column<short>(type: "smallint", nullable: false),
                cover_image_url = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                is_pinned = table.Column<bool>(type: "boolean", nullable: false),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_news_articles", x => x.id);
                table.CheckConstraint("ck_news_articles_body_format", "\"body_format\" IN ('Markdown', 'Html')");
                table.CheckConstraint("ck_news_articles_summary_length", "char_length(\"summary\") <= 500");
                table.CheckConstraint("ck_news_articles_title_length", "char_length(\"title\") <= 200");
                table.ForeignKey(
                    name: "fk_news_articles_news_categories_category_id",
                    column: x => x.category_id,
                    principalTable: "news_categories",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_news_articles_users_author_id",
                    column: x => x.author_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "notification_digests",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                last_run_on = table.Column<DateOnly>(type: "date", nullable: true),
                claimed_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_digest_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_digests", x => x.user_id);
                table.ForeignKey(
                    name: "fk_notification_digests_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "notification_emails",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key."),
                queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_emails", x => x.id);
                table.ForeignKey(
                    name: "fk_notification_emails_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "notification_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The item in the organization's database (a document, a chat) or a request, a news article of the master; no foreign key."),
                sent_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_messages", x => x.id);
                table.CheckConstraint("ck_notification_messages_channel", "\"channel\" IN ('Email', 'Push', 'Telegram')");
                table.ForeignKey(
                    name: "fk_notification_messages_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "notification_preferences",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                email = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                push = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                telegram = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_preferences", x => new { x.user_id, x.category });
                table.CheckConstraint("ck_notification_preferences_category", "\"category\" IN ('DocumentsAction', 'DocumentsProgress', 'Chats', 'News', 'Requests', 'Exchange', 'Deals')");
                table.CheckConstraint("ck_notification_preferences_email", "\"email\" IN ('Off', 'Immediately', 'Digest')");
                table.CheckConstraint("ck_notification_preferences_push", "\"push\" IN ('Off', 'Immediately', 'Digest')");
                table.CheckConstraint("ck_notification_preferences_push_at_once", "push <> 'Digest'");
                table.CheckConstraint("ck_notification_preferences_telegram", "\"telegram\" IN ('Off', 'Immediately', 'Digest')");
                table.CheckConstraint("ck_notification_preferences_telegram_at_once", "telegram <> 'Digest'");
                table.ForeignKey(
                    name: "fk_notification_preferences_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "notification_settings",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                email_enabled = table.Column<bool>(type: "boolean", nullable: false),
                digest_hour = table.Column<int>(type: "integer", nullable: false),
                revision = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_notification_settings", x => x.user_id);
                table.CheckConstraint("ck_notification_settings_digest_hour", "digest_hour BETWEEN 0 AND 23");
                table.ForeignKey(
                    name: "fk_notification_settings_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "passkeys",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                credential_id = table.Column<byte[]>(type: "bytea", maxLength: 1023, nullable: false),
                public_key = table.Column<byte[]>(type: "bytea", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                sign_count = table.Column<long>(type: "bigint", nullable: false),
                transports = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                is_backup_eligible = table.Column<bool>(type: "boolean", nullable: false),
                is_backed_up = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_passkeys", x => x.id);
                table.ForeignKey(
                    name: "fk_passkeys_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "push_subscriptions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                endpoint = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                p256dh = table.Column<string>(type: "character varying(87)", maxLength: 87, nullable: false),
                auth = table.Column<string>(type: "character varying(22)", maxLength: 22, nullable: false),
                browser = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_success_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                failures = table.Column<int>(type: "integer", nullable: false),
                failed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_push_subscriptions", x => x.id);
                table.CheckConstraint("ck_push_subscriptions_failures", "failures >= 0");
                table.ForeignKey(
                    name: "fk_push_subscriptions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "refresh_token_families",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                protected_key = table.Column<byte[]>(type: "bytea", maxLength: 512, nullable: false),
                generation = table.Column<int>(type: "integer", nullable: false),
                rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                security_stamp = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                authentication_method = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                is_persistent = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ip_address = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                user_agent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                device_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                anomaly_reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                bound_key = table.Column<byte[]>(type: "bytea", maxLength: 600, nullable: true),
                bound_algorithm = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                bound_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                binding_confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_refresh_token_families", x => x.id);
                table.CheckConstraint("ck_refresh_token_families_binding", "(bound_key IS NULL) = (bound_algorithm IS NULL) AND (bound_key IS NULL) = (bound_at IS NULL) AND (binding_confirmed_at IS NULL OR bound_key IS NOT NULL)");
                table.CheckConstraint("ck_refresh_token_families_bound_algorithm", "\"bound_algorithm\" IN ('Es256', 'Rs256')");
                table.ForeignKey(
                    name: "fk_refresh_token_families_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:fillfactor", 85);

        migrationBuilder.CreateTable(
            name: "tax_number_confirmations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                statement = table.Column<byte[]>(type: "bytea", nullable: false),
                signature = table.Column<byte[]>(type: "bytea", nullable: false),
                statement_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                certificate_issuer = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: false),
                certificate_serial_number = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tax_number_confirmations", x => x.id);
                table.ForeignKey(
                    name: "fk_tax_number_confirmations_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "telegram_link_codes",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                code_hash = table.Column<string>(type: "character varying(43)", maxLength: 43, nullable: false),
                stamp_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_link_codes", x => x.user_id);
                table.ForeignKey(
                    name: "fk_telegram_link_codes_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "telegram_links",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                chat_id = table.Column<long>(type: "bigint", nullable: false),
                linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_telegram_links", x => x.user_id);
                table.ForeignKey(
                    name: "fk_telegram_links_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "tickets",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                number = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                priority = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                subject = table.Column<string>(type: "citext", maxLength: 200, nullable: false),
                assignee_id = table.Column<Guid>(type: "uuid", nullable: true),
                last_activity_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tickets", x => x.id);
                table.CheckConstraint("ck_tickets_category", "\"category\" IN ('Bug', 'Suggestion', 'Question', 'Access', 'Other')");
                table.CheckConstraint("ck_tickets_priority", "\"priority\" IN ('Low', 'Normal', 'High', 'Critical')");
                table.CheckConstraint("ck_tickets_status", "\"status\" IN ('New', 'InProgress', 'WaitingForAuthor', 'Resolved', 'Closed')");
                table.CheckConstraint("ck_tickets_subject_length", "char_length(\"subject\") <= 200");
                table.ForeignKey(
                    name: "fk_tickets_users_assignee_id",
                    column: x => x.assignee_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "fk_tickets_users_author_id",
                    column: x => x.author_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "user_claims",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                claim_type = table.Column<string>(type: "text", nullable: true),
                claim_value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_claims", x => x.id);
                table.ForeignKey(
                    name: "fk_user_claims_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_logins",
            columns: table => new
            {
                login_provider = table.Column<string>(type: "text", nullable: false),
                provider_key = table.Column<string>(type: "text", nullable: false),
                provider_display_name = table.Column<string>(type: "text", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_logins", x => new { x.login_provider, x.provider_key });
                table.ForeignKey(
                    name: "fk_user_logins_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_palettes",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                theme = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                accent = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                background = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                surface = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                text_color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_palettes", x => new { x.user_id, x.theme });
                table.CheckConstraint("ck_user_palettes_accent", "accent ~ '^#[0-9a-f]{6}$'");
                table.CheckConstraint("ck_user_palettes_background", "background ~ '^#[0-9a-f]{6}$'");
                table.CheckConstraint("ck_user_palettes_surface", "surface ~ '^#[0-9a-f]{6}$'");
                table.CheckConstraint("ck_user_palettes_text_color", "text_color ~ '^#[0-9a-f]{6}$'");
                table.CheckConstraint("ck_user_palettes_theme", "\"theme\" IN ('Light', 'Dark')");
                table.ForeignKey(
                    name: "fk_user_palettes_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_tokens",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                login_provider = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                value = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_tokens", x => new { x.user_id, x.login_provider, x.name });
                table.ForeignKey(
                    name: "fk_user_tokens_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "api_keys",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                secret_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                scopes = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                last_used_address = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                end_reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_api_keys", x => x.id);
                table.CheckConstraint("ck_api_keys_end", "(ended_at IS NULL) = (end_reason IS NULL)");
                table.CheckConstraint("ck_api_keys_end_reason", "\"end_reason\" IN ('Revoked', 'RevokedByAdministrator', 'Expired', 'AccountChanged', 'Restored')");
                table.CheckConstraint("ck_api_keys_expires_at", "expires_at > created_at");
                table.CheckConstraint("ck_api_keys_secret_hash", "octet_length(secret_hash) = 32");
                table.ForeignKey(
                    name: "fk_api_keys_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_api_keys_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "member_repairs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "Null: every organization of the account"),
                revision = table.Column<long>(type: "bigint", nullable: false),
                attempts = table.Column<int>(type: "integer", nullable: false),
                next_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                leased_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_member_repairs", x => x.id);
                table.ForeignKey(
                    name: "fk_member_repairs_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_member_repairs_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("Npgsql:StorageParameter:autovacuum_analyze_scale_factor", 0.02)
            .Annotation("Npgsql:StorageParameter:autovacuum_vacuum_scale_factor", 0.02);

        migrationBuilder.CreateTable(
            name: "memberships",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_memberships", x => new { x.user_id, x.organization_id });
                table.ForeignKey(
                    name: "fk_memberships_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_memberships_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "participations",
            columns: table => new
            {
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                admitted = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_participations", x => new { x.user_id, x.organization_id });
                table.ForeignKey(
                    name: "fk_participations_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_participations_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "provisioned_accounts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                connection_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "scim_connections.id, no foreign key: another module's table"),
                connection_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id of the organization's database, no foreign key"),
                role_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "roles.id, no foreign key: the mark outlives the role"),
                external_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_provisioned_accounts", x => x.id);
                table.ForeignKey(
                    name: "fk_provisioned_accounts_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_provisioned_accounts_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "scim_connections",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                organization_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                organization_unit_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "organization_units.id of the organization's database, no foreign key"),
                role_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "roles.id, no foreign key: a role that is gone stops the connection from creating people"),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                last_used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_scim_connections", x => x.id);
                table.CheckConstraint("ck_scim_connections_token_hash", "octet_length(token_hash) = 32");
                table.ForeignKey(
                    name: "fk_scim_connections_organizations_organization_id",
                    column: x => x.organization_id,
                    principalTable: "organizations",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_scim_connections_users_created_by_id",
                    column: x => x.created_by_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "news_comments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                article_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                parent_id = table.Column<Guid>(type: "uuid", nullable: true),
                root_id = table.Column<Guid>(type: "uuid", nullable: false),
                depth = table.Column<int>(type: "integer", nullable: false),
                body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                edited_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                is_deleted = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_news_comments", x => x.id);
                table.CheckConstraint("ck_news_comments_depth", "depth BETWEEN 0 AND 50 AND (parent_id IS NULL) = (depth = 0)");
                table.ForeignKey(
                    name: "fk_news_comments_news_articles_article_id",
                    column: x => x.article_id,
                    principalTable: "news_articles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_news_comments_news_comments_parent_id",
                    column: x => x.parent_id,
                    principalTable: "news_comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_news_comments_users_author_id",
                    column: x => x.author_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "news_views",
            columns: table => new
            {
                article_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                viewed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_news_views", x => new { x.article_id, x.user_id });
                table.ForeignKey(
                    name: "fk_news_views_news_articles_article_id",
                    column: x => x.article_id,
                    principalTable: "news_articles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_news_views_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ticket_messages",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                author_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                body = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_ticket_messages", x => x.id);
                table.UniqueConstraint("ak_ticket_messages_id_ticket_id", x => new { x.id, x.ticket_id });
                table.CheckConstraint("ck_ticket_messages_kind", "\"kind\" IN ('Comment', 'StatusChanged', 'Assigned')");
                table.CheckConstraint("ck_ticket_messages_status", "\"status\" IN ('New', 'InProgress', 'WaitingForAuthor', 'Resolved', 'Closed')");
                table.ForeignKey(
                    name: "fk_ticket_messages_tickets_ticket_id",
                    column: x => x.ticket_id,
                    principalTable: "tickets",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_ticket_messages_users_author_id",
                    column: x => x.author_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "news_reactions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                article_id = table.Column<Guid>(type: "uuid", nullable: false),
                comment_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                reacted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_news_reactions", x => x.id);
                table.CheckConstraint("ck_news_reactions_kind", "\"kind\" IN ('Like', 'Dislike', 'Love', 'Clap', 'Celebrate', 'Laugh', 'Wow', 'Thinking', 'Sad', 'Angry')");
                table.ForeignKey(
                    name: "fk_news_reactions_news_articles_article_id",
                    column: x => x.article_id,
                    principalTable: "news_articles",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_news_reactions_news_comments_comment_id",
                    column: x => x.comment_id,
                    principalTable: "news_comments",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_news_reactions_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ticket_attachments",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                message_id = table.Column<Guid>(type: "uuid", nullable: false),
                ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                position = table.Column<int>(type: "integer", nullable: false),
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
                table.PrimaryKey("pk_ticket_attachments", x => x.id);
                table.ForeignKey(
                    name: "fk_ticket_attachments_ticket_messages_message_id_ticket_id",
                    columns: x => new { x.message_id, x.ticket_id },
                    principalTable: "ticket_messages",
                    principalColumns: new[] { "id", "ticket_id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.InsertData(
            table: "news_categories",
            columns: new[] { "id", "code", "name", "sort_order" },
            values: new object[,]
            {
                { (short)1, "feature", "Нові можливості", (short)1 },
                { (short)2, "maintenance", "Технічні роботи", (short)2 },
                { (short)3, "guide", "Інструкції", (short)3 },
                { (short)4, "security", "Безпека", (short)4 },
                { (short)5, "legislation", "Законодавство", (short)5 },
                { (short)6, "announcement", "Оголошення", (short)6 }
            });

        migrationBuilder.CreateIndex(
            name: "ix_activation_challenges_created_at",
            table: "activation_challenges",
            column: "created_at");

        migrationBuilder.CreateIndex(
            name: "ix_activation_challenges_email_hash_created_at",
            table: "activation_challenges",
            columns: new[] { "email_hash", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_activation_challenges_user_id",
            table: "activation_challenges",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_ended_at",
            table: "api_keys",
            column: "ended_at",
            filter: "ended_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_organization_id_created_at",
            table: "api_keys",
            columns: new[] { "organization_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_api_keys_user_id_created_at",
            table: "api_keys",
            columns: new[] { "user_id", "created_at" });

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
            name: "ix_backup_runs_organization_id_started_at",
            table: "backup_runs",
            columns: new[] { "organization_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_backup_runs_queued",
            table: "backup_runs",
            column: "organization_id",
            unique: true,
            filter: "outcome = 'Queued'")
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_backup_runs_started_at_id",
            table: "backup_runs",
            columns: new[] { "started_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_email_outbox_failed_at_next_attempt_at",
            table: "email_outbox",
            columns: new[] { "failed_at", "next_attempt_at" });

        migrationBuilder.CreateIndex(
            name: "ix_identity_provider_domains_domain",
            table: "identity_provider_domains",
            column: "domain",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_identity_provider_domains_provider_id",
            table: "identity_provider_domains",
            column: "provider_id");

        migrationBuilder.CreateIndex(
            name: "ix_identity_providers_name",
            table: "identity_providers",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_inbox_messages_processed_at",
            table: "inbox_messages",
            column: "processed_at");

        migrationBuilder.CreateIndex(
            name: "ix_maintenance_windows_open",
            table: "maintenance_windows",
            column: "is_open",
            unique: true,
            filter: "is_open");

        migrationBuilder.CreateIndex(
            name: "ix_maintenance_windows_starts_at_id",
            table: "maintenance_windows",
            columns: new[] { "starts_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_media_files_news_article_id",
            table: "media_files",
            column: "news_article_id");

        migrationBuilder.CreateIndex(
            name: "ix_media_files_purpose_created_at",
            table: "media_files",
            columns: new[] { "purpose", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_next_attempt_at",
            table: "member_repairs",
            column: "next_attempt_at");

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_organization_id",
            table: "member_repairs",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_member_repairs_user_id_organization_id",
            table: "member_repairs",
            columns: new[] { "user_id", "organization_id" },
            unique: true)
            .Annotation("Npgsql:NullsDistinct", false);

        migrationBuilder.CreateIndex(
            name: "ix_memberships_organization_id",
            table: "memberships",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_articles_author_id",
            table: "news_articles",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_articles_category_id",
            table: "news_articles",
            column: "category_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_articles_is_pinned_published_at",
            table: "news_articles",
            columns: new[] { "is_pinned", "published_at" });

        migrationBuilder.CreateIndex(
            name: "ix_news_articles_slug",
            table: "news_articles",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_news_categories_code",
            table: "news_categories",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_news_categories_name",
            table: "news_categories",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_news_comments_article_id_parent_id_created_at",
            table: "news_comments",
            columns: new[] { "article_id", "parent_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_news_comments_article_id_root_id_created_at_id",
            table: "news_comments",
            columns: new[] { "article_id", "root_id", "created_at", "id" });

        migrationBuilder.CreateIndex(
            name: "ix_news_comments_author_id",
            table: "news_comments",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_comments_parent_id",
            table: "news_comments",
            column: "parent_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_reactions_article_id",
            table: "news_reactions",
            column: "article_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_reactions_article_reader",
            table: "news_reactions",
            columns: new[] { "article_id", "user_id" },
            unique: true,
            filter: "comment_id IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_news_reactions_comment_reader",
            table: "news_reactions",
            columns: new[] { "comment_id", "user_id" },
            unique: true,
            filter: "comment_id IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_news_reactions_user_id",
            table: "news_reactions",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_news_views_user_id",
            table: "news_views",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_notification_emails_queued_at",
            table: "notification_emails",
            column: "queued_at");

        migrationBuilder.CreateIndex(
            name: "ix_notification_emails_user_id_queued_at",
            table: "notification_emails",
            columns: new[] { "user_id", "queued_at" });

        migrationBuilder.CreateIndex(
            name: "ix_notification_messages_sent_at",
            table: "notification_messages",
            column: "sent_at");

        migrationBuilder.CreateIndex(
            name: "ix_notification_messages_user_id_channel_sent_at",
            table: "notification_messages",
            columns: new[] { "user_id", "channel", "sent_at" });

        migrationBuilder.CreateIndex(
            name: "ix_organizations_code",
            table: "organizations",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_organizations_database_name",
            table: "organizations",
            column: "database_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_organizations_root_type_id",
            table: "organizations",
            column: "root_type_id");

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
            name: "ix_participations_organization_id",
            table: "participations",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_passkeys_credential_id",
            table: "passkeys",
            column: "credential_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_passkeys_user_id",
            table: "passkeys",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_connection_id_external_id",
            table: "provisioned_accounts",
            columns: new[] { "connection_id", "external_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_organization_id",
            table: "provisioned_accounts",
            column: "organization_id");

        migrationBuilder.CreateIndex(
            name: "ix_provisioned_accounts_user_id",
            table: "provisioned_accounts",
            column: "user_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_subscriptions_endpoint",
            table: "push_subscriptions",
            column: "endpoint",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_push_subscriptions_user_id_created_at",
            table: "push_subscriptions",
            columns: new[] { "user_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_refresh_token_families_user_id",
            table: "refresh_token_families",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_role_claims_role_id_claim_type_claim_value",
            table: "role_claims",
            columns: new[] { "role_id", "claim_type", "claim_value" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_roles_code",
            table: "roles",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_roles_normalized_name",
            table: "roles",
            column: "normalized_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_scim_connections_created_by_id",
            table: "scim_connections",
            column: "created_by_id");

        migrationBuilder.CreateIndex(
            name: "ix_scim_connections_organization_id_created_at",
            table: "scim_connections",
            columns: new[] { "organization_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_sign_in_guards_window_ends_at",
            table: "sign_in_guards",
            column: "window_ends_at");

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_area_owner_id",
            table: "storage_reservations",
            columns: new[] { "area", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_storage_reservations_expires_at",
            table: "storage_reservations",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_tax_number_confirmations_statement_hash",
            table: "tax_number_confirmations",
            column: "statement_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_tax_number_confirmations_user_id",
            table: "tax_number_confirmations",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_telegram_link_codes_code_hash",
            table: "telegram_link_codes",
            column: "code_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_telegram_links_chat_id",
            table: "telegram_links",
            column: "chat_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_ticket_attachments_message_id_ticket_id",
            table: "ticket_attachments",
            columns: new[] { "message_id", "ticket_id" });

        migrationBuilder.CreateIndex(
            name: "ix_ticket_attachments_ticket_id",
            table: "ticket_attachments",
            column: "ticket_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_messages_author_id",
            table: "ticket_messages",
            column: "author_id");

        migrationBuilder.CreateIndex(
            name: "ix_ticket_messages_ticket_id_created_at",
            table: "ticket_messages",
            columns: new[] { "ticket_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_tickets_assignee_id",
            table: "tickets",
            column: "assignee_id");

        migrationBuilder.CreateIndex(
            name: "ix_tickets_author_id_last_activity_at",
            table: "tickets",
            columns: new[] { "author_id", "last_activity_at" });

        migrationBuilder.CreateIndex(
            name: "ix_tickets_number",
            table: "tickets",
            column: "number",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_tickets_status_last_activity_at",
            table: "tickets",
            columns: new[] { "status", "last_activity_at" });

        migrationBuilder.CreateIndex(
            name: "ix_trust_list_approvals_kind_value",
            table: "trust_list_approvals",
            columns: new[] { "kind", "value" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_two_factor_redemptions_expires_at",
            table: "two_factor_redemptions",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_unit_types_code",
            table: "unit_types",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_unit_types_name",
            table: "unit_types",
            column: "name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_claims_user_id",
            table: "user_claims",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_user_logins_user_id",
            table: "user_logins",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_confirmed_tax_number",
            table: "users",
            column: "tax_number",
            unique: true,
            filter: "tax_number_confirmed_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_users_last_name_first_name",
            table: "users",
            columns: new[] { "last_name", "first_name" });

        migrationBuilder.CreateIndex(
            name: "ix_users_normalized_email",
            table: "users",
            column: "normalized_email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_normalized_user_name",
            table: "users",
            column: "normalized_user_name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_photo_id",
            table: "users",
            column: "photo_id");

        migrationBuilder.CreateIndex(
            name: "ix_users_tax_number",
            table: "users",
            column: "tax_number");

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
            name: "activation_challenges");

        migrationBuilder.DropTable(
            name: "api_keys");

        migrationBuilder.DropTable(
            name: "audit_checkpoints");

        migrationBuilder.DropTable(
            name: "audit_entries");

        migrationBuilder.DropTable(
            name: "audit_links");

        migrationBuilder.DropTable(
            name: "audit_links_quarantine");

        migrationBuilder.DropTable(
            name: "backup_runs");

        migrationBuilder.DropTable(
            name: "data_protection_keys");

        migrationBuilder.DropTable(
            name: "email_outbox");

        migrationBuilder.DropTable(
            name: "identity_provider_domains");

        migrationBuilder.DropTable(
            name: "inbox_messages");

        migrationBuilder.DropTable(
            name: "maintenance_windows");

        migrationBuilder.DropTable(
            name: "member_repairs");

        migrationBuilder.DropTable(
            name: "memberships");

        migrationBuilder.DropTable(
            name: "news_reactions");

        migrationBuilder.DropTable(
            name: "news_views");

        migrationBuilder.DropTable(
            name: "notification_digests");

        migrationBuilder.DropTable(
            name: "notification_emails");

        migrationBuilder.DropTable(
            name: "notification_messages");

        migrationBuilder.DropTable(
            name: "notification_preferences");

        migrationBuilder.DropTable(
            name: "notification_settings");

        migrationBuilder.DropTable(
            name: "outbox_messages");

        migrationBuilder.DropTable(
            name: "participations");

        migrationBuilder.DropTable(
            name: "passkeys");

        migrationBuilder.DropTable(
            name: "platform_secrets");

        migrationBuilder.DropTable(
            name: "provisioned_accounts");

        migrationBuilder.DropTable(
            name: "push_subscriptions");

        migrationBuilder.DropTable(
            name: "refresh_token_families");

        migrationBuilder.DropTable(
            name: "role_claims");

        migrationBuilder.DropTable(
            name: "scim_connections");

        migrationBuilder.DropTable(
            name: "sign_in_guards");

        migrationBuilder.DropTable(
            name: "storage_reservations");

        migrationBuilder.DropTable(
            name: "storage_sweeps");

        migrationBuilder.DropTable(
            name: "tax_number_confirmations");

        migrationBuilder.DropTable(
            name: "telegram_bots");

        migrationBuilder.DropTable(
            name: "telegram_link_codes");

        migrationBuilder.DropTable(
            name: "telegram_links");

        migrationBuilder.DropTable(
            name: "ticket_attachments");

        migrationBuilder.DropTable(
            name: "trust_list_approvals");

        migrationBuilder.DropTable(
            name: "two_factor_redemptions");

        migrationBuilder.DropTable(
            name: "user_claims");

        migrationBuilder.DropTable(
            name: "user_logins");

        migrationBuilder.DropTable(
            name: "user_palettes");

        migrationBuilder.DropTable(
            name: "user_tokens");

        migrationBuilder.DropTable(
            name: "identity_providers");

        migrationBuilder.DropTable(
            name: "news_comments");

        migrationBuilder.DropTable(
            name: "roles");

        migrationBuilder.DropTable(
            name: "organizations");

        migrationBuilder.DropTable(
            name: "ticket_messages");

        migrationBuilder.DropTable(
            name: "news_articles");

        migrationBuilder.DropTable(
            name: "unit_types");

        migrationBuilder.DropTable(
            name: "tickets");

        migrationBuilder.DropTable(
            name: "news_categories");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropTable(
            name: "media_files");

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:citext", ",,")
            .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");
    }
}
