using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aizen.Modules.MarineIntelligence.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddAssessmentAndTrainingCapture : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "agent_run_inputs",
                schema: "marineintelligence",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AgentRunId = table.Column<long>(type: "bigint", nullable: false),
                    Language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ProblemTextRedacted = table.Column<string>(type: "text", nullable: false),
                    ClarificationQuestionsJson = table.Column<string>(type: "jsonb", nullable: true),
                    ClarificationAnswersRedactedJson = table.Column<string>(type: "jsonb", nullable: true),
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
                    table.PrimaryKey("PK_agent_run_inputs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ai_training_consents",
                schema: "marineintelligence",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Granted = table.Column<bool>(type: "boolean", nullable: false),
                    ConsentTextVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    GrantedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevokedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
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
                    table.PrimaryKey("PK_ai_training_consents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "assessment_examples",
                schema: "marineintelligence",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssessmentId = table.Column<long>(type: "bigint", nullable: false),
                    OwnerUserId = table.Column<long>(type: "bigint", nullable: false),
                    Language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Channel = table.Column<int>(type: "integer", nullable: false),
                    ProblemTextRedacted = table.Column<string>(type: "text", nullable: false),
                    VesselContextJson = table.Column<string>(type: "jsonb", nullable: false),
                    ModelOutputJson = table.Column<string>(type: "jsonb", nullable: false),
                    ModelId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PromptVersion = table.Column<int>(type: "integer", nullable: true),
                    OwnerEditedProposalJson = table.Column<string>(type: "jsonb", nullable: true),
                    ProviderFindingJson = table.Column<string>(type: "jsonb", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ConsentTextVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    LabelStatus = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("PK_assessment_examples", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "assessments",
                schema: "marineintelligence",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RunId = table.Column<long>(type: "bigint", nullable: false),
                    OwnerUserId = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<long>(type: "bigint", nullable: false),
                    Language = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ProblemTextRedacted = table.Column<string>(type: "text", nullable: false),
                    ClarificationQuestionsJson = table.Column<string>(type: "jsonb", nullable: true),
                    ClarificationAnswersRedactedJson = table.Column<string>(type: "jsonb", nullable: true),
                    OutputJson = table.Column<string>(type: "jsonb", nullable: false),
                    ModelId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PromptId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PromptVersion = table.Column<int>(type: "integer", nullable: true),
                    SafetyLevel = table.Column<int>(type: "integer", nullable: false),
                    ProposalTitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    ProposalDescription = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ProposalServiceCategoryCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProposalPriority = table.Column<int>(type: "integer", nullable: false),
                    ProposalLocationCityCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ProposalLocationMarinaName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ProposalEditedByOwner = table.Column<bool>(type: "boolean", nullable: false),
                    OriginalProposalJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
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
                    table.PrimaryKey("PK_assessments", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_agent_run_inputs_AgentRunId",
                schema: "marineintelligence",
                table: "agent_run_inputs",
                column: "AgentRunId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ai_training_consents_UserId",
                schema: "marineintelligence",
                table: "ai_training_consents",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_assessment_examples_AssessmentId",
                schema: "marineintelligence",
                table: "assessment_examples",
                column: "AssessmentId");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_examples_LabelStatus",
                schema: "marineintelligence",
                table: "assessment_examples",
                column: "LabelStatus");

            migrationBuilder.CreateIndex(
                name: "IX_assessment_examples_OwnerUserId_CreatedAtUtc",
                schema: "marineintelligence",
                table: "assessment_examples",
                columns: new[] { "OwnerUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_assessments_OwnerUserId_CreatedAtUtc",
                schema: "marineintelligence",
                table: "assessments",
                columns: new[] { "OwnerUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_assessments_RunId",
                schema: "marineintelligence",
                table: "assessments",
                column: "RunId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "agent_run_inputs",
                schema: "marineintelligence");

            migrationBuilder.DropTable(
                name: "ai_training_consents",
                schema: "marineintelligence");

            migrationBuilder.DropTable(
                name: "assessment_examples",
                schema: "marineintelligence");

            migrationBuilder.DropTable(
                name: "assessments",
                schema: "marineintelligence");
        }
    }
}
