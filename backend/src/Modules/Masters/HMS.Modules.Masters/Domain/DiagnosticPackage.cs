using HMS.Shared.Kernel;

namespace HMS.Modules.Masters.Domain;

/// <summary>
/// A bundle of <see cref="DiagnosticService"/> tests sold at one discounted price (e.g. a
/// "Master Health Checkup" package) — the aggregate root for its <see cref="Items"/>, mirroring
/// PatientVisit/PatientVisitConsultation's own aggregate-root + child shape. TotalPrice is a
/// deliberate, independent bundle-discount price — never derived from summing item prices, and
/// never recomputed when items change, so a package's price stays exactly what Billing quoted
/// a patient. Items get added/removed one at a time after creation (AddItem/RemoveItem) for the
/// package detail page's "add/remove one test" workflow — RemoveItem has no PatientVisit
/// equivalent (visits only ever grow), added here because packages need it.
/// </summary>
internal class DiagnosticPackage : Entity
{
    public string Code { get; private set; } = null!;
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public decimal TotalPrice { get; private set; }

    /// <summary>What it costs the hospital to run the whole package once — the package's own
    /// running cost, as distinct from <see cref="TotalPrice"/>, what the patient is billed.
    /// Like the bundle price it's a deliberate figure, not derived from the tests. Defaults to 0
    /// (not yet costed), matching DiagnosticService.CostPrice; profit reports then fall back to
    /// the sum of the tests' own running costs.</summary>
    public decimal CostPrice { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Where the package sits in the Price List (ADR-154) — lower comes first; null
    /// for one not placed yet, listed after the placed ones by name.</summary>
    public int? SortOrder { get; private set; }

    /// <summary>The hospital's fixed part of <see cref="TotalPrice"/>, in percent (ADR-286); the lab
    /// gets the rest. Null until one is entered: the Lab Collection report then splits the price by
    /// the package's running cost.</summary>
    public decimal? HospitalSharePercent { get; private set; }

    /// <summary>The outside lab the whole package is sent to (ADR-286) — an app-level reference into
    /// DiagnosticProvider, like DiagnosticService.ProviderId. Null when our own lab does it. Each
    /// test inside keeps its own outside lab for when it is billed alone.</summary>
    public Guid? ProviderId { get; private set; }

    private readonly List<DiagnosticPackageItem> _items = [];
    public IReadOnlyCollection<DiagnosticPackageItem> Items => _items.AsReadOnly();

    // Required by EF Core materialization.
    private DiagnosticPackage()
    {
    }

    private DiagnosticPackage(
        Guid id,
        string code,
        string name,
        string? description,
        decimal totalPrice,
        decimal costPrice,
        bool isActive,
        Guid? createdBy)
        : base(id, createdBy)
    {
        Code = code;
        Name = name;
        Description = description;
        TotalPrice = totalPrice;
        CostPrice = costPrice;
        IsActive = isActive;
    }

    public static DiagnosticPackage Create(
        string code,
        string name,
        string? description,
        decimal totalPrice,
        decimal costPrice,
        bool isActive,
        IReadOnlyList<Guid> serviceIds,
        Guid? createdBy)
    {
        Guard.AgainstNullOrWhiteSpace(code, nameof(code));
        Guard.AgainstNullOrWhiteSpace(name, nameof(name));
        GuardPrices(totalPrice, costPrice);

        var package = new DiagnosticPackage(
            Guid.CreateVersion7(),
            code.Trim(),
            name.Trim(),
            description?.Trim(),
            totalPrice,
            costPrice,
            isActive,
            createdBy);

        foreach (var serviceId in serviceIds)
        {
            package._items.Add(DiagnosticPackageItem.Create(package.Id, serviceId));
        }

        return package;
    }

    public void Update(
        string code,
        string name,
        string? description,
        decimal totalPrice,
        decimal costPrice,
        bool isActive,
        Guid? updatedBy)
    {
        Guard.AgainstNullOrWhiteSpace(code, nameof(code));
        Guard.AgainstNullOrWhiteSpace(name, nameof(name));
        GuardPrices(totalPrice, costPrice);

        Code = code.Trim();
        Name = name.Trim();
        Description = description?.Trim();
        TotalPrice = totalPrice;
        CostPrice = costPrice;
        IsActive = isActive;
        MarkUpdated(updatedBy);
    }

    /// <summary>Sets the package's place in the Price List (ADR-154).</summary>
    public void SetSortOrder(int? sortOrder)
    {
        if (sortOrder is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(sortOrder), "The list order starts at 1.");
        }

        SortOrder = sortOrder;
    }

    /// <summary>Sets the package's fixed hospital share and the lab that gets the rest
    /// (ADR-286).</summary>
    public void SetLabShare(decimal? hospitalSharePercent, Guid? providerId)
    {
        HospitalSharePercent = LabShare.CheckPercent(hospitalSharePercent, nameof(hospitalSharePercent));
        ProviderId = providerId;
    }

    private static void GuardPrices(decimal totalPrice, decimal costPrice)
    {
        if (totalPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(totalPrice), "Total price cannot be negative.");
        }

        if (costPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(costPrice), "Cost price cannot be negative.");
        }
    }

    public DiagnosticPackageItem AddItem(Guid serviceId, Guid? updatedBy)
    {
        var item = DiagnosticPackageItem.Create(Id, serviceId);
        _items.Add(item);
        MarkUpdated(updatedBy);
        return item;
    }

    /// <returns>false if no item with that id exists on this package.</returns>
    public bool RemoveItem(Guid itemId, Guid? updatedBy)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return false;
        }

        _items.Remove(item);
        MarkUpdated(updatedBy);
        return true;
    }
}
