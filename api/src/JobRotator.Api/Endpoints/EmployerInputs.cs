using FluentValidation;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;

namespace JobRotator.Api.Endpoints;

/// <summary>What an employer sends to register. The email comes from the body because Clerk's session token does not carry one.</summary>
public record NewEmployerInput(string Name, string Contact, string Email, Location Location);

/// <summary>Only the fields that are sent change.</summary>
public record EmployerPatchInput(string? Name, string? Contact, Location? Location);

/// <summary>A <see cref="NewOpening"/> without the employer, who is always the caller.</summary>
public record NewOpeningInput(
    string Title,
    Category Field,
    WorkKind Kind,
    CoverReason? CoverReason,
    Location Location,
    Workplace Workplace,
    OpeningHours Hours,
    DateOnly Start,
    DateOnly? End,
    Pay? Pay,
    string Summary,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> RequiredCredentials,
    int Spots,
    RotationPlan? Rotation = null,
    string? Niche = null,
    bool OpenToAnyone = false)
{
    public NewOpening ToNewOpening(Guid employerId) => new(
        employerId, Title.Trim(), Field, Kind, CoverReason, Location, Workplace, Hours, Start, End, Pay, Summary.Trim(),
        [.. Requirements.Select(r => r.Trim())], [.. RequiredCredentials.Select(r => r.Trim())], Spots,
        Rotation, string.IsNullOrWhiteSpace(Niche) ? null : Niche.Trim(), OpenToAnyone);
}

/// <param name="EndWork">With closing: also end the work of anyone on it and cancel what is booked. Otherwise they keep it.</param>
public record OpeningStatusInput(OpeningStatus Status, bool EndWork = false);

/// <param name="NotStarted">They never came, rather than finishing today.</param>
public record EndWorkInput(bool NotStarted = false);

/// <summary>Everything about an opening that a company can correct. All of it is sent each time.</summary>
public record EditOpeningInput(string Title, string Summary, IReadOnlyList<string> Requirements, Pay? Pay, DateOnly Start, DateOnly? End);

/// <summary>Why the company is passing on the next person. Kept for admins, never shown to the member.</summary>
public record PassInput(string Reason);

public sealed class PassValidator : AbstractValidator<PassInput>
{
    public PassValidator() =>
        RuleFor(x => x.Reason).Must(v => v is not null && v.Trim().Length is >= 10 and <= 500)
            .WithMessage("Say why you are passing, in 10 to 500 characters. Job Rotator staff read every reason.");
}

/// <summary>A company accepting someone into a rotation role's group, or turning them down with a reason only staff read.</summary>
public record DecisionInput(bool? Accept, string? Reason = null);

public sealed class DecisionValidator : AbstractValidator<DecisionInput>
{
    public DecisionValidator()
    {
        RuleFor(x => x.Accept).NotNull().WithMessage("Say whether you accept this person.");
        RuleFor(x => x.Reason).Must(v => v is not null && v.Trim().Length is >= 10 and <= 500)
            .When(x => x.Accept == false)
            .WithMessage("Say why they are not right for this group, in 10 to 500 characters. Job Rotator staff read every reason.");
    }
}

/// <summary>An opening as its employer sees it in a list: the opening itself, without the line.</summary>
public record OpeningSummary(
    Guid Id,
    string Title,
    Category Field,
    WorkKind Kind,
    CoverReason? CoverReason,
    Location Location,
    Workplace Workplace,
    OpeningHours Hours,
    DateOnly Start,
    DateOnly? End,
    Pay? Pay,
    string Summary,
    IReadOnlyList<string> Requirements,
    IReadOnlyList<string> RequiredCredentials,
    int Spots,
    OpeningStatus Status,
    DateTimeOffset Posted,
    Origin Origin,
    RotationPlan? Rotation,
    string? Niche,
    bool OpenToAnyone)
{
    public static OpeningSummary From(Opening o) => new(
        o.Id, o.Title, o.Field, o.Kind, o.CoverReason, o.Location, o.Workplace, o.Hours, o.Start, o.End, o.Pay,
        o.Summary, o.Requirements, o.RequiredCredentials, o.Spots, o.Status, o.Posted, o.Origin, o.Rotation, o.Niche, o.OpenToAnyone);
}

/// <summary>
/// Applications counts the people who applied to it from the job board. FeaturedUntil is set while a paid Featured listing
/// runs, and stays as a past date after it ends.
/// </summary>
public record OpeningWithCounts(OpeningSummary Opening, QueueCounts Counts, int Applications = 0, DateTimeOffset? FeaturedUntil = null);

public sealed class NewEmployerValidator : AbstractValidator<NewEmployerInput>
{
    public NewEmployerValidator()
    {
        RuleFor(x => x.Name).Must(v => v is not null && v.Trim().Length is >= 2 and <= 120)
            .WithMessage("Enter your business name, between 2 and 120 characters.");
        RuleFor(x => x.Contact).Must(v => v is not null && v.Trim().Length is >= 2 and <= 80)
            .WithMessage("Enter a contact name, between 2 and 80 characters.");
        RuleFor(x => x.Email).Must(v => v is not null && v.Length <= 120 && System.Net.Mail.MailAddress.TryCreate(v, out var a) && a.Address == v)
            .WithMessage("Enter a valid email address.");
        RuleFor(x => x.Location).IsInEnum().WithMessage("Choose where you are based.");
    }
}

