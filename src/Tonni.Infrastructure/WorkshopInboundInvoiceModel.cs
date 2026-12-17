using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopInboundInvoiceModel
{
    internal static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var row = model.Entity<WorkshopInboundInvoice>();
        row.ToTable("nfe_importacao_oficina");
        row.HasKey(item => new { item.CompanyId, item.BranchId, item.Id });
        row.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned");
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.SequenceNumber }).IsUnique()
            .HasDatabaseName(db.Table("nfe_entrada_numero_unico"));
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.AccessKey, item.Environment }).IsUnique()
            .HasDatabaseName(db.Table("nfe_entrada_chave_ambiente"));
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Archived, item.IssuedOn })
            .HasDatabaseName(db.Table("nfe_entrada_emissao"));
        row.Property(item => item.AccessKey).HasMaxLength(44);
        row.Property(item => item.Protocol).HasMaxLength(17);
        row.Property(item => item.Environment).HasMaxLength(1);
        row.Property(item => item.SenderName).HasMaxLength(150);
        row.Property(item => item.SenderCnpj).HasMaxLength(14);
        row.Property(item => item.RecipientCnpj).HasMaxLength(14);
        row.Property(item => item.IssuedOn).HasConversion(date).HasColumnType("date");
        row.Property(item => item.Total).HasPrecision(15, 2);
        row.Property(item => item.ItemsJson).HasColumnType("json");
        row.Property(item => item.Fingerprint).HasMaxLength(64);
        row.Property(item => item.Xml).HasColumnType("mediumblob");
        row.Property(item => item.Note).HasMaxLength(350);
        row.Property(item => item.Version).IsConcurrencyToken();
        row.HasOne<Branch>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.BranchId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<WorkshopPurchase>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.PurchaseId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Account>().WithMany().HasForeignKey(item => item.ImportedBy).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Account>().WithMany().HasForeignKey(item => item.ReviewedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
