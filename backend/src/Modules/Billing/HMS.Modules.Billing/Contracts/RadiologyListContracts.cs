using HMS.Modules.Patients.Contracts;

namespace HMS.Modules.Billing.Contracts;

/// <summary>
/// Where a scan's bill stands, as the Radiology list's Billing Status column shows it (ADR-210):
/// Paid once its line is paid; OnHold while a discount on its bill waits for a Super Admin
/// (the bill can't take a payment until then, ADR-109); Cancelled once its bill is voided or
/// reverted; NotPaid otherwise.
/// </summary>
public enum RadiologyBillingStatus
{
    NotPaid,
    Paid,
    OnHold,
    Cancelled,
}

/// <summary>
/// One billed scan — a BillingType.Radiology invoice line — on the Radiology page's list
/// (ADR-210). The patient's title, age, gender and phone come from the patient's record (the
/// bill keeps only name and UHID); when the record can't be read they are left unset and
/// PatientName (the name on the bill) stands in. ConsultantId is the line's billed (referring)
/// consultant, which survives payment (see ProcedureListItem). Nothing about money: the list is
/// for the scan room, which needs to know whether the scan is paid for, not what it cost.
/// </summary>
public record RadiologyListItem
{
    public Guid InvoiceId { get; init; }
    public Guid InvoiceLineItemId { get; init; }
    public string InvoiceNumber { get; init; } = string.Empty;
    /// <summary>The visit the scan was billed on: its label prints that visit's OP No, token and
    /// date (ADR-273).</summary>
    public Guid VisitId { get; init; }
    public Guid PatientId { get; init; }
    /// <summary>The name on the bill.</summary>
    public string PatientName { get; init; } = string.Empty;
    public string PatientUhid { get; init; } = string.Empty;
    public Title? PatientTitle { get; init; }
    public string? PatientFirstName { get; init; }
    public string? PatientLastName { get; init; }
    public int? PatientAge { get; init; }
    public Gender? PatientGender { get; init; }
    public string? PatientPhone { get; init; }
    public string? ServiceId { get; init; }
    /// <summary>The scan as billed: its Masters name with any rate option and "bedside"
    /// ("X-Ray Knee (AP and LAT, bedside)"), a package's name, or "Others - …" for a scan named
    /// at the counter.</summary>
    public string? ServiceName { get; init; }
    /// <summary>The scan's Diagnostic Category (Digital X-ray, Cardiology, Ultrasound…); unset
    /// for an "Others" scan or a package, which have no one category.</summary>
    public Guid? CategoryId { get; init; }
    public string? ConsultantId { get; init; }
    public string? ConsultantName { get; init; }
    public string? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    /// <summary>When the scan was billed.</summary>
    public DateTime CreatedAt { get; init; }
    public RadiologyBillingStatus BillingStatus { get; init; }
    /// <summary>ADR-211: when the scan was marked done (its label printed); null while the scan
    /// is pending.</summary>
    public DateTime? ScanCompletedAt { get; init; }
}

/// <summary>The Radiology list's filters (ADR-210). Search matches the patient's name, UHID or
/// phone, the bill number, or the scan's name. CategoryId keeps scans of that Diagnostic
/// Category only; ConsultantId the scans billed to that (referring) consultant.</summary>
public record RadiologyListQuery
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? Search { get; init; }
    public Guid? CategoryId { get; init; }
    public string? ConsultantId { get; init; }
}
