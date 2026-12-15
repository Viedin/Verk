using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261214193510_SizeDashboardPins : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Height",
            table: "DashboardPins",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "Width",
            table: "DashboardPins",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Height",
            table: "DashboardPins");

        migrationBuilder.DropColumn(
            name: "Width",
            table: "DashboardPins");
    }
}
