namespace Mawid.Application.Common;

public static class TimeProviderExtensions
{
    /// <summary>Current UTC time truncated to whole seconds (the precision of every stored <c>*Utc</c> column).</summary>
    public static DateTime UtcNowSeconds(this TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return new DateTime(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), DateTimeKind.Utc);
    }
}
