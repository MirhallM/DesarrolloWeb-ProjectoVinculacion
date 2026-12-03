namespace backend.Catalog;

/// <summary>Filtro de visibilidad aplicable desde el panel administrativo (US-17).</summary>
public enum AdminVisibilityFilter
{
    All,
    Visible,
    Hidden,
}

/// <summary>
/// Resultado normalizado de la búsqueda administrativa por nombre, descripción Aspel o código de artículo (<c>CVE_ART</c>).
/// </summary>
/// <param name="RawText">Texto original sin recortar espacios iniciales (para priorizar códigos con espacios significativos en Aspel).</param>
/// <param name="CollapsedText">Texto recortado y con espacios internos colapsados.</param>
/// <param name="CodeContainsPattern">Patrón <c>%...%</c> ya escapado para buscar por subcadena en <c>products.code</c>.</param>
/// <param name="CodePrefixPattern">Patrón <c>...%</c> ya escapado para priorizar coincidencias por prefijo de código.</param>
/// <param name="Terms">Palabras escapadas que deben aparecer en nombre para mostrar o descripción original.</param>
public sealed record AdminNormalizedSearch(
    string RawText,
    string CollapsedText,
    string CodeContainsPattern,
    string CodePrefixPattern,
    IReadOnlyList<string> Terms)
{
    public static readonly AdminNormalizedSearch None = new(
        string.Empty,
        string.Empty,
        string.Empty,
        string.Empty,
        []);

    public bool HasSearch => CollapsedText.Length > 0;
}

/// <summary>
/// Validación y normalización de parámetros de consulta para <c>GET /api/admin/products</c> (US-17).
/// A diferencia de la búsqueda pública, admite búsquedas desde 1 carácter para localizar códigos cortos
/// y conserva el texto sin recortar al inicio para distinguir códigos de Aspel con espacios a la izquierda.
/// </summary>
public static class AdminProductSearch
{
    public const int MaxRawLength = 120;
    public const int MaxSearchLength = 100;
    public const int MaxSearchTerms = 6;

    public static bool TryNormalizeSearch(
        string? raw,
        out AdminNormalizedSearch search,
        out string? error)
    {
        search = AdminNormalizedSearch.None;
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        if (raw.Length > MaxRawLength)
        {
            error = $"El parámetro 'search' admite como máximo {MaxSearchLength} caracteres.";
            return false;
        }

        var words = raw.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var collapsed = string.Join(' ', words);

        if (collapsed.Length > MaxSearchLength)
        {
            error = $"El parámetro 'search' admite como máximo {MaxSearchLength} caracteres.";
            return false;
        }

        if (words.Length > MaxSearchTerms)
        {
            error = $"El parámetro 'search' admite como máximo {MaxSearchTerms} palabras.";
            return false;
        }

        // Conserva espacios iniciales (si los hubiera) pero quita saltos de línea o espacios finales accidentales al copiar.
        var rawPreservingLeadingSpaces = raw.TrimEnd();
        var escapedCodeTarget = CatalogSearch.EscapeLikePattern(collapsed);

        search = new AdminNormalizedSearch(
            RawText: rawPreservingLeadingSpaces,
            CollapsedText: collapsed,
            CodeContainsPattern: $"%{escapedCodeTarget}%",
            CodePrefixPattern: $"{escapedCodeTarget}%",
            Terms: words.Select(CatalogSearch.EscapeLikePattern).ToArray());

        return true;
    }

    public static bool TryParseVisibility(
        string? raw,
        out AdminVisibilityFilter visibility,
        out string? error)
    {
        error = null;

        if (string.IsNullOrWhiteSpace(raw))
        {
            visibility = AdminVisibilityFilter.All;
            return true;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "all":
                visibility = AdminVisibilityFilter.All;
                return true;
            case "visible":
                visibility = AdminVisibilityFilter.Visible;
                return true;
            case "hidden":
                visibility = AdminVisibilityFilter.Hidden;
                return true;
            default:
                visibility = AdminVisibilityFilter.All;
                error = "El parámetro 'visibility' solo admite 'all', 'visible' o 'hidden'.";
                return false;
        }
    }

    public static bool TryNormalizeSort(
        string? rawSort,
        string? rawOrder,
        bool hasSearch,
        out string normalizedSort,
        out bool descending,
        out string? sortError,
        out string? orderError)
    {
        sortError = null;
        orderError = null;

        normalizedSort = string.IsNullOrWhiteSpace(rawSort)
            ? (hasSearch ? "relevance" : "name")
            : rawSort.Trim().ToLowerInvariant();

        if (normalizedSort is not ("name" or "code" or "price" or "stock" or "synced" or "relevance"))
        {
            sortError = "El parámetro 'sort' solo admite 'name', 'code', 'price', 'stock', 'synced' o 'relevance'.";
        }
        else if (normalizedSort == "relevance" && !hasSearch)
        {
            sortError = "El orden 'relevance' requiere un texto de búsqueda activo.";
        }

        var defaultOrder = normalizedSort is "relevance" or "synced" ? "desc" : "asc";
        var effectiveOrder = string.IsNullOrWhiteSpace(rawOrder)
            ? defaultOrder
            : rawOrder.Trim().ToLowerInvariant();

        descending = effectiveOrder == "desc";

        if (effectiveOrder is not ("asc" or "desc"))
        {
            orderError = "El parámetro 'order' solo admite 'asc' o 'desc'.";
        }
        else if (normalizedSort == "relevance" && effectiveOrder == "asc")
        {
            orderError = "El orden 'relevance' solo admite dirección 'desc'.";
        }

        return sortError is null && orderError is null;
    }
}
