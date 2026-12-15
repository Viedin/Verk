using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261210092340_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Credentials",
            columns: table => new
            {
                Name = table.Column<string>(type: "TEXT", nullable: false),
                EncryptedValue = table.Column<byte[]>(type: "BLOB", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Credentials", x => x.Name);
            });

        migrationBuilder.CreateTable(
            name: "Variables",
            columns: table => new
            {
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Value = table.Column<string>(type: "TEXT", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Variables", x => x.Name);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Credentials");

        migrationBuilder.DropTable(
            name: "Variables");
    }
}
