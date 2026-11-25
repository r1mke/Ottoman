using Ottoman.Domain;

namespace Ottoman.Application.Common;

/// <summary>
/// A search term typed above a list. Longer than <see cref="FieldLimits.Search"/> characters (after trimming) is
/// refused with a 400 in Bosnian, the same limit the apps put on their search fields.
/// </summary>
public static class SearchText
{
    public const int MaxLength = FieldLimits.Search;

    public static readonly string Message = $"Pretraga može imati najviše {MaxLength} znakova.";

    /// <summary>The problem in Bosnian, or null when the term is acceptable (empty is fine: no search).</summary>
    public static string? Problem(string? search) =>
        search is not null && search.Trim().Length > MaxLength ? Message : null;
}
