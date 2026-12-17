using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarSalesModel
{
    public static void Configure(ModelBuilder model)
    {
        var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue),
            value => DateOnly.FromDateTime(value));
        var unit = model.Entity<SolarConsumer>().ToTable("unidade_consumidora_solar");
        unit.Property(row => row.Id).ValueGeneratedNever();
        unit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        unit.Property(row => row.Site).HasMaxLength(300);
        unit.Property(row => row.City).HasMaxLength(100);
        unit.Property(row => row.State).HasMaxLength(2);
        unit.Property(row => row.ConsumerClass).HasMaxLength(50);
        unit.HasOne<CatalogItem>().WithOne().HasForeignKey<SolarConsumer>(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey<CatalogItem>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        unit.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var premise = model.Entity<SolarPremise>().ToTable("premissa_solar");
        premise.Property(row => row.Id).ValueGeneratedNever();
        premise.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        premise.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Id });
        premise.HasAlternateKey(row => row.Number);
        premise.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        premise.HasIndex(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Active, row.Updated });
        premise.Property(row => row.Name).HasMaxLength(120);
        premise.Property(row => row.MonthlyUsage).HasPrecision(12, 3);
        premise.Property(row => row.Tariff).HasPrecision(10, 5);
        premise.Property(row => row.TargetPercent).HasPrecision(5, 2);
        premise.Property(row => row.ReferenceFrom).HasConversion(day).HasColumnType("date");
        premise.Property(row => row.ReferenceUntil).HasConversion(day).HasColumnType("date");
        premise.Property(row => row.TariffDay).HasConversion(day).HasColumnType("date");
        premise.Property(row => row.Version).IsConcurrencyToken();
        premise.Property(row => row.CreateHash).HasMaxLength(64);
        premise.HasOne<SolarConsumer>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.UnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var bill = model.Entity<SolarReferenceBill>().ToTable("conta_referencia_solar");
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.UnitId, row.PremiseId, row.Uploaded });
        bill.Property(row => row.Name).HasMaxLength(160);
        bill.Property(row => row.MediaType).HasMaxLength(60);
        bill.Property(row => row.Content).HasColumnType("mediumblob");
        bill.HasOne<SolarConsumer>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.UnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<SolarPremise>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.UnitId, Id = row.PremiseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var opportunity = model.Entity<SolarOpportunity>().ToTable("oportunidade_solar");
        opportunity.Property(row => row.Id).ValueGeneratedNever();
        opportunity.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        opportunity.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Id });
        opportunity.HasAlternateKey(row => row.Number);
        opportunity.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        opportunity.HasIndex(row => new { row.CompanyId, row.BranchId, row.State, row.FollowUp });
        opportunity.HasIndex(row => new { row.CompanyId, row.BranchId, row.ResponsibleId, row.Number });
        opportunity.Property(row => row.Title).HasMaxLength(150);
        opportunity.Property(row => row.Origin).HasMaxLength(80);
        opportunity.Property(row => row.Contact).HasMaxLength(160);
        opportunity.Property(row => row.Need).HasMaxLength(1500);
        opportunity.Property(row => row.FollowUp)
            .HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        opportunity.Property(row => row.Estimate).HasPrecision(14, 2);
        opportunity.Property(row => row.State).HasMaxLength(25);
        opportunity.Property(row => row.BeforeLoss).HasMaxLength(25);
        opportunity.Property(row => row.CreateHash).HasMaxLength(64);
        opportunity.Property(row => row.Version).IsConcurrencyToken();
        opportunity.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        opportunity.HasOne<SolarConsumer>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.UnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var events = model.Entity<SolarOpportunityEvent>().ToTable("oportunidade_solar_evento");
        events.HasIndex(row => new { row.CompanyId, row.BranchId, row.OpportunityId, row.Created });
        events.Property(row => row.State).HasMaxLength(25);
        events.Property(row => row.Note).HasMaxLength(400);
        events.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        events.HasOne<SolarOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var intake = model.Entity<SolarOrderIntake>().ToTable("ordem_origem_solar");
        intake.HasKey(row => row.OrderId);
        intake.Property(row => row.Snapshot).HasColumnType("json");
        intake.HasIndex(row => new { row.CompanyId, row.BranchId, row.OpportunityId }).IsUnique();
        intake.HasOne<WorkOrder>().WithOne().HasForeignKey<SolarOrderIntake>(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey<WorkOrder>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        intake.HasOne<SolarOpportunity>().WithOne().HasForeignKey<SolarOrderIntake>(row => new { row.CompanyId, row.BranchId, row.UnitId, Id = row.OpportunityId })
            .HasPrincipalKey<SolarOpportunity>(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        intake.HasOne<SolarPremise>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.UnitId, Id = row.PremiseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.UnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
