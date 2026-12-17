using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestCashPositionModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> date)
    {
        var position = model.Entity<PestCashPosition>().ToTable("manejo_posicao_caixa");
        position.Property(row => row.Id).ValueGeneratedNever();
        position.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        position.Property(row => row.Amount).HasPrecision(14, 2);
        position.Property(row => row.Note).HasMaxLength(350);
        position.Property(row => row.Version).IsConcurrencyToken();
        position.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day }).IsUnique();
        position.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Day });
        position.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
