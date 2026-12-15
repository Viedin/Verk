using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261214132722_LiveApps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "PagesJson",
            table: "RunOutputs");

        migrationBuilder.AddColumn<bool>(
            name: "AppEnabled",
            table: "JobVersions",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AppEnabled",
            table: "JobVersions");

        migrationBuilder.AddColumn<string>(
            name: "PagesJson",
            table: "RunOutputs",
            type: "TEXT",
            nullable: true);
    }
}
