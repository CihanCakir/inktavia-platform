using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aizen.Modules.MarineIntelligence.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalAndServiceRequestLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LastActionError",
                schema: "marineintelligence",
                table: "assessments",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposalVersion",
                schema: "marineintelligence",
                table: "assessments",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "ServiceRequestId",
                schema: "marineintelligence",
                table: "assessments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ServiceRequestId",
                schema: "marineintelligence",
                table: "assessment_examples",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReconciliationAttempts",
                schema: "marineintelligence",
                table: "agent_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "approval_grants",
                schema: "marineintelligence",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RunId = table.Column<long>(type: "bigint", nullable: false),
                    OwnerUserId = table.Column<long>(type: "bigint", nullable: false),
                    ToolName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ToolVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActionLevel = table.Column<int>(type: "integer", nullable: false),
                    ArgumentsHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IdempotencyKey = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposalVersion = table.Column<int>(type: "integer", nullable: false),
                    GrantedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ConsumedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: true),
                    PublicId = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifyHost = table.Column<string>(type: "text", nullable: true),
                    ModifyUserId = table.Column<long>(type: "bigint", nullable: true),
                    ModifyDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreateUserId = table.Column<long>(type: "bigint", nullable: true),
                    CreateHost = table.Column<string>(type: "text", nullable: true),
                    CreateDate = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IsDeleted = table.Column<bool>(type: "boolean", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeletedBy = table.Column<long>(type: "bigint", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_grants", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_approval_grants_IdempotencyKey",
                schema: "marineintelligence",
                table: "approval_grants",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_approval_grants_RunId_Active",
                schema: "marineintelligence",
                table: "approval_grants",
                column: "RunId",
                unique: true,
                filter: "\"Status\" = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_grants",
                schema: "marineintelligence");

            migrationBuilder.DropColumn(
                name: "LastActionError",
                schema: "marineintelligence",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "ProposalVersion",
                schema: "marineintelligence",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "ServiceRequestId",
                schema: "marineintelligence",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "ServiceRequestId",
                schema: "marineintelligence",
                table: "assessment_examples");

            migrationBuilder.DropColumn(
                name: "ReconciliationAttempts",
                schema: "marineintelligence",
                table: "agent_runs");
        }
    }
}
