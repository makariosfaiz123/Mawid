using Mawid.Application.Abstractions;
using Mawid.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Mawid.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the use-case services. The composition root must also provide: repositories, <c>IUnitOfWork</c>,
    /// the ports from <c>Abstractions</c>, <c>AppLinks</c> and a <c>TimeProvider</c>.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICurrentBusinessAccessor, CurrentBusinessAccessor>();
        services.AddScoped<AvailabilityEngine>();
        services.AddScoped<AppointmentNotifications>();
        services.AddScoped<IBusinessService, BusinessService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IStaffManagementService, StaffManagementService>();
        services.AddScoped<IAvailabilityService, AvailabilityService>();
        services.AddScoped<IBookingService, BookingService>();
        services.AddScoped<IOwnerAppointmentService, OwnerAppointmentService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IAuthService, AuthService>();
        services.TryAddSingleton(new PasswordResetOptions());
        services.AddScoped<IPasswordResetService, PasswordResetService>();
        services.TryAddSingleton(new JobOptions());
        services.AddSingleton<JobRunLock>();
        services.AddScoped<IJobService, JobService>();
        return services;
    }
}
