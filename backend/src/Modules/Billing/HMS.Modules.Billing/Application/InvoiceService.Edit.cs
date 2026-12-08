using System.Globalization;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.Billing.Application.Mapping;
using HMS.Modules.Billing.Contracts;
using HMS.Modules.Billing.Domain;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Patients.Contracts;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Billing.Application;

/// <summary>
/// Bill editing (ADR-193): a counter bill made today can be corrected in place — keeping its
/// number — instead of being cancelled and billed again. A Super Admin can correct a bill from
/// any day (ADR-223). While nothing on it is paid its lines can be changed, added and removed,
/// priced and checked exactly as a new bill's are; once anything is paid the amounts are locked
/// and only the consultants can change. Either way the bill can move to another patient or
/// visit. Its lab order follows it.
/// </summary>
internal partial class InvoiceService
{
    private const string EditReloadMessage = "This bill was changed meanwhile. Reload it and edit again.";

    public async Task<Result<InvoiceEditStatusResponse>> GetEditStatusAsync(Guid id, bool isSuperAdmin, CancellationToken cancellationToken)
    {
        var invoice = await _repository.GetByIdAsync(id, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceEditStatusResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{id}' was not found.");
        }

        // The completed-scan lock (ADR-212) counts only when nothing else stops the edit, so the
        // page can tell "show the scan popup" apart from every older reason (button hidden).
        var ruleReason = await GetEditBlockReasonAsync(invoice, isSuperAdmin, cancellationToken);
        var scanReason = ruleReason is null ? CompletedScanLock.EditReason(invoice, isSuperAdmin) : null;
        var reason = ruleReason ?? scanReason;
        return Result<InvoiceEditStatusResponse>.Success(new InvoiceEditStatusResponse
        {
            CanEdit = reason is null,
            Reason = reason,
            LockedByCompletedScan = scanReason is not null,
            AmountsLocked = invoice.Items.Any(i => i.PaymentStatus == PaymentStatus.Paid),
            LabStartedLineIds = reason is null ? [.. await LabStartedLinesAsync(invoice, cancellationToken)] : [],
        });
    }

    /// <summary>
    /// Why <paramref name="invoice"/> can't be edited, or null if it can. The same bills a
    /// cancellation can be asked for (InvoiceRevertService): OP and Emergency counter bills made
    /// today, hospital time — an older bill is a settled day's collection. A Super Admin can edit
    /// a bill from any day (ADR-223): a paid bill's amounts stay locked whatever its date, so the
    /// day's collection doesn't change. A bill with a discount, or with a cancellation waiting, is
    /// left alone: both are decisions already taken on the bill as it stands.
    /// </summary>
    private async Task<string?> GetEditBlockReasonAsync(Invoice invoice, bool isSuperAdmin, CancellationToken cancellationToken)
    {
        if (invoice.IsVoided)
        {
            return invoice.IsReverted ? "This bill has been cancelled, so it can't be edited." : "This bill has been voided, so it can't be edited.";
        }

        if (invoice.Items.Any(i => i.BillingType is BillingType.Pharmacy or BillingType.InpatientCharge))
        {
            return "Only OP bills can be edited — this bill has pharmacy or inpatient charges.";
        }

        if (invoice.EncounterType is not (null or VisitType.OP or VisitType.Emergency))
        {
            return $"Only OP and Emergency bills can be edited — this bill belongs to a {invoice.EncounterType} visit.";
        }

        var billDate = InvoiceRevertService.HospitalDate(invoice.CreatedAt);
        if (!isSuperAdmin && billDate != InvoiceRevertService.HospitalDate(_clock.GetUtcNow().UtcDateTime))
        {
            return $"Only today's bills can be edited — this bill is from {billDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}.";
        }

        if (invoice.DiscountStatus == InvoiceDiscountRequestStatus.Pending)
        {
            return "This bill has a discount waiting for approval, so it can't be edited.";
        }

        if (invoice.Items.Any(i => i.Discount > 0))
        {
            return "This bill has a discount, so it can't be edited. Cancel it and bill again instead.";
        }

        if (await _revertRequestRepository.HasPendingAsync(invoice.Id, cancellationToken))
        {
            return "This bill has a cancellation request waiting for Super Admin approval, so it can't be edited.";
        }

        return null;
    }

