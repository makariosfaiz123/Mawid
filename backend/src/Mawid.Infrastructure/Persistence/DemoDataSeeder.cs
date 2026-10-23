using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace Mawid.Infrastructure.Persistence;

/// <summary>
/// Creates the demo owner and the "صالون النخبة" business with services, staff, hours, time off and sample
/// appointments. Appointments go through the real booking service so the slot table stays consistent. Seeded
/// customers have no email address, so enabling a real email provider never mails fake people.
/// Never seeds when the demo owner already exists.
/// </summary>
public sealed class DemoDataSeeder(
    IIdentityService identity,
    IBusinessRepository businesses,
    IServiceRepository services,
    IStaffRepository staffRepository,
    IAppointmentRepository appointments,
    IBookingService booking,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IConfiguration configuration,
    ILogger<DemoDataSeeder> logger)
{
    public const string DemoSlug = "demo-salon";

    private static readonly DayOfWeek[] WorkingDays =
        [DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var email = configuration["Seed:DemoOwnerEmail"];
        var password = configuration["Seed:DemoOwnerPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("Demo seeding is enabled but Seed:DemoOwnerEmail / Seed:DemoOwnerPassword are not set; skipping");
            return;
        }

        var registered = await identity.RegisterAsync(email, password, "Demo Owner", cancellationToken);
        if (registered.IsFailure)
        {
            if (registered.Error!.Code == "email_taken")
            {
                logger.LogInformation("Demo owner already exists; demo data is not seeded again");
                return;
            }

            throw new InvalidOperationException($"Could not create the demo owner: {registered.Error.Code}");
        }

        var now = clock.UtcNowSeconds();
        var business = Business.Create(
            registered.Value.Id,
            "صالون النخبة",
            DemoSlug,
            "أفضل صالون حلاقة وعناية بالشعر في وسط البلد",
            "+20 2 2575 6789",
            "12 شارع التحرير، وسط البلد، القاهرة",
            Business.DefaultTimeZoneId,
            now);
        businesses.Add(business);

        var cut = Service.Create(business.Id, "قص شعر", null, 30, 150m, 0, now);
        var beard = Service.Create(business.Id, "حلاقة دقن", null, 15, 80m, 1, now);
        var combo = Service.Create(business.Id, "قص + دقن", null, 45, 200m, 2, now);
        var colour = Service.Create(business.Id, "صبغة", null, 90, 400m, 3, now);
        Service[] allServices = [cut, beard, combo, colour];
        foreach (var service in allServices)
        {
            services.Add(service);
        }

        var ahmed = Staff.Create(business.Id, "أحمد", null, 0, now);
        var mahmoud = Staff.Create(business.Id, "محمود", null, 1, now);
        var youssef = Staff.Create(business.Id, "يوسف", null, 2, now);
        ahmed.SetServices([cut.Id, beard.Id, combo.Id, colour.Id]);
        mahmoud.SetServices([cut.Id, beard.Id, combo.Id]);
        youssef.SetServices([cut.Id, beard.Id, combo.Id, colour.Id]);
        foreach (var member in new[] { ahmed, mahmoud, youssef })
        {
            staffRepository.Add(member);
            // Saturday–Thursday 10:00–14:00 and 15:00–20:00; Friday off.
            var hours = WorkingDays.SelectMany(day => new[]
            {
                WorkingHour.Create(member.Id, day, new TimeOnly(10, 0), new TimeOnly(14, 0)),
                WorkingHour.Create(member.Id, day, new TimeOnly(15, 0), new TimeOnly(20, 0)),
            }).ToList();
            await staffRepository.ReplaceWorkingHoursAsync(member.Id, hours, cancellationToken);
        }

        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var today = BusinessTime.Today(now, zone);
        var leaveStart = today.AddDays(7);
        staffRepository.AddTimeOff(TimeOff.Create(youssef.Id, leaveStart, leaveStart.AddDays(2), "إجازة"));

        await unitOfWork.SaveChangesAsync(cancellationToken);

        var created = await SeedAppointmentsAsync(business, zone, today, cut, beard, combo, colour, ahmed, mahmoud, youssef, cancellationToken);
        logger.LogInformation("Seeded demo business '{Slug}' with {Appointments} appointments", DemoSlug, created);
    }

    private sealed record Plan(int DayOffset, string Time, Service Service, Staff? Staff, string Customer, string Phone, Fate Fate);

    private enum Fate
    {
        Confirmed,
        CancelledByCustomer,
        CancelledByOwner,
        Completed,
        NoShow,
    }

    private async Task<int> SeedAppointmentsAsync(
        Business business, DateTimeZone zone, DateOnly today,
        Service cut, Service beard, Service combo, Service colour,
        Staff ahmed, Staff mahmoud, Staff youssef,
        CancellationToken cancellationToken)
    {
        var future = NextWorkingDays(today, 1, 5, forward: true);
        var past = NextWorkingDays(today, 1, 4, forward: false);

        List<Plan> plans =
        [
            new(future[0], "10:00", cut, ahmed, "كريم عادل", "01011112222", Fate.Confirmed),
            new(future[0], "12:30", beard, mahmoud, "محمد سمير", "01022223333", Fate.Confirmed),
            new(future[1], "11:00", combo, youssef, "عمرو حسن", "01033334444", Fate.Confirmed),
            new(future[1], "16:00", cut, null, "ياسر فتحي", "01044445555", Fate.CancelledByCustomer),
            new(future[2], "10:30", colour, ahmed, "هاني مصطفى", "01055556666", Fate.Confirmed),
            new(future[2], "17:00", beard, null, "طارق جمال", "01066667777", Fate.Confirmed),
            new(future[3], "15:30", cut, mahmoud, "أيمن رضا", "01077778888", Fate.CancelledByOwner),
            new(future[3], "18:00", combo, null, "خالد إبراهيم", "01088889999", Fate.Confirmed),
            new(future[4], "11:30", cut, youssef, "سامح نبيل", "01099990000", Fate.Confirmed),

            new(past[0], "10:30", cut, ahmed, "وائل شريف", "01011110001", Fate.Completed),
            new(past[1], "15:15", combo, mahmoud, "باسم ماهر", "01022220002", Fate.Completed),
            new(past[2], "12:00", cut, youssef, "رامي عاطف", "01033330003", Fate.Completed),
            new(past[3], "11:00", beard, ahmed, "مازن فؤاد", "01044440004", Fate.NoShow),
        ];

        var created = 0;
        foreach (var plan in plans)
        {
            var date = plan.Fate is Fate.Completed or Fate.NoShow ? today.AddDays(-plan.DayOffset) : today.AddDays(plan.DayOffset);
            var start = zone.AtLeniently(LocalDate.FromDateOnly(date) + LocalTime.FromTimeOnly(TimeOnly.ParseExact(plan.Time, "HH:mm")))
                .ToInstant().ToDateTimeUtc();

            var request = new CreateAppointmentRequest(
                plan.Service.Id,
                plan.Staff?.Id,
                start,
                new CustomerRequest(plan.Customer, plan.Phone, null),
                "ar",
                null);
            var outcome = await booking.CreateForBusinessAsync(business, request, AppointmentSource.Manual, null, cancellationToken);
            if (outcome.IsFailure)
            {
                logger.LogWarning("Could not seed an appointment ({Code}); continuing", outcome.Error!.Code);
                continue;
            }

            created++;
            await ApplyFateAsync(business, outcome.Value.Appointment.Id, plan.Fate, cancellationToken);
        }

        return created;
    }

    private async Task ApplyFateAsync(Business business, Guid appointmentId, Fate fate, CancellationToken cancellationToken)
    {
        if (fate == Fate.Confirmed)
        {
            return;
        }

        var appointment = await appointments.GetAsync(business.Id, appointmentId, cancellationToken);
        if (appointment is null)
        {
            return;
        }

        var now = clock.UtcNowSeconds();
        switch (fate)
        {
            case Fate.CancelledByCustomer:
                appointment.CancelByCustomer(now);
                break;
            case Fate.CancelledByOwner:
                appointment.CancelByOwner(now, "ظرف طارئ");
                break;
            case Fate.Completed:
                appointment.Complete(now);
                break;
            case Fate.NoShow:
                appointment.MarkNoShow(now);
                break;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Calendar offsets (1 = next/previous day, …) of the first <paramref name="count"/> working days.</summary>
    private static List<int> NextWorkingDays(DateOnly today, int first, int count, bool forward)
    {
        var offsets = new List<int>();
        for (var offset = first; offsets.Count < count; offset++)
        {
            var date = forward ? today.AddDays(offset) : today.AddDays(-offset);
            if (date.DayOfWeek != DayOfWeek.Friday)
            {
                offsets.Add(offset);
            }
        }

        return offsets;
    }
}
