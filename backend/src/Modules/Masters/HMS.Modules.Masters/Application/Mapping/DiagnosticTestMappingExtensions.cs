using HMS.Modules.Masters.Contracts;
using HMS.Modules.Masters.Domain;

namespace HMS.Modules.Masters.Application.Mapping;

internal static class DiagnosticTestMappingExtensions
{
    public static DiagnosticTestResponse ToResponse(this DiagnosticTest diagnosticTest) => new()
    {
        Id = diagnosticTest.Id,
        Name = diagnosticTest.Name,
        ServiceType = diagnosticTest.ServiceType,
        Category = diagnosticTest.Category,
        Price = diagnosticTest.Price,
        CostPrice = diagnosticTest.CostPrice,
        IsOutsourced = diagnosticTest.IsOutsourced,
        ReferenceLab = diagnosticTest.ReferenceLab,
        IsActive = diagnosticTest.IsActive,
        SortOrder = diagnosticTest.SortOrder,
        DoctorChargeAtBilling = diagnosticTest.DoctorChargeAtBilling,
        DoctorCharge = diagnosticTest.DoctorCharge,
        CreatedAt = diagnosticTest.CreatedAt,
        UpdatedAt = diagnosticTest.UpdatedAt,
    };
}
