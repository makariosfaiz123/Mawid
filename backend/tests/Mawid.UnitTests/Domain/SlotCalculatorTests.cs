using Mawid.Domain.Scheduling;
using Mawid.Domain.ValueObjects;
using NodaTime;

namespace Mawid.UnitTests.Domain;

public sealed class SlotCalculatorTests
{
    private static readonly DateTimeZone Cairo = DateTimeZoneProviders.Tzdb["Africa/Cairo"];
    private static readonly DateTimeZone NewYork = DateTimeZoneProviders.Tzdb["America/New_York"];
    private static readonly DateTimeZone Kolkata = DateTimeZoneProviders.Tzdb["Asia/Kolkata"];

    // 2026-11-02 is a Monday; Cairo is UTC+2 on that date (DST ended on 2026-10-29).
    private static readonly LocalDate Day = new(2026, 11, 2);
    private static readonly Instant LongBefore = Instant.FromUtc(2026, 10, 1, 0, 0);

    private static TimeInterval Interval(string start, string end) =>
        new(TimeOnly.Parse(start), TimeOnly.Parse(end));

    private static Instant At(DateTimeZone zone, LocalDate date, string time) =>
        zone.AtStrictly(date + LocalTime.FromTimeOnly(TimeOnly.Parse(time))).ToInstant();

    private static IReadOnlySet<Instant> Occupied(DateTimeZone zone, LocalDate date, params string[] times) =>
        times.Select(t => At(zone, date, t)).ToHashSet();

    private static SlotRequest Request(
        IReadOnlyList<TimeInterval> intervals,
        int duration = 30,
        DateTimeZone? zone = null,
        LocalDate? date = null,
        Instant? now = null,
        bool timeOff = false,
        IReadOnlySet<Instant>? occupied = null,
        int? minNotice = null,
        int? maxAdvance = null) =>
        new(zone ?? Cairo, date ?? Day, now ?? LongBefore, duration, intervals, timeOff,
            occupied ?? new HashSet<Instant>(), minNotice, maxAdvance);

    private static string[] Local(IReadOnlyList<Instant> slots, DateTimeZone zone) =>
        slots.Select(s => s.InZone(zone).LocalDateTime.TimeOfDay.ToString("HH:mm", null)).ToArray();

    [Fact]
    public void Single_interval_30_minute_service_yields_every_quarter_hour_until_13_30()
    {
        var slots = SlotCalculator.Calculate(Request([Interval("10:00", "14:00")]));

        var local = Local(slots, Cairo);
        slots.Count.ShouldBe(15);
        local[0].ShouldBe("10:00");
        local[^1].ShouldBe("13:30");
        local.ShouldContain("11:15");
    }

    [Fact]
    public void Two_intervals_never_produce_a_candidate_that_crosses_the_break()
    {
        var slots = SlotCalculator.Calculate(Request([Interval("10:00", "14:00"), Interval("15:00", "20:00")], duration: 60));

        var local = Local(slots, Cairo);
        local.ShouldNotContain("13:15");
        local.ShouldNotContain("13:30");
        local.ShouldNotContain("13:45");
        local.ShouldNotContain("14:00");
        local.ShouldContain("13:00");
        local.ShouldContain("15:00");
        local[^1].ShouldBe("19:00");
    }

    [Fact]
    public void Service_longer_than_the_interval_yields_nothing_from_it()
    {
        var slots = SlotCalculator.Calculate(Request([Interval("10:00", "11:00"), Interval("15:00", "17:00")], duration: 90));

        Local(slots, Cairo).ShouldBe(["15:00", "15:15", "15:30"]);
    }

    [Fact]
    public void Exact_fit_at_the_interval_end_is_allowed_but_one_quarter_later_is_not()
    {
        var local = Local(SlotCalculator.Calculate(Request([Interval("10:00", "14:00")])), Cairo);

        local.ShouldContain("13:30");
        local.ShouldNotContain("13:45");
    }

    [Fact]
    public void An_occupied_cell_removes_every_overlapping_start()
    {
        var occupied = Occupied(Cairo, Day, "11:00", "11:15");

        var local = Local(SlotCalculator.Calculate(Request([Interval("10:00", "14:00")], occupied: occupied)), Cairo);

        local.ShouldNotContain("10:45");
        local.ShouldNotContain("11:00");
        local.ShouldNotContain("11:15");
        local.ShouldContain("10:30");
        local.ShouldContain("11:30");
    }

    [Fact]
    public void An_occupied_cell_in_the_middle_of_a_90_minute_window_removes_every_touching_start()
    {
        var occupied = Occupied(Cairo, Day, "11:30");

        var local = Local(SlotCalculator.Calculate(Request([Interval("10:00", "14:00")], duration: 90, occupied: occupied)), Cairo);

        // A 90-minute booking needs six cells; every start from 10:15 (10:15-11:45) to 11:30 touches 11:30.
        local.ShouldNotContain("10:15");
        local.ShouldNotContain("10:30");
        local.ShouldNotContain("11:00");
        local.ShouldNotContain("11:30");
        local.ShouldContain("10:00");
        local.ShouldContain("11:45");
    }

