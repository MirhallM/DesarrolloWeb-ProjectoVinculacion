using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Data.Migrations
{
    /// <inheritdoc />
    public partial class StoreProductImagesInDatabase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Agregado a mano (US-16). Hasta ahora product_images solo tenía las filas de seed-dev, con URLs de prueba
            // en image_path: no hay bytes que conservar. Sin este DELETE, esas filas quedarían con content_sha256 = ''
            // y width = height = 0, y fallarían las restricciones CHECK de abajo. En Railway la tabla debe estar vacía
            // antes del despliegue (docs/deployment.md).
            migrationBuilder.Sql("DELETE FROM product_images;");

            // image_path queda obsoleta pero se conserva con DEFAULT '': el contenedor anterior la sigue leyendo durante
            // el cambio de versión y, vacía, muestra la imagen genérica en vez de fallar. Se quita en una migración posterior.
            migrationBuilder.AlterColumn<string>(
                name: "image_path",
                table: "product_images",
                type: "text",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "content_sha256",
                table: "product_images",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "height",
                table: "product_images",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "width",
                table: "product_images",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "product_image_contents",
                columns: table => new
                {
                    product_image_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_image_contents", x => x.product_image_id);
                    table.CheckConstraint("ck_product_image_contents_content", "octet_length(content) > 0");
                    table.ForeignKey(
                        name: "fk_product_image_contents_product_images_product_image_id",
                        column: x => x.product_image_id,
                        principalTable: "product_images",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_product_images_height",
                table: "product_images",
                sql: "height > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_product_images_width",
                table: "product_images",
                sql: "width > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "product_image_contents");

            migrationBuilder.DropCheckConstraint(
                name: "ck_product_images_height",
                table: "product_images");

            migrationBuilder.DropCheckConstraint(
                name: "ck_product_images_width",
                table: "product_images");

            migrationBuilder.DropColumn(
                name: "content_sha256",
                table: "product_images");

            migrationBuilder.DropColumn(
                name: "height",
                table: "product_images");

            migrationBuilder.DropColumn(
                name: "width",
                table: "product_images");

            migrationBuilder.AlterColumn<string>(
                name: "image_path",
                table: "product_images",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text",
                oldDefaultValue: "");
        }
    }
}
