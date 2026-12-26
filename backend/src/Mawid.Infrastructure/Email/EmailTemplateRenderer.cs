using System.Globalization;
using System.Net;
using System.Text;
using Mawid.Application.Abstractions;
using Mawid.Domain;

namespace Mawid.Infrastructure.Email;

/// <summary>
/// Code-based HTML emails (no Razor): four appointment kinds and the password reset × two languages, inline CSS, single column, 600 px max.
/// Every dynamic value is HTML-encoded. Dates use fixed name tables so output does not depend on ICU data
/// being present on the host.
/// </summary>
public sealed class EmailTemplateRenderer : IEmailTemplateRenderer
{
    private static readonly string[] EnDays = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
    private static readonly string[] EnMonths =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
    private static readonly string[] ArDays = ["الأحد", "الاثنين", "الثلاثاء", "الأربعاء", "الخميس", "الجمعة", "السبت"];
    private static readonly string[] ArMonths =
        ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"];

    private const int MaxSubjectLength = 200;

    public RenderedEmail Render(EmailTemplateModel model)
    {
        var ar = model.Language == "ar";
        var copy = ar ? Arabic(model) : English(model);

        var subject = Sanitize(copy.Subject);
        var html = BuildHtml(model, copy, ar);
        return new RenderedEmail(subject, html);
    }

    public RenderedEmail RenderPasswordReset(PasswordResetEmailModel model)
    {
        var ar = model.Language == "ar";
        var (subject, greeting, button, note) = ar
            ? ("إعادة تعيين كلمة السر – موعد",
                $"أهلاً {model.FullName}، وصلنا طلب لإعادة تعيين كلمة السر لحسابك. اضغط الزر لاختيار كلمة سر جديدة.",
                "اختيار كلمة سر جديدة",
                $"يعمل الرابط مرة واحدة ولمدة {model.LifetimeMinutes} دقيقة. إذا لم تطلب ذلك فتجاهل هذه الرسالة، ولن تتغير كلمة السر.")
            : ("Reset your password – Mawid",
                $"Hi {model.FullName}, we received a request to reset your password. Use the button to choose a new one.",
                "Choose a new password",
                $"The link works once and for {model.LifetimeMinutes} minutes. If you did not ask for this, ignore this email and your password stays the same.");

        var sb = new StringBuilder();
        OpenLayout(sb, subject, ar);
        sb.Append($"<h1 style=\"margin:0 0 16px;font-size:22px;line-height:1.3;\">{E(subject)}</h1>");
        sb.Append($"<p style=\"margin:0 0 16px;font-size:16px;line-height:1.5;\">{E(greeting)}</p>");
        AppendLink(sb, model.ResetUrl, button);
        sb.Append($"<p style=\"margin:0;font-size:13px;line-height:1.5;color:#52525b;\">{E(note)}</p>");
        CloseLayout(sb);
        return new RenderedEmail(Sanitize(subject), sb.ToString());
    }

    public static string FormatDate(DateTime local, bool arabic) => arabic
        ? $"{ArDays[(int)local.DayOfWeek]}، {local.Day} {ArMonths[local.Month - 1]} {local.Year}"
        : $"{EnDays[(int)local.DayOfWeek]}, {local.Day} {EnMonths[local.Month - 1]} {local.Year}";

    public static string FormatTime(DateTime local, bool arabic)
    {
        if (!arabic)
        {
            return local.ToString("HH:mm", CultureInfo.InvariantCulture); // en-GB: 24-hour clock
        }

        var hour12 = local.Hour % 12 == 0 ? 12 : local.Hour % 12;
        return $"{hour12}:{local.Minute:00} {(local.Hour < 12 ? "ص" : "م")}";
    }

