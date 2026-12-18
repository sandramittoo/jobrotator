using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FluentValidation;

namespace JobRotator.Api.Endpoints;

/// <summary>Honeypot: real people never see or fill <c>jr_hp</c>. A filled one means a bot, which is told it worked and ignored.</summary>
public interface IHoneypot
{
    string? JrHp { get; }
}

// These mirror the zod schemas in src/lib/schemas.ts. The site sends every field as text, so fields are nullable
// strings here and the validators below decide what is acceptable, with the same messages.

public record ContactInput(string? Name, string? Email, string? Message, [property: JsonPropertyName("jr_hp")] string? JrHp) : IHoneypot;

public record SubscribeInput(string? Email, [property: JsonPropertyName("jr_hp")] string? JrHp) : IHoneypot;

/// <summary><c>Headcount</c> is text because the site's forms send text; a JSON number is read as text too, like zod's coerce.</summary>
public record TalentInput(
    string? Company, string? ContactName, string? Email, string? Role,
    [property: JsonConverter(typeof(TextOrNumberConverter))] string? Headcount,
    string? Message, [property: JsonPropertyName("jr_hp")] string? JrHp) : IHoneypot;

public record SponsorInput(
    string? Company, string? ContactName, string? Email, string? Interest, string? Budget, string? Message,
    [property: JsonPropertyName("jr_hp")] string? JrHp) : IHoneypot;

public record StartupInput(
    string? Name, string? Email, string? Business, string? Stage, string? Need, string? Message,
    [property: JsonPropertyName("jr_hp")] string? JrHp) : IHoneypot;

/// <summary>The text fields of an application, read from the multipart form.</summary>
public record ApplyInput(string? JobId, string? Name, string? Email, string? Phone, string? CoverNote, string? Consent);

/// <summary>The CV builder's data (src/lib/cv.ts). Every field is required to be present, as in the zod schema.</summary>
public record BuiltCvInput(
    string? Name, string? Headline, string? Email, string? Phone, string? Location, string? Summary,
    List<BuiltCvExperience>? Experience, List<BuiltCvEducation>? Education, string? Skills);

public record BuiltCvExperience(string? Role, string? Company, string? Dates, string? Details);

public record BuiltCvEducation(string? Qualification, string? School, string? Year);

/// <summary>Reads a JSON string or number as text.</summary>
public sealed class TextOrNumberConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => reader.GetString(),
        JsonTokenType.Number => reader.GetDouble().ToString(CultureInfo.InvariantCulture),
        JsonTokenType.Null => null,
        _ => throw new JsonException("Expected text or a number."),
    };

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

public static partial class FormRules
{
    public const string BadEmail = "Please enter a valid email address.";

    public static readonly string[] SponsorInterests =
    [
        "Advertise on the website", "Sponsor a programme", "Advertising plus employee memberships", "Not sure yet",
    ];

    public static readonly string[] SponsorBudgets =
    [
        "Prefer to discuss", "Under $1,000", "$1,000 to $10,000", "$10,000 to $50,000", "Over $50,000",
    ];

    public static readonly string[] StartupStages = ["Just an idea", "Getting started", "Already trading"];

    public static readonly string[] StartupNeeds =
    [
        "Registering and setting up", "A business plan", "Funding and grants", "Finding staff",
        "Branding and a website", "Not sure yet",
    ];

    // zod's email check, with \z so a trailing newline cannot slip past the end anchor.
    [GeneratedRegex(@"^(?!\.)(?!.*\.\.)([A-Za-z0-9_'+\-\.]*)[A-Za-z0-9_+\-]@([A-Za-z0-9][A-Za-z0-9\-]*\.)+[A-Za-z]{2,}\z")]
    private static partial Regex EmailPattern();

    public static bool IsEmail(string? v) => v is not null && EmailPattern().IsMatch(v);

    [GeneratedRegex(@"^\+?[0-9\s().\-]{7,20}\z")]
    private static partial Regex PhonePattern();

    /// <summary>Length after trimming, which is how every zod string here is measured.</summary>
    private static int Len(string? v) => (v ?? "").Trim().Length;

    /// <summary>A required text field between <paramref name="min"/> and <paramref name="max"/> characters once trimmed.</summary>
    public static IRuleBuilderOptions<T, string?> Text<T>(this IRuleBuilder<T, string?> rule, int min, string tooShort, int max, string tooLong) =>
        rule.Must(v => Len(v) >= min).WithMessage(tooShort)
            .Must(v => Len(v) <= max).WithMessage(tooLong);

    /// <summary>An optional text field: missing or blank is fine, longer than <paramref name="max"/> is not.</summary>
    public static IRuleBuilderOptions<T, string?> OptionalText<T>(this IRuleBuilder<T, string?> rule, int max, string tooLong) =>
        rule.Must(v => Len(v) <= max).WithMessage(tooLong);

    public static IRuleBuilderOptions<T, string?> FullName<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Text(2, "Please enter your full name.", 80, "Please keep this under 80 characters.");

    public static IRuleBuilderOptions<T, string?> EmailAddress<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(IsEmail).WithMessage(BadEmail)
            .Must(v => Len(v) <= 120).WithMessage("Please keep this under 120 characters.");

    public static IRuleBuilderOptions<T, string?> OneOf<T>(this IRuleBuilder<T, string?> rule, string[] options, string message) =>
        rule.Must(v => v is not null && options.Contains(v)).WithMessage(message);

    public static IRuleBuilderOptions<T, string?> PhoneNumber<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(v => PhonePattern().IsMatch((v ?? "").Trim())).WithMessage("Please enter a valid phone number.");

