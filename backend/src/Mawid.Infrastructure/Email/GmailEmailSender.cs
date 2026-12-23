using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Mawid.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Mawid.Infrastructure.Email;

public sealed class GmailOptions
{
    public const string SectionName = "Gmail";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "Mawid";
}

/// <summary>Exchanges the long-lived refresh token for short-lived access tokens and caches them.</summary>
public sealed class GmailAccessTokenProvider(IHttpClientFactory httpFactory, IOptions<GmailOptions> options, TimeProvider clock)
{
    public const string HttpClientName = "gmail-token";
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
    private const int MaxBodyChars = 200;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private DateTimeOffset _expiresAt;

    public void Invalidate() => _token = null;

    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        if (IsValid())
        {
            return _token!;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (IsValid())
            {
                return _token!;
            }

            var gmail = options.Value;
            using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = gmail.ClientId,
                    ["client_secret"] = gmail.ClientSecret,
                    ["refresh_token"] = gmail.RefreshToken,
                    ["grant_type"] = "refresh_token",
                }),
            };

            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var snippet = body.Length <= MaxBodyChars ? body : body[..MaxBodyChars];
                throw new EmailSendException($"Google token endpoint responded {(int)response.StatusCode}: {snippet}");
            }

            using var json = JsonDocument.Parse(body);
            var root = json.RootElement;
            if (!root.TryGetProperty("access_token", out var accessToken) || string.IsNullOrEmpty(accessToken.GetString()))
            {
                throw new EmailSendException("Google token endpoint returned no access token.");
            }

            var lifetime = root.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var seconds) ? seconds : 300;
            _expiresAt = clock.GetUtcNow().AddSeconds(Math.Max(lifetime - 60, 30));
            _token = accessToken.GetString();
            return _token!;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool IsValid() => _token is not null && clock.GetUtcNow() < _expiresAt;
}

/// <summary>
/// Sends from the owner's own Gmail account through the Gmail API over HTTPS (scope <c>gmail.send</c>).
/// Needs no custom domain and no third-party provider; Gmail signs the message itself.
/// </summary>
public sealed class GmailEmailSender(HttpClient http, GmailAccessTokenProvider tokens, IOptions<GmailOptions> options) : IEmailSender
{
    private const int MaxBodyChars = 200;

    public async Task SendAsync(string to, string toName, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var gmail = options.Value;
        var raw = Base64Url(MimeMessageBuilder.Build(gmail.SenderName, gmail.SenderEmail, toName, to, subject, htmlBody));

        for (var attempt = 0; ; attempt++)
        {
            var accessToken = await tokens.GetAsync(cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Post, "gmail/v1/users/me/messages/send")
            {
                Content = JsonContent.Create(new { raw }),
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return;
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                tokens.Invalidate(); // the cached access token was revoked or expired early: fetch a new one once
                continue;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var snippet = body.Length <= MaxBodyChars ? body : body[..MaxBodyChars];
            throw new EmailSendException($"Gmail API responded {(int)response.StatusCode}: {snippet}");
        }
    }

    private static string Base64Url(string mime) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(mime)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>Builds a minimal RFC 5322 HTML message with RFC 2047 encoded headers (Arabic-safe) and a base64 body.</summary>
internal static class MimeMessageBuilder
{
    private const int EncodedWordChunkBytes = 45; // 45 bytes -> 60 base64 chars, so each encoded word stays under 75 chars
    private const int BodyLineLength = 76;

    public static string Build(string fromName, string fromEmail, string toName, string toEmail, string subject, string htmlBody)
    {
        RejectLineBreaks(fromName);
        RejectLineBreaks(toName);
        RejectLineBreaks(subject);
        RejectAddress(fromEmail);
        RejectAddress(toEmail);

        var builder = new StringBuilder();
        builder.Append("From: ").Append(Mailbox(fromName, fromEmail)).Append("\r\n");
        builder.Append("To: ").Append(Mailbox(toName, toEmail)).Append("\r\n");
        builder.Append("Subject: ").Append(EncodeText(subject)).Append("\r\n");
        builder.Append("MIME-Version: 1.0\r\n");
        builder.Append("Content-Type: text/html; charset=UTF-8\r\n");
        builder.Append("Content-Transfer-Encoding: base64\r\n");
        builder.Append("\r\n");

        var body = Convert.ToBase64String(Encoding.UTF8.GetBytes(htmlBody));
        for (var i = 0; i < body.Length; i += BodyLineLength)
        {
            builder.Append(body, i, Math.Min(BodyLineLength, body.Length - i)).Append("\r\n");
        }

        return builder.ToString();
    }

    private static string Mailbox(string name, string email) =>
        string.IsNullOrWhiteSpace(name) ? email : $"{EncodeText(name.Trim(), forPhrase: true)} <{email}>";

    private static string EncodeText(string text, bool forPhrase = false)
    {
        var plainAscii = text.All(c => c is >= ' ' and <= '~');
        if (plainAscii)
        {
            // A phrase (display name) may only be plain when it has no specials that need quoting.
            var safePhrase = text.All(c => char.IsAsciiLetterOrDigit(c) || c == ' ');
            if (!forPhrase && text.Length <= 60 || forPhrase && safePhrase && text.Length <= 60)
            {
                return text;
            }
        }

        var words = new List<string>();
        var current = new StringBuilder();
        var currentBytes = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var length = rune.Utf8SequenceLength;
            if (currentBytes + length > EncodedWordChunkBytes)
            {
                words.Add(EncodedWord(current.ToString()));
                current.Clear();
                currentBytes = 0;
            }

            current.Append(rune.ToString());
            currentBytes += length;
        }

        if (current.Length > 0)
        {
            words.Add(EncodedWord(current.ToString()));
        }

        return string.Join("\r\n ", words);
    }

    private static string EncodedWord(string text) => $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}?=";

    private static void RejectLineBreaks(string value)
    {
        if (value.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
        {
            throw new EmailSendException("An email header value contains a line break.");
        }
    }

    private static void RejectAddress(string address)
    {
        RejectLineBreaks(address);
        if (string.IsNullOrWhiteSpace(address) || address.AsSpan().IndexOfAny(" <>,;\"") >= 0 || !address.Contains('@'))
        {
            throw new EmailSendException("An email address is not valid.");
        }
    }
}
