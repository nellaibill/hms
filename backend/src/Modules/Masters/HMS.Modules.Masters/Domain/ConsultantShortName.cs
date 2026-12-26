namespace HMS.Modules.Masters.Domain;

/// <summary>
/// The short name a consultant has until one is typed (ADR-277), in the hospital's own rule: the
/// initial and the first letter of the first name ("Dr. S. Meena, M.D (OBG)" → "SM"), or the
/// first two letters of the first name when there is no initial ("Dr. Arun Kumar" → "AR").
/// </summary>
internal static class ConsultantShortName
{
    private static readonly string[] Titles = ["Dr", "Prof", "Mr", "Mrs", "Ms", "Miss"];

    public static string DefaultFor(string name)
    {
        // Degrees and specialities follow a comma or stand in brackets.
        var person = name.Split(',', '(')[0];
        var words = person.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Split('.', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length > 0)
            .ToList();
        // "Dr.S.Meena" is one word of three parts, so titles are dropped part by part.
        var parts = words.SelectMany(word => word)
            .SkipWhile(part => Titles.Contains(part, StringComparer.OrdinalIgnoreCase))
            .ToList();

        var firstName = parts.Find(part => part.Length > 1);
        if (firstName is null)
        {
            // Nothing but initials ("Dr. A. K").
            return string.Concat(parts.Take(2)).ToUpperInvariant();
        }

        // The initial stands before the first name, or alone at the end ("Dr. Meena S"). A dotted
        // pair at the end is a degree with no comma before it ("Dr. Arun Kumar M.D").
        var initial = parts[0].Length == 1 ? parts[0]
            : words[^1] is [{ Length: 1 } last] ? last
            : null;

        return (initial is null ? firstName[..2] : initial + firstName[0]).ToUpperInvariant();
    }
}
