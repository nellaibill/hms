namespace HMS.Modules.Masters.Domain;

/// <summary>ADR-286's one rule for a lab test's or package's fixed split: the hospital's part is a
/// percentage of the price from 0 to 100, and the lab gets the rest. Null means no percentage has
/// been entered.</summary>
internal static class LabShare
{
    public static decimal? CheckPercent(decimal? hospitalSharePercent, string paramName)
        => hospitalSharePercent is < 0 or > 100
            ? throw new ArgumentOutOfRangeException(paramName, "The hospital's share must be between 0 and 100 percent.")
            : hospitalSharePercent;
}
