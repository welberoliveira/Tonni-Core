using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateWarrantyModel
{
    public static void Configure(ModelBuilder model)
    {
        var warranty = model.Entity<ClimateWarranty>().ToTable("garantia_clima");
        warranty.HasAlternateKey(row => row.SequenceNumber);
        warranty.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        warranty.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        warranty.HasIndex(row => new { row.CompanyId, row.BranchId, row.EndsOn });
        warranty.Property(row => row.Service).HasMaxLength(150);
        warranty.Property(row => row.Conditions).HasMaxLength(2000);
        warranty.Property(row => row.Issuer).HasMaxLength(150);
        warranty.Property(row => row.ArchiveReason).HasMaxLength(350);
        warranty.Property(row => row.Version).IsConcurrencyToken();
        warranty.Property(row => row.StartsOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        warranty.Property(row => row.EndsOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        warranty.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var policy = model.Entity<ClimateWarrantyPolicy>().ToTable("garantia_clima_regra");
        policy.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind }).IsUnique();
        policy.Property(row => row.Kind).HasMaxLength(40);
        policy.Property(row => row.Conditions).HasMaxLength(2000);
        policy.Property(row => row.Version).IsConcurrencyToken();
    }
}
