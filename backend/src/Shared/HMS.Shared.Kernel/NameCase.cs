using System.Text;

namespace HMS.Shared.Kernel;

/// <summary>
/// A person's name the way the hospital writes it (ADR-170, ADR-182): every word starts with a
/// capital letter and the rest of it is small, however it was typed or imported —
/// "SUDALAIAMMAL" → "Sudalaiammal", "esakki MUTHU" → "Esakki Muthu", "s.KARTHIKEYAN" →
/// "S.Karthikeyan", "B/O MARIAMMAL" → "B/O Mariammal".
/// <para>A new word starts after any character that is not a letter or a digit (a space, a dot,
/// a hyphen, an apostrophe, a slash) — the same rule as PostgreSQL's <c>initcap</c>, which the
/// name-case data migrations use, and as the web app's <c>toNameCase</c>. Tamil script has no
/// case and passes through unchanged.</para>
/// </summary>
public static class NameCase
{
    public static string Format(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        var builder = new StringBuilder(value.Length);
        var startOfWord = true;
        foreach (var rune in value.EnumerateRunes())
        {
            builder.Append((startOfWord ? Rune.ToUpperInvariant(rune) : Rune.ToLowerInvariant(rune)).ToString());
            startOfWord = !Rune.IsLetterOrDigit(rune);
        }

        return builder.ToString();
    }
}