public sealed class EmployerPatchValidator : AbstractValidator<EmployerPatchInput>
{
    public EmployerPatchValidator()
    {
        When(x => x.Name is not null, () => RuleFor(x => x.Name!).Must(v => v.Trim().Length is >= 2 and <= 120)
            .WithMessage("Enter your business name, between 2 and 120 characters."));
        When(x => x.Contact is not null, () => RuleFor(x => x.Contact!).Must(v => v.Trim().Length is >= 2 and <= 80)
            .WithMessage("Enter a contact name, between 2 and 80 characters."));
        When(x => x.Location is not null, () => RuleFor(x => x.Location!.Value).IsInEnum()
            .WithMessage("Choose where you are based.").OverridePropertyName("location"));
    }
}

public sealed class NewOpeningValidator : AbstractValidator<NewOpeningInput>
{
    public NewOpeningValidator()
    {
        RuleFor(x => x.Title).Must(v => v is not null && v.Trim().Length >= 2).WithMessage("Add a job title.")
            .Must(v => v is null || v.Trim().Length <= 120).WithMessage("Keep the job title to 120 characters or fewer.");
        RuleFor(x => x.Field).IsInEnum().WithMessage("Choose a field.");
        RuleFor(x => x.Kind).IsInEnum().WithMessage("Choose the kind of work.");
        RuleFor(x => x.Location).IsInEnum().WithMessage("Choose a location.");
        RuleFor(x => x.Workplace).IsInEnum().WithMessage("Choose on-site, hybrid or remote.");
        RuleFor(x => x.Hours).IsInEnum().WithMessage("Choose full time or part time.");
        RuleFor(x => x.Spots).GreaterThanOrEqualTo(1).WithMessage("At least one person.")
            .LessThanOrEqualTo(50).WithMessage("Choose between 1 and 50 people.");
        RuleFor(x => x.Summary).Must(v => v is not null && v.Trim().Length >= 1).WithMessage("Describe the work in a sentence or two.")
            .Must(v => v is null || v.Trim().Length <= 600).WithMessage("Keep the summary to 600 characters or fewer.");
        // Same three rules, in the same order and words, as openingSchema in src/lib/platform/schemas.ts.
        RuleFor(x => x.CoverReason)
            .Must((x, reason) => x.Kind != WorkKind.Cover || reason is not null).WithMessage("Choose why cover is needed.");
        RuleFor(x => x.CoverReason)
            .Must((x, reason) => x.Kind == WorkKind.Cover || reason is null).WithMessage("A reason applies to cover work only.");
        RuleFor(x => x.CoverReason).Must(r => r is null || Enum.IsDefined(r.Value)).WithMessage("Choose why cover is needed.");
        RuleFor(x => x.End).Cascade(CascadeMode.Stop)
            .Must((x, end) => x.Kind == WorkKind.Permanent || end is not null).WithMessage("Add an end date.")
            .Must((x, end) => end is null || end >= x.Start).WithMessage("The end date is before the start.");
        When(x => x.Pay is not null, () =>
        {
            RuleFor(x => x.Pay!.Amount).GreaterThan(0).WithMessage("Pay must be above zero.").OverridePropertyName("pay.amount");
            RuleFor(x => x.Pay!.Period).IsInEnum().WithMessage("Choose how the pay is counted.").OverridePropertyName("pay.period");
        });
        RuleFor(x => x.Requirements).Must(v => v is not null && v.Count <= 8 && v.All(s => s is { Length: >= 1 and <= 140 }))
            .WithMessage("List up to 8 requirements, each up to 140 characters.");
        RuleFor(x => x.RequiredCredentials).Must(v => v is not null && v.Count <= 10 && v.All(s => s is { Length: >= 1 and <= 100 }))
            .WithMessage("List up to 10 required credentials, each up to 100 characters.");
        // Same rules and words as openingSchema in src/lib/platform/schemas.ts. Whether the niche is on the list is checked
        // against the database by the endpoint, since admins can add niches.
        RuleFor(x => x.Niche).Must(v => v is null || v.Trim().Length <= 60).WithMessage("Choose a niche from the list.");
        RuleFor(x => x.Niche).Must((x, v) => string.IsNullOrWhiteSpace(v) || !x.OpenToAnyone)
            .WithMessage("Choose a niche or open the role to anyone, not both.");
        When(x => x.Rotation is not null, () =>
        {
            RuleFor(x => x.Rotation!.GroupSize).InclusiveBetween(RotationPlan.MinGroup, RotationPlan.MaxGroup)
                .WithMessage("Choose a group of 5 to 7 people.").OverridePropertyName("rotation.groupSize");
            RuleFor(x => x.Rotation!.StintWeeks).InclusiveBetween(RotationPlan.MinWeeks, RotationPlan.MaxWeeks)
                .WithMessage("Choose stints of 2 to 13 weeks.").OverridePropertyName("rotation.stintWeeks");
            RuleFor(x => x.Spots).Equal(1).WithMessage("A rotation role has one person on a stint at a time.");
            // The last stint is cut short to fit the end date, but a role over before a second person could start is not a rotation.
            RuleFor(x => x.End).Must((x, end) => end is null || end < x.Start || end >= x.Start.AddDays(7 * x.Rotation!.StintWeeks))
                .WithMessage(x => $"This ends before a second person could start. End it on or after {x.Start.AddDays(7 * x.Rotation!.StintWeeks):MMM d, yyyy}, or choose a one-off line.");
        });
    }
}

public sealed class OpeningStatusValidator : AbstractValidator<OpeningStatusInput>
{
    public OpeningStatusValidator()
    {
        RuleFor(x => x.EndWork).Must((x, end) => !end || x.Status == OpeningStatus.Closed).WithMessage("Work only ends with the role when you close it.");
        RuleFor(x => x.Status).Must(s => s is OpeningStatus.Open or OpeningStatus.Paused or OpeningStatus.Closed)
            .WithMessage("Choose open, paused or closed.");
    }
}
