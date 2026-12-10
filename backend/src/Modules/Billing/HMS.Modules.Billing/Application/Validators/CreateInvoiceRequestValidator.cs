using FluentValidation;
using HMS.Modules.Billing.Contracts;

namespace HMS.Modules.Billing.Application.Validators;

internal class CreateInvoiceRequestValidator : AbstractValidator<CreateInvoiceRequest>
{
    public CreateInvoiceRequestValidator()
    {
        RuleFor(x => x.PatientId).NotEmpty();
        RuleFor(x => x.VisitId).NotEmpty();
        RuleFor(x => x.PatientName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PatientUhid).NotEmpty().MaximumLength(30);

        // Mirrors mockBillingStore.ts's saveBillingForPatient: an invoice with nothing
        // billed isn't a record worth keeping.
        RuleFor(x => x.Items).NotEmpty().WithMessage("At least one billing item is required.");

        RuleForEach(x => x.Items).SetValidator(new CreateInvoiceLineItemRequestValidator());

        // Per-row shape only (Method/Amount/ReferenceNumber) — whether the rows' amounts add
        // up correctly (exactly NetAmount when split across more than one row, at least
        // NetAmount for a single row) depends on the invoice's own computed total, which isn't
        // known until InvoiceService builds it; that cross-field check lives there instead.
        When(x => x.Payments is { Count: > 0 }, () =>
        {
            RuleForEach(x => x.Payments!).SetValidator(new CreateInvoicePaymentRequestValidator());
        });

        // A discount on any line is a discount request (ADR-109): the Super Admin decides on
        // the reason, so it is required, along with how the counter entered it.
        When(x => x.Items.Any(i => i.Discount > 0), () =>
        {
            RuleFor(x => x.DiscountReason).NotEmpty().WithMessage("A reason is required for a discount.").MaximumLength(500);
            RuleFor(x => x.DiscountType).IsInEnum();
            RuleFor(x => x.DiscountValue).GreaterThan(0);
            RuleFor(x => x.DiscountValue).LessThanOrEqualTo(100).When(x => x.DiscountType == InvoiceDiscountType.Percent).WithMessage("A percentage discount can't be more than 100%.");
        });
    }
}

/// <summary>ADR-193: an edited bill — the same shape rules as a new one, its discount (ADR-238)
/// included. A payment is taken only to settle a paid bill's changed lab tests (ADR-224) or
/// refund a paid line's discount.</summary>
internal class UpdateInvoiceRequestValidator : AbstractValidator<UpdateInvoiceRequest>
{
    public UpdateInvoiceRequestValidator()
    {
        RuleFor(x => x.PatientId).NotEmpty();
        RuleFor(x => x.VisitId).NotEmpty();
        RuleFor(x => x.PatientName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PatientUhid).NotEmpty().MaximumLength(30);
        RuleFor(x => x.Items).NotEmpty().WithMessage("At least one billing item is required.");
        RuleForEach(x => x.Items).SetValidator(new CreateInvoiceLineItemRequestValidator());
        RuleFor(x => x.SettlementMethod).IsInEnum().When(x => x.SettlementMethod is not null);
        RuleFor(x => x.SettlementReference).MaximumLength(100);

        When(x => x.Items.Any(i => i.Discount > 0), () =>
        {
            RuleFor(x => x.DiscountReason).NotEmpty().WithMessage("A reason is required for a discount.").MaximumLength(500);
            RuleFor(x => x.DiscountType).IsInEnum();
            RuleFor(x => x.DiscountValue).GreaterThan(0);
            RuleFor(x => x.DiscountValue).LessThanOrEqualTo(100).When(x => x.DiscountType == InvoiceDiscountType.Percent).WithMessage("A percentage discount can't be more than 100%.");
        });
    }
}

internal class CreateInvoicePaymentRequestValidator : AbstractValidator<CreateInvoicePaymentRequest>
{
    public CreateInvoicePaymentRequestValidator()
    {
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.ReferenceNumber).MaximumLength(100);
    }
}

internal class CreateInvoiceLineItemRequestValidator : AbstractValidator<CreateInvoiceLineItemRequest>
{
    public CreateInvoiceLineItemRequestValidator()
    {
        RuleFor(x => x.BillingType).IsInEnum();
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Discount).GreaterThanOrEqualTo(0);
        RuleFor(x => x.DepartmentId).MaximumLength(100);
        RuleFor(x => x.ConsultantId).MaximumLength(100);
        RuleFor(x => x.ServiceId).MaximumLength(100);
        RuleFor(x => x.RateOptionName).MaximumLength(40);

        // ADR-140: rate options and the bedside add-on are Radiology's alone.
        RuleFor(x => x.BillingType)
            .Equal(BillingType.Radiology)
            .When(x => x.RateOptionId.HasValue || x.IsBedside)
            .WithMessage("Only a radiology line can have a rate option or be done at the bedside.");

