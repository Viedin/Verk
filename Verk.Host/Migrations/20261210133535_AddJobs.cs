using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Kvarn.Host.Migrations;

/// <inheritdoc />
public partial class _20261210133535_AddJobs : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Trigger",
            table: "Runs",
            type: "TEXT",
            nullable: false,
            defaultValue: "Manual");

        migrationBuilder.AddColumn<string>(
            name: "VersionId",
            table: "Runs",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "VersionNumber",
            table: "Runs",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ApiTokens",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                Name = table.Column<string>(type: "TEXT", nullable: false),
                Hash = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                LastUsedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApiTokens", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "JobVersions",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                JobId = table.Column<string>(type: "TEXT", nullable: false),
                Number = table.Column<int>(type: "INTEGER", nullable: false),
                Source = table.Column<string>(type: "TEXT", nullable: false),
                Credentials = table.Column<string>(type: "TEXT", nullable: false),
                Variables = table.Column<string>(type: "TEXT", nullable: false),
                Schedule = table.Column<string>(type: "TEXT", nullable: true),
                UploadedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
                DeployedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_JobVersions", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ApiTokens_Hash",
            table: "ApiTokens",
            column: "Hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_JobVersions_JobId_Id",
            table: "JobVersions",
            columns: new[] { "JobId", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApiTokens");

        migrationBuilder.DropTable(
            name: "JobVersions");

        migrationBuilder.DropColumn(
            name: "Trigger",
            table: "Runs");

        migrationBuilder.DropColumn(
            name: "VersionId",
            table: "Runs");

        migrationBuilder.DropColumn(
            name: "VersionNumber",
            table: "Runs");
    }
}
