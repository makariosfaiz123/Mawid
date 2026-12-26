using System.Globalization;
using System.Net.Mail;
using FluentValidation;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Domain.Entities;
using Mawid.Domain.Scheduling;
using Mawid.Domain.ValueObjects;

namespace Mawid.Application.Validation;

internal static class Rules
{
    public const string PasswordMessage = "Password must be at least 8 characters and contain a digit.";

    /// <summary>Digits are ASCII only, exactly like Identity's own <c>RequireDigit</c> check.</summary>
    public static bool IsValidPassword(string? password) =>
        password is { Length: >= 8 and <= 128 } && password.Any(char.IsAsciiDigit);

    /// <summary>Dates outside this range are typing mistakes, and the extremes overflow UTC conversions.</summary>
    private static readonly DateOnly MinDate = new(2000, 1, 1);
    private static readonly DateOnly MaxDate = new(2100, 12, 31);

    public const string DateMessage = "The date must be between 2000-01-01 and 2100-12-31.";

    public static bool IsSupportedDate(DateOnly date) => date >= MinDate && date <= MaxDate;

    /// <summary>A validation error for the first date outside the supported range; missing dates are ignored.</summary>
    public static Error? CheckDates(params ReadOnlySpan<(string Field, DateOnly? Date)> dates)
    {
        foreach (var (field, date) in dates)
        {
            if (date is { } value && !IsSupportedDate(value))
            {
                return Errors.Validation(field, DateMessage);
            }
        }

        return null;
    }

    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254)
        {
            return false;
        }

        return MailAddress.TryCreate(email, out var address)
               && address.Address == email
               && address.Host.Contains('.');
    }

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

    public static bool IsValidRowVersion(string? value)
    {
        if (value is null)
        {
            return true;
        }

        Span<byte> buffer = stackalloc byte[64];
        return Convert.TryFromBase64String(value, buffer, out var written) && written > 0;
    }
}

public sealed class CreateAppointmentRequestValidator : AbstractValidator<CreateAppointmentRequest>
{
    public CreateAppointmentRequestValidator(bool emailRequired)
    {
        RuleFor(x => x.ServiceId).NotEmpty().WithMessage("Service is required.");

        RuleFor(x => x.StartUtc)
            .Must(s => Rules.IsSupportedDate(DateOnly.FromDateTime(s)))
            .WithMessage("Start time is required and must be a real date.")
            .Must(s => s.Minute % 15 == 0 && s.Second == 0 && s.Millisecond == 0)
            .WithMessage("Start time must be on the 15-minute grid.");

        RuleFor(x => x.Customer).NotNull().WithMessage("Customer details are required.");
        When(x => x.Customer is not null, () =>
        {
            RuleFor(x => x.Customer!.Name)
                .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
                .WithMessage("Name must be 2–100 characters.");

            RuleFor(x => x.Customer!.Phone)
                .Must(p => PhoneNumber.TryParse(p, out _))
                .WithMessage("Enter a valid Egyptian mobile number.");

            if (emailRequired)
            {
                RuleFor(x => x.Customer!.Email)
                    .Must(Rules.IsValidEmail)
                    .WithMessage("Enter a valid email address.");
            }
            else
            {
                RuleFor(x => x.Customer!.Email)
                    .Must(e => string.IsNullOrWhiteSpace(e) || Rules.IsValidEmail(e))
                    .WithMessage("Enter a valid email address.");
            }
        });

        RuleFor(x => x.Language)
            .Must(l => l is null or "ar" or "en")
            .WithMessage("Language must be 'ar' or 'en'.");

        RuleFor(x => x.Notes).MaximumLength(500);
    }
}

public sealed class CreateBusinessRequestValidator : AbstractValidator<CreateBusinessRequest>
{
    public CreateBusinessRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
            .WithMessage("Name must be 2–100 characters.");