    private static string BuildHtml(EmailTemplateModel m, Copy copy, bool ar)
    {
        var align = ar ? "right" : "left";
        var sb = new StringBuilder();
        OpenLayout(sb, copy.Subject, ar);
        sb.Append($"<p style=\"margin:0 0 4px;font-size:14px;color:#52525b;\">{E(m.BusinessName)}</p>");
        sb.Append($"<h1 style=\"margin:0 0 16px;font-size:22px;line-height:1.3;\">{E(copy.Heading)}</h1>");
        sb.Append($"<p style=\"margin:0 0 16px;font-size:16px;line-height:1.5;\">{E(copy.Greeting)}</p>");

        if (!string.IsNullOrWhiteSpace(m.Reason))
        {
            sb.Append($"<p style=\"margin:0 0 16px;font-size:15px;line-height:1.5;padding:12px;background:#fef3c7;border-radius:6px;\"><strong>{E(copy.ReasonLabel)}:</strong> {E(m.Reason)}</p>");
        }

        sb.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"margin:0 0 20px;font-size:15px;\">");
        Row(sb, copy.ServiceLabel, m.ServiceName, align);
        Row(sb, copy.StaffLabel, m.StaffName, align);
        Row(sb, copy.DateLabel, FormatDate(m.StartLocal, ar), align);
        Row(sb, copy.TimeLabel, FormatTime(m.StartLocal, ar), align);
        Row(sb, copy.DurationLabel, copy.Duration(m.DurationMinutes), align);
        Row(sb, copy.PriceLabel, copy.Price(m.Price), align);
        if (!string.IsNullOrWhiteSpace(m.BusinessPhone))
        {
            Row(sb, copy.PhoneLabel, m.BusinessPhone, align);
        }

        if (!string.IsNullOrWhiteSpace(m.BusinessAddress))
        {
            Row(sb, copy.AddressLabel, m.BusinessAddress, align);
        }

        sb.Append("</table>");

        var (linkUrl, linkText) = m.Kind == EmailKind.CancellationByOwner
            ? (m.RebookUrl, copy.RebookLink)
            : (m.ManageUrl, copy.ManageLink);
        if (!string.IsNullOrEmpty(linkUrl))
        {
            AppendLink(sb, linkUrl, linkText);
        }

        if (m.Kind is EmailKind.BookingConfirmation or EmailKind.Reminder)
        {
            sb.Append($"<p style=\"margin:0;font-size:13px;line-height:1.5;color:#52525b;\">{E(copy.CancellationNote(m.CancellationCutoffMinutes))}</p>");
        }

        CloseLayout(sb);
        return sb.ToString();

