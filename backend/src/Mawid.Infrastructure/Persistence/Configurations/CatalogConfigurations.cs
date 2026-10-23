using Mawid.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mawid.Infrastructure.Persistence.Configurations;

internal sealed class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("Services", t =>
        {
            t.HasCheckConstraint("CK_Services_Duration", "[DurationMinutes] % 15 = 0 AND [DurationMinutes] BETWEEN 15 AND 480");
            t.HasCheckConstraint("CK_Services_Price", "[Price] >= 0");
        });
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(300);
        builder.Property(s => s.Price).HasColumnType("decimal(10,2)");

        builder.HasOne<Business>().WithMany().HasForeignKey(s => s.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.BusinessId, s.IsActive, s.SortOrder });
    }
}

internal sealed class StaffConfiguration : IEntityTypeConfiguration<Staff>
{
    public void Configure(EntityTypeBuilder<Staff> builder)
    {
        builder.ToTable("Staff");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).ValueGeneratedNever();

        builder.Property(s => s.Name).HasMaxLength(100).IsRequired();
        builder.Property(s => s.Phone).HasMaxLength(20);
        builder.Ignore(s => s.ServiceIds);

        builder.HasOne<Business>().WithMany().HasForeignKey(s => s.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(s => s.ServiceLinks).WithOne().HasForeignKey(l => l.StaffId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.BusinessId, s.IsActive, s.SortOrder });
    }
}

internal sealed class StaffServiceConfiguration : IEntityTypeConfiguration<StaffService>
{
    public void Configure(EntityTypeBuilder<StaffService> builder)
    {
        builder.ToTable("StaffServices");
        builder.HasKey(l => new { l.StaffId, l.ServiceId });
        builder.HasOne<Service>().WithMany().HasForeignKey(l => l.ServiceId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class WorkingHourConfiguration : IEntityTypeConfiguration<WorkingHour>
{
    public void Configure(EntityTypeBuilder<WorkingHour> builder)
    {
        builder.ToTable("WorkingHours", t => t.HasCheckConstraint("CK_WorkingHours_Range", "[StartTime] < [EndTime]"));
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Id).ValueGeneratedNever();

        builder.Property(h => h.DayOfWeek).HasConversion<byte>();
        builder.Property(h => h.StartTime).HasColumnType("time(0)");
        builder.Property(h => h.EndTime).HasColumnType("time(0)");

        builder.HasOne<Staff>().WithMany().HasForeignKey(h => h.StaffId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(h => new { h.StaffId, h.DayOfWeek });
    }
}

internal sealed class TimeOffConfiguration : IEntityTypeConfiguration<TimeOff>
{
    public void Configure(EntityTypeBuilder<TimeOff> builder)
    {
        builder.ToTable("TimeOffs", t => t.HasCheckConstraint("CK_TimeOffs_Range", "[StartDate] <= [EndDate]"));
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).ValueGeneratedNever();

        builder.Property(t => t.StartDate).HasColumnType("date");
        builder.Property(t => t.EndDate).HasColumnType("date");
        builder.Property(t => t.Reason).HasMaxLength(200);

        builder.HasOne<Staff>().WithMany().HasForeignKey(t => t.StaffId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(t => new { t.StaffId, t.StartDate, t.EndDate });
    }
}
