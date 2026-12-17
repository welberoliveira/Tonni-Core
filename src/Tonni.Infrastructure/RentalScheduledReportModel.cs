using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalScheduledReportModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> date)
    {
        var favorite = model.Entity<RentalReportFavorite>().ToTable("relatorio_favorito");
        favorite.HasKey(row => new { row.CompanyId, row.BranchId, row.AccountId, row.View });
        favorite.Property(row => row.View).HasMaxLength(24);
        favorite.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        favorite.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);

        var schedule = model.Entity<RentalReportSchedule>().ToTable("relatorio_agendado");
        schedule.Property(row => row.Id).ValueGeneratedNever();
        schedule.Property(row => row.Name).HasMaxLength(120);
        schedule.Property(row => row.View).HasMaxLength(24);
        schedule.Property(row => row.Frequency).HasMaxLength(16);
        schedule.Property(row => row.Format).HasMaxLength(3);
        schedule.Property(row => row.BookingStatus).HasMaxLength(32);
        schedule.Property(row => row.SelectionJson).HasColumnType("json");
        schedule.Property(row => row.RecipientFingerprint).HasMaxLength(64);
        schedule.Property(row => row.RecipientName).HasMaxLength(150);
        schedule.Property(row => row.Version).IsConcurrencyToken();
        schedule.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        schedule.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Name });
        schedule.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var occurrence = model.Entity<RentalReportOccurrence>().ToTable("relatorio_agendado_execucao");
        occurrence.Property(row => row.Id).ValueGeneratedNever();
        occurrence.Property(row => row.From).HasConversion(date).HasColumnType("date");
        occurrence.Property(row => row.To).HasConversion(date).HasColumnType("date");
        occurrence.HasOne<RentalReportSchedule>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ScheduleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasIndex(row => row.JobId).IsUnique();
        occurrence.HasIndex(row => new { row.CompanyId, row.BranchId, row.ScheduleId, row.Due, row.ScheduleVersion }).IsUnique();
    }
}
