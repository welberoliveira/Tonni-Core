using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateOrderOpeningModel
{
    internal static void Configure(ModelBuilder model)
    {
        var opening = model.Entity<ClimateOrderOpening>().ToTable("abertura_ordem_clima");
        opening.HasKey(row => row.OrderId);
        opening.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        opening.Property(row => row.Submission).HasMaxLength(64);
        opening.Property(row => row.Place).HasMaxLength(150);
        opening.Property(row => row.Room).HasMaxLength(150);
        opening.Property(row => row.Category).HasMaxLength(20);
        opening.Property(row => row.Priority).HasMaxLength(20);
        opening.Property(row => row.Problem).HasMaxLength(1500);
        opening.Property(row => row.Notes).HasMaxLength(1500);
        opening.Property(row => row.CommercialDetails).HasColumnType("json");
        opening.Property(row => row.ServiceAddress).HasColumnType("json");
        opening.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opening.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opening.HasOne<ClimateRoom>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RoomId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        opening.HasOne<Account>().WithMany().HasForeignKey(row => row.OpenedBy).OnDelete(DeleteBehavior.Restrict);

        var draft = model.Entity<ClimateOrderDraft>().ToTable("rascunho_ordem_clima");
        draft.HasKey(row => new { row.CompanyId, row.BranchId, row.Id });
        draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.AuthorId, row.UpdatedAt });
        draft.Property(row => row.Title).HasMaxLength(180);
        draft.Property(row => row.FormData).HasColumnType("json");
        draft.Property(row => row.Version).IsConcurrencyToken();
        draft.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
