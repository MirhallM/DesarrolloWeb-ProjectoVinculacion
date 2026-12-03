namespace backend.Catalog;

/// <summary>Resultado de normalizar el texto de búsqueda pública.</summary>
/// <param name="Text">Texto recortado y con espacios colapsados (para la relevancia). Vacío si no hay búsqueda.</param>
/// <param name="Terms">Palabras que deben aparecer en el nombre, ya con los comodines escapados.</param>
public sealed record NormalizedSearch(string Text, IReadOnlyList<string> Terms)
{
    public static readonly NormalizedSearch None = new(string.Empty, []);

    public bool HasSearch => Terms.Count > 0;
}

/// <summary>
/// Normalización del parámetro <c>search</c> de GET /api/products (US-11) y declaración de las funciones de
/// PostgreSQL que usa la consulta (se mapean con HasDbFunction en AppDbContext).
/// </summary>
public static class CatalogSearch
{
    public const int MinSearchLength = 2;
    public const int MaxSearchLength = 100;
    public const int MaxSearchTerms = 6;

    /// <summary>
    /// Reglas:
    /// 1. Se recorta y se parte en palabras separadas por espacios (varios espacios cuentan como uno).
    /// 2. Si el texto completo tiene menos de <see cref="MinSearchLength"/> caracteres, no hay búsqueda.
    /// 3. Dentro de una búsqueda más larga, las palabras de 1 carácter se <b>conservan</b>: "leche 1" busca
    ///    "leche" y "1" (el nombre debe contener ambas), de modo que encuentra "Leche Entera 1 L" y no
    ///    productos con "leche" sin ese dígito. Ignorarlas daría resultados que el usuario no pidió.
    /// 4. Si después de aplicar lo anterior no queda ninguna palabra, no hay búsqueda.
    /// 5. Más de <see cref="MaxSearchLength"/> caracteres o más de <see cref="MaxSearchTerms"/> palabras es un error.
    /// Los caracteres <c>%</c>, <c>_</c> y <c>\</c> se escapan para que no actúen como comodines de ILIKE.
    /// </summary>
    public static bool TryNormalize(string? raw, out NormalizedSearch search, out string? error)
    {
        search = NormalizedSearch.None;
        error = null;

        var words = (raw ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var text = string.Join(' ', words);

        if (text.Length > MaxSearchLength)
        {
            error = $"El parámetro 'search' admite como máximo {MaxSearchLength} caracteres.";
            return false;
        }

        if (words.Length > MaxSearchTerms)
        {
            error = $"El parámetro 'search' admite como máximo {MaxSearchTerms} palabras.";
            return false;
        }

        if (text.Length < MinSearchLength)
        {
            return true;
        }

        search = new NormalizedSearch(text, words.Select(EscapeLikePattern).ToArray());
        return true;
    }

    /// <summary>Patrón <c>%palabra%</c> para ILIKE ... ESCAPE '\'.</summary>
    public static string ToContainsPattern(string escapedTerm) => $"%{escapedTerm}%";

    /// <summary>Escapa <c>\</c>, <c>%</c> y <c>_</c> para usarlos de forma literal en <c>ILIKE ... ESCAPE '\'</c>.</summary>
    public static string EscapeLikePattern(string term) =>
        term.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    // Stubs para HasDbFunction: solo se traducen a SQL, nunca se ejecutan en C#.

    /// <summary>public.f_unaccent(text): unaccent inmutable (la expresión del índice de búsqueda).</summary>
    public static string Unaccent(string value) =>
        throw new NotSupportedException("Solo se puede usar dentro de consultas EF Core.");

    /// <summary>
    /// pg_trgm similarity(a, b). Se usa en lugar de word_similarity porque esta da 1.0 a cualquier nombre que
    /// contenga la palabra completa; similarity penaliza los nombres más largos y desempata a favor del más cercano.
    /// </summary>
    public static float Similarity(string search, string target) =>
        throw new NotSupportedException("Solo se puede usar dentro de consultas EF Core.");
}