    [Fact]
    public void A_time_off_date_yields_nothing()
    {
        SlotCalculator.Calculate(Request([Interval("10:00", "14:00")], timeOff: true)).ShouldBeEmpty();
    }

    [Fact]
    public void No_intervals_means_a_day_off()
    {
        SlotCalculator.Calculate(Request([])).ShouldBeEmpty();
    }

    [Fact]
    public void Min_notice_removes_earlier_starts_and_null_bypasses()
    {
        var now = At(Cairo, Day, "10:00");
        var intervals = new[] { Interval("10:00", "14:00") };

        var withNotice = Local(SlotCalculator.Calculate(Request(intervals, now: now, minNotice: 120)), Cairo);
        var bypassed = Local(SlotCalculator.Calculate(Request(intervals, now: now, minNotice: null)), Cairo);

        withNotice[0].ShouldBe("12:00");
        bypassed[0].ShouldBe("10:00");
    }

    [Fact]
    public void Max_advance_drops_dates_beyond_today_plus_N_and_null_bypasses()
    {
        var now = At(Cairo, Day, "09:00");
        var intervals = new[] { Interval("10:00", "14:00") };

        SlotCalculator.Calculate(Request(intervals, date: Day.PlusDays(60), now: now, maxAdvance: 60)).ShouldNotBeEmpty();
        SlotCalculator.Calculate(Request(intervals, date: Day.PlusDays(61), now: now, maxAdvance: 60)).ShouldBeEmpty();
        SlotCalculator.Calculate(Request(intervals, date: Day.PlusDays(61), now: now, maxAdvance: null)).ShouldNotBeEmpty();
    }

    [Fact]
    public void Business_local_today_uses_the_time_zone_not_UTC()
    {
        // 23:30 UTC on Nov 2 is already 01:30 on Nov 3 in Cairo.
        var now = Instant.FromUtc(2026, 11, 2, 23, 30);
        var intervals = new[] { Interval("10:00", "14:00") };

        // With maxAdvance 0 only "today" is bookable. Cairo's today is Nov 3; UTC's would be Nov 2.
        SlotCalculator.Calculate(Request(intervals, date: new LocalDate(2026, 11, 3), now: now, maxAdvance: 0)).ShouldNotBeEmpty();
        SlotCalculator.Calculate(Request(intervals, date: new LocalDate(2026, 11, 4), now: now, maxAdvance: 0)).ShouldBeEmpty();
    }

    [Fact]
    public void Dst_spring_forward_uses_real_elapsed_time_and_never_lands_in_the_skipped_hour()
    {
        var date = new LocalDate(2026, 3, 8);

        var slots = SlotCalculator.Calculate(Request([Interval("01:00", "04:00")], zone: NewYork, date: date));

        // 01:00 EST (06:00Z) to 04:00 EDT (08:00Z) is two real hours: 30-minute starts 06:00Z … 07:30Z.
        slots.Count.ShouldBe(7);
        slots[0].ShouldBe(Instant.FromUtc(2026, 3, 8, 6, 0));
        slots[^1].ShouldBe(Instant.FromUtc(2026, 3, 8, 7, 30));
        slots.Select(s => s.InZone(NewYork).Hour).ShouldNotContain(2);
    }

    [Fact]
    public void Dst_fall_back_spans_3_5_real_hours_without_duplicate_starts()
    {
        var date = new LocalDate(2026, 11, 1);

        var slots = SlotCalculator.Calculate(Request([Interval("00:30", "03:00")], zone: NewYork, date: date));

        // 00:30 EDT (04:30Z) to 03:00 EST (08:00Z) is 3.5 real hours: starts 04:30Z … 07:30Z.
        slots.Count.ShouldBe(13);
        slots[0].ShouldBe(Instant.FromUtc(2026, 11, 1, 4, 30));
        slots[^1].ShouldBe(Instant.FromUtc(2026, 11, 1, 7, 30));
        slots.Distinct().Count().ShouldBe(slots.Count);
    }

    [Fact]
    public void Half_hour_zone_starts_stay_on_the_UTC_quarter_hour_grid()
    {
        var slots = SlotCalculator.Calculate(Request([Interval("10:00", "12:00")], zone: Kolkata));

        slots.ShouldAllBe(s => s.ToUnixTimeSeconds() % (15 * 60) == 0);
        slots[0].ShouldBe(Instant.FromUtc(2026, 11, 2, 4, 30));
    }

    [Fact]
    public void Results_are_sorted_ascending_and_distinct_even_for_overlapping_intervals()
    {
        var slots = SlotCalculator.Calculate(Request([Interval("12:00", "14:00"), Interval("10:00", "13:00")]));

        slots.ShouldBe(slots.OrderBy(s => s).ToList());
        slots.Distinct().Count().ShouldBe(slots.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    [InlineData(-15)]
    public void Invalid_durations_are_rejected(int duration)
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            SlotCalculator.Calculate(Request([Interval("10:00", "14:00")], duration: duration)));
    }
}
