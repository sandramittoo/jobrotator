using FluentValidation;
using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;

namespace JobRotator.Api.Endpoints;

/// <summary>Unlike a member's own switch, an admin may set any status.</summary>
public record AdminMemberStatusInput(MemberStatus Status);

/// <summary><c>verified</c> must be sent: a missing value must never count as taking verification away.</summary>
/// <param name="Reason">Why the proof was not accepted. The member is told, so they can send a better one.</param>
public record VerifyCredentialInput(bool? Verified, string? Reason = null);

/// <summary>A <see cref="NewOpeningInput"/> plus the employer it is posted for.</summary>
public record AdminOpeningInput(
    Guid? EmployerId,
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
    public NewOpeningInput ToOpening() => new(
        Title, Field, Kind, CoverReason, Location, Workplace, Hours, Start, End, Pay, Summary, Requirements, RequiredCredentials, Spots,
        Rotation, Niche, OpenToAnyone);
}

/// <summary>A row on the overview's activity list.</summary>
public record ActivityItem(DateTimeOffset At, string Text);

public record MemberCounts(int Available, int Placed, int Paused, int Hired);

public record BuyoutCounts(int Offered, int Accepted, int Declined, int Paid);

/// <summary>An opening as an admin lists it: the opening, its line counts and whose it is.</summary>
public record AdminOpening(OpeningSummary Opening, QueueCounts Counts, Guid EmployerId, string EmployerName);

public sealed class AdminMemberStatusValidator : AbstractValidator<AdminMemberStatusInput>
{
    public AdminMemberStatusValidator() =>
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose available, placed, paused or hired.");
}

/// <summary>The email of someone who has signed up, to give admin access.</summary>
public record GrantAdminInput(string Email);

/// <summary>One person with admin access. <paramref name="You"/> marks the caller, who cannot remove themselves.</summary>
public record AdminAccess(string ClerkId, string? Email, DateTimeOffset Since, bool You);

public sealed class GrantAdminValidator : AbstractValidator<GrantAdminInput>
{
    public GrantAdminValidator() =>
        RuleFor(x => x.Email)
            .Must(e => e is { Length: > 0 and <= 254 } && System.Net.Mail.MailAddress.TryCreate(e.Trim(), out _) && e.Contains('.'))
            .WithMessage("Enter the email they signed up with.");
}

public sealed class VerifyCredentialValidator : AbstractValidator<VerifyCredentialInput>
{
    public VerifyCredentialValidator()
    {
        RuleFor(x => x.Verified).NotNull().WithMessage("Say whether the credential is verified.");
        RuleFor(x => x.Reason).Must(v => v is null || v.Trim().Length <= 300).WithMessage("Keep the reason to 300 characters or fewer.");
    }
}

/// <summary>The opening rules are the employer's own; this adds the one field an admin must supply.</summary>
public sealed class AdminOpeningValidator : AbstractValidator<AdminOpeningInput>
{
    public AdminOpeningValidator()
    {
        RuleFor(x => x.EmployerId).NotNull().WithMessage("Choose the employer.");
        RuleFor(x => x).Custom((input, context) =>
        {
            foreach (var failure in new NewOpeningValidator().Validate(input.ToOpening()).Errors)
                context.AddFailure(failure.PropertyName, failure.ErrorMessage);
        });
    }
}
