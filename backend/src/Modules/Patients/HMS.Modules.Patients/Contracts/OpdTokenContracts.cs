namespace HMS.Modules.Patients.Contracts;

/// <summary>How a token reads on screen and on paper (ADR-199): "R-3" for the third Regular
/// patient of a consultant's day, "P-1" for the first Priority one.</summary>
public static class OpdTokenLabel
{
    public static string Format(OpdTokenQueue queue, int number)
        => $"{(queue == OpdTokenQueue.Priority ? "P" : "R")}-{number}";

    public static string? Format(OpdTokenQueue? queue, int? number)
        => queue is { } q && number is { } n ? Format(q, n) : null;
}

/// <summary>One paid consultation on a visit's bill, as Billing hands it to
/// IPatientVisitService.AssignOpTokensAsync (ADR-199): the consultant billed and the
/// consultation type billed, which decides the token queue.</summary>
public sealed record PaidConsultation(Guid ConsultantId, Guid? ConsultationTypeId);

/// <summary>A consultation line's OPD token (ADR-199).</summary>
public record OpdTokenResponse
{
    public Guid ConsultationId { get; init; }
    public Guid ConsultantId { get; init; }
    public DateOnly TokenDate { get; init; }
    public OpdTokenQueue TokenQueue { get; init; }
    public int TokenNumber { get; init; }
    /// <summary>"R-3" / "P-1".</summary>
    public string TokenLabel { get; init; } = string.Empty;
}
