using System.Globalization;
using HMS.Modules.ActivityLog.Application;
using HMS.Modules.ActivityLog.Contracts;
using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.IPD.Application.Mapping;
using HMS.Modules.IPD.Contracts;
using HMS.Modules.IPD.Domain;
using HMS.Modules.Patients.Application;
using HMS.Shared.Kernel;
using Microsoft.Extensions.Logging;
using IpNumberTrigger = HMS.Modules.Patients.Contracts.IpNumberTrigger;

namespace HMS.Modules.IPD.Application;

/// <summary>
/// Public (not internal): AdmissionAdvancesController — which ASP.NET Core requires to be a
/// public class with a public constructor for controller discovery/DI activation — takes this
/// as a constructor dependency; a public constructor cannot have an internal parameter type
/// (CS0051).
/// </summary>
public interface IAdmissionAdvanceService
{
    Task<Result<AdmissionAdvanceResponse>> CreateAsync(Guid admissionId, CreateAdmissionAdvanceRequest request, Guid? actorId, CancellationToken cancellationToken);

    /// <summary>Corrects a recorded advance (ADR-290). <paramref name="canEditAnyDay"/>: the caller
    /// may change one from an earlier day too, not just today's.</summary>
    Task<Result<AdmissionAdvanceResponse>> UpdateAsync(
        Guid admissionId, Guid advanceId, CreateAdmissionAdvanceRequest request, Guid? actorId, bool canEditAnyDay, CancellationToken cancellationToken);

    /// <summary>The admission's advances, oldest first. <paramref name="canEdit"/> and
    /// <paramref name="canEditAnyDay"/> are the caller's rights, and decide each one's CanEdit.</summary>
    Task<Result<IReadOnlyList<AdmissionAdvanceResponse>>> GetByAdmissionIdAsync(
        Guid admissionId, bool canEdit, bool canEditAnyDay, CancellationToken cancellationToken);
}

internal class AdmissionAdvanceService : IAdmissionAdvanceService
{
    private readonly IAdmissionAdvanceRepository _repository;
    private readonly IAdmissionRepository _admissionRepository;
    private readonly IPatientVisitService _patientVisitService;
    private readonly IActivityLogService _activityLog;
    private readonly ILogger<AdmissionAdvanceService> _logger;

    public AdmissionAdvanceService(
        IAdmissionAdvanceRepository repository,
        IAdmissionRepository admissionRepository,
        IPatientVisitService patientVisitService,
        IActivityLogService activityLog,
        ILogger<AdmissionAdvanceService> logger)
    {
        _repository = repository;
        _admissionRepository = admissionRepository;
        _patientVisitService = patientVisitService;
        _activityLog = activityLog;
        _logger = logger;
    }

    public async Task<Result<AdmissionAdvanceResponse>> CreateAsync(Guid admissionId, CreateAdmissionAdvanceRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var admission = await _admissionRepository.GetByIdAsync(admissionId, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionAdvanceResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{admissionId}' was not found.");
        }

        var advance = AdmissionAdvance.Create(admissionId, request.Amount, request.Method, request.ReferenceNumber, request.Remarks, actorId);

        await _repository.AddAsync(advance, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);

        var ipNumber = await IssueIpNumberAsync(admission, actorId, cancellationToken);

        return Result<AdmissionAdvanceResponse>.Success(advance.ToResponse() with { IpNumber = ipNumber });
    }

    /// <summary>
    /// ADR-104: an IP/Day Care/Observation visit gets its IP No once an advance is paid on its
    /// admission. Asking again for a visit that already has its number changes nothing, which
    /// also means any later advance retries one that failed. Best-effort, like Billing's OP No
    /// step (ADR-103): the advance is already saved and must never fail because of this, so a
    /// failure is logged instead. Returns the linked visit's IP No, or null if there's no linked
    /// visit or it failed.
    /// </summary>
    private async Task<string?> IssueIpNumberAsync(Admission admission, Guid? actorId, CancellationToken cancellationToken)
    {
        if (admission.VisitId is not { } visitId)
        {
            return null;
        }

        try
        {
            var result = await _patientVisitService.AssignIpNumberAsync(admission.PatientId, visitId, IpNumberTrigger.AdvancePaid, actorId, cancellationToken);
            if (result is not { IsSuccess: true, Value: { } visit })
            {
                _logger.LogWarning(
                    "Patients: could not issue an IP No for visit '{VisitId}' after an advance on admission '{AdmissionId}' — {ErrorCode}: {Error}",
                    visitId, admission.Id, result?.ErrorCode, result?.Error);
                return null;
            }

            return visit.VisitNumber;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Patients: issuing an IP No for visit '{VisitId}' after an advance on admission '{AdmissionId}' threw unexpectedly — the advance itself was still saved.", visitId, admission.Id);
            return null;
        }
    }

