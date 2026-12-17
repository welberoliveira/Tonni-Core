using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class FiscalModel
{
    public static void Configure(ModelBuilder model, TonniDb db, string product)
    {
        var workshop = product == "extintores";
        var climate = product == "climatizacao";
        if (product == "agua-e-gas")
            model.Entity<WaterCounterSale>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
                .HasName(db.Table("balcao_venda_escopo_unico"));
        var draft = model.Entity<FiscalDraft>().ToTable("fiscal_rascunho", table => table.HasCheckConstraint(db.Table("fiscal_origem_valida"),
            (climate ? "order_id IS NULL AND sale_id IS NULL AND receivable_id IS NOT NULL" :
                workshop ? "order_id IS NULL AND (sale_id IS NOT NULL) + (receivable_id IS NOT NULL) = 1" :
                "(order_id IS NOT NULL) + (sale_id IS NOT NULL) + (receivable_id IS NOT NULL) = 1") + " AND total >= 0"));
        draft.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        draft.HasAlternateKey(row => row.SequenceNumber);
        draft.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        draft.Property(row => row.Version).IsConcurrencyToken();
        draft.Property(row => row.Kind).HasMaxLength(24);
        draft.Property(row => row.Environment).HasMaxLength(20);
        draft.Property(row => row.SourceCode).HasMaxLength(20);
        draft.Property(row => row.Client).HasMaxLength(150);
        draft.Property(row => row.Total).HasPrecision(16, 2);
        draft.Property(row => row.Snapshot).HasColumnType("longtext");
        draft.Property(row => row.CreateFingerprint).HasMaxLength(64);
        draft.Property(row => row.Status).HasMaxLength(30);
        draft.Property(row => row.ArchiveReason).HasMaxLength(350);
        draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.Operation }).IsUnique();
        draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Environment }).IsUnique();
        draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.Environment }).IsUnique();
        draft.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        if (workshop)
        {
            draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.SaleId, row.Environment, row.Kind }).IsUnique();
            draft.HasOne<WorkshopCounterSale>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SaleId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else if (!climate)
        {
            draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.SaleId, row.Environment }).IsUnique();
            draft.HasOne<WaterCounterSale>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SaleId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        if (climate)
        {
            draft.HasOne<ClimateBill>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else
            draft.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        draft.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var attempt = model.Entity<FiscalAttempt>().ToTable("fiscal_tentativa");
        attempt.HasKey(row => new { row.CompanyId, row.BranchId, row.DraftId, row.Number });
        attempt.HasIndex(row => new { row.CompanyId, row.BranchId, row.DraftId, row.Operation }).IsUnique();
        attempt.Property(row => row.Author).HasMaxLength(150);
        attempt.Property(row => row.Status).HasMaxLength(30);
        attempt.Property(row => row.Message).HasMaxLength(350);
        attempt.Property(row => row.Snapshot).HasColumnType("longtext");
        attempt.HasOne<FiscalDraft>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DraftId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        attempt.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        ConfigureIssuer(model);
        ConfigureSubmission(model, db, climate);
        if (!climate) ConfigureNfe(model);
    }

    private static void ConfigureIssuer(ModelBuilder model)
    {
        var issuer = model.Entity<FiscalIssuer>().ToTable("fiscal_emitente");
        issuer.HasKey(row => new { row.CompanyId, row.BranchId });
        issuer.Property(row => row.Name).HasMaxLength(150);
        issuer.Property(row => row.Cnpj).HasMaxLength(14);
        issuer.Property(row => row.MunicipalRegistration).HasMaxLength(15);
        issuer.Property(row => row.Municipality).HasMaxLength(7);
        issuer.Property(row => row.Address).HasMaxLength(250);
        issuer.Property(row => row.PostalCode).HasMaxLength(8);
        issuer.Property(row => row.Version).IsConcurrencyToken();
        issuer.HasOne<Branch>().WithOne().HasForeignKey<FiscalIssuer>(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey<Branch>(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureSubmission(ModelBuilder model, TonniDb db, bool climate)
    {
        var item = model.Entity<NfseSubmission>().ToTable("nfse_envio");
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.DpsId).HasMaxLength(45);
        item.HasIndex(row => row.DpsId).IsUnique();
        item.Property(row => row.Dps).HasColumnType("mediumblob");
        item.Property(row => row.DraftHash).HasMaxLength(64);
        item.Property(row => row.Status).HasMaxLength(30);
        item.Property(row => row.Message).HasMaxLength(350);
        item.Property(row => row.AccessKey).HasMaxLength(50);
        item.Property(row => row.Invoice).HasColumnType("mediumblob");
        if (climate)
        {
            item.Property(row => row.InvoiceNumber).HasMaxLength(13).IsUnicode(false);
            item.Property(row => row.InvoiceNetTotal).HasPrecision(17, 2);
            item.HasIndex(row => new { row.CompanyId, row.BranchId, row.Status, row.InvoiceIssuedAt })
                .HasDatabaseName(db.Table("nfse_carteira_emissao"));
        }
        else
        {
            item.Ignore(row => row.InvoiceNumber);
            item.Ignore(row => row.InvoiceIssuedAt);
            item.Ignore(row => row.InvoiceNetTotal);
        }
        item.Property(row => row.Version).IsConcurrencyToken();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.DraftId, row.Created });
        item.HasOne<FiscalDraft>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DraftId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureNfe(ModelBuilder model)
    {
        var item = model.Entity<NfeSubmission>().ToTable("nfe_envio");
        item.Property(row => row.Id).ValueGeneratedNever();
        item.Property(row => row.AccessKey).HasMaxLength(44);
        item.Property(row => row.ReservedKey).HasMaxLength(44);
        item.HasIndex(row => row.ReservedKey).IsUnique();
        item.Property(row => row.Digest).HasMaxLength(28);
        item.Property(row => row.SignerFingerprint).HasMaxLength(64);
        item.Property(row => row.StateRegistration).HasMaxLength(13);
        item.Property(row => row.SourceHash).HasMaxLength(64);
        item.Property(row => row.SignedXml).HasColumnType("mediumblob");
        item.Property(row => row.AuthorizedXml).HasColumnType("mediumblob");
        item.Property(row => row.Status).HasMaxLength(30);
        item.Property(row => row.Message).HasMaxLength(350);
        item.Property(row => row.Protocol).HasMaxLength(15);
        item.Property(row => row.Version).IsConcurrencyToken();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.DraftId, row.Created });
        item.HasOne<FiscalDraft>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DraftId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
