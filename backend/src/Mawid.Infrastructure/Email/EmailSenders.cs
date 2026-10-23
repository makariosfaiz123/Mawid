using System.Collections.Concurrent;
using System.Net.Http.Json;
using Mawid.Application.Abstractions;
using Mawid.Application.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mawid.Infrastructure.Email;

public sealed class BrevoOptions
{
    public const string SectionName = "Brevo";

    public string ApiKey { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "Mawid";
}

public sealed class EmailSendException(string message) : Exception(message);

/// <summary>Sends through Brevo's HTTP API (the free hosting plan cannot send SMTP).</summary>
public sealed class BrevoEmailSender(HttpClient http, IOptions<BrevoOptions> options) : IEmailSender
{
    private const int MaxBodyChars = 200;

    public async Task SendAsync(string to, string toName, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var brevo = options.Value;
        using var request = new HttpRequestMessage(HttpMethod.Post, "v3/smtp/email")
        {
            Content = JsonContent.Create(new
            {
                sender = new { name = brevo.SenderName, email = brevo.SenderEmail },
                to = new[] { new { email = to, name = toName } },
                subject,
                htmlContent = htmlBody,
            }),
        };
        request.Headers.Add("api-key", brevo.ApiKey);

        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode)
        {
            return; // 201 = sent, 202 = scheduled
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var snippet = body.Length <= MaxBodyChars ? body : body[..MaxBodyChars];
        throw new EmailSendException($"Brevo responded {(int)response.StatusCode}: {snippet}");
    }
}

public sealed record SentEmail(string To, string ToName, string Subject, string HtmlBody, DateTime SentAtUtc);

/// <summary>Development and test sender: keeps messages in memory and logs a masked line.</summary>
public sealed class FakeEmailSender(TimeProvider clock, ILogger<FakeEmailSender> logger) : IEmailSender
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public IReadOnlyCollection<SentEmail> Sent => [.. _sent];

    /// <summary>When set, sending to a matching recipient throws (lets tests exercise retries).</summary>
    public Func<string, bool>? FailWhen { get; set; }

    /// <summary>Test hook awaited at the start of every send (lets a test hold a send in flight).</summary>
    public Func<CancellationToken, Task>? OnSend { get; set; }

    public void Clear() => _sent.Clear();

    public async Task SendAsync(string to, string toName, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        if (OnSend is { } hook)
        {
            await hook(cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (FailWhen?.Invoke(to) == true)
        {
            throw new EmailSendException("Fake sender configured to fail.");
        }

        _sent.Enqueue(new SentEmail(to, toName, subject, htmlBody, clock.GetUtcNow().UtcDateTime));
        logger.LogInformation("Fake email to {To}: {Subject}", LogMask.Email(to), subject);
    }
}
