using HMS.Modules.Billing.Contracts;
using HMS.Modules.IPD.Application.Abstractions;
using HMS.Modules.Patients.Application;

namespace HMS.Modules.IPD.Application;

/// <summary>
/// ADR-257: the IP advances taken in a period, for Billing's collections list — an advance is
/// money taken on the day it's taken, before there's any bill. Billing can't reference IPD, so it
/// asks through <see cref="IIpAdvanceReceipts"/>, which this implements.
/// </summary>
internal sealed class IpAdvanceReceipts : IIpAdvanceReceipts
{
    private readonly IAdmissionAdvanceRepository _advanceRepository;
    private readonly IPatientService _patientService;

    public IpAdvanceReceipts(IAdmissionAdvanceRepository advanceRepository, IPatientService patientService)
    {
        _advanceRepository = advanceRepository;
        _patientService = patientService;
    }

    public async Task<IReadOnlyList<IpAdvanceReceipt>> GetTakenAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken)
    {
        var taken = await _advanceRepository.GetTakenAsync(fromUtc, toUtc, cancellationToken);
        if (taken.Count == 0)
        {
            return [];
        }

        // Named as on the final bill (IPDBillingService). A patient that can't be found keeps the
        // money listed, with no name.
        var patients = new Dictionary<Guid, (string Name, string Uhid)>();
        foreach (var patientId in taken.Select(row => row.PatientId).Distinct())
        {
            var patient = await _patientService.GetByIdAsync(patientId, cancellationToken);
            if (patient is { IsSuccess: true, Value: { } found })
            {
                patients[patientId] = ($"{found.FirstName} {found.LastName}".Trim(), found.Uhid);
            }
        }

        return taken
            .Select(row =>
            {
                var (name, uhid) = patients.GetValueOrDefault(row.PatientId, (string.Empty, string.Empty));
                return new IpAdvanceReceipt
                {
                    AdvanceId = row.Advance.Id,
                    TakenAt = row.Advance.CreatedAt,
                    Amount = row.Advance.Amount,
                    Method = IPDBillingService.ToBillingMethod(row.Advance.Method),
                    ReferenceNumber = row.Advance.ReferenceNumber,
                    PatientId = row.PatientId,
                    PatientName = name,
                    PatientUhid = uhid,
                    AdmissionNumber = row.AdmissionNumber,
                };
            })
            .ToList();
    }
}
