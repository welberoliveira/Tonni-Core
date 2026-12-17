using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestEquipmentModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var equipment = model.Entity<PestEquipment>().ToTable("manejo_equipamento");
        equipment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        equipment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        equipment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Identification }).IsUnique();
        equipment.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        equipment.Property(row => row.Identification).HasMaxLength(120);
        equipment.Property(row => row.Kind).HasMaxLength(25);
        equipment.Property(row => row.Notes).HasMaxLength(1500);
        equipment.Property(row => row.NextReview).HasConversion(date).HasColumnType("date");
        equipment.Property(row => row.Version).IsConcurrencyToken();
        equipment.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);

        var review = model.Entity<PestEquipmentReview>().ToTable("manejo_equipamento_revisao");
        review.HasIndex(row => new { row.CompanyId, row.BranchId, row.EquipmentId, row.ReviewedOn });
        review.Property(row => row.ReviewedOn).HasConversion(date).HasColumnType("date");
        review.Property(row => row.NextReview).HasConversion(date).HasColumnType("date");
        review.Property(row => row.Actor).HasMaxLength(150);
        review.Property(row => row.Notes).HasMaxLength(800);
        review.HasOne<PestEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        review.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var use = model.Entity<PestEquipmentUse>().ToTable("manejo_equipamento_uso");
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.EquipmentId, row.ReturnedAt });
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.IssuedAt });
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReturnOperationId }).IsUnique();
        use.Property(row => row.Equipment).HasMaxLength(120);
        use.Property(row => row.Kind).HasMaxLength(25);
        use.Property(row => row.Technician).HasMaxLength(150);
        use.Property(row => row.Issuer).HasMaxLength(150);
        use.Property(row => row.ReturnedBy).HasMaxLength(150);
        use.Property(row => row.ReturnNotes).HasMaxLength(800);
        use.HasOne<PestEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<Account>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<Account>().WithMany().HasForeignKey(row => row.IssuerId).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<Account>().WithMany().HasForeignKey(row => row.ReturnedById).OnDelete(DeleteBehavior.Restrict);
    }
}
