using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSiteContentImageStorage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "content_sha256",
                table: "site_content",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cta_text",
                table: "site_content",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "display_order",
                table: "site_content",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<long>(
                name: "file_size_bytes",
                table: "site_content",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "height",
                table: "site_content",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "mime_type",
                table: "site_content",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "width",
                table: "site_content",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "site_content_image_contents",
                columns: table => new
                {
                    site_content_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_site_content_image_contents", x => x.site_content_id);
                    table.CheckConstraint("ck_site_content_image_contents_non_empty", "octet_length(content) > 0");
                    table.ForeignKey(
                        name: "fk_site_content_image_contents_site_content_site_content_id",
                        column: x => x.site_content_id,
                        principalTable: "site_content",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_site_content_display_order",
                table: "site_content",
                sql: "display_order >= 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "site_content_image_contents");

            migrationBuilder.DropCheckConstraint(
                name: "ck_site_content_display_order",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "content_sha256",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "cta_text",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "display_order",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "file_size_bytes",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "height",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "mime_type",
                table: "site_content");

            migrationBuilder.DropColumn(
                name: "width",
                table: "site_content");
        }
    }
}
