using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ReceivableReminderModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> day)
    {
        var policy = model.Entity<ReceivableReminderPolicy>().ToTable("regua_receber");
        policy.HasKey(row => new { row.CompanyId, row.BranchId });
        policy.Property(row => row.Offsets).HasColumnType("json");
        policy.Property(row => row.Channel).HasMaxLength(12);
        policy.Property(row => row.Version).IsConcurrencyToken();
        policy.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        policy.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);

        var notice = model.Entity<ReceivableReminderNotice>().ToTable("regua_receber_envio");
        notice.Property(row => row.DueOn).HasConversion(day).HasColumnType("date");
        notice.Property(row => row.Day).HasConversion(day).HasColumnType("date");
        notice.Property(row => row.Channel).HasMaxLength(12);
        notice.Property(row => row.RecipientFingerprint).HasMaxLength(64);
        notice.Property(row => row.Balance).HasPrecision(16, 2);
        notice.Property(row => row.SkipReason).HasMaxLength(160);
        notice.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.PartNumber, row.DueOn, row.Offset }).IsUnique();
        notice.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        notice.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.Id).OnDelete(DeleteBehavior.Restrict);
        notice.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
