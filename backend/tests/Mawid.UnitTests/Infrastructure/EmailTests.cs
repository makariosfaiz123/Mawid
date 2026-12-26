using System.Net;
using System.Text.Json;
using Mawid.Application.Abstractions;
using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Domain.ValueObjects;
using Mawid.Infrastructure.Email;
using Mawid.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Mawid.UnitTests.Infrastructure;

public sealed class EmailTemplateTests
{
    private readonly EmailTemplateRenderer _renderer = new();

    private static EmailTemplateModel Model(
        EmailKind kind = EmailKind.BookingConfirmation,
        string language = "en",
        string businessName = "Elite Salon",
        string customer = "Sara",
        string? reason = null,
        int cutoff = 240,
        DateTime? local = null) => new(
            kind, language, businessName, "+201000000000", "1 Tahrir St, Cairo", customer, "Haircut", "Ahmed",
            local ?? new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Unspecified), 30, 150m, cutoff,
            "https://web.test/en/b/elite/manage/abc#token=xyz", "https://web.test/en/b/elite", reason);

    [Theory]
    [InlineData(EmailKind.BookingConfirmation, "en", "Your appointment is confirmed")]
    [InlineData(EmailKind.CancellationByCustomer, "en", "You cancelled your appointment")]
    [InlineData(EmailKind.CancellationByOwner, "en", "Your appointment was cancelled by Elite Salon")]
    [InlineData(EmailKind.Reminder, "en", "Reminder: your appointment tomorrow")]
    [InlineData(EmailKind.BookingConfirmation, "ar", "تم تأكيد موعدك")]
    [InlineData(EmailKind.CancellationByCustomer, "ar", "لقد ألغيت موعدك")]
    [InlineData(EmailKind.CancellationByOwner, "ar", "تم إلغاء موعدك من Elite Salon")]
    [InlineData(EmailKind.Reminder, "ar", "تذكير: موعدك غدًا")]
    public void Every_kind_renders_in_both_languages_with_the_right_subject(EmailKind kind, string language, string subjectStart)
    {
        var email = _renderer.Render(Model(kind, language));

        email.Subject.ShouldStartWith(subjectStart);
        email.HtmlBody.ShouldContain("<!DOCTYPE html>");
        email.HtmlBody.ShouldContain("Elite Salon");
        email.HtmlBody.ShouldContain("Haircut");
    }

    [Fact]
    public void Arabic_is_right_to_left_and_English_left_to_right()
    {
        var ar = _renderer.Render(Model(language: "ar")).HtmlBody;
        var en = _renderer.Render(Model(language: "en")).HtmlBody;

        ar.ShouldContain("lang=\"ar\" dir=\"rtl\"");
        ar.ShouldContain("text-align:right");
        en.ShouldContain("lang=\"en\" dir=\"ltr\"");
        en.ShouldContain("text-align:left");
    }

    [Theory]
    [InlineData("en", "dir=\"ltr\"", "for 60 minutes")]
    [InlineData("ar", "dir=\"rtl\"", "ولمدة 60 دقيقة")]
    public void The_password_reset_email_has_the_link_the_lifetime_and_encoded_names(string language, string dir, string lifetime)
    {
        var email = _renderer.RenderPasswordReset(new PasswordResetEmailModel(
            language, "<b>Omar</b>", "https://web.test/reset-password#token=a.b", 60));

        email.HtmlBody.ShouldContain(dir);
        email.HtmlBody.ShouldContain(lifetime);
        email.HtmlBody.ShouldContain("href=\"https://web.test/reset-password#token=a.b\"");
        email.HtmlBody.ShouldContain("&lt;b&gt;Omar&lt;/b&gt;");
        email.HtmlBody.ShouldNotContain("<b>Omar");
    }

    [Fact]
    public void Every_dynamic_value_is_html_encoded()
    {
        const string evil = "<script>alert('x')</script>&\"";
        var email = _renderer.Render(Model(businessName: evil, customer: evil, reason: evil));

        email.HtmlBody.ShouldNotContain("<script>");
        email.HtmlBody.ShouldContain("&lt;script&gt;");
        email.HtmlBody.ShouldContain("&amp;");
    }

    [Fact]
    public void The_subject_is_plain_text_without_line_breaks()
    {
        var email = _renderer.Render(Model(businessName: "Salon\r\nBcc: attacker@example.com"));

        email.Subject.ShouldNotContain("\r");
        email.Subject.ShouldNotContain("\n");
        email.Subject.Length.ShouldBeLessThanOrEqualTo(200);
    }

    [Fact]
    public void English_shows_the_business_local_date_and_24_hour_time()
    {
        var email = _renderer.Render(Model(local: new DateTime(2026, 11, 2, 14, 30, 0)));

        email.HtmlBody.ShouldContain("Monday, 2 November 2026");
        email.HtmlBody.ShouldContain("14:30");
        email.HtmlBody.ShouldContain("30 min");
        email.HtmlBody.ShouldContain("150.00 EGP");
    }

    [Fact]
    public void Arabic_shows_arabic_names_and_a_12_hour_clock()
    {
        var email = _renderer.Render(Model(language: "ar", local: new DateTime(2026, 11, 2, 14, 30, 0)));

        email.HtmlBody.ShouldContain("الاثنين، 2 نوفمبر 2026");
        email.HtmlBody.ShouldContain("2:30 م");
        email.HtmlBody.ShouldContain("30 دقيقة");
        EmailTemplateRenderer.FormatTime(new DateTime(2026, 1, 1, 0, 5, 0), arabic: true).ShouldBe("12:05 ص");
        EmailTemplateRenderer.FormatTime(new DateTime(2026, 1, 1, 12, 0, 0), arabic: true).ShouldBe("12:00 م");
    }

    [Fact]
    public void The_manage_link_and_cutoff_note_appear_for_confirmations_and_reminders()
    {
        var confirmation = _renderer.Render(Model(EmailKind.BookingConfirmation, cutoff: 240)).HtmlBody;
        var reminder = _renderer.Render(Model(EmailKind.Reminder, cutoff: 60)).HtmlBody;
        var arabic = _renderer.Render(Model(EmailKind.BookingConfirmation, "ar", cutoff: 120)).HtmlBody;

        confirmation.ShouldContain("https://web.test/en/b/elite/manage/abc#token=xyz");
        confirmation.ShouldContain("up to 4 hours before");
        reminder.ShouldContain("up to 1 hour before");
        arabic.ShouldContain("ساعتين");
    }

    [Fact]
    public void An_owner_cancellation_links_to_rebooking_and_shows_the_reason()
    {
        var html = _renderer.Render(Model(EmailKind.CancellationByOwner, reason: "Stylist is ill")).HtmlBody;

        html.ShouldContain("Stylist is ill");
        html.ShouldContain("href=\"https://web.test/en/b/elite\"");
        html.ShouldNotContain("manage/abc");
    }

    [Fact]
    public void A_customer_cancellation_receipt_has_no_cutoff_note()
    {
        _renderer.Render(Model(EmailKind.CancellationByCustomer)).HtmlBody.ShouldNotContain("hours before");
    }

    [Fact]
    public void Layout_is_single_column_inline_css_at_most_600px()
    {
        var html = _renderer.Render(Model()).HtmlBody;

        html.ShouldContain("max-width:600px");
        html.ShouldNotContain("<style");
        html.ShouldNotContain("<img");
    }
}

