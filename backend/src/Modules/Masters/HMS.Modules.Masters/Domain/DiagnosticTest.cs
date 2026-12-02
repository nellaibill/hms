using HMS.Modules.Masters.Contracts;
using HMS.Shared.Kernel;

namespace HMS.Modules.Masters.Domain;

/// <summary>
/// A billable laboratory test, radiology test, or minor procedure (e.g. "Complete Blood
/// Count", "Digital X-ray", "Wound Dressing") with its standard patient-facing price — shared
/// reference data for Billing's Laboratory/Radiology/Procedure sections, replacing the
/// frontend's former hardcoded catalogs. ServiceType picks which billing section offers the
/// item. IsOutsourced/ReferenceLab record
/// that an in-house lab routes the sample to an external lab (e.g. Q-LAB) rather than running
/// it itself — informational for now, not used in any billing calculation.
/// </summary>
internal class DiagnosticTest : Entity
{
    public string Name { get; private set; } = null!;
    public DiagnosticTestServiceType ServiceType { get; private set; }
    public string? Category { get; private set; }
    public decimal Price { get; private set; }

    /// <summary>What it actually costs the hospital to run this test once (reagents,
    /// consumables, an allocated share of equipment/staff time) — as distinct from
    /// <see cref="Price"/>, what the patient is billed. Defaults to 0 (unknown/not yet costed)
    /// rather than being required, since this is being added after hundreds of tests were
    /// already seeded without it; a margin report should treat 0 as "no cost data," not "free
    /// to run."</summary>
    public decimal CostPrice { get; private set; }

    public bool IsOutsourced { get; private set; }
    public string? ReferenceLab { get; private set; }
    public bool IsActive { get; private set; } = true;

    /// <summary>Where the item sits in the Price List (ADR-154) — lower comes first; null for
    /// an item not placed yet, listed after the placed ones by name.</summary>
    public int? SortOrder { get; private set; }

    /// <summary>Procedures only (ADR-161): the counter enters a doctor's charge when billing it
    /// (e.g. a tapping or an intubation, whose doctor's fee varies). The charge is added on top
    /// of <see cref="Price"/> and is all the doctor's; <see cref="CostPrice"/> stays the
    /// hospital's running cost. Always false for any other service type.</summary>
    public bool DoctorChargeAtBilling { get; private set; }

    /// <summary>Procedures (ADR-169) and injections (ADR-172): the doctor's share of
    /// <see cref="Price"/>, as a scan has (ADR-140), so profit = Price − DoctorCharge − CostPrice,
    /// with <see cref="CostPrice"/> the hospital's running cost. 0 for any other service type, and
    /// for a procedure whose doctor's charge is entered at billing (ADR-161) instead.</summary>
    public decimal DoctorCharge { get; private set; }

    // Required by EF Core materialization.
    private DiagnosticTest()
    {
    }

    private DiagnosticTest(
        Guid id,
        string name,
        DiagnosticTestServiceType serviceType,
        string? category,
        decimal price,
        decimal costPrice,
        bool isOutsourced,
        string? referenceLab,
        bool isActive,
        Guid? createdBy)
        : base(id, createdBy)
    {
        Name = name;
        ServiceType = serviceType;
        Category = category;
        Price = price;
        CostPrice = costPrice;
        IsOutsourced = isOutsourced;
        ReferenceLab = referenceLab;
        IsActive = isActive;
    }

    public static DiagnosticTest Create(
        string name,
        DiagnosticTestServiceType serviceType,
        string? category,
        decimal price,
        decimal costPrice,
        bool isOutsourced,
        string? referenceLab,
        bool isActive,
        Guid? createdBy)
    {
        Guard.AgainstNullOrWhiteSpace(name, nameof(name));
        if (price < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Price cannot be negative.");
        }
        if (costPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(costPrice), "Cost price cannot be negative.");
        }

        return new DiagnosticTest(
            Guid.CreateVersion7(),
            name.Trim(),
            serviceType,
            category?.Trim(),
            price,
            costPrice,
            isOutsourced,
            referenceLab?.Trim(),
            isActive,
            createdBy);
    }

    public void Update(
        string name,
        DiagnosticTestServiceType serviceType,
        string? category,
        decimal price,
        decimal costPrice,
        bool isOutsourced,
        string? referenceLab,
        bool isActive,
        Guid? updatedBy)
    {
        Guard.AgainstNullOrWhiteSpace(name, nameof(name));
        if (price < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(price), "Price cannot be negative.");
        }
        if (costPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(costPrice), "Cost price cannot be negative.");
        }

        Name = name.Trim();
        ServiceType = serviceType;
        Category = category?.Trim();
        Price = price;
        CostPrice = costPrice;
        IsOutsourced = isOutsourced;
        ReferenceLab = referenceLab?.Trim();
        IsActive = isActive;
        MarkUpdated(updatedBy);
    }

    /// <summary>Sets the item's place in the Price List (ADR-154).</summary>
    public void SetSortOrder(int? sortOrder)
    {
        if (sortOrder is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sortOrder), "The list order starts at 1.");
        }

        SortOrder = sortOrder;
    }

    /// <summary>Turns ADR-161's doctor's charge at billing on or off. Only a procedure can take
    /// one, so it is always off for any other service type, including a procedure later moved
    /// to another type.</summary>
    public void SetDoctorChargeAtBilling(bool doctorChargeAtBilling)
    {
        DoctorChargeAtBilling = doctorChargeAtBilling && ServiceType == DiagnosticTestServiceType.Procedure;
        if (DoctorChargeAtBilling)
        {
            DoctorCharge = 0m;
        }
    }

    /// <summary>Sets the doctor's share of a procedure (ADR-169) or an injection (ADR-172). Kept
    /// only on an injection, or on a procedure that doesn't take its doctor's charge at billing;
    /// any other item, including one later moved to another type, gets 0. Set it after
    /// <see cref="SetDoctorChargeAtBilling"/>.</summary>
    public void SetDoctorCharge(decimal doctorCharge)
    {
        if (doctorCharge < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(doctorCharge), "Doctor's share cannot be negative.");
        }

        var keepsShare = ServiceType switch
        {
            DiagnosticTestServiceType.Procedure => !DoctorChargeAtBilling,
            DiagnosticTestServiceType.Injection => true,
            _ => false,
        };
        DoctorCharge = keepsShare ? doctorCharge : 0m;
    }
}
