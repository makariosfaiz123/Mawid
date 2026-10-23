using Mawid.Domain.Entities;
using Mawid.Domain.Scheduling;
using NodaTime;

namespace Mawid.Application.Dtos;

/// <summary>Manual entity → DTO mapping (no mapping library).</summary>
public static class Mapping
{
    public static string FormatTime(TimeOnly time) => time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public static BusinessDto ToDto(this Business b) => new(
        b.Id, b.Slug, b.Name, b.Description, b.Phone, b.Address, b.TimeZoneId,
        b.MinNoticeMinutes, b.MaxAdvanceDays, b.CancellationCutoffMinutes, b.IsActive, b.CreatedAtUtc);

    public static BookingRulesDto ToRulesDto(this Business b) =>
        new(b.MinNoticeMinutes, b.MaxAdvanceDays, b.CancellationCutoffMinutes);

    public static ServiceDto ToDto(this Service s) => new(
        s.Id, s.Name, s.Description, s.DurationMinutes, s.Price, s.IsActive, s.SortOrder);

    public static PublicServiceDto ToPublicDto(this Service s) =>
        new(s.Id, s.Name, s.Description, s.DurationMinutes, s.Price);

    public static StaffDto ToDto(this Staff s) =>
        new(s.Id, s.Name, s.Phone, s.IsActive, s.SortOrder, s.ServiceIds.ToList());

    public static TimeOffDto ToDto(this TimeOff t) => new(t.Id, t.StartDate, t.EndDate, t.Reason);

    public static BookingResponse ToBookingResponse(
        this Appointment a, Business business, string staffName, string manageToken) => new(
            a.Id,
            a.Status,
            a.StartUtc,
            a.EndUtc,
            new BookingServiceDto(a.ServiceId, a.ServiceName, a.DurationMinutes, a.Price),
            new PersonRefDto(a.StaffId, staffName),
            new CustomerDto(a.CustomerName, a.CustomerPhone, a.CustomerEmail),
            manageToken,
            a.CancelUntilUtc(business.CancellationCutoffMinutes));

    public static PublicAppointmentDto ToPublicDto(this Appointment a, Business business, string staffName, DateTime nowUtc)
    {
        var zone = BusinessTime.GetZone(business.TimeZoneId);
        var (date, time) = BusinessTime.ToLocal(a.StartUtc, zone);
        return new PublicAppointmentDto(
            a.Id,
            a.Status,
            a.StartUtc,
            a.EndUtc,
            date,
            FormatTime(time),
            new BookingServiceDto(a.ServiceId, a.ServiceName, a.DurationMinutes, a.Price),
            new PersonRefDto(a.StaffId, staffName),
            new CustomerDto(a.CustomerName, a.CustomerPhone, a.CustomerEmail),
            a.CanBeCancelledByCustomer(nowUtc, business.CancellationCutoffMinutes),
            a.CancelUntilUtc(business.CancellationCutoffMinutes),
            new BusinessContactDto(business.Slug, business.Name, business.Phone, business.Address, business.TimeZoneId));
    }

    public static OwnerAppointmentDto ToOwnerDto(this Appointment a, DateTimeZone zone)
    {
        var (date, time) = BusinessTime.ToLocal(a.StartUtc, zone);
        return new OwnerAppointmentDto(
            a.Id,
            a.Status,
            a.StartUtc,
            a.EndUtc,
            date,
            FormatTime(time),
            new AppointmentServiceRefDto(a.ServiceId, a.ServiceName, a.DurationMinutes),
            new PersonRefDto(a.StaffId, a.Staff?.Name ?? string.Empty),
            new CustomerDto(a.CustomerName, a.CustomerPhone, a.CustomerEmail),
            a.Price,
            a.Source,
            a.Notes,
            a.CancellationReason,
            Convert.ToBase64String(a.RowVersion));
    }
}