    public async Task<Result<AdmissionAdvanceResponse>> UpdateAsync(
        Guid admissionId, Guid advanceId, CreateAdmissionAdvanceRequest request, Guid? actorId, bool canEditAnyDay, CancellationToken cancellationToken)
    {
        var admission = await _admissionRepository.GetByIdAsync(admissionId, cancellationToken);
        if (admission is null)
        {
            return Result<AdmissionAdvanceResponse>.Failure(IPDErrorCodes.NotFound, $"Admission '{admissionId}' was not found.");
        }

        var advance = (await _repository.GetByAdmissionIdAsync(admissionId, cancellationToken)).FirstOrDefault(a => a.Id == advanceId);
        if (advance is null)
        {
            return Result<AdmissionAdvanceResponse>.Failure(IPDErrorCodes.NotFound, $"Advance '{advanceId}' was not found on this admission.");
        }

        if (EditBlockReason(advance, admission, canEditAnyDay) is { } reason)
        {
            return Result<AdmissionAdvanceResponse>.Failure(IPDErrorCodes.AdvanceLocked, reason);
        }

        var before = advance.ToResponse();
        advance.Update(request.Amount, request.Method, request.ReferenceNumber, request.Remarks, actorId);
        await _repository.SaveChangesAsync(cancellationToken);

        var after = advance.ToResponse() with { CanEdit = true };
        var changes = DescribeChanges(before, after);
        if (changes.Count > 0)
        {
            // Best-effort audit write (never throws — see IActivityLogService).
            await _activityLog.LogAsync(new ActivityLogRequest
            {
                Action = ActivityLogActions.Update,
                Module = ActivityLogModules.Billing,
                EntityType = "AdmissionAdvance",
                EntityId = advance.Id.ToString(),
                EntityReference = admission.AdmissionNumber,
                Description = $"Edited the IP advance of {HospitalTimeZone.DateAt(advance.CreatedAt).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} on {admission.AdmissionNumber}: {string.Join("; ", changes)}",
                OldValues = LoggedValues(before),
                NewValues = LoggedValues(after),
                UserId = actorId,
            }, cancellationToken);
        }

        return Result<AdmissionAdvanceResponse>.Success(after);
    }

    private static string? EditBlockReason(AdmissionAdvance advance, Admission admission, bool canEditAnyDay)
        => AdvanceEditRule.BlockReason(advance.CreatedAt, admission.FinalInvoiceId is not null, canEditAnyDay, HospitalTimeZone.Today);

    private static List<string> DescribeChanges(AdmissionAdvanceResponse before, AdmissionAdvanceResponse after)
    {
        var changes = new List<string>();
        if (before.Amount != after.Amount) changes.Add($"amount {Money(before.Amount)} → {Money(after.Amount)}");
        if (before.Method != after.Method) changes.Add($"method {before.Method} → {after.Method}");
        if (before.ReferenceNumber != after.ReferenceNumber) changes.Add($"reference {before.ReferenceNumber ?? "none"} → {after.ReferenceNumber ?? "none"}");
        if (before.Remarks != after.Remarks) changes.Add("remarks changed");
        return changes;
    }

    private static object LoggedValues(AdmissionAdvanceResponse advance)
        => new { advance.Amount, Method = advance.Method.ToString(), advance.ReferenceNumber, advance.Remarks };

    private static string Money(decimal amount) => "₹" + amount.ToString("#,##0.00", CultureInfo.InvariantCulture);

    public async Task<Result<IReadOnlyList<AdmissionAdvanceResponse>>> GetByAdmissionIdAsync(
        Guid admissionId, bool canEdit, bool canEditAnyDay, CancellationToken cancellationToken)
    {
        var admission = await _admissionRepository.GetByIdAsync(admissionId, cancellationToken);
        if (admission is null)
        {
            return Result<IReadOnlyList<AdmissionAdvanceResponse>>.Failure(IPDErrorCodes.NotFound, $"Admission '{admissionId}' was not found.");
        }

        var advances = await _repository.GetByAdmissionIdAsync(admissionId, cancellationToken);
        return Result<IReadOnlyList<AdmissionAdvanceResponse>>.Success(
            advances.Select(a => a.ToResponse() with { CanEdit = canEdit && EditBlockReason(a, admission, canEditAnyDay) is null }).ToList());
    }
}
