using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecuritySubscriptionModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var terms = model.Entity<SecuritySubscriptionTerms>().ToTable("assinatura_condicoes");
        terms.HasKey(row => row.CompanyId);
        terms.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
        terms.Property(row => row.TrialStartsOn).HasConversion(date).HasColumnType("date");
        terms.Property(row => row.TrialEndsOn).HasConversion(date).HasColumnType("date");
        terms.Property(row => row.Name).HasMaxLength(100);
        terms.Property(row => row.MonthlyPrice).HasPrecision(12, 2);
        terms.Property(row => row.MonthlyExtraPrice).HasPrecision(12, 2);
        terms.Property(row => row.AnnualPrice).HasPrecision(12, 2);
        terms.Property(row => row.AnnualExtraPrice).HasPrecision(12, 2);
        terms.Property(row => row.UpdatedBy).HasMaxLength(100);
        terms.Property(row => row.Version).IsConcurrencyToken();
        terms.HasQueryFilter(row => row.CompanyId == db.CompanyId);

        var request = model.Entity<SecuritySubscriptionRequest>().ToTable("assinatura_solicitacao");
        request.HasOne<SecuritySubscriptionTerms>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
        request.HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.OperationId }).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.Status, row.StartsOn });
        request.Property(row => row.Number).HasColumnType("smallint unsigned");
        request.Property(row => row.Name).HasMaxLength(100);
        request.Property(row => row.Period).HasMaxLength(10);
        request.Property(row => row.Amount).HasPrecision(12, 2);
        request.Property(row => row.Status).HasMaxLength(12);
        request.Property(row => row.ReviewedBy).HasMaxLength(100);
        request.Property(row => row.ReviewReason).HasMaxLength(300);
        request.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        request.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        request.Property(row => row.Version).IsConcurrencyToken();
        request.HasQueryFilter(row => row.CompanyId == db.CompanyId);
    }
}
