namespace HMS.Modules.Laboratory.Contracts;

/// <summary>
/// One reference range as the lab types it: "0.2" to "1.2". Kept as text so the printout shows
/// the lab's own decimals ("0.0 - 0.3", not "0 - 0.3"). Either end may be left out: only a high
/// prints as "Up to 5", only a low as "10 and above".
/// </summary>
public record LabRangeBounds
{
    public string? Low { get; init; }
    public string? High { get; init; }
}

/// <summary>
/// The lab's own range for one result line (ADR-208). <see cref="Key"/> names the line:
/// "line:sgot" for a line of the built-in result templates (one key per line, whichever
/// templates use it — ADR-209), or "service:{diagnosticServiceId}" for a test with no template. The result form picks, in this
/// order: <see cref="Child"/> for a patient aged 1–15, then <see cref="Male"/> or
/// <see cref="Female"/> by the patient's sex, then <see cref="All"/>, and prints
/// <see cref="Text"/> when no number range applies (e.g. "Negative").
/// </summary>
public record LabReferenceRangeEntry
{
    public string Key { get; init; } = string.Empty;

    /// <summary>Replaces the line's built-in unit when set.</summary>
    public string? Unit { get; init; }

    public LabRangeBounds? All { get; init; }
    public LabRangeBounds? Male { get; init; }
    public LabRangeBounds? Female { get; init; }

    /// <summary>For a patient aged 1 to 15 years.</summary>
    public LabRangeBounds? Child { get; init; }

    /// <summary>Printed as the reference range when no number range applies.</summary>
    public string? Text { get; init; }
}

/// <summary>Every range the lab has set. A line with no entry keeps its built-in range (or none,
/// for a single test). Saving replaces the whole list.</summary>
public record LabReferenceRangesRequest
{
    public IReadOnlyList<LabReferenceRangeEntry> Entries { get; init; } = [];
}

public record LabReferenceRangesResponse
{
    public IReadOnlyList<LabReferenceRangeEntry> Entries { get; init; } = [];

    /// <summary>When the ranges were last saved; null until they first are.</summary>
    public DateTime? SavedAt { get; init; }
}
