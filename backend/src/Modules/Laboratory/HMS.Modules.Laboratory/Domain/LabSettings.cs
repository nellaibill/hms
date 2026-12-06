using HMS.Shared.Kernel;

namespace HMS.Modules.Laboratory.Domain;

/// <summary>
/// One row per hospital database: the lab's own reference ranges (ADR-208), edited on Laboratory
/// Workflow → Reference Ranges. Null until the lab first saves that page; the result forms use
/// their built-in ranges until then. Stored as one serialized
/// Contracts.LabReferenceRangesRequest in a jsonb column, the same way BillingSettings keeps its
/// approval settings (ADR-136), so a field added later needs no migration.
/// </summary>
internal class LabSettings : Entity
{
    public string ReferenceRangesJson { get; private set; } = null!;

    // Required by EF Core materialization.
    private LabSettings()
    {
    }

    private LabSettings(Guid id, string referenceRangesJson, Guid? createdBy)
        : base(id, createdBy)
    {
        ReferenceRangesJson = referenceRangesJson;
    }

    public static LabSettings Create(string referenceRangesJson, Guid? createdBy)
    {
        Guard.AgainstNullOrWhiteSpace(referenceRangesJson, nameof(referenceRangesJson));
        return new LabSettings(Guid.CreateVersion7(), referenceRangesJson, createdBy);
    }

    public void UpdateReferenceRanges(string referenceRangesJson, Guid? updatedBy)
    {
        Guard.AgainstNullOrWhiteSpace(referenceRangesJson, nameof(referenceRangesJson));
        ReferenceRangesJson = referenceRangesJson;
        MarkUpdated(updatedBy);
    }
}
