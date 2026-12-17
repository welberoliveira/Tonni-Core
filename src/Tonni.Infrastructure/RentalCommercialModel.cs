using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalCommercialModel
{
    internal static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> day)
    {
        var rate = model.Entity<RentalRate>().ToTable("tarifa_locacao");
        rate.Property(row => row.Id).ValueGeneratedNever();
        rate.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        rate.HasAlternateKey(row => row.Number);
        rate.Property(row => row.StartsOn).HasConversion(day).HasColumnType("date");
        rate.Property(row => row.Version).IsConcurrencyToken();
        rate.Property(row => row.CreateHash).HasMaxLength(64);
        rate.Property(row => row.Daily).HasPrecision(14, 2);
        rate.Property(row => row.Weekly).HasPrecision(14, 2);
        rate.Property(row => row.Fortnightly).HasPrecision(14, 2);
        rate.Property(row => row.Monthly).HasPrecision(14, 2);
        rate.Property(row => row.Freight).HasPrecision(14, 2);
        rate.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.StartsOn }).IsUnique();
        rate.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var quote = model.Entity<RentalQuote>().ToTable("orcamento_locacao");
        quote.Property(row => row.Id).ValueGeneratedNever();
        quote.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        quote.HasAlternateKey(row => row.Number);
        quote.Property(row => row.Starts).HasConversion(day).HasColumnType("date");
        quote.Property(row => row.Ends).HasConversion(day).HasColumnType("date");
        quote.Property(row => row.Title).HasMaxLength(150);
        quote.Property(row => row.Site).HasMaxLength(300);
        quote.Property(row => row.Notes).HasMaxLength(1000);
        quote.Property(row => row.Total).HasPrecision(14, 2);
        quote.Property(row => row.Snapshot).HasColumnType("json");
        quote.Property(row => row.State).HasMaxLength(25);
        quote.Property(row => row.Respondent).HasMaxLength(150);
        quote.Property(row => row.DecisionNote).HasMaxLength(500);
        quote.Property(row => row.Version).IsConcurrencyToken();
        quote.Property(row => row.CreateHash).HasMaxLength(64);
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.State, row.Archived, row.Number });
        quote.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        quote.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
    }
}