        RuleFor(x => x.Slug)
            .Must(s => SlugRules.IsValidFormat(s))
            .WithMessage("Slug must be 3–40 characters: lowercase letters, digits and single hyphens.")
            .Must(s => s is null || !SlugRules.IsReserved(s))
            .WithMessage("This slug is reserved.");

        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Address).MaximumLength(200);

        RuleFor(x => x.TimeZoneId)
            .Must(tz => string.IsNullOrWhiteSpace(tz) || BusinessTime.IsValidTimeZone(tz))
            .WithMessage("Unknown time zone.");
    }
}

public sealed class UpdateBusinessRequestValidator : AbstractValidator<UpdateBusinessRequest>
{
    public UpdateBusinessRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
            .WithMessage("Name must be 2–100 characters.");

        RuleFor(x => x.Description).MaximumLength(500);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Address).MaximumLength(200);
        RuleFor(x => x.MinNoticeMinutes).NotNull().InclusiveBetween(0, 10080);
        RuleFor(x => x.MaxAdvanceDays).NotNull().InclusiveBetween(1, 90);
        RuleFor(x => x.CancellationCutoffMinutes).NotNull().InclusiveBetween(0, 10080);
        RuleFor(x => x.IsActive).NotNull().WithMessage("isActive is required.");
    }
}

public sealed class UpsertServiceRequestValidator : AbstractValidator<UpsertServiceRequest>
{
    public UpsertServiceRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
            .WithMessage("Name must be 2–100 characters.");

        RuleFor(x => x.Description).MaximumLength(300);

        RuleFor(x => x.DurationMinutes)
            .Must(d => d.HasValue && Service.IsValidDuration(d.Value))
            .WithMessage("Duration must be a multiple of 15 minutes between 15 and 480.");

        RuleFor(x => x.Price)
            .Must(p => p.HasValue && p.Value is >= 0m and <= 100000m && decimal.Round(p.Value, 2) == p.Value)
            .WithMessage("Price must be between 0 and 100000 with at most two decimals.");
    }
}

public sealed class UpsertStaffRequestValidator : AbstractValidator<UpsertStaffRequest>
{
    public UpsertStaffRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
            .WithMessage("Name must be 2–100 characters.");

        RuleFor(x => x.Phone).MaximumLength(20);
    }
}

public sealed class SetStaffServicesRequestValidator : AbstractValidator<SetStaffServicesRequest>
{
    public SetStaffServicesRequestValidator()
    {
        RuleFor(x => x.ServiceIds).NotNull().WithMessage("serviceIds is required.");
    }
}

public sealed class ReplaceWorkingHoursRequestValidator : AbstractValidator<ReplaceWorkingHoursRequest>
{
    public const int MaxIntervalsPerDay = 4;

    public ReplaceWorkingHoursRequestValidator()
    {
        RuleFor(x => x.Intervals).NotNull().WithMessage("intervals is required.");

        When(x => x.Intervals is not null, () =>
        {
            RuleForEach(x => x.Intervals!).NotNull().ChildRules(interval =>
            {
                interval.RuleFor(i => i.DayOfWeek)
                    .Must(d => d is >= 0 and <= 6)
                    .WithMessage("dayOfWeek must be 0 (Sunday) to 6 (Saturday).");
                interval.RuleFor(i => i.Start)
                    .Must(s => Rules.TryParseTime(s, out var t) && t.Minute % 15 == 0)
                    .WithMessage("Start must be HH:mm on a 15-minute boundary.");
                interval.RuleFor(i => i.End)
                    .Must(s => Rules.TryParseTime(s, out var t) && t.Minute % 15 == 0)
                    .WithMessage("End must be HH:mm on a 15-minute boundary.");
            });

            RuleFor(x => x.Intervals!).Custom((intervals, context) =>
            {
                var parsed = new List<(int Day, TimeOnly Start, TimeOnly End, int Index)>();
                for (var i = 0; i < intervals.Count; i++)
                {
                    var interval = intervals[i];
                    if (interval is null
                        || !Rules.TryParseTime(interval.Start, out var start)
                        || !Rules.TryParseTime(interval.End, out var end))
                    {
                        continue;
                    }

                    if (start >= end)
                    {
                        context.AddFailure($"Intervals[{i}].End", "End must be after start.");
                        continue;
                    }

                    parsed.Add((interval.DayOfWeek ?? -1, start, end, i));
                }

                foreach (var day in parsed.GroupBy(p => p.Day))
                {
                    var ordered = day.OrderBy(p => p.Start).ToList();
                    if (ordered.Count > MaxIntervalsPerDay)
                    {
                        context.AddFailure("Intervals", $"At most {MaxIntervalsPerDay} intervals per day are allowed.");
                    }

                    for (var i = 1; i < ordered.Count; i++)
                    {
                        if (ordered[i].Start < ordered[i - 1].End)
                        {
                            context.AddFailure($"Intervals[{ordered[i].Index}].Start", "Intervals on the same day must not overlap.");
                        }
                    }
                }
            });
        });
    }
}

