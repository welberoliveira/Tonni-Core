using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstStructureModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<CatalogItem>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName(db.Table("cadastro_item_escopo_unico"));
        var establishment = model.Entity<SstEstablishment>().ToTable("estabelecimento");
        establishment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        establishment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id })
            .HasName(db.Table("estabelecimento_empregador_unico"));
        establishment.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Name }).IsUnique();
        establishment.Property(row => row.Name).HasMaxLength(150);
        establishment.Property(row => row.TaxId).HasMaxLength(20);
        establishment.Property(row => row.Address).HasMaxLength(250);
        establishment.Property(row => row.StateCode).HasMaxLength(2).IsFixedLength();
        establishment.Property(row => row.Responsible).HasMaxLength(150);
        establishment.Property(row => row.InspectionReportEmails).HasMaxLength(SstEstablishment.InspectionReportEmailsLimit);
        establishment.Property(row => row.Version).IsConcurrencyToken();
        establishment.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var thirdParty = model.Entity<SstThirdParty>().ToTable("terceiro");
        thirdParty.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName(db.Table("terceiro_escopo_unico"));
        thirdParty.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id })
            .HasName(db.Table("terceiro_empregador_escopo_unico"));
        thirdParty.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("terceiro_numero_unico"));
        thirdParty.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        thirdParty.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.TaxId })
            .HasDatabaseName(db.Table("terceiro_empregador_inscricao_unico")).IsUnique();
        thirdParty.Property(row => row.Name).HasMaxLength(150);
        thirdParty.Property(row => row.TaxId).HasMaxLength(14).IsUnicode(false);
        thirdParty.Property(row => row.Version).IsConcurrencyToken();
        thirdParty.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var external = model.Entity<SstExternalEnvironment>().ToTable("ambiente_externo");
        external.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        external.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("ambiente_externo_numero_unico"));
        external.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        external.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Name }).IsUnique();
        external.Property(row => row.Name).HasMaxLength(150);
        external.Property(row => row.Kind).HasMaxLength(25);
        external.Property(row => row.Address).HasMaxLength(250);
        external.Property(row => row.Notes).HasMaxLength(1000);
        external.Property(row => row.Version).IsConcurrencyToken();
        external.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var role = model.Entity<SstRole>().ToTable("funcao_estabelecimento");
        role.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        role.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Sector, row.Name }).IsUnique();
        role.Property(row => row.Sector).HasMaxLength(120);
        role.Property(row => row.Name).HasMaxLength(120);
        role.Property(row => row.Cbo).HasMaxLength(12);
        role.Property(row => row.Description).HasMaxLength(1000);
        role.Property(row => row.Version).IsConcurrencyToken();
        role.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var worker = model.Entity<SstWorker>().ToTable("trabalhador_vinculo");
        worker.Property(row => row.Id).ValueGeneratedNever();
        worker.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        worker.Property(row => row.Employment).HasMaxLength(15);
        worker.Property(row => row.Supervisor).HasDefaultValue(false);
        worker.Property(row => row.BiometricStatus).HasMaxLength(15);
        worker.Property(row => row.ProtectedBirthDate).HasMaxLength(512);
        worker.Property(row => row.CpfHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        worker.HasIndex(row => new { row.CompanyId, row.BranchId, row.CpfHash }).HasDatabaseName(db.Table("trabalhador_cpf_idx"));
        worker.Property(row => row.AdmittedOn).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        worker.HasOne<CatalogItem>().WithOne().HasForeignKey<SstWorker>(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey<CatalogItem>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        worker.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        worker.HasOne<SstThirdParty>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ThirdPartyId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("trabalhador_terceiro_fk")).OnDelete(DeleteBehavior.Restrict);
        worker.HasOne<Account>().WithMany().HasForeignKey(row => row.ThirdPartyAuthorId)
            .HasConstraintName(db.Table("trabalhador_terceiro_autor_fk")).OnDelete(DeleteBehavior.Restrict);

        var cpfKey = model.Entity<SstWorkerCpfKey>().ToTable("trabalhador_cpf_chave");
        cpfKey.HasKey(row => row.BranchId);
        cpfKey.Property(row => row.BranchId).ValueGeneratedNever();
        cpfKey.Property(row => row.ProtectedKey).HasMaxLength(400).IsUnicode(false);
        cpfKey.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var group = model.Entity<SstGroup>().ToTable("grupo_exposicao");
        group.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        group.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("grupo_exposicao_numero_unico"));
        group.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        group.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Name }).IsUnique();
        group.Property(row => row.Name).HasMaxLength(150);
        group.Property(row => row.Environment).HasMaxLength(150);
        group.Property(row => row.AdditionalEnvironments).HasMaxLength(1500);
        group.Property(row => row.Notes).HasMaxLength(1000);
        group.Property(row => row.Version).IsConcurrencyToken();
        group.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        group.HasOne<SstExternalEnvironment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.ExternalEnvironmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName(db.Table("ghe_ambiente_externo_fk")).OnDelete(DeleteBehavior.Restrict);

        var roles = model.Entity<SstGroupRole>().ToTable("grupo_exposicao_funcao");
        roles.HasKey(row => new { row.GroupId, row.RoleId });
        roles.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        roles.HasOne<SstRole>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RoleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var workers = model.Entity<SstGroupWorker>().ToTable("grupo_exposicao_trabalhador");
        workers.HasKey(row => new { row.GroupId, row.WorkerId });
        workers.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        workers.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var order = model.Entity<SstOrderExposure>().ToTable("ordem_exposicao");
        order.HasKey(row => row.OrderId);
        order.Property(row => row.Snapshot).HasColumnType("json");
        order.HasOne<WorkOrder>().WithOne().HasForeignKey<SstOrderExposure>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var import = model.Entity<SstWorkerImport>().ToTable("trabalhador_importacao");
        import.Property(row => row.Id).ValueGeneratedNever();
        import.Property(row => row.Author).HasMaxLength(150);
        import.Property(row => row.Result).HasColumnType("json");
        import.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        import.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var groupImport = model.Entity<SstGroupImport>().ToTable("ghe_importacao");
        groupImport.Property(row => row.Id).ValueGeneratedNever();
        groupImport.Property(row => row.Author).HasMaxLength(150);
        groupImport.Property(row => row.Result).HasColumnType("json");
        groupImport.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        groupImport.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var transfer = model.Entity<SstWorkerTransfer>().ToTable("trabalhador_transferencia",
            table => table.HasCheckConstraint("sst_transferencia_locais_distintos", "source_establishment_id <> destination_establishment_id"));
        transfer.Property(row => row.Id).ValueGeneratedNever();
        transfer.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id, row.SourceEstablishmentId, row.DestinationEstablishmentId })
            .HasName(db.Table("transferencia_escopo_unico"));
        transfer.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        transfer.Property(row => row.Source).HasMaxLength(350);
        transfer.Property(row => row.Destination).HasMaxLength(350);
        transfer.Property(row => row.Author).HasMaxLength(150);
        transfer.Property(row => row.Reason).HasMaxLength(300);
        transfer.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SourceEstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DestinationEstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var transferItem = model.Entity<SstWorkerTransferItem>().ToTable("trabalhador_transferencia_item");
        transferItem.HasKey(row => row.SourceWorkerId);
        transferItem.Property(row => row.SourceWorkerId).ValueGeneratedNever();
        transferItem.HasIndex(row => row.DestinationWorkerId).IsUnique();
        transferItem.Property(row => row.Name).HasMaxLength(150);
        transferItem.Property(row => row.SourceRegistration).HasMaxLength(150);
        transferItem.Property(row => row.DestinationRegistration).HasMaxLength(150);
        transferItem.Property(row => row.DestinationRole).HasMaxLength(250);
        transferItem.Property(row => row.Employment).HasMaxLength(15);
        transferItem.Property(row => row.ThirdPartyName).HasMaxLength(150);
        transferItem.Property(row => row.Admission).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        transferItem.HasOne<SstWorkerTransfer>().WithMany().HasForeignKey(row => new
            { row.CompanyId, row.BranchId, Id = row.TransferId, row.SourceEstablishmentId, row.DestinationEstablishmentId })
            .HasPrincipalKey(row => new
            { row.CompanyId, row.BranchId, row.Id, row.SourceEstablishmentId, row.DestinationEstablishmentId })
            .HasConstraintName(db.Table("transferencia_item_lote_fk")).OnDelete(DeleteBehavior.Restrict);
        transferItem.HasOne<SstWorker>().WithMany().HasForeignKey(row => new
            { row.CompanyId, row.BranchId, EstablishmentId = row.SourceEstablishmentId, Id = row.SourceWorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName(db.Table("transferencia_item_origem_fk")).OnDelete(DeleteBehavior.Restrict);
        transferItem.HasOne<SstWorker>().WithMany().HasForeignKey(row => new
            { row.CompanyId, row.BranchId, EstablishmentId = row.DestinationEstablishmentId, Id = row.DestinationWorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName(db.Table("transferencia_item_destino_fk")).OnDelete(DeleteBehavior.Restrict);
    }
}
