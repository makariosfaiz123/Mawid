using System.Net;
using System.Text.RegularExpressions;
using Mawid.Application.Dtos;
using Mawid.Domain;
using Mawid.Infrastructure.Email;
using Mawid.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace Mawid.IntegrationTests.Auth;

public sealed partial class PasswordResetTests : IAsyncLifetime
{
    private const string OldPassword = "Passw0rd1"; // what Scenario registers with
    private const string NewPassword = "Brand-new-7";

    private ApiFactory _factory = null!;
    private ApiClient _client = null!;

    public async Task InitializeAsync()
    {
        _factory = await ApiFactory.CreateAsync();
        _client = _factory.CreateApiClient();
    }

    public async Task DisposeAsync() => await _factory.DisposeAsync();

    [GeneratedRegex("href=\"(?<url>[^\"]*/reset-password#token=(?<token>[^\"]+))\"")]
    private static partial Regex ResetLink();

    private Task<ApiResult> ForgotAsync(string email, string? language = "en") =>
        _client.PostAsync("/api/v1/auth/forgot-password", new { email, language });

    private Task<ApiResult> ResetAsync(string token, string newPassword = NewPassword) =>
        _client.PostAsync("/api/v1/auth/reset-password", new { token, newPassword });

    private async Task<int> LoginStatusAsync(string email, string password) =>
        (await _client.PostAsync("/api/v1/auth/login", new { email, password })).Status;

    private SentEmail[] ResetEmailsTo(string email) =>
        [.. _factory.Emails.Sent.Where(m => m.To == email && ResetLink().IsMatch(m.HtmlBody))];

    private string TokenSentTo(string email) =>
        WebUtility.HtmlDecode(ResetLink().Match(ResetEmailsTo(email)[^1].HtmlBody).Groups["token"].Value);

