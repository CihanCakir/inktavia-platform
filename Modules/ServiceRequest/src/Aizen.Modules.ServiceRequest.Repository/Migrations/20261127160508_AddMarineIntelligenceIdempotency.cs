using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aizen.Modules.ServiceRequest.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddMarineIntelligenceIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExternalIdempotencyKey",
                schema: "servicerequest",
                table: "service_requests",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                schema: "servicerequest",
                table: "service_requests",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceReference",
                schema: "servicerequest",
                table: "service_requests",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_service_requests_ExternalIdempotencyKey",
                schema: "servicerequest",
                table: "service_requests",
                column: "ExternalIdempotencyKey",
                unique: true,
                filter: "\"ExternalIdempotencyKey\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_service_requests_ExternalIdempotencyKey",
                schema: "servicerequest",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "ExternalIdempotencyKey",
                schema: "servicerequest",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "Source",
                schema: "servicerequest",
                table: "service_requests");

            migrationBuilder.DropColumn(
                name: "SourceReference",
                schema: "servicerequest",
                table: "service_requests");
        }
    }
}
