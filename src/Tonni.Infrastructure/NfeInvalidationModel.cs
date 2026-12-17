using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class NfeInvalidationModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var row = model.Entity<NfeInvalidation>().ToTable("nfe_inutilizacao", table =>
            table.HasCheckConstraint(db.Table("nfe_inutilizacao_faixa_valida"),
                "`year` BETWEEN 2006 AND 2099 AND series BETWEEN 0 AND 999 AND first_number BETWEEN 1 AND 999999999 " +
                "AND last_number BETWEEN first_number AND 999999999 AND last_number - first_number < 10000"));
        row.Property(item => item.Id).ValueGeneratedNever();
        row.HasAlternateKey(item => item.SequenceNumber);
        row.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        row.Property(item => item.Cnpj).HasMaxLength(14).IsUnicode(false);
        row.Property(item => item.Reason).HasMaxLength(255);
        row.Property(item => item.Fingerprint).HasMaxLength(64).IsUnicode(false);
        row.Property(item => item.Status).HasMaxLength(40);
        row.Property(item => item.Message).HasMaxLength(350);
        row.Property(item => item.Protocol).HasMaxLength(15).IsUnicode(false);
        row.Property(item => item.RequestXml).HasColumnType("mediumblob");
        row.Property(item => item.ResponseXml).HasColumnType("mediumblob");
        row.Property(item => item.Version).IsConcurrencyToken();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Cnpj, item.Series, item.FirstNumber });
        row.HasOne<Branch>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.BranchId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Account>().WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
