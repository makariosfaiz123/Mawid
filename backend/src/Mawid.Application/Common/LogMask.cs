namespace Mawid.Application.Common;

/// <summary>Masks personal data before it reaches a log line.</summary>
public static class LogMask
{
    /// <summary><c>+201012345678</c> → <c>+20101****678</c>.</summary>
    public static string Phone(string? phone)
    {
        if (string.IsNullOrEmpty(phone))
        {
            return "";
        }

        return phone.Length <= 8
            ? new string('*', phone.Length)
            : string.Concat(phone.AsSpan(0, 6), new string('*', phone.Length - 9), phone.AsSpan(phone.Length - 3));
    }

    /// <summary><c>ahmed@gmail.com</c> → <c>a***@gmail.com</c>.</summary>
    public static string Email(string? email)
    {
        if (string.IsNullOrEmpty(email))
        {
            return "";
        }

        var at = email.IndexOf('@');
        return at <= 0 ? "***" : $"{email[0]}***{email[at..]}";
    }
}
