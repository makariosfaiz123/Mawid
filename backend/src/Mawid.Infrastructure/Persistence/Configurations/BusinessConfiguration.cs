using Mawid.Domain;
using Mawid.Domain.Entities;
using Mawid.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Mawid.Infrastructure.Persistence.Configurations;

internal sealed class BusinessConfiguration : IEntityTypeConfiguration<Business>
{
    public void Configure(EntityTypeBuilder<Business> builder)
    {
        builder.ToTable("Businesses");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.Id).ValueGeneratedNever();

        builder.Property(b => b.Name).HasMaxLength(100).IsRequired();
        builder.Property(b => b.Slug).HasMaxLength(40).IsRequired();
        builder.Property(b => b.Description).HasMaxLength(500);
        builder.Property(b => b.Phone).HasMaxLength(20);
        builder.Property(b => b.Address).HasMaxLength(200);
        builder.Property(b => b.TimeZoneId).HasMaxLength(64).IsRequired();

        builder.HasIndex(b => b.Slug).IsUnique().HasDatabaseName(ConstraintNames.BusinessSlug);
        builder.HasIndex(b => b.OwnerUserId).IsUnique().HasDatabaseName(ConstraintNames.BusinessOwner);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(b => b.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Businesses_MinNotice", "[MinNoticeMinutes] BETWEEN 0 AND 10080");
            t.HasCheckConstraint("CK_Businesses_MaxAdvance", "[MaxAdvanceDays] BETWEEN 1 AND 90");
            t.HasCheckConstraint("CK_Businesses_Cutoff", "[CancellationCutoffMinutes] BETWEEN 0 AND 10080");
        });
    }
}
