using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.Repositories;
using Mawid.Domain.ValueObjects;
using Mawid.Infrastructure;
using Mawid.Infrastructure.Identity;
using Mawid.Infrastructure.Persistence;
using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Mawid.IntegrationTests.Persistence;

/// <summary>The database is the last line of defence against double booking; these tests hit a real SQL Server.</summary>
public sealed class PersistenceTests : IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Start = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

    private ServiceProvider _provider = null!;
    private Guid _businessId;
    private Staff _staff = null!;
    private Service _service = null!;

    public async Task InitializeAsync()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = await SqlServerHost.NewDatabaseConnectionStringAsync("persist"),
            })
            .Build();
        _provider = new ServiceCollection().AddPersistence(configuration).BuildServiceProvider();

        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();
        await db.Database.MigrateAsync();

        var owner = new ApplicationUser { Id = Guid.NewGuid(), UserName = "owner@test.dev", FullName = "Owner", CreatedAtUtc = Now };
        db.Users.Add(owner);
        var business = Business.Create(owner.Id, "Salon", $"salon-{Guid.NewGuid():N}"[..20], null, null, null, "Africa/Cairo", Now);
        _service = Service.Create(business.Id, "Cut", null, 30, 150m, 0, Now);
        _staff = Staff.Create(business.Id, "Ahmed", null, 0, Now);
        _staff.SetServices([_service.Id]);
        db.AddRange(business, _service, _staff);
        await db.SaveChangesAsync();
        _businessId = business.Id;
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    private Appointment NewAppointment(DateTime start, string? key = null, string phone = "+201012345678") =>
        Appointment.Create(
            _businessId, _staff.Id, _service, start, new CustomerInfo("Guest", phone, "g@example.com"),
            "en", null, AppointmentSource.Online, key, Now);

    private async Task SaveAsync(AsyncServiceScope scope, Appointment appointment)
    {
        scope.ServiceProvider.GetRequiredService<IAppointmentRepository>().Add(appointment);
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(default);
    }

    [Fact]
    public async Task The_model_matches_the_migration_snapshot()
    {
        await using var scope = _provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MawidDbContext>();

        (await db.Database.GetPendingMigrationsAsync()).ShouldBeEmpty();
        db.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    [Fact]
    public async Task A_booking_writes_one_slot_row_per_15_minutes_and_reads_back_as_utc()
    {
        await using (var scope = _provider.CreateAsyncScope())
        {
            await SaveAsync(scope, NewAppointment(Start));
        }

        await using var read = _provider.CreateAsyncScope();
        var db = read.ServiceProvider.GetRequiredService<MawidDbContext>();
        var slots = await db.AppointmentSlots.Where(s => s.StaffId == _staff.Id).OrderBy(s => s.SlotStartUtc).ToListAsync();
        slots.Select(s => s.SlotStartUtc).ShouldBe([Start, Start.AddMinutes(15)]);
        slots.ShouldAllBe(s => s.SlotStartUtc.Kind == DateTimeKind.Utc);
        (await db.Appointments.SingleAsync()).StartUtc.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public async Task Overlapping_bookings_for_the_same_staff_are_rejected_by_the_slot_primary_key()
    {
        await using (var first = _provider.CreateAsyncScope())
        {
            await SaveAsync(first, NewAppointment(Start));
        }

        await using var second = _provider.CreateAsyncScope();
        var ex = await Should.ThrowAsync<UniqueConstraintViolationException>(
            () => SaveAsync(second, NewAppointment(Start.AddMinutes(15), phone: "+201099999999")));

        ex.ConstraintName.ShouldBe(ConstraintNames.AppointmentSlotsPrimaryKey);

        // The failed attempt left nothing behind (appointment + slots + outbox are all-or-nothing).
        second.ServiceProvider.GetRequiredService<IUnitOfWork>().DiscardChanges();
        var db = second.ServiceProvider.GetRequiredService<MawidDbContext>();
        (await db.Appointments.CountAsync(a => a.CustomerPhone == "+201099999999")).ShouldBe(0);
    }

    [Fact]
    public async Task Adjacent_bookings_are_accepted()
    {
        await using (var first = _provider.CreateAsyncScope())
        {
            await SaveAsync(first, NewAppointment(Start));
        }

        await using var second = _provider.CreateAsyncScope();
        await SaveAsync(second, NewAppointment(Start.AddMinutes(30), phone: "+201099999999"));
    }

    [Fact]
    public async Task The_same_idempotency_key_cannot_be_stored_twice_but_null_keys_can()
    {
        var key = $"key-{Guid.NewGuid():N}";
        await using (var first = _provider.CreateAsyncScope())
        {
            await SaveAsync(first, NewAppointment(Start, key));
        }

        await using var second = _provider.CreateAsyncScope();
        var ex = await Should.ThrowAsync<UniqueConstraintViolationException>(
            () => SaveAsync(second, NewAppointment(Start.AddHours(2), key)));
        ex.ConstraintName.ShouldBe(ConstraintNames.AppointmentIdempotencyKey);
        second.ServiceProvider.GetRequiredService<IUnitOfWork>().DiscardChanges();

        await SaveAsync(second, NewAppointment(Start.AddHours(3)));
        await SaveAsync(second, NewAppointment(Start.AddHours(4)));
    }

    [Fact]
    public async Task Idempotency_keys_are_scoped_per_business()
    {
        var key = $"shared-{Guid.NewGuid():N}";
        await using (var scope = _provider.CreateAsyncScope())
        {
            await SaveAsync(scope, NewAppointment(Start, key));
            var repo = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();

            (await repo.GetByIdempotencyKeyAsync(_businessId, key, default)).ShouldNotBeNull();
            (await repo.GetByIdempotencyKeyAsync(Guid.NewGuid(), key, default)).ShouldBeNull();
        }
    }

    [Fact]
    public async Task Cancelling_deletes_the_slot_rows_and_frees_the_time()
    {
        var appointment = NewAppointment(Start);
        await using (var scope = _provider.CreateAsyncScope())
        {
            await SaveAsync(scope, appointment);
        }

        await using (var scope = _provider.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
            var loaded = (await repo.GetAsync(_businessId, appointment.Id, default))!;
            loaded.Slots.Count.ShouldBe(2);
            loaded.CancelByCustomer(Now);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(default);
        }

        await using var verify = _provider.CreateAsyncScope();
        var db = verify.ServiceProvider.GetRequiredService<MawidDbContext>();
        (await db.AppointmentSlots.CountAsync(s => s.AppointmentId == appointment.Id)).ShouldBe(0);
        await SaveAsync(verify, NewAppointment(Start, phone: "+201099999999")); // the freed time is bookable again
    }

    [Fact]
    public async Task A_stale_row_version_is_reported_as_a_concurrency_conflict()
    {
        var appointment = NewAppointment(Start);
        await using (var scope = _provider.CreateAsyncScope())
        {
            await SaveAsync(scope, appointment);
        }

        byte[] staleVersion;
        await using (var scope = _provider.CreateAsyncScope())
        {
            var repo = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
            var loaded = (await repo.GetAsync(_businessId, appointment.Id, default))!;
            staleVersion = loaded.RowVersion;
            loaded.QueueReminder(Now);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(default);
        }

        await using var other = _provider.CreateAsyncScope();
        var otherRepo = other.ServiceProvider.GetRequiredService<IAppointmentRepository>();
        var again = (await otherRepo.GetAsync(_businessId, appointment.Id, default))!;
        otherRepo.SetExpectedRowVersion(again, staleVersion);
        again.CancelByOwner(Now, null);

        await Should.ThrowAsync<ConcurrencyConflictException>(
            () => other.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(default));
    }

    [Fact]
    public async Task Queries_are_scoped_by_business_and_status()
    {
        await using var scope = _provider.CreateAsyncScope();
        await SaveAsync(scope, NewAppointment(Start));
        var repo = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
        var staffIds = new[] { _staff.Id };

        var slots = await repo.GetSlotsAsync(staffIds, Start.Date, Start.Date.AddDays(1), default);
        var counts = await repo.CountActiveByStaffAsync(staffIds, Start.Date, Start.Date.AddDays(1), default);
        var upcoming = await repo.CountUpcomingConfirmedForPhoneAsync(_businessId, "+201012345678", Now, default);

        slots.Count.ShouldBe(2);
        counts[_staff.Id].ShouldBe(1);
        upcoming.ShouldBe(1);
        (await repo.CountUpcomingConfirmedForPhoneAsync(Guid.NewGuid(), "+201012345678", Now, default)).ShouldBe(0);
        (await repo.HasUpcomingConfirmedForServiceAsync(_service.Id, Now, default)).ShouldBeTrue();
        (await repo.HasUpcomingConfirmedForStaffAsync(_staff.Id, Start.AddHours(1), default)).ShouldBeFalse();
    }

    [Fact]
    public async Task Staff_service_links_and_tenant_scoping_work_against_the_database()
    {
        await using var scope = _provider.CreateAsyncScope();
        var staffRepo = scope.ServiceProvider.GetRequiredService<IStaffRepository>();

        var eligible = await staffRepo.ListEligibleAsync(_businessId, _service.Id, null, default);
        var wrongBusiness = await staffRepo.ListEligibleAsync(Guid.NewGuid(), _service.Id, null, default);
        var loaded = await staffRepo.GetAsync(_businessId, _staff.Id, default);
        var foreign = await staffRepo.GetAsync(Guid.NewGuid(), _staff.Id, default);

        eligible.Select(s => s.Id).ShouldBe([_staff.Id]);
        wrongBusiness.ShouldBeEmpty();
        loaded!.Offers(_service.Id).ShouldBeTrue();
        foreign.ShouldBeNull();
    }
}
