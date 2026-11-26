using FluentValidation;

namespace Ottoman.Application.Common;

/// <summary>
/// Characters no name or free text may contain: NUL and the other control characters (tab and line breaks are fine),
/// and the Unicode bidi overrides/isolates (U+202A-U+202E, U+2066-U+2069) that can make "gpj.exe" display as "exe.jpg"
/// or reorder a name in a list. Checked once for every request, before validation.
/// </summary>
public static class TextSafety
{
    public const string Message = "Tekst sadrži nedozvoljene znakove.";

    public static bool IsForbidden(char c) =>
        (c < ' ' && c is not ('\t' or '\n' or '\r'))
        || c == '\u007F'
        || c is >= '\u202A' and <= '\u202E'
        || c is >= '\u2066' and <= '\u2069';

    /// <summary>At least one character a person can see: not a space and not an invisible format mark (zero-width, direction).</summary>
    public static bool HasVisibleText(string? text) =>
        !string.IsNullOrEmpty(text)
        && text.Any(c => !char.IsWhiteSpace(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format);

    public static bool IsSafe(string? text)
    {
        if (string.IsNullOrEmpty(text)) return true;
        foreach (var c in text)
            if (IsForbidden(c)) return false;
        return true;
    }
}

/// <summary>
/// A first or last name is one line of visible text: required, at most <see cref="Ottoman.Domain.FieldLimits.PersonName"/>
/// characters, and no line break or tab (free text may have them, a name in a list or in a greeting must not).
/// </summary>
public static class PersonNameRules
{
    public static FluentValidation.IRuleBuilderOptions<T, string> PersonName<T>(this FluentValidation.IRuleBuilder<T, string> rule) => rule
        .NotEmpty().MaximumLength(Ottoman.Domain.FieldLimits.PersonName)
        .Must(TextSafety.HasVisibleText).WithMessage("{PropertyName} mora imati vidljive znakove.")
        .Must(n => n is null || n.All(c => c is not ('\n' or '\r' or '\t'))).WithMessage("{PropertyName} ne smije sadržavati novi red ni tabulator.");
}