        static void Row(StringBuilder builder, string label, string value, string align) =>
            builder.Append($"<tr><td style=\"padding:6px 0;color:#52525b;width:38%;text-align:{align};\">{WebUtility.HtmlEncode(label)}</td>")
                .Append($"<td style=\"padding:6px 0;font-weight:600;text-align:{align};\">{WebUtility.HtmlEncode(value)}</td></tr>");
    }

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static void OpenLayout(StringBuilder sb, string title, bool ar)
    {
        var dir = ar ? "rtl" : "ltr";
        var align = ar ? "right" : "left";
        sb.Append($"<!DOCTYPE html><html lang=\"{(ar ? "ar" : "en")}\" dir=\"{dir}\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append($"<title>{E(title)}</title></head>");
        sb.Append($"<body dir=\"{dir}\" style=\"margin:0;padding:0;background:#f4f4f5;font-family:Tahoma,Arial,sans-serif;color:#18181b;\">");
        sb.Append("<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"background:#f4f4f5;\"><tr><td align=\"center\" style=\"padding:24px 12px;\">");
        sb.Append($"<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"max-width:600px;background:#ffffff;border-radius:8px;text-align:{align};\"><tr><td style=\"padding:28px 24px;\">");
    }

    private static void CloseLayout(StringBuilder sb) =>
        sb.Append("</td></tr></table></td></tr></table></body></html>");

    private static void AppendLink(StringBuilder sb, string url, string text)
    {
        sb.Append($"<p style=\"margin:0 0 20px;\"><a href=\"{E(url)}\" style=\"display:inline-block;padding:12px 20px;background:#0f766e;color:#ffffff;text-decoration:none;border-radius:6px;font-size:16px;\">{E(text)}</a></p>");
        sb.Append($"<p style=\"margin:0 0 16px;font-size:12px;color:#71717a;word-break:break-all;\">{E(url)}</p>");
    }

    private static string Sanitize(string subject)
    {
        var clean = subject.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return clean.Length <= MaxSubjectLength ? clean : clean[..MaxSubjectLength];
    }

    private sealed record Copy(
        string Subject,
        string Heading,
        string Greeting,
        string ManageLink,
        string RebookLink,
        string ReasonLabel,
        string ServiceLabel,
        string StaffLabel,
        string DateLabel,
        string TimeLabel,
        string DurationLabel,
        string PriceLabel,
        string PhoneLabel,
        string AddressLabel,
        Func<int, string> Duration,
        Func<decimal, string> Price,
        Func<int, string> CancellationNote);

    private static Copy English(EmailTemplateModel m)
    {
        var (subject, heading, greeting) = m.Kind switch
        {
            EmailKind.BookingConfirmation => (
                $"Your appointment is confirmed – {m.BusinessName}",
                "Your appointment is confirmed",
                $"Hi {m.CustomerName}, your booking is confirmed. We look forward to seeing you."),
            EmailKind.CancellationByCustomer => (
                $"You cancelled your appointment – {m.BusinessName}",
                "You cancelled your appointment",
                $"Hi {m.CustomerName}, this is a receipt: your appointment below has been cancelled."),
            EmailKind.CancellationByOwner => (
                $"Your appointment was cancelled by {m.BusinessName}",
                "Your appointment was cancelled",
                $"Hi {m.CustomerName}, we're sorry — {m.BusinessName} had to cancel the appointment below."),
            _ => (
                $"Reminder: your appointment tomorrow – {m.BusinessName}",
                "Reminder: your appointment is tomorrow",
                $"Hi {m.CustomerName}, a friendly reminder about your upcoming appointment."),
        };

        return new Copy(
            subject, heading, greeting,
            "View or cancel my appointment", "Book another time", "Reason",
            "Service", "With", "Date", "Time", "Duration", "Price", "Phone", "Address",
            minutes => $"{minutes} min",
            price => $"{price.ToString("0.00", CultureInfo.InvariantCulture)} EGP",
            cutoff => cutoff % 60 == 0
                ? $"You can cancel online up to {cutoff / 60} hour{(cutoff / 60 == 1 ? "" : "s")} before your appointment."
                : $"You can cancel online up to {cutoff} minutes before your appointment.");
    }

    private static Copy Arabic(EmailTemplateModel m)
    {
        var (subject, heading, greeting) = m.Kind switch
        {
            EmailKind.BookingConfirmation => (
                $"تم تأكيد موعدك – {m.BusinessName}",
                "تم تأكيد موعدك",
                $"أهلاً {m.CustomerName}، تم تأكيد حجزك. في انتظارك!"),
            EmailKind.CancellationByCustomer => (
                $"لقد ألغيت موعدك – {m.BusinessName}",
                "لقد ألغيت موعدك",
                $"أهلاً {m.CustomerName}، هذا إيصال بإلغاء الموعد الموضح أدناه."),
            EmailKind.CancellationByOwner => (
                $"تم إلغاء موعدك من {m.BusinessName}",
                "تم إلغاء موعدك",
                $"أهلاً {m.CustomerName}، نأسف، اضطر {m.BusinessName} لإلغاء الموعد الموضح أدناه."),
            _ => (
                $"تذكير: موعدك غدًا – {m.BusinessName}",
                "تذكير: موعدك غدًا",
                $"أهلاً {m.CustomerName}، تذكير ودّي بموعدك القادم."),
        };

        return new Copy(
            subject, heading, greeting,
            "عرض الموعد أو إلغاؤه", "احجز موعدًا آخر", "السبب",
            "الخدمة", "مع", "التاريخ", "الوقت", "المدة", "السعر", "الهاتف", "العنوان",
            minutes => $"{minutes} دقيقة",
            price => $"{price.ToString("0.00", CultureInfo.InvariantCulture)} ج.م",
            cutoff => cutoff % 60 == 0
                ? $"يمكنك الإلغاء من خلال الرابط حتى {ArabicHours(cutoff / 60)} قبل الموعد."
                : $"يمكنك الإلغاء من خلال الرابط حتى {cutoff} دقيقة قبل الموعد.");
    }

    private static string ArabicHours(int hours) => hours switch
    {
        0 => "لحظة بدء الموعد",
        1 => "ساعة",
        2 => "ساعتين",
        >= 3 and <= 10 => $"{hours} ساعات",
        _ => $"{hours} ساعة",
    };
}