    /// <summary>zod's <c>coerce.number().int().min(1).max(500)</c>: blank counts as 0, anything that is not a number fails.</summary>
    public static string? HeadcountError(string? value)
    {
        var raw = (value ?? "").Trim();
        double n;
        if (value is null) return "Enter a number of people.";
        if (raw.Length == 0) n = 0;
        else if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out n) || double.IsInfinity(n))
            return "Enter a number of people.";
        if (n != Math.Floor(n)) return "Enter a whole number.";
        if (n < 1) return "At least 1 person.";
        if (n > 500) return "For more than 500 people, tell us in the message.";
        return null;
    }
}

public sealed class ContactValidator : AbstractValidator<ContactInput>
{
    public ContactValidator()
    {
        RuleFor(x => x.Name).FullName();
        RuleFor(x => x.Email).EmailAddress();
        RuleFor(x => x.Message).Text(10, "Tell us a little more (at least 10 characters).", 2000, "Please keep your message under 2000 characters.");
    }
}

public sealed class SubscribeValidator : AbstractValidator<SubscribeInput>
{
    public SubscribeValidator() => RuleFor(x => x.Email).EmailAddress();
}

public sealed class TalentValidator : AbstractValidator<TalentInput>
{
    public TalentValidator()
    {
        RuleFor(x => x.Company).Text(2, "Please enter your company name.", 120, "Please keep this under 120 characters.");
        RuleFor(x => x.ContactName).FullName();
        RuleFor(x => x.Email).EmailAddress();
        RuleFor(x => x.Role).Text(2, "Which role do you need to fill?", 120, "Please keep this under 120 characters.");
        RuleFor(x => x.Headcount).Must(v => FormRules.HeadcountError(v) is null).WithMessage(x => FormRules.HeadcountError(x.Headcount));
        RuleFor(x => x.Message).OptionalText(2000, "Please keep this under 2000 characters.");
    }
}

public sealed class SponsorValidator : AbstractValidator<SponsorInput>
{
    public SponsorValidator()
    {
        RuleFor(x => x.Company).Text(2, "Please enter your company name.", 120, "Please keep this under 120 characters.");
        RuleFor(x => x.ContactName).FullName();
        RuleFor(x => x.Email).EmailAddress();
        RuleFor(x => x.Interest).OneOf(FormRules.SponsorInterests, "Choose what you are interested in.");
        RuleFor(x => x.Budget).OneOf(FormRules.SponsorBudgets, "Choose a budget from the list.").When(x => x.Budget is not null);
        RuleFor(x => x.Message).OptionalText(2000, "Please keep this under 2000 characters.");
    }
}

public sealed class StartupValidator : AbstractValidator<StartupInput>
{
    public StartupValidator()
    {
        RuleFor(x => x.Name).FullName();
        RuleFor(x => x.Email).EmailAddress();
        RuleFor(x => x.Business).OptionalText(120, "Please keep this under 120 characters.");
        RuleFor(x => x.Stage).OneOf(FormRules.StartupStages, "Choose where you are now.");
        RuleFor(x => x.Need).OneOf(FormRules.StartupNeeds, "Choose what you need help with.");
        RuleFor(x => x.Message).OptionalText(2000, "Please keep this under 2000 characters.");
    }
}

public sealed class ApplyValidator : AbstractValidator<ApplyInput>
{
    public ApplyValidator()
    {
        RuleFor(x => x.JobId).Must(v => !string.IsNullOrEmpty(v)).WithMessage("Choose a job to apply for.");
        RuleFor(x => x.Name).FullName();
        RuleFor(x => x.Email).EmailAddress();
        RuleFor(x => x.Phone).PhoneNumber();
        RuleFor(x => x.CoverNote).OptionalText(1500, "Please keep your note under 1500 characters.");
        RuleFor(x => x.Consent).Must(v => v == "on").WithMessage("Please confirm we can share your details with the employer.");
    }
}

/// <summary>The same limits as <c>cvSchema</c> in src/lib/cv.ts. Any failure is one message to the applicant, so the messages here are not shown.</summary>
public sealed class BuiltCvValidator : AbstractValidator<BuiltCvInput>
{
    public BuiltCvValidator()
    {
        RuleFor(x => x.Name).Text(2, "Add your full name.", 80, "Too long.");
        RuleFor(x => x.Headline).NotNull().OptionalText(100, "Too long.");
        RuleFor(x => x.Email).NotNull().Must(v => v is null or "" || (FormRules.IsEmail(v) && v.Trim().Length <= 120)).WithMessage("Bad email.");
        RuleFor(x => x.Phone).NotNull().OptionalText(30, "Too long.");
        RuleFor(x => x.Location).NotNull().OptionalText(80, "Too long.");
        RuleFor(x => x.Summary).NotNull().OptionalText(800, "Too long.");
        RuleFor(x => x.Skills).NotNull().OptionalText(400, "Too long.");
        RuleFor(x => x.Experience).NotNull().Must(l => l is null || l.Count <= 6).WithMessage("Too many.");
        RuleForEach(x => x.Experience).ChildRules(e =>
        {
            e.RuleFor(x => x.Role).NotNull().OptionalText(80, "Too long.");
            e.RuleFor(x => x.Company).NotNull().OptionalText(80, "Too long.");
            e.RuleFor(x => x.Dates).NotNull().OptionalText(40, "Too long.");
            e.RuleFor(x => x.Details).NotNull().OptionalText(600, "Too long.");
        });
        RuleFor(x => x.Education).NotNull().Must(l => l is null || l.Count <= 4).WithMessage("Too many.");
        RuleForEach(x => x.Education).ChildRules(e =>
        {
            e.RuleFor(x => x.Qualification).NotNull().OptionalText(100, "Too long.");
            e.RuleFor(x => x.School).NotNull().OptionalText(100, "Too long.");
            e.RuleFor(x => x.Year).NotNull().OptionalText(20, "Too long.");
        });
    }
}
