using System.Text.RegularExpressions;

namespace HMS.Modules.Branding.Contracts;

/// <summary>
/// Which Hospital Reference Data screens (Settings → Hospital Reference Data) a Receptionist's
/// sign-in sees (ADR-176). The Super Admin switches each one on or off on that page. With at
/// least one on, the Receptionist gets the Settings menu with just that card; with none, Settings
/// stays the Super Admin's alone (ADR-150). Stored as one jsonb column, like
/// <see cref="ReportVisibilitySettings"/>. Price List was switched on for every hospital by the
/// migration that added it.
/// </summary>
public record ReceptionistAccessSettings
{
    /// <summary><see cref="ReferenceDataKeys"/>-shaped keys: a Masters entity key such as
    /// "department", or "price-list", "employees" and the other cards the web app lists.</summary>
    public List<string> VisibleReferenceData { get; init; } = [];
}

/// <summary>
/// The keys of Hospital Reference Data's cards — the web app's Masters entity keys (registry.ts)
/// plus its own cards ("price-list", "employees"…). Checked by shape, not against a list, so a card
/// added to the web app can be switched without a server change; the web app ignores a key it
/// doesn't list.
/// </summary>
public static partial class ReferenceDataKeys
{
    /// <summary>At most this many cards are listed; a longer list isn't a real request.</summary>
    public const int MaxCount = 100;

    [GeneratedRegex("^[a-z][a-zA-Z0-9-]{0,63}$")]
    private static partial Regex KeyPattern();

    public static bool IsValid(string? value) => value is not null && KeyPattern().IsMatch(value);
}