public sealed class BrevoEmailSenderTests
{
    private sealed class CapturingHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private static BrevoEmailSender Sender(HttpMessageHandler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.brevo.com/") },
        Options.Create(new BrevoOptions { ApiKey = "secret-key", SenderEmail = "noreply@mawid.app", SenderName = "Mawid" }));

    [Fact]
    public async Task It_posts_the_documented_v3_request_shape()
    {
        var handler = new CapturingHandler(HttpStatusCode.Created);

        await Sender(handler).SendAsync("sara@example.com", "Sara", "Hello", "<p>Hi</p>", default);

        handler.Request!.Method.ShouldBe(HttpMethod.Post);
        handler.Request.RequestUri!.ToString().ShouldBe("https://api.brevo.com/v3/smtp/email");
        handler.Request.Headers.GetValues("api-key").ShouldBe(["secret-key"]);
        using var json = JsonDocument.Parse(handler.Body!);
        var root = json.RootElement;
        root.GetProperty("sender").GetProperty("email").GetString().ShouldBe("noreply@mawid.app");
        root.GetProperty("sender").GetProperty("name").GetString().ShouldBe("Mawid");
        root.GetProperty("to")[0].GetProperty("email").GetString().ShouldBe("sara@example.com");
        root.GetProperty("to")[0].GetProperty("name").GetString().ShouldBe("Sara");
        root.GetProperty("subject").GetString().ShouldBe("Hello");
        root.GetProperty("htmlContent").GetString().ShouldBe("<p>Hi</p>");
    }

    [Fact]
    public async Task A_failure_response_throws_without_leaking_the_api_key()
    {
        var handler = new CapturingHandler(HttpStatusCode.Unauthorized, "{\"message\":\"Key not found\"}");

        var ex = await Should.ThrowAsync<EmailSendException>(
            () => Sender(handler).SendAsync("a@b.com", "A", "s", "<p/>", default));

        ex.Message.ShouldContain("401");
        ex.Message.ShouldNotContain("secret-key");
    }
}

