using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopAuxiliaryModel
{
    public static void Configure(ModelBuilder model)
    {
        var row = model.Entity<WorkshopAuxiliary>().ToTable("auxiliar_oficina");
        row.HasKey(item => new { item.CompanyId, item.BranchId, item.Id });
        row.Property(item => item.Id).ValueGeneratedNever();
        row.Property(item => item.Kind).HasMaxLength(32);
        row.Property(item => item.Name).HasMaxLength(100);
        row.Property(item => item.Version).IsConcurrencyToken();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Kind, item.Name }).IsUnique();
        row.HasOne<Branch>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.BranchId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
