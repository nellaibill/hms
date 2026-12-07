using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using HMS.Modules.Laboratory.Contracts;

namespace HMS.Modules.Laboratory.Application.Validators;

/// <summary>Reference Ranges page (ADR-208): each line once, numbers where a range is typed, and
/// low no higher than high.</summary>
internal partial class LabReferenceRangesRequestValidator : AbstractValidator<LabReferenceRangesRequest>
{
    public const int MaxEntries = 2000;

    /// <summary>The longest printed text a range may carry. It is copied into each result's
    /// reference range, which allows the same (LabResultParameter.ReferenceRange).</summary>
    public const int MaxTextLength = 2000;

    public LabReferenceRangesRequestValidator()
    {
        RuleFor(x => x.Entries).NotNull();
        RuleFor(x => x.Entries.Count).LessThanOrEqualTo(MaxEntries).When(x => x.Entries is not null)
            .WithMessage($"At most {MaxEntries} reference ranges can be saved.");
        RuleFor(x => x.Entries)
            .Must(entries => entries.Select(e => (e.Key ?? string.Empty).Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == entries.Count)
            .When(x => x.Entries is not null)
            .WithMessage("Each test line can have only one reference range.");

        RuleForEach(x => x.Entries).SetValidator(new LabReferenceRangeEntryValidator()).When(x => x.Entries is not null);
    }

    [GeneratedRegex(@"^[A-Za-z0-9]+:[A-Za-z0-9_-]+$")]
    internal static partial Regex KeyPattern();

    [GeneratedRegex(@"^-?\d+(\.\d+)?$|^-?\.\d+$")]
    internal static partial Regex NumberPattern();

    internal static bool IsNumberOrBlank(string? value)
        => string.IsNullOrWhiteSpace(value) || NumberPattern().IsMatch(value.Trim());

    internal static bool LowNotAboveHigh(LabRangeBounds bounds)
    {
        if (string.IsNullOrWhiteSpace(bounds.Low) || string.IsNullOrWhiteSpace(bounds.High)
            || !IsNumberOrBlank(bounds.Low) || !IsNumberOrBlank(bounds.High))
        {
            return true;
        }

        return decimal.Parse(bounds.Low.Trim(), CultureInfo.InvariantCulture) <= decimal.Parse(bounds.High.Trim(), CultureInfo.InvariantCulture);
    }
}

internal class LabReferenceRangeEntryValidator : AbstractValidator<LabReferenceRangeEntry>
{
    public LabReferenceRangeEntryValidator()
    {
        RuleFor(x => x.Key).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Key)
            .Must(key => LabReferenceRangesRequestValidator.KeyPattern().IsMatch(key.Trim()))
            .When(x => !string.IsNullOrWhiteSpace(x.Key))
            .WithMessage("'{PropertyValue}' is not a test line this page knows.");
        RuleFor(x => x.Unit).MaximumLength(30);
        RuleFor(x => x.Text).MaximumLength(LabReferenceRangesRequestValidator.MaxTextLength);

        RuleFor(x => x.All!).SetValidator(new LabRangeBoundsValidator("Range")).When(x => x.All is not null);
        RuleFor(x => x.Male!).SetValidator(new LabRangeBoundsValidator("Male range")).When(x => x.Male is not null);
        RuleFor(x => x.Female!).SetValidator(new LabRangeBoundsValidator("Female range")).When(x => x.Female is not null);
        RuleFor(x => x.Child!).SetValidator(new LabRangeBoundsValidator("Child range")).When(x => x.Child is not null);
    }
}

internal class LabRangeBoundsValidator : AbstractValidator<LabRangeBounds>
{
    public LabRangeBoundsValidator(string label)
    {
        RuleFor(x => x.Low).MaximumLength(20).Must(LabReferenceRangesRequestValidator.IsNumberOrBlank)
            .WithMessage($"{label}: low must be a number.");
        RuleFor(x => x.High).MaximumLength(20).Must(LabReferenceRangesRequestValidator.IsNumberOrBlank)
            .WithMessage($"{label}: high must be a number.");
        RuleFor(x => x).Must(LabReferenceRangesRequestValidator.LowNotAboveHigh)
            .WithName(label)
            .WithMessage($"{label}: low must not be higher than high.");
    }
}
