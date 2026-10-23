using Mawid.Application.Dtos;
using Mawid.Application.Services;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Infrastructure.Email;
using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Mawid.IntegrationTests.Jobs;

public sealed class JobsTests : IAsyncLifetime
{
    private ApiFactory _factory = null!;
    private Salon _salon = null!;

    // Factory "now" is Sunday 2026-11-01 08:00 Cairo, so Cairo dates below are fixed.
    private static readonly DateOnly Sunday = new(2026, 11, 1);
    private static readonly DateOnly Tuesday = new(2026, 11, 3);
    private static readonly DateOnly Wednesday = new(2026, 11, 4);

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync(start: ApiFactory.SundayMorning);
        _salon = await Scenario.CreateSalonAsync(_factory, staffCount: 2);
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    private void SetCairoTime(DateOnly date, string time) =>
        _factory.Time.SetUtcNow(new DateTimeOffset(Salon.AtLocal(date, time), TimeSpan.Zero));

    private static JobRunResult Result(ApiResult response)
    {
        response.Status.ShouldBe(200, response.ToString());
        return response.Json<JobRunResult>();
    }

    private Task<int> OutboxCountAsync(EmailKind kind) =>
        _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == kind));

    [Fact]
    public async Task The_job_key_is_required_and_compared_exactly()
    {
        (await _factory.RunJobsAsync(key: null)).Status.ShouldBe(401);
        var wrong = await _factory.RunJobsAsync("wrong-key");
        wrong.Status.ShouldBe(401);
        wrong.Code.ShouldBe("unauthorized");
        (await _factory.RunJobsAsync(ApiFactory.JobsKey + "x")).Status.ShouldBe(401);
        (await _factory.RunJobsAsync(ApiFactory.JobsKey[..^1])).Status.ShouldBe(401);

        (await _factory.RunJobsAsync()).Status.ShouldBe(200);
    }

    [Fact]
    public async Task The_endpoint_is_not_available_to_browsers_through_CORS()
    {
        var client = _factory.CreateApiClient();

        var result = await client.SendAsync(
            HttpMethod.Post, "/internal/jobs/run", null,
            ("X-Job-Key", ApiFactory.JobsKey), ("Origin", "http://localhost:3000"));

        result.Status.ShouldBe(200);
        result.Header("Access-Control-Allow-Origin").ShouldBeNull();
    }

    [Fact]
    public async Task An_idle_run_reports_zeroes()
    {
        var result = Result(await _factory.RunJobsAsync());

        result.RemindersQueued.ShouldBe(0);
        result.EmailsFailed.ShouldBe(0);
        result.BudgetExhausted.ShouldBeFalse();
        result.DurationMs.ShouldBeGreaterThanOrEqualTo(0);
    }

    [Fact]
    public async Task Reminders_are_queued_only_for_eligible_appointments_and_only_once()
    {
        // Eligible: booked now (Sunday) for Wednesday 10:00.
        var eligible = await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id, phone: "01011111111");
        // Booked now but cancelled straight away: never a reminder.
        var cancelled = await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:30"), _salon.Staff[0].Id, phone: "01022222222");
        (await _salon.Guest.PostAsync($"/api/v1/public/appointments/{cancelled.Id}/cancel", new { }, _salon.ManageToken(cancelled))).Status.ShouldBe(200);
        // Booked Tuesday noon for Wednesday 11:00: created only 23 h before the start, so no reminder.
        SetCairoTime(Tuesday, "12:00");
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "11:00"), _salon.Staff[0].Id, phone: "01033333333");
        _factory.Emails.Clear();

        var first = Result(await _factory.RunJobsAsync());
        var second = Result(await _factory.RunJobsAsync());

        first.RemindersQueued.ShouldBe(1);
        first.EmailsSent.ShouldBe(1);
        second.RemindersQueued.ShouldBe(0);
        second.EmailsSent.ShouldBe(0);
        (await OutboxCountAsync(EmailKind.Reminder)).ShouldBe(1);

        var reminder = _factory.Emails.Sent.ShouldHaveSingleItem();
        reminder.To.ShouldBe("guest@example.com");
        reminder.Subject.ShouldStartWith("Reminder: your appointment tomorrow");
        reminder.HtmlBody.ShouldContain($"/manage/{eligible.Id}#token=");
        reminder.HtmlBody.ShouldContain("10:00"); // business-local time, not UTC
    }

    [Fact]
    public async Task Appointments_without_an_email_never_get_a_reminder()
    {
        var manual = await _salon.Owner.PostAsync("/api/v1/owner/appointments", new
        {
            serviceId = _salon.Service.Id,
            staffId = _salon.Staff[0].Id,
            startUtc = Salon.AtLocal(Wednesday, "10:00"),
            customer = new { name = "Walk-in", phone = "01044444444" },
        });
        manual.Status.ShouldBe(201, manual.ToString());
        SetCairoTime(Tuesday, "12:00");

        Result(await _factory.RunJobsAsync()).RemindersQueued.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_email_is_retried_and_counts_attempts()
    {
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id);
        SetCairoTime(Tuesday, "12:00");
        _factory.Emails.FailWhen = _ => true;

        var failing = Result(await _factory.RunJobsAsync());

        failing.RemindersQueued.ShouldBe(1);
        failing.EmailsSent.ShouldBe(0);
        failing.EmailsFailed.ShouldBe(1);
        var attempts = await _factory.QueryDbAsync(db => db.EmailOutbox
            .Where(m => m.Kind == EmailKind.Reminder).Select(m => new { m.Attempts, m.LastError, m.SentAtUtc }).SingleAsync());
        attempts.Attempts.ShouldBe(1);
        attempts.LastError.ShouldNotBeNullOrEmpty();
        attempts.SentAtUtc.ShouldBeNull();

        _factory.Emails.FailWhen = null;
        var retry = Result(await _factory.RunJobsAsync());

        retry.RemindersQueued.ShouldBe(0); // already queued, not queued again
        retry.EmailsSent.ShouldBe(1);
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == EmailKind.Reminder && m.SentAtUtc != null))).ShouldBe(1);
    }

    [Fact]
    public async Task A_message_that_keeps_failing_is_abandoned_after_five_attempts()
    {
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id);
        SetCairoTime(Tuesday, "12:00");
        _factory.Emails.FailWhen = _ => true;

        for (var run = 0; run < 7; run++)
        {
            await _factory.RunJobsAsync();
        }

        var attempts = await _factory.QueryDbAsync(db => db.EmailOutbox.Where(m => m.Kind == EmailKind.Reminder).Select(m => m.Attempts).SingleAsync());
        attempts.ShouldBe(EmailOutboxMessage.MaxAttempts);
    }

    [Fact]
    public async Task A_reminder_for_an_appointment_cancelled_after_queueing_is_skipped()
    {
        var booking = await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id);
        SetCairoTime(Tuesday, "12:00");
        _factory.Emails.FailWhen = _ => true;
        Result(await _factory.RunJobsAsync()).RemindersQueued.ShouldBe(1); // queued, but sending failed

        // The owner cancels; the customer gets the cancellation notice but must not also get the stale reminder.
        var refreshed = await _salon.Guest.PostAsync("/api/v1/auth/refresh", new { refreshToken = _salon.Auth.RefreshToken });
        _salon.Owner.AccessToken = refreshed.Json<AuthResponse>().AccessToken;
        _factory.Emails.FailWhen = null;
        _factory.Emails.Clear();
        (await _salon.Owner.PostAsync($"/api/v1/owner/appointments/{booking.Id}/cancel")).Status.ShouldBe(200);

        var run = Result(await _factory.RunJobsAsync());

        _factory.Emails.Sent.ShouldNotContain(e => e.Subject.StartsWith("Reminder", StringComparison.Ordinal));
        run.EmailsSent.ShouldBe(0);
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == EmailKind.Reminder && m.SentAtUtc != null))).ShouldBe(1);
    }

    [Fact]
    public async Task An_overlapping_run_is_rejected_with_409()
    {
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id);
        SetCairoTime(Tuesday, "12:00");

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _factory.Emails.OnSend = async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        };

        var firstRun = _factory.RunJobsAsync(); // blocks inside the email send, holding the run lock
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));

        var overlapping = await _factory.RunJobsAsync();
        overlapping.Status.ShouldBe(409, overlapping.ToString());
        overlapping.Code.ShouldBe("job_already_running");

        release.SetResult();
        Result(await firstRun).EmailsSent.ShouldBe(1);
        _factory.Emails.OnSend = null;
        (await _factory.RunJobsAsync()).Status.ShouldBe(200); // the lock was released
    }

    [Fact]
    public async Task Sent_outbox_rows_and_expired_refresh_tokens_are_purged_after_30_days()
    {
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id); // sends a confirmation
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.SentAtUtc != null))).ShouldBeGreaterThan(0);

        Result(await _factory.RunJobsAsync()).OutboxPurged.ShouldBe(0); // too young

        // The owner's refresh token expires after 7 days and is purged 30 days after that.
        _factory.Time.Advance(TimeSpan.FromDays(38));
        var result = Result(await _factory.RunJobsAsync());

        result.OutboxPurged.ShouldBeGreaterThan(0);
        result.RefreshTokensPurged.ShouldBeGreaterThan(0);
        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.SentAtUtc != null))).ShouldBe(0);
    }

    [Fact]
    public async Task Unsent_outbox_rows_are_never_purged()
    {
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id);
        _factory.Time.Advance(TimeSpan.FromDays(31));
        _factory.Emails.FailWhen = _ => true;
        await _factory.QueryDbAsync(async db =>
        {
            await db.EmailOutbox.ExecuteUpdateAsync(s => s.SetProperty(m => m.SentAtUtc, (DateTime?)null).SetProperty(m => m.Attempts, 0));
            return 0;
        });

        await _factory.RunJobsAsync();

        (await _factory.QueryDbAsync(db => db.EmailOutbox.CountAsync())).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task A_zero_budget_stops_every_stage_immediately_and_says_so()
    {
        await using var tiny = await ApiFactory.CreateAsync(c => c["Jobs:BudgetSeconds"] = "0", start: ApiFactory.SundayMorning);

        var result = Result(await tiny.RunJobsAsync());

        result.BudgetExhausted.ShouldBeTrue();
        result.RemindersQueued.ShouldBe(0);
        result.EmailsSent.ShouldBe(0);
    }

    [Fact]
    public async Task Pending_confirmation_emails_that_failed_at_booking_time_are_sent_by_the_job()
    {
        _factory.Emails.FailWhen = _ => true;
        await _salon.BookOkAsync(Salon.AtLocal(Wednesday, "10:00"), _salon.Staff[0].Id); // immediate dispatch fails
        _factory.Emails.Sent.ShouldBeEmpty();
        _factory.Emails.FailWhen = null;

        var result = Result(await _factory.RunJobsAsync());

        result.EmailsSent.ShouldBe(1);
        _factory.Emails.Sent.ShouldHaveSingleItem().Subject.ShouldStartWith("Your appointment is confirmed");
    }
}
