using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopServiceCatalogModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var service = model.Entity<WorkshopCatalogService>().ToTable("servico_catalogo_oficina");
        service.Property(row => row.Id).ValueGeneratedNever();
        service.HasKey(row => new { row.CompanyId, row.BranchId, row.Id });
        service.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        service.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name, row.Kind }).IsUnique();
        service.Property(row => row.Name).HasMaxLength(150);
        service.Property(row => row.Kind).HasMaxLength(25);
        service.Property(row => row.TaxCode).HasMaxLength(6);
        service.Property(row => row.IssRate).HasPrecision(5, 2);
        service.Property(row => row.DefaultPrice).HasPrecision(16, 2);
        service.Property(row => row.Version).IsConcurrencyToken();
        service.Property(row => row.Submission).HasMaxLength(64).IsFixedLength().IsUnicode(false);

        var counter = model.Entity<WorkshopCounterItem>();
        counter.Property(row => row.CatalogName).HasMaxLength(150);
        counter.Property(row => row.CatalogTaxCode).HasMaxLength(6);
        counter.Property(row => row.CatalogIssRate).HasPrecision(5, 2);
        counter.HasOne<WorkshopCatalogService>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CatalogServiceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("balcao_item_servico_catalogo_fk"));

        var quote = model.Entity<WorkshopQuoteLine>();
        quote.Property(row => row.CatalogName).HasMaxLength(150);
        quote.Property(row => row.CatalogTaxCode).HasMaxLength(6);
        quote.Property(row => row.CatalogIssRate).HasPrecision(5, 2);
        quote.HasOne<WorkshopCatalogService>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CatalogServiceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("orc_item_servico_catalogo_fk"));
    }
}
