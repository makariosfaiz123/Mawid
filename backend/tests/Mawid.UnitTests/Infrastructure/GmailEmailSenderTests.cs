using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mawid.Infrastructure.Email;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Mawid.UnitTests.Infrastructure;

public sealed class GmailEmailSenderTests
{
    private sealed class RoutingHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request, body));
            return respond(request, body);
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Token(string token = "access-1") =>
        Json(HttpStatusCode.OK, $"{{\"access_token\":\"{token}\",\"expires_in\":3600,\"token_type\":\"Bearer\"}}");

    private static readonly IOptions<GmailOptions> Options = Microsoft.Extensions.Options.Options.Create(new GmailOptions
    {
        ClientId = "client-id",
        ClientSecret = "client-secret-value",
        RefreshToken = "refresh-token-value",
        SenderEmail = "owner@gmail.com",
        SenderName = "Mawid",
    });

    private sealed record Rig(GmailEmailSender Sender, RoutingHandler Handler, FakeTimeProvider Clock, GmailAccessTokenProvider Tokens);

    private static Rig CreateRig(Func<HttpRequestMessage, string, HttpResponseMessage> respond)
    {
        var handler = new RoutingHandler(respond);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero));
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GmailAccessTokenProvider.HttpClientName).Returns(_ => new HttpClient(handler));
        var tokens = new GmailAccessTokenProvider(factory, Options, clock);
        var sender = new GmailEmailSender(new HttpClient(handler) { BaseAddress = new Uri("https://gmail.googleapis.com/") }, tokens, Options);
        return new Rig(sender, handler, clock, tokens);
    }

    private static HttpResponseMessage Default(HttpRequestMessage request, string body) =>
        request.RequestUri!.Host == "oauth2.googleapis.com" ? Token() : Json(HttpStatusCode.OK, "{\"id\":\"1\"}");

    private static string DecodeRaw(string requestBody)
    {
        using var json = JsonDocument.Parse(requestBody);
        var raw = json.RootElement.GetProperty("raw").GetString()!.Replace('-', '+').Replace('_', '/');
        raw = raw.PadRight(raw.Length + (4 - raw.Length % 4) % 4, '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(raw));
    }

    private static string DecodeEncodedWords(string headerValue)
    {
        var unfolded = headerValue.Replace("\r\n ", string.Empty);
        return Regex.Replace(unfolded, @"=\?UTF-8\?B\?(?<b>[^?]+)\?=",
            m => Encoding.UTF8.GetString(Convert.FromBase64String(m.Groups["b"].Value)));
    }

    private static string Header(string mime, string name)
    {
        var headers = mime[..mime.IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        var match = Regex.Match(headers, $@"(?m)^{name}: (?<v>[^\r\n]*(?:\r\n[ \t][^\r\n]*)*)");
        return match.Success ? match.Groups["v"].Value : string.Empty;
    }

    [Fact]
    public async Task It_sends_a_bearer_authorized_gmail_api_request_with_a_decodable_message()
    {
        var rig = CreateRig(Default);

        await rig.Sender.SendAsync("sara@example.com", "سارة", "تأكيد حجزك في صالون الأمل", "<p>أهلاً بك</p>", default);

        var send = rig.Handler.Calls.Single(c => c.Request.RequestUri!.Host == "gmail.googleapis.com");
        send.Request.Method.ShouldBe(HttpMethod.Post);
        send.Request.RequestUri!.AbsolutePath.ShouldBe("/gmail/v1/users/me/messages/send");
        send.Request.Headers.Authorization!.ToString().ShouldBe("Bearer access-1");

        var mime = DecodeRaw(send.Body);
        Header(mime, "From").ShouldBe("Mawid <owner@gmail.com>");
        DecodeEncodedWords(Header(mime, "To")).ShouldBe("سارة <sara@example.com>");
        DecodeEncodedWords(Header(mime, "Subject")).ShouldBe("تأكيد حجزك في صالون الأمل");
        Header(mime, "Content-Type").ShouldBe("text/html; charset=UTF-8");
        var body = mime[(mime.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4)..].Replace("\r\n", string.Empty);
        Encoding.UTF8.GetString(Convert.FromBase64String(body)).ShouldBe("<p>أهلاً بك</p>");
    }

    [Fact]
    public async Task A_long_arabic_subject_is_folded_into_short_encoded_words()
    {
        var rig = CreateRig(Default);
        var subject = string.Concat(Enumerable.Repeat("تذكير بموعدك غداً ", 6)).Trim();

        await rig.Sender.SendAsync("a@b.com", "A", subject, "<p/>", default);

        var mime = DecodeRaw(rig.Handler.Calls.Single(c => c.Request.RequestUri!.Host == "gmail.googleapis.com").Body);
        var raw = Header(mime, "Subject");
        foreach (var line in raw.Split("\r\n"))
        {
            line.Trim().Length.ShouldBeLessThanOrEqualTo(75);
        }

        DecodeEncodedWords(raw).ShouldBe(subject);
    }

    [Fact]
    public async Task The_access_token_is_fetched_once_and_reused_until_it_nearly_expires()
    {
        var rig = CreateRig(Default);

        await rig.Sender.SendAsync("a@b.com", "A", "s", "<p/>", default);
        await rig.Sender.SendAsync("c@d.com", "C", "s", "<p/>", default);
        rig.Handler.Calls.Count(c => c.Request.RequestUri!.Host == "oauth2.googleapis.com").ShouldBe(1);

        rig.Clock.Advance(TimeSpan.FromMinutes(59)); // inside the one-minute safety margin
        await rig.Sender.SendAsync("e@f.com", "E", "s", "<p/>", default);
        rig.Handler.Calls.Count(c => c.Request.RequestUri!.Host == "oauth2.googleapis.com").ShouldBe(2);
    }

    [Fact]
    public async Task The_token_request_uses_the_refresh_token_grant()
    {
        var rig = CreateRig(Default);

        await rig.Sender.SendAsync("a@b.com", "A", "s", "<p/>", default);

        var token = rig.Handler.Calls.Single(c => c.Request.RequestUri!.Host == "oauth2.googleapis.com");
        token.Request.RequestUri!.ToString().ShouldBe("https://oauth2.googleapis.com/token");
        token.Body.ShouldContain("grant_type=refresh_token");
        token.Body.ShouldContain("refresh_token=refresh-token-value");
        token.Body.ShouldContain("client_id=client-id");
    }

    [Fact]
    public async Task A_rejected_token_triggers_one_refresh_and_one_retry()
    {
        var sends = 0;
        var tokenCalls = 0;
        var rig = CreateRig((request, _) =>
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com")
            {
                return Token($"access-{++tokenCalls}");
            }

            return ++sends == 1
                ? Json(HttpStatusCode.Unauthorized, "{\"error\":{\"message\":\"Invalid Credentials\"}}")
                : Json(HttpStatusCode.OK, "{\"id\":\"1\"}");
        });

        await rig.Sender.SendAsync("a@b.com", "A", "s", "<p/>", default);

        sends.ShouldBe(2);
        tokenCalls.ShouldBe(2);
        rig.Handler.Calls.Last().Request.Headers.Authorization!.ToString().ShouldBe("Bearer access-2");
    }

    [Fact]
    public async Task A_failed_token_exchange_throws_without_leaking_secrets()
    {
        var rig = CreateRig((_, _) => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}"));

        var ex = await Should.ThrowAsync<EmailSendException>(
            () => rig.Sender.SendAsync("a@b.com", "A", "s", "<p/>", default));

        ex.Message.ShouldContain("400");
        ex.Message.ShouldContain("invalid_grant");
        ex.Message.ShouldNotContain("client-secret-value");
        ex.Message.ShouldNotContain("refresh-token-value");
    }

    [Fact]
    public async Task A_send_failure_throws_with_the_status_and_no_token()
    {
        var rig = CreateRig((request, _) => request.RequestUri!.Host == "oauth2.googleapis.com"
            ? Token()
            : Json(HttpStatusCode.Forbidden, "{\"error\":{\"message\":\"Daily user sending limit exceeded\"}}"));

        var ex = await Should.ThrowAsync<EmailSendException>(
            () => rig.Sender.SendAsync("a@b.com", "A", "s", "<p/>", default));

        ex.Message.ShouldContain("403");
        ex.Message.ShouldNotContain("access-1");
    }

    [Theory]
    [InlineData("Hello\r\nBcc: victim@example.com", "Sara", "sara@example.com")]
    [InlineData("Hello", "Sara\nBcc: victim@example.com", "sara@example.com")]
    [InlineData("Hello", "Sara", "sara@example.com\r\nBcc: victim@example.com")]
    [InlineData("Hello", "Sara", "sara@example.com>, <victim@example.com")]
    public async Task Header_injection_attempts_are_rejected_before_anything_is_sent(string subject, string name, string to)
    {
        var rig = CreateRig(Default);

        await Should.ThrowAsync<EmailSendException>(() => rig.Sender.SendAsync(to, name, subject, "<p/>", default));

        rig.Handler.Calls.ShouldBeEmpty();
    }
}
