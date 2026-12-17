using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class TeamAccessModelMapping
{
    internal static void Configure(ModelBuilder model, bool climate)
    {
        var access = model.Entity<TeamAccessModel>().ToTable(climate ? "modelo_acesso_clima" : "modelo_acesso");
        access.Property(row => row.Id).ValueGeneratedNever();
        access.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        access.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        access.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        access.Property(row => row.Name).HasMaxLength(120);
        access.Property(row => row.Description).HasMaxLength(500);
        access.Property(row => row.Role).HasMaxLength(20);
        access.Property(row => row.Version).IsConcurrencyToken();
        access.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var application = model.Entity<TeamInvitationModel>().ToTable(climate ? "convite_modelo_acesso_clima" : "convite_modelo_acesso");
        application.HasKey(row => row.InvitationId);
        application.Property(row => row.InvitationId).ValueGeneratedNever();
        application.Property(row => row.Name).HasMaxLength(120);
        application.HasOne<Invitation>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.InvitationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        application.HasOne<TeamAccessModel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ModelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