    /// <summary>The bill's lines whose tests the lab has started on. Best-effort: if the
    /// Laboratory module can't be asked, none count as started (Laboratory still won't take a
    /// started test off its order, see ILabOrderService.SyncFromInvoiceAsync).</summary>
    private async Task<IReadOnlyCollection<Guid>> LabStartedLinesAsync(Invoice invoice, CancellationToken cancellationToken)
    {
        if (!invoice.Items.Any(RaisesLabOrder))
        {
            return [];
        }

        try
        {
            return await _labOrderService.GetStartedInvoiceLinesAsync(invoice.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Laboratory: could not check which tests on invoice '{InvoiceId}' the lab has started — treated as none.", invoice.Id);
            return [];
        }
    }

    public async Task<Result<InvoiceResponse>> UpdateAsync(Guid id, UpdateInvoiceRequest request, BillingActor actor, CancellationToken cancellationToken)
    {
        var actorId = actor.UserId;

        var invoice = await _repository.GetByIdAsync(id, cancellationToken);
        if (invoice is null)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.NotFound, $"Invoice '{id}' was not found.");
        }

        if ((await GetEditBlockReasonAsync(invoice, actor.IsSuperAdmin, cancellationToken) ?? CompletedScanLock.EditReason(invoice, actor.IsSuperAdmin)) is { } blocked)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.EditNotAllowed, blocked);
        }

        if (request.Items.Count == 0)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.EmptyInvoice, "At least one billing item is required.");
        }

        if (request.Items.Any(i => i.Discount > 0))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.EditNotAllowed, "A discount can't be added when editing a bill.");
        }

        // Which saved line each row is.
        var savedLines = invoice.Items.ToDictionary(i => i.Id);
        var rowIds = request.Items.Where(i => i.Id is not null).Select(i => i.Id!.Value).ToList();
        if (rowIds.Count != rowIds.Distinct().Count() || rowIds.Any(rowId => !savedLines.ContainsKey(rowId)))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.LineItemNotFound, EditReloadMessage);
        }

        if (request.Items.Any(i => i.Id is { } rowId && savedLines[rowId].BillingType != i.BillingType))
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.EditNotAllowed, "A line can't change to another kind of service — remove it and add a new line instead.");
        }

        // The patient and visit the bill is for now, checked as for a new bill (ADR-117).
        var patientChanged = request.PatientId != invoice.PatientId;
        var visitChanged = request.VisitId != invoice.VisitId;
        var encounterType = invoice.EncounterType;
        if (patientChanged && !(await _patientService.GetByIdAsync(request.PatientId, cancellationToken)).IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(BillingErrorCodes.InvalidPatient, $"Patient '{request.PatientId}' was not found.");
        }

        if (patientChanged || visitChanged)
        {
            VisitType? visitType = null;
            if (request.VisitId != request.PatientId)
            {
                if (await _patientVisitService.GetByIdAsync(request.PatientId, request.VisitId, cancellationToken) is not { IsSuccess: true, Value: { } visit })
                {
                    return Result<InvoiceResponse>.Failure(
                        BillingErrorCodes.InvalidVisit,
                        $"Visit '{request.VisitId}' isn't one of this patient's visits. Reload the patient and choose the visit again.");
                }

                if (visit.VisitType is not (VisitType.OP or VisitType.Emergency))
                {
                    return Result<InvoiceResponse>.Failure(BillingErrorCodes.EditNotAllowed, $"A bill can only be moved to an OP or Emergency visit — this is a {visit.VisitType} visit.");
                }

                visitType = visit.VisitType;
            }

            encounterType = AccountCategoryRules.EncounterTypeFor(visitType, request.Items.Select(i => i.BillingType));
        }

        var labStarted = await LabStartedLinesAsync(invoice, cancellationToken);
        if (patientChanged && labStarted.Count > 0)
        {
            return Result<InvoiceResponse>.Failure(
                BillingErrorCodes.LabAlreadyStarted,
                "The lab has already collected a sample for this bill, so it can't be moved to another patient. Cancel it and bill the right patient instead.");
        }

        var before = invoice.ToResponse();
        var hadLabLines = invoice.Items.Any(RaisesLabOrder);
        var consultantsBefore = invoice.Items
            .Where(i => i.BillingType == BillingType.Consultation)
            .ToDictionary(i => i.Id, i => i.BilledConsultantId ?? i.ConsultantId);
        var changes = new List<string>();

        var applied = invoice.Items.Any(i => i.PaymentStatus == PaymentStatus.Paid)
            ? await ApplyPaidBillEditAsync(invoice, request, savedLines, changes, actorId, cancellationToken)
            : await ApplyUnpaidBillEditAsync(invoice, request, savedLines, labStarted, changes, actorId, cancellationToken);
        if (!applied.IsSuccess)
        {
            return Result<InvoiceResponse>.Failure(applied.ErrorCode!, applied.Error!);
        }

        var patientName = NameCase.Format(request.PatientName.Trim());
        var patientUhid = request.PatientUhid.Trim();
        if (patientChanged || visitChanged || patientName != invoice.PatientName || patientUhid != invoice.PatientUhid)
        {
            changes.Insert(0, patientChanged
                ? $"moved from {invoice.PatientName} ({invoice.PatientUhid}) to {patientName} ({patientUhid})"
                : visitChanged ? "moved to another visit" : $"patient shown as {patientName} ({patientUhid})");
            invoice.ChangePatient(request.PatientId, request.VisitId, patientName, patientUhid, encounterType, actorId);
        }

        // Nothing to save: the bill already reads as asked.
        if (changes.Count == 0)
        {
            return Result<InvoiceResponse>.Success(before);
        }

        if (invoice.NetAmount != before.NetAmount)
        {
            changes.Add($"total {ActivityLogMoney.Format(before.NetAmount)} → {ActivityLogMoney.Format(invoice.NetAmount)}");
        }

        await _repository.SaveChangesAsync(cancellationToken);

        // A Super Admin's edit of an older bill (ADR-223) names the bill's day, since it changes
        // that day's reports after the fact.
        var billDate = InvoiceRevertService.HospitalDate(invoice.CreatedAt);
        var olderBill = billDate != InvoiceRevertService.HospitalDate(_clock.GetUtcNow().UtcDateTime)
            ? $" (bill of {billDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})"
            : string.Empty;
        var after = invoice.ToResponse();
        await LogAsync(ActivityLogActions.Update, invoice, $"Edited invoice {invoice.InvoiceNumber}{olderBill}: {string.Join("; ", changes)}", before, after, actorId, cancellationToken);

        // A consultation's consultant corrected on a bill that stayed on its visit: the patient
        // waits in the new doctor's queue now, not the old one's (ADR-199).
        if (!patientChanged && !visitChanged && invoice.VisitId != invoice.PatientId)
        {
            await MoveChangedConsultationsAsync(invoice, consultantsBefore, actorId, cancellationToken);
        }

        // The bill may now be on a visit whose consultation is paid (moved, or a ₹0 consultation
        // added) — that visit gets its OP No (ADR-103) and its OPD tokens (ADR-199). A visit it
        // left keeps any it was given.
        var (opNumber, tokens) = await IssueOpNumberIfConsultationPaidAsync(invoice, actorId, cancellationToken);

        if (hadLabLines || invoice.Items.Any(RaisesLabOrder))
        {
            await SyncLabOrderAsync(invoice, actorId, cancellationToken);
        }

        return Result<InvoiceResponse>.Success(after with { OpNumber = opNumber, Tokens = tokens });
    }

    /// <summary>
    /// ADR-199: for each consultation line whose consultant this edit changed, moves the visit's
    /// line for the old consultant to the new one (only while the patient hasn't been seen —
    /// see IPatientVisitService.MoveConsultationAsync). That clears its token, so the token hook
    /// that runs next gives one in the new consultant's queue. Best-effort: the edit is saved and
    /// never fails because of this.
    /// </summary>
    private async Task MoveChangedConsultationsAsync(Invoice invoice, IReadOnlyDictionary<Guid, string?> consultantsBefore, Guid? actorId, CancellationToken cancellationToken)
    {
        foreach (var line in invoice.Items.Where(i => i.BillingType == BillingType.Consultation))
        {
            if (!consultantsBefore.TryGetValue(line.Id, out var oldConsultant)
                || !Guid.TryParse(oldConsultant, out var fromConsultantId)
                || !Guid.TryParse(line.BilledConsultantId ?? line.ConsultantId, out var toConsultantId)
                || fromConsultantId == toConsultantId
                || !Guid.TryParse(line.DepartmentId, out var toDepartmentId))
            {
                continue;
            }

            try
            {
                var moved = await _patientVisitService.MoveConsultationAsync(invoice.PatientId, invoice.VisitId, fromConsultantId, toConsultantId, toDepartmentId, actorId, cancellationToken);
                if (!moved.IsSuccess)
                {
                    _logger.LogWarning(
                        "Patients: could not move visit '{VisitId}' to consultant '{ConsultantId}' after invoice '{InvoiceId}' was edited — {ErrorCode}: {Error}",
                        invoice.VisitId, toConsultantId, invoice.Id, moved.ErrorCode, moved.Error);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Patients: moving visit '{VisitId}' to consultant '{ConsultantId}' after invoice '{InvoiceId}' was edited threw unexpectedly — the edit itself still succeeded.", invoice.VisitId, toConsultantId, invoice.Id);
            }
        }
    }

    /// <summary>
    /// A bill with something paid: the money is settled, so every saved line must come back
    /// billed exactly as it was — only its consultant and department may change. A consultation's
    /// new consultant must offer its consultation type, and its cost becomes that consultant's
    /// share (ADR-153); other lines keep their cost, which doesn't depend on the consultant.
    /// </summary>
    private async Task<Result> ApplyPaidBillEditAsync(
        Invoice invoice,
        UpdateInvoiceRequest request,
        IReadOnlyDictionary<Guid, InvoiceLineItem> savedLines,
        List<string> changes,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        const string LockedMessage = "This bill is paid, so only the consultant and the patient can be changed. To change what was billed, cancel the bill and bill again.";
        if (request.Items.Count != savedLines.Count
            || request.Items.Any(row => row.Id is not { } rowId || !IsBilledAsSaved(savedLines[rowId], row)))
        {
            return Result.Failure(BillingErrorCodes.PaidAmountsLocked, LockedMessage);
        }

        var changed = request.Items
            .Where(row => !IsSameConsultant(savedLines[row.Id!.Value], row))
            .ToList();
        if (changed.Count == 0)
        {
            return Result.Success();
        }

        var offeredCheck = await ValidateConsultationTypesOfferedAsync(changed, cancellationToken);
        if (!offeredCheck.IsSuccess)
        {
            return offeredCheck;
        }

        var consultations = changed.Where(row => row.BillingType == BillingType.Consultation).ToList();
        var consultationCosts = await ResolveLineCostsAsync(
            consultations,
            new (decimal? Amount, decimal? DoctorCharge)[consultations.Count],
            new decimal?[consultations.Count],
            cancellationToken);

        foreach (var row in changed)
        {
            var line = savedLines[row.Id!.Value];
            var index = consultations.IndexOf(row);
            (decimal? UnitCost, decimal? UnitDoctorShare)? cost = index < 0
                ? null
                : (consultationCosts[index]?.UnitCost, consultationCosts[index]?.UnitDoctorShare);
            changes.Add(await DescribeConsultantChangeAsync(line, row, cancellationToken));
            invoice.ChangeLineConsultant(line.Id, row.DepartmentId, row.ConsultantId, cost, actorId);
        }

        return Result.Success();
    }

    /// <summary>
    /// A bill with nothing paid: its lines are checked and priced exactly as a new bill's
    /// (CreateAsync). A saved line that comes back changed is rewritten and costed again from
    /// today's Masters; one that comes back as it was keeps its cost. New lines are added first
    /// and missing ones removed last, so the bill always has a line. A Laboratory line the lab
    /// has started on can't be changed or removed — its consultant still can.
    /// </summary>
    private async Task<Result> ApplyUnpaidBillEditAsync(
        Invoice invoice,
        UpdateInvoiceRequest request,
        IReadOnlyDictionary<Guid, InvoiceLineItem> savedLines,
        IReadOnlyCollection<Guid> labStarted,
        List<string> changes,
        Guid? actorId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<CreateInvoiceLineItemRequest> items = request.Items;

        foreach (var startedId in labStarted.Where(savedLines.ContainsKey))
        {
            var row = request.Items.FirstOrDefault(i => i.Id == startedId);
            if (row is null || !IsBilledAsSaved(savedLines[startedId], row))
            {
                return Result.Failure(
                    BillingErrorCodes.LabAlreadyStarted,
                    $"The lab has already collected the sample for a {savedLines[startedId].BillingType} line on this bill, so that line can't be changed or removed — only its consultant can.");
            }
        }

        var chargeCheck = await ValidateConsultationChargesAsync(items, cancellationToken);
        if (!chargeCheck.IsSuccess)
        {
            return chargeCheck;
        }

        var offeredCheck = await ValidateConsultationTypesOfferedAsync(items, cancellationToken);
        if (!offeredCheck.IsSuccess)
        {
            return offeredCheck;
        }

        var bedsideCharges = await ResolveBedsideChargesAsync(items, cancellationToken);
        if (!bedsideCharges.IsSuccess)
        {
            return Result.Failure(bedsideCharges.ErrorCode!, bedsideCharges.Error!);
        }

        var doctorCharges = await ResolveDoctorChargesAsync(items, cancellationToken);
        if (!doctorCharges.IsSuccess)
        {
            return Result.Failure(doctorCharges.ErrorCode!, doctorCharges.Error!);
        }

        var lineCosts = await ResolveLineCostsAsync(items, bedsideCharges.Value!, doctorCharges.Value!, cancellationToken);

        int added = 0, revised = 0, removed = 0;
        for (var index = 0; index < request.Items.Count; index++)
        {
            var row = request.Items[index];
            var spec = new InvoiceLineItemSpec(
                row.BillingType,
                row.DepartmentId,
                row.ConsultantId,
                row.ServiceId,
                row.PackageId,
                row.Quantity,
                row.UnitPrice,
                Discount: 0m,
                DiscountApproved: false,
                DiscountApprovedBy: null,
                RateOptionId: row.RateOptionId,
                RateOptionName: row.RateOptionName,
                IsBedside: row.IsBedside,
                BedsideAmount: bedsideCharges.Value![index].Amount,
                BedsideDoctorCharge: bedsideCharges.Value![index].DoctorCharge,
                UnitCost: lineCosts[index]?.UnitCost,
                UnitDoctorShare: lineCosts[index]?.UnitDoctorShare,
                DoctorCharge: doctorCharges.Value![index],
                CustomServiceName: row.CustomServiceName);

            if (row.Id is not { } rowId)
            {
                invoice.AddLine(spec, actorId);
                added++;
                continue;
            }

            var line = savedLines[rowId];
            if (!IsSameLine(line, spec))
            {
                if (IsBilledAsSaved(line, row))
                {
                    changes.Add(await DescribeConsultantChangeAsync(line, row, cancellationToken));
                }
                else
                {
                    revised++;
                }

                invoice.ReviseLine(rowId, spec, actorId);
            }
        }

        var keptIds = request.Items.Where(i => i.Id is not null).Select(i => i.Id!.Value).ToHashSet();
        foreach (var line in savedLines.Values.Where(l => !keptIds.Contains(l.Id)))
        {
            invoice.RemoveLine(line.Id, actorId);
            removed++;
        }

        if (added > 0)
        {
            changes.Add(added == 1 ? "added 1 line" : $"added {added} lines");
        }

        if (revised > 0)
        {
            changes.Add(revised == 1 ? "changed 1 line" : $"changed {revised} lines");
        }

        if (removed > 0)
        {
            changes.Add(removed == 1 ? "removed 1 line" : $"removed {removed} lines");
        }

        return Result.Success();
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Whether <paramref name="row"/> bills what <paramref name="line"/> bills, at the
    /// same price — everything but the consultant and department. A bedside amount or doctor's
    /// charge left out counts as unchanged.</summary>
    private static bool IsBilledAsSaved(InvoiceLineItem line, CreateInvoiceLineItemRequest row)
        => row.BillingType == line.BillingType
            && Normalize(row.ServiceId) == line.ServiceId
            && row.PackageId == line.PackageId
            && row.Quantity == line.Quantity
            && row.UnitPrice == line.UnitPrice
            && row.RateOptionId == line.RateOptionId
            && row.IsBedside == line.IsBedside
            && (row.BedsideAmount ?? line.BedsideAmount) == line.BedsideAmount
            && (row.DoctorCharge ?? line.DoctorCharge) == line.DoctorCharge
            && Normalize(row.CustomServiceName) == line.CustomServiceName;

    private static bool IsSameConsultant(InvoiceLineItem line, CreateInvoiceLineItemRequest row)
        => Normalize(row.ConsultantId) == (line.ConsultantId ?? line.BilledConsultantId)
            && Normalize(row.DepartmentId) == line.DepartmentId;

    /// <summary>Whether a saved unpaid line already reads as <paramref name="spec"/> — if so it
    /// is left alone, cost and all.</summary>
    private static bool IsSameLine(InvoiceLineItem line, InvoiceLineItemSpec spec)
        => Normalize(spec.DepartmentId) == line.DepartmentId
            && Normalize(spec.ConsultantId) == line.ConsultantId
            && Normalize(spec.ServiceId) == line.ServiceId
            && spec.PackageId == line.PackageId
            && spec.Quantity == line.Quantity
            && spec.UnitPrice == line.UnitPrice
            && spec.RateOptionId == line.RateOptionId
            && Normalize(spec.RateOptionName) == line.RateOptionName
            && spec.IsBedside == line.IsBedside
            && spec.BedsideAmount == line.BedsideAmount
            && spec.BedsideDoctorCharge == line.BedsideDoctorCharge
            && spec.DoctorCharge == line.DoctorCharge
            && Normalize(spec.CustomServiceName) == line.CustomServiceName;

    /// <summary>"Consultation consultant Dr. S. Karthikeyan → Dr. M. Ramalakshmi".</summary>
    private async Task<string> DescribeConsultantChangeAsync(InvoiceLineItem line, CreateInvoiceLineItemRequest row, CancellationToken cancellationToken)
    {
        var from = await ResolveConsultantNameAsync(line.ConsultantId ?? line.BilledConsultantId, cancellationToken) ?? "none";
        var to = await ResolveConsultantNameAsync(Normalize(row.ConsultantId), cancellationToken) ?? "none";
        return from == to ? $"{line.BillingType} department changed" : $"{line.BillingType} consultant {from} → {to}";
    }

    /// <summary>Keeps the bill's lab order in step with the edited bill. Best-effort, like
    /// raising it in CreateAsync: the edit is already saved and never fails because of this.</summary>
    private async Task SyncLabOrderAsync(Invoice invoice, Guid? actorId, CancellationToken cancellationToken)
    {
        try
        {
            string? source = null;
            if (invoice.VisitId != invoice.PatientId
                && await _patientVisitService.GetByIdAsync(invoice.PatientId, invoice.VisitId, cancellationToken) is { IsSuccess: true, Value: { } visit })
            {
                source = visit.VisitType.ToString();
            }

            var result = await _labOrderService.SyncFromInvoiceAsync(
                new CreateLabOrderFromInvoiceRequest
                {
                    InvoiceId = invoice.Id,
                    PatientId = invoice.PatientId,
                    PatientName = invoice.PatientName,
                    PatientUhid = invoice.PatientUhid,
                    VisitId = invoice.VisitId,
                    Source = source,
                    Lines = LabOrderLines(invoice),
                },
                actorId,
                cancellationToken);

            if (!result.IsSuccess)
            {
                _logger.LogWarning(
                    "Laboratory: could not update the lab order for edited invoice '{InvoiceId}' — {ErrorCode}: {Error}",
                    invoice.Id, result.ErrorCode, result.Error);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Laboratory: updating the lab order for edited invoice '{InvoiceId}' threw unexpectedly — the edit itself still succeeded.", invoice.Id);
        }
    }
}
