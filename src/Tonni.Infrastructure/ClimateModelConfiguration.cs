using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateModelConfiguration
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var place = model.Entity<ClimatePlace>().ToTable("local_climatizado");
        place.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        place.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Name }).IsUnique();
        place.Property(row => row.Name).HasMaxLength(150);
        place.Property(row => row.Contact).HasMaxLength(150);
        place.Property(row => row.Address).HasMaxLength(300);
        place.Property(row => row.PostalCode).HasMaxLength(9);
        place.Property(row => row.Street).HasMaxLength(150);
        place.Property(row => row.Number).HasMaxLength(20);
        place.Property(row => row.Complement).HasMaxLength(100);
        place.Property(row => row.District).HasMaxLength(100);
        place.Property(row => row.Phone).HasMaxLength(30);
        place.Property(row => row.PreventiveMode).HasMaxLength(20);
        place.Property(row => row.Observation).HasMaxLength(1000);
        place.Property(row => row.City).HasMaxLength(120);
        place.Property(row => row.State).HasMaxLength(2);
        place.Property(row => row.AccessNotes).HasMaxLength(1000);
        place.Property(row => row.Version).IsConcurrencyToken();
        place.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var room = model.Entity<ClimateRoom>().ToTable("ambiente_climatizado");
        room.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        room.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlaceId, row.Name }).IsUnique();
        room.Property(row => row.Name).HasMaxLength(150);
        room.Property(row => row.Usage).HasMaxLength(30);
        room.Property(row => row.RoomType).HasMaxLength(32);
        room.Property(row => row.OutsideAir).HasMaxLength(40);
        room.Property(row => row.TargetTemperature).HasPrecision(6, 2);
        room.Property(row => row.MinimumTemperature).HasPrecision(6, 2);
        room.Property(row => row.MaximumTemperature).HasPrecision(6, 2);
        room.Property(row => row.TargetHumidity).HasPrecision(5, 2);
        room.Property(row => row.Area).HasPrecision(10, 2);
        room.Property(row => row.PmocNotes).HasMaxLength(1000);
        room.Property(row => row.Version).IsConcurrencyToken();
        room.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var reference = model.Entity<ClimateReference>().ToTable("classificacao_modelo");
        reference.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        reference.HasIndex(row => new { row.CompanyId, row.BranchId, row.Category, row.Name }).IsUnique();
        reference.Property(row => row.Category).HasMaxLength(20);
        reference.Property(row => row.Name).HasMaxLength(120);
        reference.Property(row => row.Notes).HasMaxLength(1000);
        reference.Property(row => row.Version).IsConcurrencyToken();
        reference.Property(row => row.IncludesInPmoc).HasDefaultValue(true).ValueGeneratedNever();
        reference.Property(row => row.AutomaticallySuggestPlan).HasDefaultValue(true).ValueGeneratedNever();
        reference.HasOne<ClimateMaintenancePlan>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SuggestedMaintenancePlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_tipo_plano_sugerido_fk");
        reference.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var body = model.Entity<ClimateModel>().ToTable("modelo_climatizacao");
        body.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        body.HasIndex(row => new { row.CompanyId, row.BranchId, row.Manufacturer, row.Name }).IsUnique();
        body.HasIndex(row => new { row.CompanyId, row.BranchId, row.ManufacturerId, row.ModelCode })
            .IsUnique().HasDatabaseName("climatizacao_modelo_codigo_uk");
        body.Property(row => row.ModelCode).HasMaxLength(64);
        body.Property(row => row.Manufacturer).HasMaxLength(120);
        body.Property(row => row.Name).HasMaxLength(150);
        body.Property(row => row.Kind).HasMaxLength(80);
        body.Property(row => row.Refrigerant).HasMaxLength(50);
        body.Property(row => row.TechnicalNotes).HasMaxLength(1000);
        body.Property(row => row.Version).IsConcurrencyToken();
        body.HasOne<ClimateReference>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ManufacturerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_modelo_fabricante_fk");
        body.HasOne<ClimateReference>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentTypeId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_modelo_tipo_fk");

        var favorite = model.Entity<ClimateModelFavorite>().ToTable("modelo_clima_favorito");
        favorite.HasKey(row => new { row.CompanyId, row.BranchId, row.AccountId, row.ModelId });
        favorite.HasOne<ClimateModel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ModelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        favorite.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);

        var equipment = model.Entity<ClimateEquipment>().ToTable("equipamento_climatizacao");
        equipment.Property(row => row.Id).ValueGeneratedNever();
        equipment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        equipment.Property(row => row.MinimumTemperature).HasPrecision(6, 2);
        equipment.Property(row => row.MaximumTemperature).HasPrecision(6, 2);
        equipment.Property(row => row.Serial).HasMaxLength(100);
        equipment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Serial }).IsUnique();
        equipment.Property(row => row.Refrigerant).HasMaxLength(50);
        equipment.Property(row => row.InstalledOn)
            .HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                date => date.HasValue ? DateOnly.FromDateTime(date.Value) : null).HasColumnType("date");
        equipment.Property(row => row.TagNumber).HasColumnType("smallint unsigned");
        equipment.Property(row => row.WarrantyUntil)
            .HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                date => date.HasValue ? DateOnly.FromDateTime(date.Value) : null).HasColumnType("date");
        equipment.Property(row => row.ReplacementEstimate).HasPrecision(12, 2);
        equipment.Property(row => row.OperatingMode).HasMaxLength(60);
        equipment.Property(row => row.Criticality).HasMaxLength(12);
        equipment.Property(row => row.RatedCapacity).HasPrecision(10, 2);
        equipment.Property(row => row.RatedUnit).HasMaxLength(10);
        equipment.Property(row => row.AirFilter).HasMaxLength(100);
        equipment.Property(row => row.Voltage).HasMaxLength(40);
        equipment.Property(row => row.Current).HasPrecision(8, 2);
        equipment.Property(row => row.Position).HasMaxLength(300);
        equipment.Property(row => row.AdditionalFieldsJson).HasColumnType("json");
        equipment.HasOne<CatalogItem>().WithOne().HasForeignKey<ClimateEquipment>(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey<CatalogItem>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        equipment.HasOne<ClimateRoom>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RoomId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        equipment.HasOne<ClimateModel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ModelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var order = model.Entity<ClimateOrderEquipment>().ToTable("ordem_equipamento_clima");
        order.HasKey(row => row.OrderId);
        order.Property(row => row.Snapshot).HasColumnType("json");
        order.Property<string?>("PlaceKey").HasMaxLength(36)
            .HasComputedColumnSql("JSON_UNQUOTE(JSON_EXTRACT(snapshot, '$.PlaceId'))", stored: true);
        order.HasOne<WorkOrder>().WithOne().HasForeignKey<ClimateOrderEquipment>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var contract = model.Entity<ClimateContract>().ToTable("contrato_clima");
        contract.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        contract.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Name }).IsUnique();
        contract.Property(row => row.Name).HasMaxLength(150);
        contract.Property(row => row.Scope).HasMaxLength(2000);
        contract.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.MonthlyValue).HasPrecision(14, 2);
        contract.Property(row => row.Version).IsConcurrencyToken();
        contract.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var renewal = model.Entity<ClimateContractRenewal>().ToTable("renovacao_contrato_clima");
        renewal.Property(row => row.Id).ValueGeneratedNever();
        renewal.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Id }).HasName("climatizacao_renovacao_contrato_escopo");
        renewal.HasIndex(row => new { row.CompanyId, row.BranchId, row.ContractId, row.StartsOn }).IsUnique();
        renewal.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        renewal.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        renewal.Property(row => row.MonthlyValue).HasPrecision(14, 2);
        renewal.Property(row => row.Reason).HasMaxLength(1200);
        renewal.Property(row => row.Author).HasMaxLength(150);
        renewal.Property(row => row.Confirmation).HasMaxLength(64);
        renewal.Property(row => row.Pdf).HasColumnType("mediumblob");
        renewal.HasOne<ClimateContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        renewal.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var signing = model.Entity<ClimateRenewalSignature>().ToTable("renovacao_clima_assinatura");
        signing.HasIndex(row => row.SecretHash).IsUnique();
        signing.Property(row => row.SecretHash).HasMaxLength(64);
        signing.Property(row => row.DocumentHash).HasMaxLength(64);
        signing.Property(row => row.Signer).HasMaxLength(150);
        signing.Property(row => row.Recipient).HasMaxLength(1024);
        signing.Property(row => row.MaskedEmail).HasMaxLength(8);
        signing.Property(row => row.Consent).HasMaxLength(256);
        signing.Property(row => row.ChallengeHash).HasMaxLength(256);
        signing.Property(row => row.ExpiresOn).HasConversion(date).HasColumnType("date");
        signing.Property(row => row.ReceiptPdf).HasColumnType("mediumblob");
        signing.Property(row => row.Version).IsConcurrencyToken();
        signing.HasOne<ClimateContractRenewal>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ContractId, Id = row.RenewalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        signing.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var covered = model.Entity<ClimateContractAsset>().ToTable("contrato_clima_equipamento");
        covered.HasKey(row => new { row.ContractId, row.EquipmentId });
        covered.HasOne<ClimateContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        covered.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var routine = model.Entity<ClimateRoutine>().ToTable("rotina_clima");
        routine.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        routine.HasIndex(row => new { row.CompanyId, row.BranchId, row.EquipmentId, row.Name }).IsUnique();
        routine.Property(row => row.Name).HasMaxLength(120);
        routine.Property(row => row.Procedure).HasMaxLength(1500);
        routine.Property(row => row.NextDay).HasConversion(date).HasColumnType("date");
        routine.Property(row => row.Version).IsConcurrencyToken();
        routine.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        routine.HasOne<ClimateContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var run = model.Entity<ClimateRoutineRun>().ToTable("rotina_clima_execucao");
        run.Property(row => row.Id).ValueGeneratedNever();
        run.Property(row => row.Name).HasMaxLength(120);
        run.Property(row => row.Procedure).HasMaxLength(1500);
        run.Property(row => row.Contract).HasMaxLength(150);
        run.Property(row => row.Automatic).HasDefaultValue(false);
        run.Property(row => row.PlannedDay).HasConversion(date).HasColumnType("date");
        run.HasIndex(row => new { row.CompanyId, row.BranchId, row.RoutineId, row.PlannedDay }).IsUnique();
        run.HasOne<ClimateRoutine>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RoutineId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        run.HasOne<WorkOrder>().WithOne().HasForeignKey<ClimateRoutineRun>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var visit = model.Entity<ClimateVisit>().ToTable("visita_clima");
        visit.Property(row => row.Id).ValueGeneratedNever();
        visit.Property(row => row.Version).IsConcurrencyToken();
        visit.Property(row => row.Kind).HasMaxLength(30);
        visit.Property(row => row.Note).HasMaxLength(1000);
        visit.Property(row => row.Place).HasMaxLength(150);
        visit.Property(row => row.Room).HasMaxLength(150);
        visit.Property<string?>("ActiveOrder").HasColumnType("varchar(36)")
            .HasComputedColumnSql("CASE WHEN cancelled IS NULL THEN order_id ELSE NULL END", stored: true);
        visit.HasIndex("CompanyId", "BranchId", "ActiveOrder").IsUnique();
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.TechnicianId, row.Starts });
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<ClimateRoom>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RoomId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