        // ADR-144: an edited bedside amount belongs to a bedside scan and is part of its price.
        // InvoiceService checks it against the hospital's share in Masters.
        RuleFor(x => x.BedsideAmount)
            .Null()
            .When(x => !x.IsBedside)
            .WithMessage("Only a bedside scan has a bedside amount.");
        RuleFor(x => x.BedsideAmount)
            .GreaterThanOrEqualTo(0)
            .When(x => x.BedsideAmount.HasValue)
            .WithMessage("The bedside amount cannot be negative.");
        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(x => x.BedsideAmount!.Value)
            .When(x => x.BedsideAmount.HasValue)
            .WithMessage("The charge must include the bedside amount.");

        // ADR-161: a doctor's charge entered at billing belongs to a procedure and is added on top
        // of its price — or to an "Others" scan (ADR-162). InvoiceService checks a Price List
        // procedure takes one.
        RuleFor(x => x.DoctorCharge)
            .Null()
            .When(x => x.BillingType != BillingType.Procedure && !(x.BillingType == BillingType.Radiology && IsOthersLine(x)))
            .WithMessage("Only a procedure, or an \"Others\" scan, can have a doctor's charge.");
        RuleFor(x => x.DoctorCharge)
            .GreaterThanOrEqualTo(0)
            .When(x => x.DoctorCharge.HasValue)
            .WithMessage("The doctor's charge cannot be negative.");
        RuleFor(x => x.UnitPrice)
            .GreaterThanOrEqualTo(x => x.DoctorCharge!.Value)
            .When(x => x.DoctorCharge.HasValue)
            .WithMessage("The charge must include the doctor's charge.");

        // ADR-162: an "Others - Specify" procedure, injection or scan — named at the counter, with
        // its running cost (and a procedure's or scan's doctor's charge) entered, never linked to
        // the Price List, and never charged at less than what it costs.
        RuleFor(x => x.CustomServiceName)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .When(x => x.CustomServiceName is not null)
            .WithMessage("Type what the \"Others\" item is.")
            .MaximumLength(100);
        RuleFor(x => x.BillingType)
            .Must(type => type is BillingType.Procedure or BillingType.Injection or BillingType.Radiology)
            .When(IsOthersLine)
            .WithMessage("Only a procedure, injection or scan can be an \"Others\" item.");
        RuleFor(x => x)
            .Must(x => string.IsNullOrWhiteSpace(x.ServiceId) && x.PackageId is null && x.RateOptionId is null && !x.IsBedside)
            .When(IsOthersLine)
            .WithMessage("An \"Others\" item isn't a Price List item, so it has no service, package, rate option or bedside add-on.")
            .WithName("CustomServiceName");
        RuleFor(x => x.RunningCost)
            .NotNull()
            .WithMessage("Enter the hospital's running cost for the \"Others\" item.")
            .GreaterThanOrEqualTo(0)
            .WithMessage("The running cost cannot be negative.")
            .When(IsOthersLine);
        RuleFor(x => x.RunningCost)
            .Null()
            .When(x => !IsOthersLine(x))
            .WithMessage("Only an \"Others\" item has a running cost entered at billing.");
        RuleFor(x => x.DoctorCharge)
            .NotNull()
            .When(x => IsOthersLine(x) && x.BillingType is BillingType.Procedure or BillingType.Radiology)
            .WithMessage("Enter the doctor's charge for the \"Others\" item (₹0 if none).");
        RuleFor(x => x.DoctorCharge)
            .Null()
            .When(x => IsOthersLine(x) && x.BillingType == BillingType.Injection)
            .WithMessage("An \"Others\" injection has no doctor's charge; put it in the running cost.");
        RuleFor(x => x)
            .Must(x => x.UnitPrice >= (x.RunningCost ?? 0m) + (x.DoctorCharge ?? 0m))
            .When(IsOthersLine)
            .WithMessage("The charge can't be less than the doctor's charge plus the running cost.")
            .WithName("UnitPrice");

        // Mirrors billingValidation.ts's consultationBillingSchema/serviceBillingSchema:
        // "Discount cannot exceed the charge".
        RuleFor(x => x)
            .Must(x => x.Discount <= x.Quantity * x.UnitPrice)
            .WithMessage("Discount cannot exceed the charge.")
            .WithName("Discount");
    }

    /// <summary>ADR-162: an "Others - Specify" line is one sent with a typed name.</summary>
    private static bool IsOthersLine(CreateInvoiceLineItemRequest item) => item.CustomServiceName is not null;
}

internal class VoidInvoiceRequestValidator : AbstractValidator<VoidInvoiceRequest>
{
    public VoidInvoiceRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}
