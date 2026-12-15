using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261214125058_AddApps : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PagesJson",
            table: "RunOutputs",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "PagesJson",
            table: "JobVersions",
            type: "TEXT",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AppDatabases",
            columns: table => new
            {
                JobId = table.Column<string>(type: "TEXT", nullable: false),
                Content = table.Column<byte[]>(type: "BLOB", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppDatabases", x => x.JobId);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AppDatabases");

        migrationBuilder.DropColumn(
            name: "PagesJson",
            table: "RunOutputs");

        migrationBuilder.DropColumn(
            name: "PagesJson",
            table: "JobVersions");
    }
}
