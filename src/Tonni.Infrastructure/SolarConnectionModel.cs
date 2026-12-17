using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarConnectionModel
{
    internal static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), time => DateOnly.FromDateTime(time));
        var connection = model.Entity<SolarConnection>().ToTable("homologacao_solar");
        connection.Property(row => row.Id).ValueGeneratedNever();
        connection.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        connection.Property(row => row.Version).IsConcurrencyToken();
        connection.Property(row => row.Distributor).HasMaxLength(150);
        connection.Property(row => row.Protocol).HasMaxLength(100);
        connection.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        connection.Property(row => row.Notes).HasMaxLength(1500);
        connection.Property(row => row.Status).HasMaxLength(30);
        connection.Property(row => row.FileName).HasMaxLength(160);
        connection.Property(row => row.FileMedia).HasMaxLength(50);
        connection.Property(row => row.FileContent).HasColumnType("mediumblob");
        connection.Property(row => row.CreateHash).HasMaxLength(64);
        connection.HasAlternateKey(row => row.Number);
        connection.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        connection.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProjectId }).IsUnique();
        connection.HasOne<SolarProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        connection.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.RegisteredEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var entry = model.Entity<SolarConnectionEntry>().ToTable("homologacao_solar_historico");
        entry.Property(row => row.Id).ValueGeneratedNever();
        entry.Property(row => row.Action).HasMaxLength(25);
        entry.Property(row => row.Protocol).HasMaxLength(100);
        entry.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        entry.Property(row => row.Notes).HasMaxLength(1500);
        entry.Property(row => row.Author).HasMaxLength(150);
        entry.Property(row => row.FileName).HasMaxLength(160);
        entry.Property(row => row.FileMedia).HasMaxLength(50);
        entry.Property(row => row.FileContent).HasColumnType("mediumblob");
        entry.Property(row => row.Documents).HasColumnType("json");
        entry.Property(row => row.RequestHash).HasMaxLength(64);
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.ConnectionId, row.Version }).IsUnique();
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.Protocol });
        entry.HasOne<SolarConnection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ConnectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
