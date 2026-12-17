using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimatePeriodReportModel
{
    internal static void Configure(ModelBuilder model)
    {
        var report = model.Entity<ClimatePeriodReport>().ToTable("relatorio_periodo_clima");
        report.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        report.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        report.HasIndex(row => new { row.CompanyId, row.BranchId, row.Archived, row.Number });
        report.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        report.Property(row => row.Id).ValueGeneratedNever();
        report.Property(row => row.Version).IsConcurrencyToken();
        report.Property(row => row.Title).HasMaxLength(150);
        report.Property(row => row.IssueDigest).HasMaxLength(64);
        report.Property(row => row.Submission).HasMaxLength(64);
        report.Property(row => row.Layout).HasColumnType("json");
        report.Property(row => row.Pdf).HasColumnType("longblob");
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        report.Property(row => row.From).HasConversion(date).HasColumnType("date");
        report.Property(row => row.To).HasConversion(date).HasColumnType("date");

        var selected = model.Entity<ClimatePeriodReportOrder>().ToTable("relatorio_periodo_ordem_clima");
        selected.HasKey(row => new { row.ReportId, row.OrderId });
        selected.HasOne<ClimatePeriodReport>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReportId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        selected.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