public sealed class CreateTimeOffRequestValidator : AbstractValidator<CreateTimeOffRequest>
{
    public const int MaxDays = 366;

    public CreateTimeOffRequestValidator()
    {
        RuleFor(x => x.StartDate).NotNull().WithMessage("startDate is required.");
        RuleFor(x => x.EndDate).NotNull().WithMessage("endDate is required.");
        RuleFor(x => x.Reason).MaximumLength(200);

        When(x => x.StartDate.HasValue && x.EndDate.HasValue, () =>
        {
            RuleFor(x => x.StartDate).Must(d => Rules.IsSupportedDate(d!.Value)).WithMessage(Rules.DateMessage);
            RuleFor(x => x.EndDate).Must(d => Rules.IsSupportedDate(d!.Value)).WithMessage(Rules.DateMessage);

            RuleFor(x => x.EndDate)
                .Must((x, end) => end >= x.StartDate)
                .WithMessage("End date must not be before the start date.");

            RuleFor(x => x.EndDate)
                .Must((x, end) => end!.Value.DayNumber - x.StartDate!.Value.DayNumber < MaxDays)
                .WithMessage($"A time-off range may span at most {MaxDays} days.");
        });
    }
}

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Email).Must(Rules.IsValidEmail).WithMessage("Enter a valid email address.");

        RuleFor(x => x.Password).Must(Rules.IsValidPassword).WithMessage(Rules.PasswordMessage);

        RuleFor(x => x.FullName)
            .Must(n => n is not null && n.Trim().Length is >= 2 and <= 100)
            .WithMessage("Full name must be 2–100 characters.");
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(254);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email).Must(e => Rules.IsValidEmail(e?.Trim())).WithMessage("Enter a valid email address.");
        RuleFor(x => x.Language).Must(l => l is null or "ar" or "en").WithMessage("Language must be 'ar' or 'en'.");
    }
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(256);
        RuleFor(x => x.NewPassword).Must(Rules.IsValidPassword).WithMessage(Rules.PasswordMessage);
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshTokenRequestValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(256);
    }
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator()
    {
        RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(256);
    }
}

public sealed class CancelAppointmentRequestValidator : AbstractValidator<CancelAppointmentRequest>
{
    public CancelAppointmentRequestValidator()
    {
        RuleFor(x => x.Reason).MaximumLength(300);
        RuleFor(x => x.RowVersion).Must(Rules.IsValidRowVersion).WithMessage("rowVersion must be base64.");
    }
}

public sealed class AppointmentActionRequestValidator : AbstractValidator<AppointmentActionRequest>
{
    public AppointmentActionRequestValidator()
    {
        RuleFor(x => x.RowVersion).Must(Rules.IsValidRowVersion).WithMessage("rowVersion must be base64.");
    }
}
