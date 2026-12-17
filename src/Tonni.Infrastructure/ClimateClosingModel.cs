using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateClosingModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly?, DateTime?>(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null);
        var closing = model.Entity<ClimateClosing>().ToTable("fechamento_clima");
        closing.HasKey(row => row.BillId);
        closing.Property(row => row.BillId).ValueGeneratedNever();
        closing.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.BillId });
        closing.Property(row => row.From).HasConversion(date).HasColumnType("date");
        closing.Property(row => row.To).HasConversion(date).HasColumnType("date");
        closing.Property(row => row.Submission).HasMaxLength(64);
        closing.HasOne<ClimateBill>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BillId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var member = model.Entity<ClimateClosingOrder>().ToTable("fechamento_ordem_clima");
        member.Property(row => row.Id).ValueGeneratedNever();
        member.Property(row => row.Title).HasMaxLength(200);
        member.Property(row => row.OriginalAmount).HasPrecision(14, 2);
        member.Property<string?>("ActiveOrder").HasColumnType("varchar(36)")
            .HasComputedColumnSql("CASE WHEN active = 1 THEN order_id ELSE NULL END", stored: true);
        member.HasIndex("CompanyId", "BranchId", "ActiveOrder").IsUnique().HasDatabaseName("climatizacao_fechamento_ordem_ativa");
        member.HasIndex(row => new { row.CompanyId, row.BranchId, row.BillId, row.OrderId }).IsUnique()
            .HasDatabaseName("climatizacao_fechamento_ordem_unica");
        member.HasOne<ClimateClosing>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.BillId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.BillId }).OnDelete(DeleteBehavior.Restrict);
        member.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
