using Mawid.Domain;
using Mawid.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mawid.Infrastructure.Persistence.Configurations;

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("Appointments", t => t.HasCheckConstraint("CK_Appointments_Range", "[EndUtc] > [StartUtc]"));
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedNever();

        builder.Property(a => a.Status).HasConversion<byte>();
        builder.Property(a => a.Source).HasConversion<byte>();
        builder.Property(a => a.ServiceName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Price).HasColumnType("decimal(10,2)");
        builder.Property(a => a.CustomerName).HasMaxLength(100).IsRequired();
        builder.Property(a => a.CustomerPhone).HasMaxLength(20).IsRequired();
        builder.Property(a => a.CustomerEmail).HasMaxLength(254);
        builder.Property(a => a.CustomerLanguage).HasMaxLength(2).IsRequired();
        builder.Property(a => a.Notes).HasMaxLength(500);
        builder.Property(a => a.IdempotencyKey).HasMaxLength(64);
        builder.Property(a => a.CancellationReason).HasMaxLength(300);
        builder.Property(a => a.RowVersion).IsRowVersion();

        builder.HasOne<Business>().WithMany().HasForeignKey(a => a.BusinessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Staff).WithMany().HasForeignKey(a => a.StaffId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Service>().WithMany().HasForeignKey(a => a.ServiceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(a => a.Slots).WithOne().HasForeignKey(s => s.AppointmentId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(a => new { a.BusinessId, a.StartUtc });
        builder.HasIndex(a => new { a.StaffId, a.StartUtc });
        builder.HasIndex(a => new { a.BusinessId, a.CustomerPhone, a.Status, a.StartUtc });
        builder.HasIndex(a => new { a.Status, a.StartUtc });
        builder.HasIndex(a => new { a.BusinessId, a.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL")
            .HasDatabaseName(ConstraintNames.AppointmentIdempotencyKey);
    }
}

/// <summary>The double-booking guard: the primary key (StaffId, SlotStartUtc) makes overlapping bookings impossible.</summary>
internal sealed class AppointmentSlotConfiguration : IEntityTypeConfiguration<AppointmentSlot>
{
    public void Configure(EntityTypeBuilder<AppointmentSlot> builder)
    {
        builder.ToTable("AppointmentSlots");
        builder.HasKey(s => new { s.StaffId, s.SlotStartUtc }).HasName(ConstraintNames.AppointmentSlotsPrimaryKey);

        builder.HasOne<Staff>().WithMany().HasForeignKey(s => s.StaffId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.AppointmentId);
    }
}

internal sealed class EmailOutboxConfiguration : IEntityTypeConfiguration<EmailOutboxMessage>
{
    public void Configure(EntityTypeBuilder<EmailOutboxMessage> builder)
    {
        builder.ToTable("EmailOutbox");
        builder.HasKey(m => m.Id);
        builder.Property(m => m.Id).ValueGeneratedNever();

        builder.Property(m => m.Kind).HasConversion<byte>();
        builder.Property(m => m.ToEmail).HasMaxLength(254).IsRequired();
        builder.Property(m => m.ToName).HasMaxLength(100).IsRequired();
        builder.Property(m => m.Subject).HasMaxLength(200).IsRequired();
        builder.Property(m => m.HtmlBody).HasColumnType("nvarchar(max)").IsRequired();
        builder.Property(m => m.LastError).HasMaxLength(500);

        builder.HasIndex(m => new { m.SentAtUtc, m.Attempts, m.CreatedAtUtc });
    }
}
