using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261216100021_MultipleDesks : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropPrimaryKey(
            name: "PK_DashboardPins",
            table: "DashboardPins");

        migrationBuilder.AddColumn<string>(
            name: "DeskId",
            table: "DashboardPins",
            type: "TEXT",
            nullable: false,
            defaultValue: "0");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DashboardPins",
            table: "DashboardPins",
            columns: new[] { "BrowserId", "DeskId", "JobId" });

        migrationBuilder.CreateTable(
            name: "DashboardDesks",
            columns: table => new
            {
                BrowserId = table.Column<string>(type: "TEXT", nullable: false),
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DashboardDesks", x => new { x.BrowserId, x.Id });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM DashboardPins WHERE DeskId <> '0'");

        migrationBuilder.DropTable(
            name: "DashboardDesks");

        migrationBuilder.DropPrimaryKey(
            name: "PK_DashboardPins",
            table: "DashboardPins");

        migrationBuilder.DropColumn(
            name: "DeskId",
            table: "DashboardPins");

        migrationBuilder.AddPrimaryKey(
            name: "PK_DashboardPins",
            table: "DashboardPins",
            columns: new[] { "BrowserId", "JobId" });
    }
}
