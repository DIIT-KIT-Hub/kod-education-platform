using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261225000849_CounterpartiesAnnexesAndChannels : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_deliveries_channel",
            table: "notification_deliveries");

        migrationBuilder.AddColumn<int>(
            name: "annex_count",
            table: "documents",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<Guid>(
            name: "package_id",
            table: "documents",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "package_order",
            table: "documents",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "waits_for_package",
            table: "documents",
            type: "boolean",
            nullable: false,
            defaultValue: false);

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

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_deliveries_channel",
            table: "notification_deliveries",
            sql: "\"channel\" IN ('Email', 'Push', 'Telegram')");

        migrationBuilder.CreateIndex(
            name: "ix_documents_package_id_package_order",
            table: "documents",
            columns: new[] { "package_id", "package_order" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_documents_package",
            table: "documents",
            sql: "(package_id IS NULL) = (package_order IS NULL) AND package_id <> id AND package_order >= 1 AND annex_count BETWEEN 0 AND 20 AND (package_id IS NULL OR annex_count = 0)");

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
            name: "ix_document_counterparties_counterparty_id",
            table: "document_counterparties",
            column: "counterparty_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_counterparties_document_id_counterparty_id",
            table: "document_counterparties",
            columns: new[] { "document_id", "counterparty_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_counterparties_counterparty_id",
            table: "document_sent_version_counterparties",
            column: "counterparty_id");

        migrationBuilder.CreateIndex(
            name: "ix_document_sent_version_counterparties_sent_version_id_counte",
            table: "document_sent_version_counterparties",
            columns: new[] { "sent_version_id", "counterparty_id" },
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "fk_documents_documents_package_id",
            table: "documents",
            column: "package_id",
            principalTable: "documents",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_documents_documents_package_id",
            table: "documents");

        migrationBuilder.DropTable(
            name: "counterparty_contacts");

        migrationBuilder.DropTable(
            name: "document_counterparties");

        migrationBuilder.DropTable(
            name: "document_sent_version_counterparties");

        migrationBuilder.DropTable(
            name: "counterparties");

        migrationBuilder.DropCheckConstraint(
            name: "ck_notification_deliveries_channel",
            table: "notification_deliveries");

        migrationBuilder.DropIndex(
            name: "ix_documents_package_id_package_order",
            table: "documents");

        migrationBuilder.DropCheckConstraint(
            name: "ck_documents_package",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "annex_count",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "package_id",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "package_order",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "waits_for_package",
            table: "documents");

        // The deliveries planned for the channels this version added have no place under the former check.
        migrationBuilder.Sql(
            """
            DELETE FROM notification_deliveries WHERE channel <> 'Email';
            """);

        migrationBuilder.AddCheckConstraint(
            name: "ck_notification_deliveries_channel",
            table: "notification_deliveries",
            sql: "\"channel\" IN ('Email')");
    }
}
