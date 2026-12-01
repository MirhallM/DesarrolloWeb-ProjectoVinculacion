using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUnaccentSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Extensión (antes de la función, que depende de ella).
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .Annotation("Npgsql:PostgresExtension:unaccent", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            // 2. Índice anterior: ninguna consulta lo usa y le sumaría escrituras a la sincronización.
            migrationBuilder.DropIndex(
                name: "ix_products_display_name",
                table: "products");

            // 3. unaccent() es STABLE y PostgreSQL no permite funciones no inmutables en un índice: este envoltorio
            //    IMMUTABLE fija el diccionario. Si se actualiza la extensión unaccent, hay que ejecutar
            //    REINDEX INDEX ix_products_display_name_search (ver docs/database-schema.md).
            migrationBuilder.Sql("""
                CREATE FUNCTION public.f_unaccent(text) RETURNS text
                    LANGUAGE sql IMMUTABLE PARALLEL SAFE STRICT
                    RETURN public.unaccent('public.unaccent'::regdictionary, $1);
                """);

            // 4. Índice de trigramas sobre la misma expresión que usa la consulta pública (EF no modela índices por expresión).
            migrationBuilder.Sql("""
                CREATE INDEX ix_products_display_name_search
                    ON products USING gin (public.f_unaccent(display_name) gin_trgm_ops);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Orden inverso: índice nuevo → función → índice anterior → extensión.
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_products_display_name_search;");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS public.f_unaccent(text);");

            migrationBuilder.CreateIndex(
                name: "ix_products_display_name",
                table: "products",
                column: "display_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .OldAnnotation("Npgsql:PostgresExtension:unaccent", ",,");
        }
    }
}
