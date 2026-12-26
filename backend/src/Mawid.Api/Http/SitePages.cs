namespace Mawid.Api.Http;

/// <summary>
/// The two public HTML pages Google's OAuth consent screen links to (home page and privacy policy) for the Gmail
/// sender. They must stay reachable at <c>/</c> and <c>/privacy</c> on the API host, and never touch the database.
/// </summary>
public static class SitePages
{
    private const string HtmlContentType = "text/html; charset=utf-8";
    private static readonly string[] ReadMethods = [HttpMethods.Get, HttpMethods.Head];

    private static readonly string Home = Page("Mawid", """
        <h1>Mawid (<span lang="ar" dir="rtl">موعد</span>)</h1>
        <p>Mawid is an online appointment-booking platform for small businesses such as salons, barbers, clinics,
        tutoring centers and sports courts. Customers book a time slot online and receive confirmation and reminder emails.</p>
        <p>This address hosts the Mawid API. It is a portfolio project.</p>
        <p><a href="/privacy">Privacy policy</a></p>
        """);

    private static readonly string Privacy = Page("Mawid privacy policy", """
        <h1>Mawid privacy policy</h1>
        <p><strong>What we collect.</strong> When you book an appointment we store your name, phone number, email address
        and the booking details (service, staff member, time). Business owners who register also give us a name and email
        address; their password is stored only as a hash.</p>
        <p><strong>Why.</strong> Only to create and manage bookings and to send confirmation, reminder, cancellation and
        password reset emails. We send them through the Gmail API with the send-only permission; we cannot read any mailbox.</p>
        <p><strong>Sharing.</strong> The business you book with sees your booking. We do not sell your data or share it
        with anyone else, except the hosting and email services needed to run Mawid.</p>
        <p><strong>Retention and deletion.</strong> You can cancel a booking through the link in your email until the
        business's cancellation deadline. To have your data deleted, reply to any email you received from Mawid.</p>
        <p><strong>Security.</strong> Data is stored in a password-protected database and sent over HTTPS.</p>
        <p><a href="/">Back</a></p>
        """);

    public static IEndpointRouteBuilder MapSitePages(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapMethods("/", ReadMethods, () => Results.Content(Home, HtmlContentType)).ExcludeFromDescription();
        endpoints.MapMethods("/privacy", ReadMethods, () => Results.Content(Privacy, HtmlContentType)).ExcludeFromDescription();
        return endpoints;
    }

    private static string Page(string title, string body) => $$"""
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>{{title}}</title>
        <style>body{font-family:system-ui,sans-serif;max-width:42rem;margin:3rem auto;padding:0 1rem;line-height:1.6;color:#222}</style>
        </head>
        <body>
        {{body}}
        </body>
        </html>
        """;
}
