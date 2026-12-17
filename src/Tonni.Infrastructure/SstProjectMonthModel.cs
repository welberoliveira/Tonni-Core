using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstProjectMonthModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var month = model.Entity<SstProjectMonth>().ToTable("contrato_competencia");
        month.Property(row => row.Period).HasConversion(date).HasColumnType("date");
        month.Property(row => row.MonthlyFee).HasPrecision(12, 2);
        month.Property(row => row.Fingerprint).HasMaxLength(64);
        month.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProjectId, row.Period }).IsUnique();
        month.HasIndex(row => new { row.CompanyId, row.BranchId, row.Period });
        month.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReceivableId }).IsUnique();
        month.HasIndex(row => new { row.CompanyId, row.BranchId, row.ArchiveDocumentId }).IsUnique();
        month.HasOne<SstProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("competencia_contrato_fk"));
        month.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("competencia_cliente_fk"));
        month.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("competencia_recebivel_fk"));
        month.HasOne<SstArchiveDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ArchiveDocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("competencia_arquivo_fk"));
        month.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
