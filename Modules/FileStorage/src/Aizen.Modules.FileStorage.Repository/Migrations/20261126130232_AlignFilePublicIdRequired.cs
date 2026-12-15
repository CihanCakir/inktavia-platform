using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aizen.Modules.FileStorage.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AlignFilePublicIdRequired : Migration
    {
        // file_access_policies and file_versions are intentionally left in place: their entities were removed
        // from the model earlier, but dropping the tables is out of scope here — that will be a separate,
        // deliberate cleanup migration.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE file_storage.files SET \"PublicId\" = gen_random_uuid() WHERE \"PublicId\" IS NULL;");

            migrationBuilder.AlterColumn<Guid>(
                name: "PublicId",
                schema: "file_storage",
                table: "files",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "PublicId",
                schema: "file_storage",
                table: "files",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
