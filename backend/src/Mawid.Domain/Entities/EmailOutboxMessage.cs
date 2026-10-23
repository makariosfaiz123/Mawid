namespace Mawid.Domain.Entities;

public sealed class EmailOutboxMessage
{
    public const int MaxAttempts = 5;
    private const int MaxErrorLength = 500;

    private EmailOutboxMessage()
    {
    }

    public Guid Id { get; private set; }
    public Guid? AppointmentId { get; private set; }
    public EmailKind Kind { get; private set; }
    public string ToEmail { get; private set; } = null!;
    public string ToName { get; private set; } = null!;
    public string Subject { get; private set; } = null!;
    public string HtmlBody { get; private set; } = null!;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }

    public static EmailOutboxMessage Create(
        Guid? appointmentId,
        EmailKind kind,
        string toEmail,
        string toName,
        string subject,
        string htmlBody,
        DateTime nowUtc) => new()
        {
            Id = Guid.CreateVersion7(),
            AppointmentId = appointmentId,
            Kind = kind,
            ToEmail = toEmail,
            ToName = toName,
            Subject = subject,
            HtmlBody = htmlBody,
            CreatedAtUtc = nowUtc,
        };

    public void MarkSent(DateTime nowUtc)
    {
        SentAtUtc = nowUtc;
        LastError = null;
    }

    public void RecordFailure(string error)
    {
        Attempts++;
        LastError = error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
    }
}
