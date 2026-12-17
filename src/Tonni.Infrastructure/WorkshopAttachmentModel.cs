using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopAttachmentModel
{
    public static void Configure(ModelBuilder model, bool water = false)
    {
        var item = model.Entity<WorkshopAttachment>().ToTable(water ? "anexo_pedido" : "anexo_oficina");
        item.Property(row => row.Id).ValueGeneratedNever();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        item.HasIndex(row => new { row.CompanyId, row.BranchId, row.Archived, row.Created });
        item.Property(row => row.FileName).HasMaxLength(120);
        item.Property(row => row.MediaType).HasMaxLength(80);
        item.Property(row => row.Description).HasMaxLength(500);
        item.Property(row => row.ObjectKey).HasMaxLength(200);
        item.Property(row => row.Digest).HasMaxLength(64);
        item.Property(row => row.Version).IsConcurrencyToken();
        item.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        if (water)
        {
            item.Ignore(row => row.AppointmentId);
            item.HasOne<WaterDeliveryStop>().WithMany()
                .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.DeliveryStopId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            item.Ignore(row => row.DeliveryStopId);
            item.HasOne<ExtinguisherAppointment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AppointmentId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        item.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
