using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ODC.Web.Migrations.Master;

/// <inheritdoc />
public partial class _20261220115306_Passkeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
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

        migrationBuilder.CreateIndex(
            name: "ix_passkeys_credential_id",
            table: "passkeys",
            column: "credential_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_passkeys_user_id",
            table: "passkeys",
            column: "user_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "passkeys");
    }
}
