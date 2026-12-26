using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Organization;

/// <inheritdoc />
public partial class _20261226090352_DocumentRevisionsAndRecognizedTexts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "revision",
            table: "documents",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "recognition_attempts",
            table: "document_texts",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "recognize_at",
            table: "document_texts",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "recognized_at",
            table: "document_texts",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "source",
            table: "document_texts",
            type: "character varying(16)",
            maxLength: 16,
            nullable: false,
            defaultValue: "Extracted");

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

        migrationBuilder.AddCheckConstraint(
            name: "ck_document_texts_source",
            table: "document_texts",
            sql: "\"source\" IN ('Extracted', 'Recognized')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_document_texts_recognize_at",
            table: "document_texts");

        migrationBuilder.DropIndex(
            name: "ix_document_texts_recognized_at",
            table: "document_texts");

        migrationBuilder.DropCheckConstraint(
            name: "ck_document_texts_source",
            table: "document_texts");

        migrationBuilder.DropColumn(
            name: "revision",
            table: "documents");

        migrationBuilder.DropColumn(
            name: "recognition_attempts",
            table: "document_texts");

        migrationBuilder.DropColumn(
            name: "recognize_at",
            table: "document_texts");

        migrationBuilder.DropColumn(
            name: "recognized_at",
            table: "document_texts");

        migrationBuilder.DropColumn(
            name: "source",
            table: "document_texts");
    }
}
