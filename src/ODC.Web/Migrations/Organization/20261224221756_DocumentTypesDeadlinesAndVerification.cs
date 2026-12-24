using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261224221756_DocumentTypesDeadlinesAndVerification : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_kind",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_versions_kind",
            table: "document_sent_versions");

        migrationBuilder.AddColumn<int>(
            name: "days_limit",
            table: "saved_route_signers",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "document_type_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "fields",
            table: "documents",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'[]'::jsonb");

        migrationBuilder.AddColumn<int>(
            name: "days_limit",
            table: "document_signers",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "due_at",
            table: "document_signers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "waiting_since",
            table: "document_signers",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "document_type_id",
            table: "document_sent_versions",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "fields",
            table: "document_sent_versions",
            type: "jsonb",
            nullable: false,
            defaultValueSql: "'[]'::jsonb");

        migrationBuilder.AddColumn<int>(
            name: "days_limit",
            table: "document_sent_version_signers",
            type: "integer",
            nullable: true);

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
                table.CheckConstraint("ck_document_links_kind", "\"kind\" IN ('Related', 'Replaces', 'AnnexTo', 'AnswerTo')");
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
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_document_types", x => x.id);
                table.CheckConstraint("ck_document_types_code", "code ~ '^[A-Za-z0-9_-]+$'");
                table.CheckConstraint("ck_document_types_code_length", "char_length(\"code\") <= 32");
                table.CheckConstraint("ck_document_types_fields", "jsonb_typeof(fields) = 'array'");
                table.CheckConstraint("ck_document_types_name", "btrim(name::text) <> ''");
                table.CheckConstraint("ck_document_types_name_length", "char_length(\"name\") <= 100");
                table.CheckConstraint("ck_document_types_number_template", "position('{n}' in number_template) > 0");
                table.ForeignKey(
                    name: "fk_document_types_saved_route_default_route_id",
                    column: x => x.default_route_id,
                    principalTable: "saved_routes",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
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

        migrationBuilder.InsertData(
            table: "document_types",
            columns: new[] { "id", "code", "default_route_id", "description", "fields", "has_own_numbers", "is_active", "is_built_in", "name", "number_template", "sort_order" },
            values: new object[,]
            {
                { new Guid("d0c70000-0000-7000-8000-000000000001"), "Order", null, null, "[]", false, true, true, "Наказ", "{yyyy}/{n}", 10 },
                { new Guid("d0c70000-0000-7000-8000-000000000002"), "Directive", null, null, "[]", false, true, true, "Розпорядження", "{yyyy}/{n}", 20 },
                { new Guid("d0c70000-0000-7000-8000-000000000003"), "Memo", null, null, "[]", false, true, true, "Службова записка", "{yyyy}/{n}", 30 },
                { new Guid("d0c70000-0000-7000-8000-000000000004"), "Application", null, null, "[]", false, true, true, "Заява", "{yyyy}/{n}", 40 },
                { new Guid("d0c70000-0000-7000-8000-000000000005"), "Report", null, null, "[]", false, true, true, "Звіт", "{yyyy}/{n}", 50 },
                { new Guid("d0c70000-0000-7000-8000-000000000006"), "Minutes", null, null, "[]", false, true, true, "Протокол", "{yyyy}/{n}", 60 },
                { new Guid("d0c70000-0000-7000-8000-000000000007"), "Contract", null, null, "[]", false, true, true, "Договір", "{yyyy}/{n}", 70 },
                { new Guid("d0c70000-0000-7000-8000-000000000008"), "Certificate", null, null, "[]", false, true, true, "Довідка", "{yyyy}/{n}", 80 },
                { new Guid("d0c70000-0000-7000-8000-000000000009"), "Regulation", null, null, "[]", false, true, true, "Положення / інструкція", "{yyyy}/{n}", 90 },
                { new Guid("d0c70000-0000-7000-8000-00000000000a"), "Letter", null, null, "[]", false, true, true, "Лист", "{yyyy}/{n}", 100 },
                { new Guid("d0c70000-0000-7000-8000-00000000000b"), "Act", null, null, "[]", false, true, true, "Акт", "{yyyy}/{n}", 110 },
                { new Guid("d0c70000-0000-7000-8000-000000000063"), "Other", null, null, "[]", false, true, true, "Інший документ", "{yyyy}/{n}", 990 }
            });

        // Every document takes the built-in type whose code is the name its kind was stored by; the types' rows are there
        // by now. Only then may the column refuse a document without a type and the kind go. The default of the fields
        // served the rows that existed: the application always names them.
        migrationBuilder.Sql(
            """
            UPDATE documents AS d SET document_type_id = t.id FROM document_types AS t WHERE t.code = d.kind;
            UPDATE document_sent_versions AS v SET document_type_id = t.id FROM document_types AS t WHERE t.code = v.kind;

            UPDATE documents SET document_type_id = 'd0c70000-0000-7000-8000-000000000063' WHERE document_type_id IS NULL;
            UPDATE document_sent_versions SET document_type_id = 'd0c70000-0000-7000-8000-000000000063' WHERE document_type_id IS NULL;

            ALTER TABLE documents ALTER COLUMN document_type_id SET NOT NULL;
            ALTER TABLE document_sent_versions ALTER COLUMN document_type_id SET NOT NULL;
            ALTER TABLE documents ALTER COLUMN fields DROP DEFAULT;
            ALTER TABLE document_sent_versions ALTER COLUMN fields DROP DEFAULT;
            """);

        migrationBuilder.DropColumn(
            name: "kind",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "kind",
            table: "document_sent_versions");

        migrationBuilder.AddCheckConstraint(
            name: "ck_saved_route_signers_days_limit",
            table: "saved_route_signers",
            sql: "days_limit BETWEEN 1 AND 365");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment', 'DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_completed_at",
            table: "documents",
            column: "completed_at");

        migrationBuilder.CreateIndex(
            name: "ix_documents_document_type_id_created_at",
            table: "documents",
            columns: new[] { "document_type_id", "created_at" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_fields",
            table: "documents",
            sql: "jsonb_typeof(fields) = 'array'");

        migrationBuilder.CreateIndex(
            name: "ix_document_signers_due_at_pending",
            table: "document_signers",
            column: "due_at",
            filter: "status = 'Pending' AND due_at IS NOT NULL");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_signers_days_limit",
            table: "document_signers",
            sql: "days_limit BETWEEN 1 AND 365");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_versions_document_type_id",
            table: "document_sent_versions",
            column: "document_type_id");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_versions_fields",
            table: "document_sent_versions",
            sql: "jsonb_typeof(fields) = 'array'");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_version_signers_days_limit",
            table: "document_sent_version_signers",
            sql: "days_limit BETWEEN 1 AND 365");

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
            name: "ix_document_links_from_id_to_id_kind",
            table: "document_links",
            columns: new[] { "from_id", "to_id", "kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_links_to_id",
            table: "document_links",
            column: "to_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_tags_sent_version_id_tag",
            table: "document_sent_version_tags",
            columns: new[] { "sent_version_id", "tag" },
            unique: true);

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
            name: "ix_document_types_code",
            table: "document_types",
            column: "code",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_types_default_route_id",
            table: "document_types",
            column: "default_route_id");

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

        migrationBuilder.AddForeignKey(
            name: "fk_document_sent_versions_document_type_document_type_id",
            table: "document_sent_versions",
            column: "document_type_id",
            principalTable: "document_types",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_document_type_document_type_id",
            table: "documents",
            column: "document_type_id",
            principalTable: "document_types",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The kinds come back from the types before the types go: the code of a type the cabinet brought, "Other" for
        // one an organization made. The notifications of the kinds this migration added cannot stay under the former check.
        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "documents",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "kind",
            table: "document_sent_versions",
            type: "character varying(32)",
            maxLength: 32,
            nullable: true);

        migrationBuilder.Sql(
            """
            UPDATE documents AS d SET kind = CASE WHEN t.code IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other') THEN t.code::text ELSE 'Other' END
            FROM document_types AS t WHERE t.id = d.document_type_id;

            UPDATE document_sent_versions AS v SET kind = CASE WHEN t.code IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other') THEN t.code::text ELSE 'Other' END
            FROM document_types AS t WHERE t.id = v.document_type_id;

            ALTER TABLE documents ALTER COLUMN kind SET NOT NULL;
            ALTER TABLE document_sent_versions ALTER COLUMN kind SET NOT NULL;

            DELETE FROM notifications WHERE kind IN ('DocumentDeadlineSoon', 'DocumentOverdue', 'DocumentOverdueForAuthor', 'DocumentDeadlineMoved');
            """);

        migrationBuilder.DropForeignKey(
            name: "fk_document_sent_versions_document_type_document_type_id",
            table: "document_sent_versions");

        migrationBuilder.DropForeignKey(
            name: "fk_documents_document_type_document_type_id",
            table: "documents");

        migrationBuilder.DropTable(
            name: "document_deadline_changes");

        migrationBuilder.DropTable(
            name: "document_deadline_notices");

        migrationBuilder.DropTable(
            name: "document_links");

        migrationBuilder.DropTable(
            name: "document_sent_version_tags");

        migrationBuilder.DropTable(
            name: "document_tags");

        migrationBuilder.DropTable(
            name: "document_type_counters");

        migrationBuilder.DropTable(
            name: "document_verification_codes");

        migrationBuilder.DropTable(
            name: "document_types");

        migrationBuilder.DropCheckConstraint(
            name: "ck_saved_route_signers_days_limit",
            table: "saved_route_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications");

        migrationBuilder.DropIndex(
            name: "ix_documents_completed_at",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_documents_document_type_id_created_at",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_fields",
            table: "documents");

        migrationBuilder.DropIndex(
            name: "ix_document_signers_due_at_pending",
            table: "document_signers");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_signers_days_limit",
            table: "document_signers");

        migrationBuilder.DropIndex(
            name: "ix_document_sent_versions_document_type_id",
            table: "document_sent_versions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_versions_fields",
            table: "document_sent_versions");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_sent_version_signers_days_limit",
            table: "document_sent_version_signers");

        migrationBuilder.DropColumn(
            name: "days_limit",
            table: "saved_route_signers");

        migrationBuilder.DropColumn(
            name: "document_type_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "fields",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "days_limit",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "due_at",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "waiting_since",
            table: "document_signers");

        migrationBuilder.DropColumn(
            name: "document_type_id",
            table: "document_sent_versions");

        migrationBuilder.DropColumn(
            name: "fields",
            table: "document_sent_versions");

        migrationBuilder.DropColumn(
            name: "days_limit",
            table: "document_sent_version_signers");

        migrationBuilder.AddCheckConstraint(
            name: "ck_notifications_kind",
            table: "notifications",
            sql: "\"kind\" IN ('NewsReply', 'DocumentToSign', 'DocumentSigned', 'DocumentRejected', 'ChatMessage', 'TicketCreated', 'TicketReply', 'TicketStatusChanged', 'TicketAssigned', 'DocumentToApprove', 'DocumentToAcknowledge', 'DocumentForInformation', 'DocumentApproved', 'DocumentComment')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_kind",
            table: "documents",
            sql: "\"kind\" IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other')");

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_sent_versions_kind",
            table: "document_sent_versions",
            sql: "\"kind\" IN ('Order', 'Directive', 'Memo', 'Application', 'Report', 'Minutes', 'Contract', 'Certificate', 'Regulation', 'Letter', 'Act', 'Other')");
    }
}
