using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ExtinguisherModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var opening = model.Entity<ExtinguisherOrderOpening>();
        opening.ToTable("abertura_oficina").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId });
        opening.Property(row => row.Description).HasMaxLength(2000);
        opening.Property(row => row.Address).HasMaxLength(600);
        opening.Property(row => row.EstimatedAmount).HasPrecision(16, 2);
        opening.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opening.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var receipt = model.Entity<ExtinguisherReceipt>();
        receipt.ToTable("recebimento_oficina").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId });
        receipt.Property(row => row.Origin).HasMaxLength(30);
        receipt.Property(row => row.Site).HasMaxLength(300);
        receipt.Property(row => row.Receiver).HasMaxLength(150);
        receipt.Property(row => row.Notes).HasMaxLength(3000);
        receipt.Property(row => row.BatchKeeper).HasMaxLength(150);
        var calendarDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        receipt.Property(row => row.ReceivedOn).HasConversion(calendarDate).HasColumnType("date");
        receipt.Property(row => row.BatchedOn).HasConversion(calendarDate).HasColumnType("date");
        receipt.Property(row => row.ReleasedOn).HasConversion(calendarDate).HasColumnType("date");
        receipt.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        model.Entity<CatalogItem>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        var profile = model.Entity<ExtinguisherAssetProfile>().ToTable("ficha_extintor");
        profile.Property(row => row.Id).ValueGeneratedNever();
        profile.Property(row => row.Agent).HasMaxLength(40);
        profile.Property(row => row.Capacity).HasMaxLength(50);
        profile.Property(row => row.FireClass).HasMaxLength(60);
        profile.Property(row => row.SealNumber).HasMaxLength(60);
        profile.Property(row => row.Manufacturer).HasMaxLength(100);
        profile.Property(row => row.InitialReview).HasConversion(calendarDate).HasColumnType("date");
        profile.Property(row => row.QrReference).HasMaxLength(100);
        profile.Property(row => row.Notes).HasMaxLength(3000);
        profile.HasIndex(row => new { row.CompanyId, row.BranchId, row.QrReference }).IsUnique();
        profile.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        profile.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        var item = model.Entity<ExtinguisherReceiptItem>();
        item.ToTable("recebimento_extintor").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId });
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.OrderId });
        item.Property(row => row.Serial).HasMaxLength(150);
        item.Property(row => row.Description).HasMaxLength(150);
        item.HasOne<ExtinguisherReceipt>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId })
            .OnDelete(DeleteBehavior.Restrict);
        item.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var inspection = model.Entity<ExtinguisherInspection>();
        inspection.ToTable("inspecao_extintor").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId, row.EventId });
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.NextReview });
        inspection.Property(row => row.Appearance).HasMaxLength(30);
        inspection.Property(row => row.Gauge).HasMaxLength(30);
        inspection.Property(row => row.Result).HasMaxLength(30);
        inspection.Property(row => row.Pressure).HasPrecision(16, 2);
        inspection.Property(row => row.NextReview).HasConversion(calendarDate).HasColumnType("date");
        inspection.Property(row => row.Note).HasMaxLength(3000);
        inspection.Property(row => row.PhotoName).HasMaxLength(160);
        inspection.HasOne<ExtinguisherReceiptItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId })
            .OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var attempt = model.Entity<ExtinguisherBookingAttempt>().ToTable("tentativa_agenda_oficina");
        attempt.Property(row => row.Id).ValueGeneratedNever();
        attempt.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Created, row.Id });
        attempt.Property(row => row.Channel).HasMaxLength(30);
        attempt.Property(row => row.Outcome).HasMaxLength(40);
        attempt.Property(row => row.Note).HasMaxLength(500);
        attempt.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        attempt.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        var delivery = model.Entity<ExtinguisherAgendaDelivery>().ToTable("agenda_os_envio");
        delivery.Property(row => row.Id).ValueGeneratedNever();
        delivery.Property(row => row.ProtectedRecipient).HasMaxLength(500);
        delivery.Property(row => row.Pdf).HasColumnType("mediumblob");
        delivery.HasIndex(row => row.JobId).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.AppointmentId, row.Requested });
        delivery.HasOne<ExtinguisherAppointment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AppointmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        var agenda = model.Entity<ExtinguisherAppointment>();
        agenda.ToTable("agenda_oficina").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName(db.Table("agenda_oficina_escopo_unico"));
        agenda.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day, row.TechnicianId });
        agenda.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Kind });
        agenda.Property(row => row.Day).HasConversion(calendarDate).HasColumnType("date");
        agenda.Property(row => row.Kind).HasMaxLength(25);
        agenda.Property(row => row.Note).HasMaxLength(2000);
        agenda.Property(row => row.Version).IsConcurrencyToken();
        agenda.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        agenda.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        agenda.HasOne<ExtinguisherInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, OrderId = row.SourceOrderId, row.AssetId, EventId = row.InspectionEventId })
            .OnDelete(DeleteBehavior.Restrict);
        agenda.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var group = model.Entity<ExtinguisherVisitGroup>().ToTable("grupo_agenda_oficina");
        group.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        group.HasIndex(row => new { row.CompanyId, row.BranchId, row.SequenceNumber }).IsUnique();
        group.HasIndex(row => new { row.CompanyId, row.BranchId, row.TechnicianId, row.StartsOn, row.EndsOn });
        group.Property(row => row.Id).ValueGeneratedNever();
        group.Property(row => row.Title).HasMaxLength(150);
        group.Property(row => row.StartsOn).HasConversion(calendarDate).HasColumnType("date");
        group.Property(row => row.EndsOn).HasConversion(calendarDate).HasColumnType("date");
        group.Property(row => row.Version).IsConcurrencyToken();
        group.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        group.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var visit = model.Entity<ExtinguisherVisitState>().ToTable("visita_agenda_oficina");
        visit.HasKey(row => new { row.CompanyId, row.BranchId, row.AppointmentId });
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.GroupId });
        visit.HasOne<ExtinguisherAppointment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AppointmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<ExtinguisherVisitGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var plan = model.Entity<ExtinguisherRechargePlan>();
        plan.ToTable("plano_recarga").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        plan.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.Active });
        plan.Property(row => row.NextDay).HasConversion(calendarDate).HasColumnType("date");
        plan.Property(row => row.Price).HasPrecision(16, 2);
        plan.Property(row => row.Note).HasMaxLength(2000);
        plan.Property(row => row.Version).IsConcurrencyToken();
        plan.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<ExtinguisherInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, OrderId = row.SourceOrderId, row.AssetId, EventId = row.InspectionEventId })
            .OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var planDelivery = model.Entity<ExtinguisherRechargeDelivery>().ToTable("plano_recarga_envio");
        planDelivery.Property(row => row.Id).ValueGeneratedNever();
        planDelivery.Property(row => row.ProtectedRecipient).HasMaxLength(500);
        planDelivery.Property(row => row.Pdf).HasColumnType("mediumblob");
        planDelivery.HasIndex(row => row.JobId).IsUnique();
        planDelivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId, row.Requested });
        planDelivery.HasOne<ExtinguisherRechargePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        planDelivery.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        planDelivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var occurrence = model.Entity<ExtinguisherRechargeOccurrence>();
        occurrence.ToTable("plano_recarga_compromisso").HasKey(row => new { row.CompanyId, row.BranchId, row.AppointmentId });
        occurrence.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId, row.PlannedDay }).IsUnique();
        occurrence.Property(row => row.PlannedDay).HasConversion(calendarDate).HasColumnType("date");
        occurrence.Property(row => row.Price).HasPrecision(16, 2);
        occurrence.HasOne<ExtinguisherRechargePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        occurrence.HasOne<ExtinguisherAppointment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AppointmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var material = model.Entity<WorkshopMaterial>();
        material.ToTable("material_oficina").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        material.HasIndex(row => new { row.CompanyId, row.BranchId, row.Code }).IsUnique();
        material.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        material.Property(row => row.Code).HasMaxLength(40);
        material.Property(row => row.Name).HasMaxLength(150);
        material.Property(row => row.Category).HasMaxLength(30);
        material.Property(row => row.Batch).HasMaxLength(80);
        material.Property(row => row.Unit).HasMaxLength(20);
        material.Property(row => row.Location).HasMaxLength(150);
        material.Property(row => row.Supplier).HasMaxLength(150);
        material.Property(row => row.Brand).HasMaxLength(100);
        material.Property(row => row.ProductType).HasMaxLength(80);
        material.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Brand }).HasDatabaseName(db.Table("mat_marca_idx"));
        material.Property(row => row.Balance).HasPrecision(16, 3);
        material.Property(row => row.StockValue).HasPrecision(20, 2);
        material.Property(row => row.SalePrice).HasPrecision(14, 2);
        material.Property(row => row.PurchasePrice).HasPrecision(13, 4);
        material.Property(row => row.Version).IsConcurrencyToken();

        var service = model.Entity<WorkshopServiceItem>();
        service.ToTable("servico_extintor").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId, row.EventId });
        service.Property(row => row.Kind).HasMaxLength(30);
        service.Property(row => row.Work).HasMaxLength(300);
        service.Property(row => row.Agent).HasMaxLength(100);
        service.Property(row => row.Mass).HasPrecision(16, 3);
        service.Property(row => row.PerformedOn).HasConversion(calendarDate).HasColumnType("date");
        service.Property(row => row.Notes).HasMaxLength(3000);
        service.HasOne<ExtinguisherReceiptItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId })
            .OnDelete(DeleteBehavior.Restrict);
        service.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<WorkshopMaterialMovement>();
        movement.ToTable("material_oficina_movimento").HasIndex(row => new { row.CompanyId, row.BranchId, row.MaterialId, row.Created });
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId, row.EventId, row.MaterialId }).IsUnique();
        movement.Property(row => row.Kind).HasMaxLength(25);
        movement.Property(row => row.Reason).HasMaxLength(350);
        movement.Property(row => row.Quantity).HasPrecision(16, 3);
        movement.Property(row => row.BalanceAfter).HasPrecision(16, 3);
        movement.Property(row => row.UnitCost).HasPrecision(19, 4);
        movement.Property(row => row.CostAmount).HasPrecision(20, 2);
        movement.HasOne<WorkshopMaterial>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MaterialId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<ExtinguisherReceiptItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId })
            .HasConstraintName(db.Table("mat_mov_extintor_fk")).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasConstraintName(db.Table("mat_mov_evento_fk")).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkshopCountItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.InventoryId, row.MaterialId })
            .HasConstraintName(db.Table("mat_mov_inventario_fk")).OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.Created });
        movement.HasOne<WorkshopPurchaseReceipt>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseReceiptId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("mat_mov_compra_fk")).OnDelete(DeleteBehavior.Restrict);
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.PurchaseReceiptId, row.MaterialId }).IsUnique();

        var inventory = model.Entity<WorkshopCount>();
        inventory.ToTable("inventario_oficina").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        inventory.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("inventario_oficina_numero_unico"));
        inventory.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        inventory.Property(row => row.Reason).HasMaxLength(350);
        inventory.Property(row => row.Fingerprint).HasMaxLength(64);
        inventory.Property(row => row.CategoryFilter).HasMaxLength(30);
        inventory.Property(row => row.BrandFilter).HasMaxLength(100);
        inventory.HasIndex(row => new { row.CompanyId, row.BranchId, row.Created });
        inventory.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var count = model.Entity<WorkshopCountItem>();
        count.ToTable("inventario_oficina_item").HasKey(row => new { row.CompanyId, row.BranchId, row.InventoryId, row.MaterialId });
        count.Property(row => row.MaterialName).HasMaxLength(150);
        count.Property(row => row.Brand).HasMaxLength(100);
        count.Property(row => row.Expected).HasPrecision(16, 3);
        count.Property(row => row.Counted).HasPrecision(16, 3);
        count.HasOne<WorkshopCount>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.InventoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        count.HasOne<WorkshopMaterial>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MaterialId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var seal = model.Entity<WorkshopSeal>();
        seal.ToTable("selo_extintor").HasKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId });
        seal.HasIndex(row => new { row.CompanyId, row.AppliedNumber }).IsUnique();
        seal.HasIndex(row => new { row.CompanyId, row.BranchId, row.RegisteredOn });
        seal.Property(row => row.Number).HasMaxLength(80);
        seal.Property(row => row.AppliedNumber).HasMaxLength(80);
        seal.Property(row => row.RegisteredOn).HasConversion(calendarDate).HasColumnType("date");
        seal.HasOne<ExtinguisherReceiptItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.AssetId })
            .OnDelete(DeleteBehavior.Restrict);
        seal.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        seal.HasOne<WorkshopMaterial>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MaterialId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        WorkshopPurchaseModel.Configure(model, db, calendarDate);
        WorkshopInboundInvoiceModel.Configure(model, db, calendarDate);
        WorkshopPayablesModel.Configure(model, db, calendarDate);
        WorkshopReceivablesModel.Configure(model, db, calendarDate);
        WorkshopCashModel.Configure(model, db, calendarDate);
    }
}
