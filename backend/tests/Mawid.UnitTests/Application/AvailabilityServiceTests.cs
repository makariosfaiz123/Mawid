using Mawid.Domain.Entities;
using Mawid.UnitTests.Support;
using static Mawid.UnitTests.Support.TestApp;

namespace Mawid.UnitTests.Application;

public sealed class AvailabilityServiceTests
{
    private readonly TestApp _app = new();

    private static readonly DateOnly Monday = new(2026, 11, 2);

    [Fact]
    public async Task Slots_for_any_staff_are_the_sorted_union_with_business_local_labels()
    {
        var f = await _app.SeedAsync();

        var result = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, Monday, default)).ShouldSucceed();

        result.TimeZoneId.ShouldBe("Africa/Cairo");
        result.Slots.Count.ShouldBe(15 + 19); // 10:00–13:30 and 15:00–19:30 with a 30-minute service
        result.Slots[0].LocalTime.ShouldBe("10:00");
        result.Slots[0].StartUtc.ShouldBe(Local("2026-11-02", "10:00"));
        result.Slots.Select(s => s.StartUtc).ShouldBe(result.Slots.Select(s => s.StartUtc).Order().ToList());
        result.Slots.Select(s => s.LocalTime).ShouldNotContain("14:00");
    }

    [Fact]
    public async Task A_slot_disappears_for_any_only_when_every_eligible_staff_member_is_busy()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.A.Id, phone: "01011111111");
        await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.B.Id, phone: "01022222222");

        var stillThere = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, Monday, default)).ShouldSucceed();
        await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.C.Id, phone: "01033333333");
        var gone = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, Monday, default)).ShouldSucceed();

        stillThere.Slots.Select(s => s.LocalTime).ShouldContain("10:00");
        gone.Slots.Select(s => s.LocalTime).ShouldNotContain("10:00");
        gone.Slots.Select(s => s.LocalTime).ShouldNotContain("10:15"); // overlaps the 10:00–10:30 bookings
        gone.Slots.Select(s => s.LocalTime).ShouldContain("10:30");
    }

    [Fact]
    public async Task Slots_for_a_specific_staff_member_ignore_the_others()
    {
        var f = await _app.SeedAsync();
        await _app.BookOnlineAsync(f, Local("2026-11-02", "10:00"), f.A.Id);

        var forA = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, f.A.Id, Monday, default)).ShouldSucceed();
        var forB = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, f.B.Id, Monday, default)).ShouldSucceed();

        forA.Slots.Select(s => s.LocalTime).ShouldNotContain("10:00");
        forB.Slots.Select(s => s.LocalTime).ShouldContain("10:00");
    }

    [Fact]
    public async Task Today_respects_the_minimum_notice()
    {
        var f = await _app.SeedAsync(); // now = Sunday 08:00 Cairo, notice 120 → first start 10:00

        var today = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, new DateOnly(2026, 11, 1), default)).ShouldSucceed();

        today.Slots[0].LocalTime.ShouldBe("10:00");

        _app.Time.Advance(TimeSpan.FromMinutes(1));
        var later = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, new DateOnly(2026, 11, 1), default)).ShouldSucceed();
        later.Slots[0].LocalTime.ShouldBe("10:15");
    }

    [Fact]
    public async Task Days_lists_only_days_with_slots_and_skips_the_weekly_day_off()
    {
        var f = await _app.SeedAsync();

        var result = (await _app.Availability.GetDaysAsync(
            BusinessSlug, f.Haircut.Id, null, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 7), default)).ShouldSucceed();

        result.Days.Select(d => d.Date).ShouldBe(
        [
            new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 4),
            new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 7), // Friday 11-06 is off
        ]);
        result.Days.Single(d => d.Date == new DateOnly(2026, 11, 2)).SlotCount.ShouldBe(34);
    }

    [Fact]
    public async Task Days_beyond_the_max_advance_and_time_off_days_are_excluded()
    {
        var f = await _app.SeedAsync();
        _app.Store.AddTimeOff(TimeOff.Create(f.A.Id, Monday, Monday, null));
        _app.Store.AddTimeOff(TimeOff.Create(f.B.Id, Monday, Monday, null));
        _app.Store.AddTimeOff(TimeOff.Create(f.C.Id, Monday, Monday, null));
        await _app.Store.SaveChangesAsync(default);

        var near = (await _app.Availability.GetDaysAsync(
            BusinessSlug, f.Haircut.Id, null, Monday, Monday.AddDays(1), default)).ShouldSucceed();
        var far = (await _app.Availability.GetDaysAsync(
            BusinessSlug, f.Haircut.Id, null, new DateOnly(2026, 12, 30), new DateOnly(2027, 1, 3), default)).ShouldSucceed();

        near.Days.Select(d => d.Date).ShouldBe([Monday.AddDays(1)]);
        far.Days.Select(d => d.Date).ShouldBe([new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 31)]); // 60 days from 11-01
    }

    [Fact]
    public async Task Range_and_parameter_validation()
    {
        var f = await _app.SeedAsync();

        (await _app.Availability.GetDaysAsync(BusinessSlug, f.Haircut.Id, null, null, Monday, default)).ShouldFailWith("validation_failed");
        (await _app.Availability.GetDaysAsync(BusinessSlug, f.Haircut.Id, null, Monday, Monday.AddDays(-1), default)).ShouldFailWith("validation_failed");
        (await _app.Availability.GetDaysAsync(BusinessSlug, f.Haircut.Id, null, Monday, Monday.AddDays(62), default)).ShouldFailWith("validation_failed");
        (await _app.Availability.GetDaysAsync(BusinessSlug, f.Haircut.Id, null, Monday, Monday.AddDays(61), default)).ShouldSucceed();
        (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, null, default)).ShouldFailWith("validation_failed");
    }

    [Fact]
    public async Task Unknown_things_and_mismatches_use_stable_codes()
    {
        var f = await _app.SeedAsync();

        (await _app.Availability.GetSlotsAsync("missing-biz", f.Haircut.Id, null, Monday, default)).ShouldFailWith("not_found");
        (await _app.Availability.GetSlotsAsync(BusinessSlug, Guid.NewGuid(), null, Monday, default)).ShouldFailWith("not_found");
        (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, Guid.NewGuid(), Monday, default)).ShouldFailWith("not_found");
        (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Colour.Id, f.C.Id, Monday, default)).ShouldFailWith("staff_not_offering_service");
    }

    [Fact]
    public async Task An_inactive_business_has_no_availability()
    {
        var f = await _app.SeedAsync(b => b.Update("Test Salon", null, null, null, 120, 60, 240, isActive: false));

        var slots = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Haircut.Id, null, Monday, default)).ShouldSucceed();
        var days = (await _app.Availability.GetDaysAsync(BusinessSlug, f.Haircut.Id, null, Monday, Monday.AddDays(5), default)).ShouldSucceed();

        slots.Slots.ShouldBeEmpty();
        days.Days.ShouldBeEmpty();
    }

    [Fact]
    public async Task Longer_services_get_fewer_starts()
    {
        var f = await _app.SeedAsync();

        var colour = (await _app.Availability.GetSlotsAsync(BusinessSlug, f.Colour.Id, null, Monday, default)).ShouldSucceed();

        colour.Slots.Count.ShouldBe(11 + 15); // 90-minute service: 10:00–12:30 and 15:00–18:30
        colour.Slots.Select(s => s.LocalTime).ShouldNotContain("12:45");
    }
}