    private async Task<(string Email, string Token)> OwnerWithTokenAsync()
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);
        (await ForgotAsync(email)).Status.ShouldBe(204);
        return (email, TokenSentTo(email));
    }

    private static void ShouldBeInvalidToken(ApiResult result)
    {
        result.Status.ShouldBe(422, result.ToString());
        result.Code.ShouldBe("reset_token_invalid");
    }

    [Theory]
    [InlineData("en", "/en/reset-password#token=", "Reset your password")]
    [InlineData("ar", "/ar/reset-password#token=", "إعادة تعيين كلمة السر")]
    [InlineData(null, "/ar/reset-password#token=", "إعادة تعيين كلمة السر")]
    public async Task The_email_link_changes_the_password(string? language, string path, string subject)
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);

        (await ForgotAsync(email, language)).Status.ShouldBe(204);
        var message = ResetEmailsTo(email).ShouldHaveSingleItem();
        message.Subject.ShouldStartWith(subject);
        ResetLink().Match(message.HtmlBody).Groups["url"].Value.ShouldStartWith("https://web.test" + path);

        (await ResetAsync(TokenSentTo(email))).Status.ShouldBe(204);
        (await LoginStatusAsync(email, OldPassword)).ShouldBe(401);
        (await LoginStatusAsync(email, NewPassword)).ShouldBe(200);
    }

    [Fact]
    public async Task Unknown_emails_get_the_same_answer_and_no_mail()
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);

        var known = await ForgotAsync(email);
        var unknown = await ForgotAsync("nobody@example.com");

        unknown.Status.ShouldBe(known.Status);
        unknown.Raw.ShouldBe(known.Raw);
        _factory.Emails.Sent.ShouldNotContain(m => m.To == "nobody@example.com");
    }

    [Fact]
    public async Task A_link_works_once()
    {
        var (email, token) = await OwnerWithTokenAsync();
        (await ResetAsync(token)).Status.ShouldBe(204);

        ShouldBeInvalidToken(await ResetAsync(token, "Another-pass-8"));
        (await LoginStatusAsync(email, NewPassword)).ShouldBe(200);
    }

    [Fact]
    public async Task Parallel_uses_of_one_link_change_the_password_once()
    {
        var (email, token) = await OwnerWithTokenAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => ResetAsync(token, $"Parallel-{i}")));

        results.Count(r => r.Status == 204).ShouldBe(1, string.Join("\n", results.Select(r => r.ToString())));
        results.Where(r => r.Status != 204).ShouldAllBe(r => r.Status == 422);
        var winner = Array.FindIndex(results, r => r.Status == 204);
        (await LoginStatusAsync(email, $"Parallel-{winner}")).ShouldBe(200);
    }

    [Fact]
    public async Task A_link_expires_after_an_hour()
    {
        var (_, early) = await OwnerWithTokenAsync();
        var (lateEmail, late) = await OwnerWithTokenAsync();

        _factory.Time.Advance(TimeSpan.FromMinutes(59));
        (await ResetAsync(early)).Status.ShouldBe(204);

        _factory.Time.Advance(TimeSpan.FromMinutes(1));
        ShouldBeInvalidToken(await ResetAsync(late));
        (await LoginStatusAsync(lateEmail, OldPassword)).ShouldBe(200);
    }

    [Fact]
    public async Task Forged_and_foreign_tokens_are_rejected()
    {
        var (victim, victimToken) = await OwnerWithTokenAsync();
        var (_, attackerToken) = await OwnerWithTokenAsync();
        var victimId = victimToken.Split('.')[0];
        var attackerSignature = attackerToken.Split('.')[1];
        var flipped = victimToken[..^2] + (victimToken[^2] == 'A' ? 'B' : 'A') + victimToken[^1];

        string[] forged =
            [$"{victimId}.{attackerSignature}", flipped, victimId, $"{victimId}.", ".", "x", "a.b", "%%%.%%%", new('A', 256)];
        foreach (var token in forged)
        {
            ShouldBeInvalidToken(await ResetAsync(token));
        }

        (await LoginStatusAsync(victim, OldPassword)).ShouldBe(200);
    }

    [Fact]
    public async Task A_reset_ends_every_session()
    {
        var (_, first, email) = await Scenario.RegisterOwnerAsync(_factory);
        var second = (await _client.PostAsync("/api/v1/auth/login", new { email, password = OldPassword })).Json<AuthResponse>();
        await ForgotAsync(email);

        (await ResetAsync(TokenSentTo(email))).Status.ShouldBe(204);

        foreach (var session in new[] { first, second })
        {
            var refresh = await _client.PostAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken });
            refresh.Status.ShouldBe(401);
            refresh.Code.ShouldBe("refresh_token_invalid");
        }
    }

    [Fact]
    public async Task A_reset_unlocks_a_locked_account()
    {
        var (email, token) = await OwnerWithTokenAsync();
        for (var i = 0; i < 5; i++)
        {
            await LoginStatusAsync(email, "Wrong-pass9");
        }

        (await LoginStatusAsync(email, OldPassword)).ShouldBe(423);

        (await ResetAsync(token)).Status.ShouldBe(204);
        (await LoginStatusAsync(email, NewPassword)).ShouldBe(200);
    }

    [Fact]
    public async Task Weak_passwords_are_refused_and_do_not_use_up_the_link()
    {
        var (_, token) = await OwnerWithTokenAsync();

        foreach (var weak in new[] { "", "short1", "no-digits-here", "بدون-رقم-٣", new string('a', 128) + "1" })
        {
            (await ResetAsync(token, weak)).Code.ShouldBe("validation_failed");
        }

        (await ResetAsync(token)).Status.ShouldBe(204);
    }

    [Fact]
    public async Task Bad_requests_are_validation_errors()
    {
        (await ForgotAsync("not-an-email")).Code.ShouldBe("validation_failed");
        (await ForgotAsync("a@example.com", "fr")).Code.ShouldBe("validation_failed");
        (await _client.PostAsync("/api/v1/auth/forgot-password", new { })).Code.ShouldBe("validation_failed");
        (await _client.PostAsync("/api/v1/auth/reset-password", new { })).Code.ShouldBe("validation_failed");
    }

    [Fact]
    public async Task Repeated_requests_send_one_email_per_cooldown()
    {
        var (_, _, email) = await Scenario.RegisterOwnerAsync(_factory);

        for (var i = 0; i < 4; i++)
        {
            (await ForgotAsync(i % 2 == 0 ? email : email.ToUpperInvariant())).Status.ShouldBe(204);
        }

        ResetEmailsTo(email).Length.ShouldBe(1);

        _factory.Time.Advance(TimeSpan.FromMinutes(3));
        await ForgotAsync(email);
        ResetEmailsTo(email).Length.ShouldBe(2);
    }

    [Fact]
    public async Task The_public_demo_account_never_gets_a_reset_link()
    {
        await using var demo = await ApiFactory.CreateAsync(c =>
        {
            c["Features:SeedDemoData"] = "true";
            c["Seed:DemoOwnerEmail"] = "demo@mawid.app";
            c["Seed:DemoOwnerPassword"] = "Demo@12345";
        });

        var result = await demo.CreateApiClient().PostAsync("/api/v1/auth/forgot-password", new { email = "Demo@Mawid.app" });

        result.Status.ShouldBe(204);
        demo.Emails.Sent.ShouldBeEmpty();
        (await demo.QueryDbAsync(db => db.EmailOutbox.CountAsync(m => m.Kind == EmailKind.PasswordReset))).ShouldBe(0);
    }

    [Fact]
    public async Task An_email_that_could_not_be_sent_is_retried_only_while_its_link_works()
    {
        var (_, _, fresh) = await Scenario.RegisterOwnerAsync(_factory);
        var (_, _, stale) = await Scenario.RegisterOwnerAsync(_factory);

        _factory.Emails.FailWhen = _ => true;
        (await ForgotAsync(stale)).Status.ShouldBe(204);
        _factory.Time.Advance(TimeSpan.FromMinutes(40));
        (await ForgotAsync(fresh)).Status.ShouldBe(204);
        _factory.Time.Advance(TimeSpan.FromMinutes(30));

        _factory.Emails.FailWhen = null;
        (await _factory.RunJobsAsync()).Status.ShouldBe(200);
        await _factory.RunJobsAsync();

        ResetEmailsTo(fresh).Length.ShouldBe(1);
        ResetEmailsTo(stale).ShouldBeEmpty();
    }
}
