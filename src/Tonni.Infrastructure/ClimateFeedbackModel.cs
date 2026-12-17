using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateFeedbackModel
{
    public static void Configure(ModelBuilder model)
    {
        var settings = model.Entity<ClimateFeedbackSettings>().ToTable("avaliacao_clima_config");
        settings.HasKey(row => new { row.CompanyId, row.BranchId });
        settings.Property(row => row.Version).IsConcurrencyToken();

        var window = model.Entity<ClimateFeedbackWindow>().ToTable("avaliacao_clima_limite");
        window.HasKey(row => new { row.CompanyId, row.ClientId });
        window.HasOne<Client>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ClientId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var invitation = model.Entity<ClimateFeedbackInvitation>().ToTable("avaliacao_clima");
        invitation.Property(row => row.Id).ValueGeneratedNever();
        invitation.Property(row => row.SecretHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        invitation.Property(row => row.Comment).HasMaxLength(1000);
        invitation.Property(row => row.EmailStatus).HasMaxLength(24);
        invitation.Property(row => row.WhatsAppStatus).HasMaxLength(24);
        invitation.HasIndex(row => row.SecretHash).IsUnique();
        invitation.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        invitation.HasIndex(row => new { row.EmailJobId });
        invitation.HasIndex(row => new { row.WhatsAppJobId });
        invitation.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        invitation.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        invitation.HasOne<Client>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.ClientId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        invitation.ToTable(table => table.HasCheckConstraint("climatizacao_avaliacao_nota", "rating BETWEEN 1 AND 5"));
    }
}