public sealed class OutboxDispatcherTests
{
    private readonly InMemoryStore _store = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 1, 6, 0, 0, TimeSpan.Zero));
    private readonly FakeEmailSender _sender;
    private readonly OutboxDispatcher _dispatcher;

    public OutboxDispatcherTests()
    {
        _sender = new FakeEmailSender(_time, NullLogger<FakeEmailSender>.Instance);
        _dispatcher = new OutboxDispatcher(_store, _store, _store, _sender, _time, NullLogger<OutboxDispatcher>.Instance);
    }

    private async Task<EmailOutboxMessage> QueueAsync(
        string to = "a@example.com", EmailKind kind = EmailKind.BookingConfirmation, Guid? appointmentId = null)
    {
        var message = EmailOutboxMessage.Create(appointmentId, kind, to, "Name", "Subject", "<p/>", _time.GetUtcNow().UtcDateTime);
        _store.Add(message);
        await _store.SaveChangesAsync(default);
        return message;
    }

    [Fact]
    public async Task Immediate_dispatch_sends_and_marks_the_message_sent()
    {
        var message = await QueueAsync();

        await _dispatcher.TryDispatchAsync([message.Id], default);

        message.SentAtUtc.ShouldBe(_time.GetUtcNow().UtcDateTime);
        _sender.Sent.ShouldHaveSingleItem().To.ShouldBe("a@example.com");
    }

    [Fact]
    public async Task A_failed_send_increments_attempts_records_the_error_and_never_throws()
    {
        var message = await QueueAsync();
        _sender.FailWhen = _ => true;

        await _dispatcher.TryDispatchAsync([message.Id], default);

        message.SentAtUtc.ShouldBeNull();
        message.Attempts.ShouldBe(1);
        message.LastError.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Flush_retries_oldest_first_and_stops_at_five_attempts()
    {
        var first = await QueueAsync("first@example.com");
        _time.Advance(TimeSpan.FromMinutes(1));
        var second = await QueueAsync("second@example.com");
        _sender.FailWhen = to => to.StartsWith("first", StringComparison.Ordinal);

        var run1 = await _dispatcher.FlushPendingAsync(50, default);

        run1.ShouldBe(new OutboxFlushResult(1, 1));
        first.Attempts.ShouldBe(1);
        second.SentAtUtc.ShouldNotBeNull();

        for (var i = 0; i < 6; i++)
        {
            await _dispatcher.FlushPendingAsync(50, default);
        }

        first.Attempts.ShouldBe(EmailOutboxMessage.MaxAttempts);
        _sender.FailWhen = null;
        (await _dispatcher.FlushPendingAsync(50, default)).ShouldBe(new OutboxFlushResult(0, 0)); // gave up
    }

    [Fact]
    public async Task Flush_respects_the_batch_size()
    {
        for (var i = 0; i < 5; i++)
        {
            await QueueAsync($"user{i}@example.com");
        }

        var result = await _dispatcher.FlushPendingAsync(3, default);

        result.Sent.ShouldBe(3);
        _store.Outbox.Count(m => m.SentAtUtc is null).ShouldBe(2);
    }

    [Fact]
    public async Task A_reminder_for_a_cancelled_appointment_is_skipped_but_marked_done()
    {
        var service = Service.Create(Guid.NewGuid(), "Cut", null, 30, 100m, 0, _time.GetUtcNow().UtcDateTime);
        var appointment = Appointment.Create(
            service.BusinessId, Guid.NewGuid(), service, _time.GetUtcNow().UtcDateTime.AddDays(2),
            new CustomerInfo("Sara", "+201012345678", "sara@example.com"), "en", null, AppointmentSource.Online, null,
            _time.GetUtcNow().UtcDateTime);
        _store.Add(appointment);
        await _store.SaveChangesAsync(default);
        var reminder = await QueueAsync(kind: EmailKind.Reminder, appointmentId: appointment.Id);
        appointment.CancelByCustomer(_time.GetUtcNow().UtcDateTime);

        var result = await _dispatcher.FlushPendingAsync(50, default);

        _sender.Sent.ShouldBeEmpty();
        reminder.SentAtUtc.ShouldNotBeNull();
        result.ShouldBe(new OutboxFlushResult(0, 0));
    }

    [Fact]
    public async Task A_reminder_for_a_confirmed_appointment_is_sent()
    {
        var service = Service.Create(Guid.NewGuid(), "Cut", null, 30, 100m, 0, _time.GetUtcNow().UtcDateTime);
        var appointment = Appointment.Create(
            service.BusinessId, Guid.NewGuid(), service, _time.GetUtcNow().UtcDateTime.AddDays(2),
            new CustomerInfo("Sara", "+201012345678", "sara@example.com"), "en", null, AppointmentSource.Online, null,
            _time.GetUtcNow().UtcDateTime);
        _store.Add(appointment);
        await _store.SaveChangesAsync(default);
        await QueueAsync(kind: EmailKind.Reminder, appointmentId: appointment.Id);

        (await _dispatcher.FlushPendingAsync(50, default)).Sent.ShouldBe(1);
    }

    [Fact]
    public async Task A_cancelled_caller_budget_leaves_messages_unsent_and_untouched()
    {
        var message = await QueueAsync();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await _dispatcher.TryDispatchAsync([message.Id], cts.Token);

        message.SentAtUtc.ShouldBeNull();
        message.Attempts.ShouldBe(0);
    }

    [Fact]
    public async Task Fake_sender_records_messages()
    {
        await _sender.SendAsync("x@example.com", "X", "S", "<p/>", default);

        _sender.Sent.Count.ShouldBe(1);
        _sender.Clear();
        _sender.Sent.ShouldBeEmpty();
    }
}
