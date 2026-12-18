using Regex = System.Text.RegularExpressions.Regex;
using GeneratedRegexAttribute = System.Text.RegularExpressions.GeneratedRegexAttribute;
using FluentValidation;
using JobRotator.Api.Domain;

namespace JobRotator.Api.Endpoints;

/// <summary>
/// What someone sends to join: a <see cref="Member"/> without the fields the server owns (id, status, joined,
/// last placed, placements) and without credentials, which are added one at a time with their proof.
/// The email comes from the body because Clerk's session token does not carry one.
/// </summary>
public record NewMemberInput(
    string Name,
    string Email,
    string Phone,
    Location Location,
    bool AnyLocation,
    string Headline,
    string About,
    IReadOnlyList<Skill> Skills,
    IReadOnlyList<WorkKind> Kinds,
    Hours Hours,
    DateOnly AvailableFrom,
    IReadOnlyList<Group> Groups,
    string ReferredBy,
    MembershipId Plan);

/// <summary>Profile changes. Only the fields that are sent change; status is never one of them.</summary>
public record MemberPatchInput(
    string? Name,
    string? Phone,
    Location? Location,
    bool? AnyLocation,
    string? Headline,
    string? About,
    IReadOnlyList<Skill>? Skills,
    IReadOnlyList<WorkKind>? Kinds,
    Hours? Hours,
    DateOnly? AvailableFrom,
    IReadOnlyList<Group>? Groups,
    string? ReferredBy,
    MembershipId? Plan);

public record MemberStatusInput(MemberStatus Status);

public record MemberLine(Guid OpeningId, string Title, string Employer, int Place, QueueState State);

internal static partial class MemberRules
{
    [GeneratedRegex(@"^\+?[\d\s().-]{7,20}$")]
    private static partial Regex PhonePattern();

    public static IRuleBuilderOptions<T, string> Name<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => v is not null && v.Trim().Length is >= 2 and <= 80).WithMessage("Enter your full name, between 2 and 80 characters.");

    public static IRuleBuilderOptions<T, string> Phone<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => v is not null && PhonePattern().IsMatch(v.Trim())).WithMessage("Enter a phone number with 7 to 20 digits, for example 416-555-0100.");

    public static IRuleBuilderOptions<T, string> Headline<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => v is not null && v.Trim().Length <= 120).WithMessage("Keep your headline to 120 characters or fewer.");

    public static IRuleBuilderOptions<T, string> About<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => v is not null && v.Trim().Length <= 2000).WithMessage("Keep your about section to 2,000 characters or fewer.");

    public static IRuleBuilderOptions<T, string> ReferredBy<T>(this IRuleBuilder<T, string> rule) => rule
        .Must(v => v is not null && v.Trim().Length <= 120).WithMessage("Keep this to 120 characters or fewer.");

    public static IRuleBuilderOptions<T, IReadOnlyList<Skill>> Skills<T>(this IRuleBuilder<T, IReadOnlyList<Skill>> rule)
    {
        rule.ForEach(item => item.ChildRules(s =>
        {
            s.RuleFor(x => x.Field).IsInEnum().WithMessage("Choose a field.");
            s.RuleFor(x => x.Title).Must(t => t is not null && t.Trim().Length is >= 1 and <= 60)
                .WithMessage("Say what you do, in 60 characters or fewer.");
            s.RuleFor(x => x.Years).InclusiveBetween(0, 60).WithMessage("Years of experience must be between 0 and 60.");
        }));
        return rule
            .Must(v => v is { Count: >= 1 and <= 3 } && v.All(s => s is not null)).WithMessage("Add between 1 and 3 skills.")
            .Must(v => v is null || v.Any(s => s is null) || v.Select(s => s.Field).Distinct().Count() == v.Count).WithMessage("Pick a different field for each skill.");
    }

    public static IRuleBuilderOptions<T, IReadOnlyList<WorkKind>> Kinds<T>(this IRuleBuilder<T, IReadOnlyList<WorkKind>> rule) => rule
        .Must(v => v is { Count: > 0 } && v.All(Enum.IsDefined) && v.Distinct().Count() == v.Count)
        .WithMessage("Choose at least one kind of work.");

    public static IRuleBuilderOptions<T, IReadOnlyList<Group>> Groups<T>(this IRuleBuilder<T, IReadOnlyList<Group>> rule) => rule
        .Must(v => v is not null && v.All(Enum.IsDefined) && v.Distinct().Count() == v.Count)
        .WithMessage("Choose from the groups on the list.");
}

public sealed class NewMemberValidator : AbstractValidator<NewMemberInput>
{
    public NewMemberValidator()
    {
        RuleFor(x => x.Name).Name();
        RuleFor(x => x.Email).Must(v => v is not null && v.Length <= 120 && System.Net.Mail.MailAddress.TryCreate(v, out var a) && a.Address == v)
            .WithMessage("Enter a valid email address.");
        RuleFor(x => x.Phone).Phone();
        RuleFor(x => x.Location).IsInEnum().WithMessage("Choose where you live.");
        RuleFor(x => x.Headline).Headline();
        RuleFor(x => x.About).About();
        RuleFor(x => x.Skills).Skills();
        RuleFor(x => x.Kinds).Kinds();
        RuleFor(x => x.Hours).IsInEnum().WithMessage("Choose full time, part time or either.");
        RuleFor(x => x.Groups).Groups();
        RuleFor(x => x.ReferredBy).ReferredBy();
        RuleFor(x => x.Plan).IsInEnum().WithMessage("Choose a membership plan.");
    }
}

public sealed class MemberPatchValidator : AbstractValidator<MemberPatchInput>
{
    public MemberPatchValidator()
    {
        When(x => x.Name is not null, () => RuleFor(x => x.Name!).Name());
        When(x => x.Phone is not null, () => RuleFor(x => x.Phone!).Phone());
        When(x => x.Location is not null, () => RuleFor(x => x.Location!.Value).IsInEnum().WithMessage("Choose where you live.").OverridePropertyName("location"));
        When(x => x.Headline is not null, () => RuleFor(x => x.Headline!).Headline());
        When(x => x.About is not null, () => RuleFor(x => x.About!).About());
        When(x => x.Skills is not null, () => RuleFor(x => x.Skills!).Skills());
        When(x => x.Kinds is not null, () => RuleFor(x => x.Kinds!).Kinds());
        When(x => x.Hours is not null, () => RuleFor(x => x.Hours!.Value).IsInEnum().WithMessage("Choose full time, part time or either.").OverridePropertyName("hours"));
        When(x => x.Groups is not null, () => RuleFor(x => x.Groups!).Groups());
        When(x => x.ReferredBy is not null, () => RuleFor(x => x.ReferredBy!).ReferredBy());
        When(x => x.Plan is not null, () => RuleFor(x => x.Plan!.Value).IsInEnum().WithMessage("Choose a membership plan.").OverridePropertyName("plan"));
    }
}

public sealed class MemberStatusValidator : AbstractValidator<MemberStatusInput>
{
    public MemberStatusValidator() =>
        RuleFor(x => x.Status).Must(s => s is MemberStatus.Available or MemberStatus.Paused)
            .WithMessage("Choose available or paused.");
}
