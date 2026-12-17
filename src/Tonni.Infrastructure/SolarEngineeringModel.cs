using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarEngineeringModel
{
    public static void Configure(ModelBuilder model)
    {
        var item = model.Entity<SolarCatalogItem>().ToTable("item_projeto_solar");
        item.Property(row => row.Id).ValueGeneratedNever();
        item.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        item.HasAlternateKey(row => row.Number);
        item.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.Category, row.Name, row.Manufacturer, row.Model, row.Supplier }).IsUnique();
        item.Property(row => row.Category).HasMaxLength(20);
        item.Property(row => row.Name).HasMaxLength(150);
        item.Property(row => row.Manufacturer).HasMaxLength(100);
        item.Property(row => row.Model).HasMaxLength(100);
        item.Property(row => row.Supplier).HasMaxLength(150);
        item.Property(row => row.PowerWatts).HasPrecision(10, 2);
        item.Property(row => row.AreaSquareMeters).HasPrecision(8, 3);
        item.Property(row => row.ReferencePrice).HasPrecision(14, 2);
        item.Property(row => row.CreateHash).HasMaxLength(64);
        item.Property(row => row.Version).IsConcurrencyToken();

        var resource = model.Entity<SolarGenerationReference>().ToTable("fonte_geracao_solar");
        resource.Property(row => row.Id).ValueGeneratedNever();
        resource.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        resource.HasAlternateKey(row => row.Number);
        resource.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        resource.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Location });
        resource.Property(row => row.Location).HasMaxLength(150);
        resource.Property(row => row.Provider).HasMaxLength(25);
        resource.Property(row => row.SourceVersion).HasMaxLength(100);
        resource.Property(row => row.Note).HasMaxLength(500);
        resource.Property(row => row.Latitude).HasPrecision(8, 5);
        resource.Property(row => row.Longitude).HasPrecision(8, 5);
        resource.Property(row => row.Tilt).HasPrecision(5, 2);
        resource.Property(row => row.Azimuth).HasPrecision(5, 2);
        resource.Property(row => row.Loss).HasPrecision(5, 2);
        resource.Property(row => row.SpecificYield).HasPrecision(8, 2);
        resource.Property(row => row.Irradiation).HasPrecision(8, 2);
        resource.Property(row => row.ReferenceDay)
            .HasConversion(new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)))
            .HasColumnType("date");
        resource.Property(row => row.Version).IsConcurrencyToken();
        resource.Property(row => row.CreateHash).HasMaxLength(64);

        var scenario = model.Entity<SolarSizingScenario>().ToTable("dimensionamento_solar");
        scenario.Property(row => row.Id).ValueGeneratedNever();
        scenario.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        scenario.HasAlternateKey(row => row.Number);
        scenario.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        scenario.Property<string?>("SelectedOrder").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN selected = 1 THEN order_id ELSE NULL END", stored: true);
        scenario.HasIndex(nameof(SolarSizingScenario.CompanyId), nameof(SolarSizingScenario.BranchId), "SelectedOrder").IsUnique();
        scenario.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Active, row.Number });
        scenario.Property(row => row.AvailableArea).HasPrecision(10, 3);
        scenario.Property(row => row.Snapshot).HasColumnType("json");
        scenario.Property(row => row.Name).HasMaxLength(120);
        scenario.Property(row => row.Version).IsConcurrencyToken();
        scenario.Property(row => row.CreateHash).HasMaxLength(64);
        scenario.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        scenario.HasOne<SolarCatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ModuleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        scenario.HasOne<SolarGenerationReference>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ResourceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        scenario.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName("energia_solar_dimensionamento_ordem_unico");

        var layout = model.Entity<SolarLayout>().ToTable("arranjo_solar");
        layout.Property(row => row.Id).ValueGeneratedNever();
        layout.HasAlternateKey(row => row.Number);
        layout.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        layout.Property<string?>("SelectedOrder").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN selected = 1 THEN order_id ELSE NULL END", stored: true);
        layout.HasIndex(nameof(SolarLayout.CompanyId), nameof(SolarLayout.BranchId), "SelectedOrder").IsUnique();
        layout.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Active, row.Number });
        layout.Property(row => row.Snapshot).HasColumnType("json");
        layout.Property(row => row.Name).HasMaxLength(120);
        layout.Property(row => row.PlanName).HasMaxLength(160);
        layout.Property(row => row.PlanMedia).HasMaxLength(50);
        layout.Property(row => row.PlanContent).HasColumnType("mediumblob");
        layout.Property(row => row.ApprovedBy).HasMaxLength(150);
        layout.Property(row => row.Version).IsConcurrencyToken();
        layout.Property(row => row.CreateHash).HasMaxLength(64);
        layout.HasOne<SolarSizingScenario>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.SizingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        layout.HasOne<SolarCatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.InverterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var comparison = model.Entity<SolarComparison>().ToTable("comparativo_solar");
        comparison.Property(row => row.Id).ValueGeneratedNever();
        comparison.HasAlternateKey(row => row.Number);
        comparison.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        comparison.Property<string?>("SelectedOrder").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN selected = 1 THEN order_id ELSE NULL END", stored: true);
        comparison.HasIndex(nameof(SolarComparison.CompanyId), nameof(SolarComparison.BranchId), "SelectedOrder").IsUnique();
        comparison.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Active, row.Number });
        comparison.Property(row => row.Snapshot).HasColumnType("json");
        comparison.Property(row => row.Name).HasMaxLength(120);
        comparison.Property(row => row.Version).IsConcurrencyToken();
        comparison.Property(row => row.CreateHash).HasMaxLength(64);
        comparison.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        comparison.HasOne<SolarSizingScenario>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ChosenSizingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
