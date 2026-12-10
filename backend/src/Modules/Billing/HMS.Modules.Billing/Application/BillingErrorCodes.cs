namespace HMS.Modules.Billing.Application;

internal static class BillingErrorCodes
{
    public const string NotFound = "BILLING.NOT_FOUND";
    public const string EmptyInvoice = "BILLING.EMPTY_INVOICE";
    public const string InvalidPatient = "BILLING.INVALID_PATIENT";
    public const string InvalidVisit = "BILLING.INVALID_VISIT";
    public const string LineItemNotFound = "BILLING.LINE_ITEM_NOT_FOUND";
    public const string LineItemAlreadyPaid = "BILLING.LINE_ITEM_ALREADY_PAID";
    public const string AlreadyVoided = "BILLING.ALREADY_VOIDED";
    public const string InvoiceVoided = "BILLING.INVOICE_VOIDED";
    public const string HasPayments = "BILLING.HAS_PAYMENTS";
    public const string PaymentAmountMismatch = "BILLING.PAYMENT_AMOUNT_MISMATCH";
    public const string ConsultationChargeMismatch = "BILLING.CONSULTATION_CHARGE_MISMATCH";
    public const string ConsultationTypeNotOffered = "BILLING.CONSULTATION_TYPE_NOT_OFFERED";
    public const string ConsultationAlreadyBilled = "BILLING.CONSULTATION_ALREADY_BILLED";
    public const string BedsideNotOffered = "BILLING.BEDSIDE_NOT_OFFERED";
    public const string BedsideAmountTooLow = "BILLING.BEDSIDE_AMOUNT_TOO_LOW";
    public const string DoctorChargeRequired = "BILLING.DOCTOR_CHARGE_REQUIRED";
    public const string DoctorChargeNotTaken = "BILLING.DOCTOR_CHARGE_NOT_TAKEN";
    public const string RevertRequestNotFound = "BILLING.REVERT_REQUEST_NOT_FOUND";
    public const string RevertNotEligible = "BILLING.REVERT_NOT_ELIGIBLE";
    public const string RevertAlreadyPending = "BILLING.REVERT_ALREADY_PENDING";
    public const string RevertRequestNotPending = "BILLING.REVERT_REQUEST_NOT_PENDING";
    public const string RevertSuperAdminOnly = "BILLING.REVERT_SUPER_ADMIN_ONLY";
    public const string RevertPending = "BILLING.REVERT_PENDING";
    public const string DiscountRequestNotFound = "BILLING.DISCOUNT_REQUEST_NOT_FOUND";
    public const string DiscountNotEligible = "BILLING.DISCOUNT_NOT_ELIGIBLE";
    public const string DiscountAlreadyPending = "BILLING.DISCOUNT_ALREADY_PENDING";
    public const string DiscountRequestNotPending = "BILLING.DISCOUNT_REQUEST_NOT_PENDING";
    public const string DiscountNotYourApproval = "BILLING.DISCOUNT_NOT_YOUR_APPROVAL";
    public const string DiscountConsultantOnly = "BILLING.DISCOUNT_CONSULTANT_ONLY";
    public const string DiscountApprovalPending = "BILLING.DISCOUNT_APPROVAL_PENDING";
    public const string NothingToPay = "BILLING.NOTHING_TO_PAY";
    public const string InvalidDateRange = "BILLING.INVALID_DATE_RANGE";
    public const string DiscountsDisabled = "BILLING.DISCOUNTS_DISABLED";
    public const string EditNotAllowed = "BILLING.EDIT_NOT_ALLOWED";
    /// <summary>ADR-232: the caller's role doesn't have the Billing permission this needs (a
    /// service it may not bill, Edit Bill, Cancel Bill) — Roles → Billing.</summary>
    public const string NotPermitted = "BILLING.NOT_PERMITTED";
    public const string PaidAmountsLocked = "BILLING.PAID_AMOUNTS_LOCKED";
    public const string LabAlreadyStarted = "BILLING.LAB_ALREADY_STARTED";
    public const string NotAScan = "BILLING.NOT_A_SCAN";
    public const string ScanNotPaid = "BILLING.SCAN_NOT_PAID";
    public const string ScanAlreadyCompleted = "BILLING.SCAN_ALREADY_COMPLETED";
}
