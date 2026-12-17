using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var warrantyDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var site = model.Entity<SecuritySite>();
        site.ToTable("local_monitorado").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        site.HasIndex(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Name }).IsUnique();
        site.Property(item => item.Name).HasMaxLength(150);
        site.Property(item => item.Address).HasMaxLength(250);
        site.Property(item => item.AddressDetailsJson).HasColumnType("json");
        site.Property(item => item.Reference).HasMaxLength(250);
        site.Property(item => item.Contact).HasMaxLength(150);
        site.Property(item => item.BusinessHours).HasMaxLength(160);
        site.Property(item => item.Version).IsConcurrencyToken();
        site.HasOne<ClientUnit>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var system = model.Entity<InstalledSecuritySystem>();
        system.ToTable("sistema_instalado").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id });
        system.HasIndex(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Name }).IsUnique();
        system.HasIndex(item => new { item.CompanyId, item.BranchId, item.MonitoringReference }).IsUnique();
        system.Property(item => item.Name).HasMaxLength(150);
        system.Property(item => item.Kind).HasMaxLength(40);
        system.Property(item => item.Technology).HasMaxLength(120);
        system.Property(item => item.Connection).HasMaxLength(40);
        system.Property(item => item.MonitoringReference).HasMaxLength(100);
        system.Property(item => item.WarrantyUntil).HasConversion(warrantyDate).HasColumnType("date");
        system.Property(item => item.Version).IsConcurrencyToken();
        system.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var asset = model.Entity<InstalledSecurityAsset>();
        asset.ToTable("equipamento_instalado", table => table.HasCheckConstraint(db.Table("equipamento_canais_ck"),
            "channels IS NULL OR channels BETWEEN 1 AND 100000"));
        asset.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.Id });
        asset.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id }).HasName(db.Table("equipamento_ordem_uk"));
        asset.HasAlternateKey(item => item.SequenceNumber).HasName(db.Table("equipamento_numero_unico"));
        asset.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        asset.HasIndex(item => new { item.CompanyId, item.BranchId, item.Serial }).IsUnique();
        asset.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.Name });
        asset.Property(item => item.Name).HasMaxLength(150);
        asset.Property(item => item.Serial).HasMaxLength(100);
        asset.Property(item => item.Manufacturer).HasMaxLength(100);
        asset.Property(item => item.Brand).HasMaxLength(100);
        asset.Property(item => item.Model).HasMaxLength(100);
        asset.Property(item => item.CctvTechnology).HasMaxLength(40);
        asset.Property(item => item.Battery).HasMaxLength(160);
        asset.Property(item => item.InstalledOn).HasConversion(warrantyDate).HasColumnType("date");
        asset.Property(item => item.Ownership).HasMaxLength(40);
        asset.Property(item => item.InstallationSpot).HasMaxLength(100);
        asset.Property(item => item.Description).HasMaxLength(2000);
        asset.Property(item => item.Communication).HasMaxLength(120);
        asset.Property(item => item.TechnicalReference).HasMaxLength(160);
        asset.Property(item => item.Storage).HasMaxLength(120);
        asset.Property(item => item.Retention).HasMaxLength(120);
        asset.Property(item => item.WarrantyUntil).HasConversion(warrantyDate).HasColumnType("date");
        asset.Property(item => item.Version).IsConcurrencyToken();
        asset.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var occurrence = model.Entity<SecurityOccurrence>();
        occurrence.ToTable("ocorrencia", table => table.HasCheckConstraint(db.Table("ocorrencia_equipamento_ck"), "asset_id IS NULL OR system_id IS NOT NULL"))
            .HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        occurrence.HasAlternateKey(item => item.SequenceNumber).HasName(db.Table("ocorrencia_numero_unico"));
        occurrence.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        occurrence.HasIndex(item => new { item.CompanyId, item.BranchId, item.ExternalSource, item.SourceEnvironment, item.ExternalProtocol }).IsUnique();
        occurrence.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId }).IsUnique();
        occurrence.HasIndex(item => new { item.CompanyId, item.BranchId, item.Status, item.Occurred });
        occurrence.Property(item => item.Category).HasMaxLength(45);
        occurrence.Property(item => item.Priority).HasMaxLength(15);
        occurrence.Property(item => item.Description).HasMaxLength(2000);
        occurrence.Property(item => item.Status).HasMaxLength(28);
        occurrence.Property(item => item.ExternalProtocol).HasMaxLength(100);
        occurrence.Property(item => item.ExternalSource).HasMaxLength(100);
        occurrence.Property(item => item.SourceEnvironment).HasMaxLength(24);
        occurrence.Property(item => item.Version).IsConcurrencyToken();
        occurrence.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<InstalledSecurityAsset>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.AssetId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.Id })
            .HasConstraintName(db.Table("ocorrencia_equipamento_fk")).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<Account>().WithMany().HasForeignKey(item => item.AssigneeId).OnDelete(DeleteBehavior.Restrict);

        var action = model.Entity<SecurityOccurrenceAction>();
        action.ToTable("ocorrencia_acao").HasIndex(item => new { item.CompanyId, item.BranchId, item.OccurrenceId, item.OccurrenceVersion }).IsUnique();
        action.Property(item => item.Action).HasMaxLength(60);
        action.Property(item => item.Note).HasMaxLength(2000);
        action.HasOne<SecurityOccurrence>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OccurrenceId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        action.HasOne<Account>().WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);

        var reopening = model.Entity<SecurityOccurrenceReopening>();
        reopening.ToTable("ocorrencia_reabertura");
        reopening.HasIndex(item => new { item.CompanyId, item.BranchId, item.OccurrenceId, item.OccurrenceVersion }).IsUnique();
        reopening.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId }).IsUnique();
        reopening.HasIndex(item => new { item.CompanyId, item.BranchId, item.Reopened, item.OccurrenceId });
        reopening.HasOne<SecurityOccurrence>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OccurrenceId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        reopening.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        reopening.HasOne<Account>().WithMany().HasForeignKey(item => item.AssigneeId).OnDelete(DeleteBehavior.Restrict);

        ConfigureInventory(model, db);
    }

    private static void ConfigureInventory(ModelBuilder model, TonniDb db)
    {
        var part = model.Entity<SecurityPart>();
        part.ToTable("peca", table =>
        {
            table.HasCheckConstraint(db.Table("peca_saldo_valido"), "balance >= 0");
            table.HasCheckConstraint(db.Table("peca_sistema_valido"), "(system_id IS NULL) = (system_site_id IS NULL)");
        }).HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        part.HasAlternateKey(item => item.SequenceNumber).HasName(db.Table("peca_numero_unico"));
        part.Property(item => item.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        part.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.Name });
        part.Property(item => item.Name).HasMaxLength(150);
        part.Property(item => item.Location).HasMaxLength(150);
        part.Property(item => item.Supplier).HasMaxLength(150);
        part.Property(item => item.Version).IsConcurrencyToken();
        part.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SystemSiteId, item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var move = model.Entity<SecurityPartMovement>();
        move.ToTable("peca_movimento", table => table.HasCheckConstraint(db.Table("peca_movimento_valido"), "quantity <> 0 AND balance_after >= 0"));
        move.HasIndex(item => new { item.CompanyId, item.BranchId, item.PartId, item.OperationId }).IsUnique();
        move.HasIndex(item => new { item.CompanyId, item.BranchId, item.PartId, item.PartVersion }).IsUnique();
        move.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId, item.PartId });
        move.Property(item => item.Kind).HasMaxLength(24);
        move.Property(item => item.Reason).HasMaxLength(350);
        move.HasOne<SecurityPart>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.PartId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<Account>().WithMany().HasForeignKey(item => item.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
