using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarHandoverModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var delivery = model.Entity<SolarHandover>().ToTable("entrega_tecnica_solar");
        delivery.Property(row => row.Id).ValueGeneratedNever();
        delivery.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        delivery.HasAlternateKey(row => row.Number);
        delivery.Property(row => row.Version).IsConcurrencyToken();
        delivery.Property(row => row.Day).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value))).HasColumnType("date");
        delivery.Property(row => row.Responsible).HasMaxLength(150);
        delivery.Property(row => row.Recipient).HasMaxLength(150);
        delivery.Property(row => row.Notes).HasMaxLength(1500);
        delivery.Property(row => row.Documents).HasColumnType("json");
        delivery.Property(row => row.TermSettingsJson).HasColumnType("json");
        delivery.Property(row => row.TermCode).HasMaxLength(5).UseCollation("utf8mb4_bin");
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.TermCode }).IsUnique()
            .HasDatabaseName(db.Table("entrega_solar_numero_termo_unico"));
        delivery.Property(row => row.TermShareHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        delivery.Property(row => row.TermShareSecret).HasMaxLength(512);
        delivery.Property(row => row.TermShareUntil).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value))).HasColumnType("date");
        delivery.Property(row => row.TermShareVersion).HasDefaultValue(0).IsConcurrencyToken();
        delivery.HasIndex(row => row.TermShareHash).IsUnique().HasDatabaseName(db.Table("entrega_solar_termo_link_unico"));
        delivery.Property(row => row.ProofName).HasMaxLength(160);
        delivery.Property(row => row.ProofMedia).HasMaxLength(50);
        delivery.Property(row => row.ProofContent).HasColumnType("mediumblob");
        delivery.Property(row => row.CreateHash).HasMaxLength(64);
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProjectId }).IsUnique();
        delivery.HasOne<SolarProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.RegisteredEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
