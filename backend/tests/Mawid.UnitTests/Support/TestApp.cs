using Mawid.Application;
using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Scheduling;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Mawid.UnitTests.Support;

public sealed class FakeManageTokens : IManageTokenService
{
    public string Create(Guid appointmentId) => $"tok-{appointmentId:N}";

    public bool Verify(Guid appointmentId, string? token) => token == Create(appointmentId);
}

public sealed class FakeCurrentUser : ICurrentUser
{
    public Guid? UserId { get; set; }
}

public sealed class FakeRenderer : IEmailTemplateRenderer
{
    public List<EmailTemplateModel> Rendered { get; } = [];

    public RenderedEmail Render(EmailTemplateModel model)
    {
        Rendered.Add(model);
        return new RenderedEmail($"{model.Kind}:{model.Language}", $"<p>{model.ManageUrl}</p>");
    }

    public RenderedEmail RenderPasswordReset(PasswordResetEmailModel model) =>
        new($"PasswordReset:{model.Language}", $"<p>{model.ResetUrl}</p>");
}

/// <summary>Wires the real application services to in-memory fakes, with a controllable clock.</summary>
public sealed class TestApp
{
    public const string BusinessSlug = "test-salon";

    public TestApp()
    {
        // Sunday 2026-11-01 08:00 Cairo (UTC+2).
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 1, 6, 0, 0, TimeSpan.Zero));
        Links = new AppLinks("https://web.test");
        Notifications = new AppointmentNotifications(
            Renderer, Links, Dispatcher, Notifier, Time, NullLogger<AppointmentNotifications>.Instance);
        Accessor = new CurrentBusinessAccessor(User, Store);
        Engine = new AvailabilityEngine(Store, Store, Time);
        Booking = new BookingService(
            Store, Store, Store, Store, Store, Store, Engine, Tokens, Accessor, Notifications, Time);
        OwnerAppointments = new OwnerAppointmentService(Store, Store, Store, Tokens, Accessor, Notifications, Time);
        Availability = new AvailabilityService(Store, Store, Store, Accessor, Engine);
        Businesses = new BusinessService(Store, Store, Store, Store, User, Accessor, Time);
        Catalog = new CatalogService(Store, Store, Store, Accessor, Time);
        StaffManagement = new StaffManagementService(Store, Store, Store, Store, Accessor, Notifications, Time);
        Dashboard = new DashboardService(Store, Accessor, Time);
    }

    public InMemoryStore Store { get; } = new();
    public FakeTimeProvider Time { get; }
    public FakeRenderer Renderer { get; } = new();
    public IOutboxDispatcher Dispatcher { get; } = Substitute.For<IOutboxDispatcher>();
    public IRealtimeNotifier Notifier { get; } = Substitute.For<IRealtimeNotifier>();
    public FakeManageTokens Tokens { get; } = new();
    public FakeCurrentUser User { get; } = new();
    public AppLinks Links { get; }
    public AppointmentNotifications Notifications { get; }
    public ICurrentBusinessAccessor Accessor { get; }
    public AvailabilityEngine Engine { get; }
    public IBookingService Booking { get; }
    public IOwnerAppointmentService OwnerAppointments { get; }
    public IAvailabilityService Availability { get; }
    public IBusinessService Businesses { get; }
    public ICatalogService Catalog { get; }
    public IStaffManagementService StaffManagement { get; }
    public IDashboardService Dashboard { get; }

    public DateTime NowUtc => Time.GetUtcNow().UtcDateTime;

    /// <summary>A business-local wall-clock time on a date, as a UTC instant.</summary>
    public static DateTime Local(string date, string time, string timeZone = "Africa/Cairo") =>
        BusinessTime.ToUtc(NodaTime.DateTimeZoneProviders.Tzdb[timeZone]
            .AtStrictly(NodaTime.LocalDateTime.FromDateTime(DateTime.Parse($"{date}T{time}")))
            .ToInstant());

    /// <summary>
    /// Business "test-salon" (Africa/Cairo) with two services (30 and 90 minutes) and three staff
    /// working Sunday–Thursday 10:00–14:00 and 15:00–20:00. Staff A and B offer both services, C only the short one.
    /// </summary>
    public async Task<Fixture> SeedAsync(Action<Business>? configure = null)
    {
        var ownerId = Guid.NewGuid();
        User.UserId = ownerId;
        var business = Business.Create(
            ownerId, "Test Salon", BusinessSlug, null, "+201000000000", "1 Test St", "Africa/Cairo", NowUtc);
        configure?.Invoke(business);
        Store.Add(business);

        var haircut = Service.Create(business.Id, "Haircut", null, 30, 150m, 0, NowUtc);
        var colour = Service.Create(business.Id, "Colour", null, 90, 400m, 1, NowUtc);
        Store.Add(haircut);
        Store.Add(colour);

        var a = Staff.Create(business.Id, "Ahmed", null, 0, NowUtc);
        var b = Staff.Create(business.Id, "Mahmoud", null, 1, NowUtc);
        var c = Staff.Create(business.Id, "Youssef", null, 2, NowUtc);
        a.SetServices([haircut.Id, colour.Id]);
        b.SetServices([haircut.Id, colour.Id]);
        c.SetServices([haircut.Id]);
        foreach (var staff in new[] { a, b, c })
        {
            Store.Add(staff);
            var hours = new List<WorkingHour>();
            foreach (var day in new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Saturday })
            {
                hours.Add(WorkingHour.Create(staff.Id, day, new TimeOnly(10, 0), new TimeOnly(14, 0)));
                hours.Add(WorkingHour.Create(staff.Id, day, new TimeOnly(15, 0), new TimeOnly(20, 0)));
            }

            await Store.ReplaceWorkingHoursAsync(staff.Id, hours, default);
        }

        await Store.SaveChangesAsync(default);
        return new Fixture(business, haircut, colour, a, b, c);
    }

    public static CreateAppointmentRequest Request(
        Fixture f,
        DateTime startUtc,
        Guid? staffId = null,
        Service? service = null,
        string phone = "01012345678",
        string? email = "guest@example.com",
        string language = "en") => new(
            (service ?? f.Haircut).Id,
            staffId,
            startUtc,
            new CustomerRequest("Guest Customer", phone, email),
            language,
            null);

    public async Task<BookingOutcome> BookOnlineAsync(
        Fixture f, DateTime startUtc, Guid? staffId = null, Service? service = null,
        string phone = "01012345678", string? key = null)
    {
        var result = await Booking.CreatePublicAsync(
            BusinessSlug, Request(f, startUtc, staffId, service, phone), key, default);
        result.IsSuccess.ShouldBeTrue(result.Error?.Code);
        return result.Value;
    }

    public sealed record Fixture(Business Business, Service Haircut, Service Colour, Staff A, Staff B, Staff C);
}
