using System.Text.Json;
using HMS.Modules.Laboratory.Application.Abstractions;
using HMS.Modules.Laboratory.Contracts;
using HMS.Modules.Laboratory.Domain;
using Microsoft.Extensions.Logging;

namespace HMS.Modules.Laboratory.Application;

/// <summary>Laboratory Workflow → Reference Ranges (ADR-208): the lab's own ranges, read by the
/// result forms. Public for the same CS0051 reason as <see cref="ILabOrderService"/>:
/// LabReferenceRangesController takes it.</summary>
public interface ILabReferenceRangeService
{
    /// <summary>The saved ranges, or an empty list until the lab first saves them.</summary>
    Task<LabReferenceRangesResponse> GetAsync(CancellationToken cancellationToken);

    /// <summary>Replaces the saved ranges with <paramref name="request"/>'s (already validated),
    /// trimmed, with blank values and empty lines left out.</summary>
    Task<LabReferenceRangesResponse> UpdateAsync(LabReferenceRangesRequest request, Guid? actorId, CancellationToken cancellationToken);
}

internal class LabReferenceRangeService : ILabReferenceRangeService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly ILabSettingsRepository _repository;
    private readonly ILogger<LabReferenceRangeService> _logger;

    public LabReferenceRangeService(ILabSettingsRepository repository, ILogger<LabReferenceRangeService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<LabReferenceRangesResponse> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await _repository.GetAsync(cancellationToken);
        return settings is null
            ? new LabReferenceRangesResponse()
            : new LabReferenceRangesResponse { Entries = Deserialize(settings.ReferenceRangesJson), SavedAt = settings.UpdatedAt ?? settings.CreatedAt };
    }

    public async Task<LabReferenceRangesResponse> UpdateAsync(LabReferenceRangesRequest request, Guid? actorId, CancellationToken cancellationToken)
    {
        var entries = request.Entries.Select(Normalize).Where(entry => entry is not null).Select(entry => entry!).ToList();
        var json = JsonSerializer.Serialize(new LabReferenceRangesRequest { Entries = entries }, JsonOptions);

        var settings = await _repository.GetAsync(cancellationToken);
        if (settings is null)
        {
            settings = LabSettings.Create(json, actorId);
            await _repository.AddAsync(settings, cancellationToken);
        }
        else
        {
            settings.UpdateReferenceRanges(json, actorId);
        }

        await _repository.SaveChangesAsync(cancellationToken);
        return new LabReferenceRangesResponse { Entries = entries, SavedAt = settings.UpdatedAt ?? settings.CreatedAt };
    }

    // Trims everything and drops what is blank, so an untouched line on the page doesn't become
    // an entry that hides the built-in range.
    private static LabReferenceRangeEntry? Normalize(LabReferenceRangeEntry entry)
    {
        var normalized = new LabReferenceRangeEntry
        {
            Key = entry.Key.Trim(),
            Unit = Clean(entry.Unit),
            All = Normalize(entry.All),
            Male = Normalize(entry.Male),
            Female = Normalize(entry.Female),
            Child = Normalize(entry.Child),
            Text = Clean(entry.Text),
        };

        return normalized is { Unit: null, All: null, Male: null, Female: null, Child: null, Text: null } ? null : normalized;
    }

    private static LabRangeBounds? Normalize(LabRangeBounds? bounds)
    {
        var low = Clean(bounds?.Low);
        var high = Clean(bounds?.High);
        return low is null && high is null ? null : new LabRangeBounds { Low = low, High = high };
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // A row that no longer parses gives no ranges (the built-in ones apply) rather than breaking
    // result entry — the next save rewrites it.
    private IReadOnlyList<LabReferenceRangeEntry> Deserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<LabReferenceRangesRequest>(json, JsonOptions)?.Entries ?? [];
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(exception, "Stored lab reference ranges could not be read; using the built-in ranges.");
            return [];
        }
    }
}
