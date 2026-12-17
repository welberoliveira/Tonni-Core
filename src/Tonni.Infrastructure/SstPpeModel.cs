using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPpeModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var lot = model.Entity<SstPpeLot>().ToTable("epi_lote", table => table.HasCheckConstraint("epi_saldo_ck", "balance >= 0"));
        lot.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        lot.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        lot.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name, row.Approval, row.Batch }).IsUnique();
        lot.Property(row => row.Name).HasMaxLength(120);
        lot.Property(row => row.Approval).HasMaxLength(20);
        lot.Property(row => row.IsPpe).HasDefaultValue(true);
        lot.Property(row => row.Batch).HasMaxLength(60);
        lot.Property(row => row.Expiry).HasConversion(date).HasColumnType("date");
        lot.Property(row => row.Version).IsConcurrencyToken();
        lot.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var delivery = model.Entity<SstPpeDelivery>().ToTable("epi_entrega", table => table.HasCheckConstraint("epi_quantidade_ck", "quantity > 0"));
        delivery.Property(row => row.ThirdPartyName).HasMaxLength(150);
        delivery.Property(row => row.ProjectLabel).HasMaxLength(175);
        delivery.HasOne<SstProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sst_epi_entrega_projeto_fk");
        delivery.HasOne<SstThirdParty>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ThirdPartyId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("sst_epi_entrega_terceiro_fk").OnDelete(DeleteBehavior.Restrict);
        delivery.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        delivery.HasIndex(row => row.ExchangeOfId).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.DeliveredOn });
        delivery.Property(row => row.DeliveredOn).HasConversion(date).HasColumnType("date");
        delivery.Property(row => row.ReplacementOn).HasConversion(date).HasColumnType("date");
        delivery.Property(row => row.Worker).HasMaxLength(150);
        delivery.Property(row => row.Registration).HasMaxLength(150);
        delivery.Property(row => row.Establishment).HasMaxLength(150);
        delivery.Property(row => row.Author).HasMaxLength(150);
        delivery.Property(row => row.Equipment).HasMaxLength(120);
        delivery.Property(row => row.Approval).HasMaxLength(20);
        delivery.Property(row => row.IsPpe).HasDefaultValue(true);
        delivery.Property(row => row.Batch).HasMaxLength(60);
        delivery.Property(row => row.Status).HasMaxLength(30);
        delivery.Property(row => row.ReceivedBy).HasMaxLength(150);
        delivery.Property(row => row.ConfirmedBy).HasMaxLength(150);
        delivery.Property(row => row.ClosedBy).HasMaxLength(150);
        delivery.Property(row => row.CloseNote).HasMaxLength(400);
        delivery.Property(row => row.Version).IsConcurrencyToken();
        delivery.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<SstPpeLot>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LotId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<SstPpeDelivery>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExchangeOfId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<SstPpeKitIssue>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.WorkerId, Id = row.KitIssueId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sst_epi_entrega_kit_fk");

        var movement = model.Entity<SstPpeMovement>().ToTable("epi_movimento");
        movement.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id }).HasName("sst_epi_movimento_escopo");
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.LotId, row.OperationId }).IsUnique();
        movement.HasIndex(row => new { row.LotId, row.Created });
        movement.Property(row => row.Kind).HasMaxLength(30);
        movement.Property(row => row.Note).HasMaxLength(400);
        movement.Property(row => row.Author).HasMaxLength(150);
        movement.HasOne<SstPpeLot>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LotId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<SstPpeDelivery>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DeliveryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var kit = model.Entity<SstPpeKit>().ToTable("epi_kit");
        kit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        kit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        kit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        kit.Property(row => row.Name).HasMaxLength(120);
        kit.Property(row => row.Version).IsConcurrencyToken();
        kit.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<SstPpeKitItem>().ToTable("epi_kit_item", table => table.HasCheckConstraint("epi_kit_quantidade_ck", "quantity > 0"));
        item.HasKey(row => new { row.KitId, row.LotId });
        item.HasOne<SstPpeKit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.KitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<SstPpeLot>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LotId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var issue = model.Entity<SstPpeKitIssue>().ToTable("epi_kit_entrega");
        issue.Property(row => row.Id).ValueGeneratedNever();
        issue.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Id }).HasName("sst_epi_kit_entrega_escopo");
        issue.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        issue.Property(row => row.KitName).HasMaxLength(120);
        issue.HasOne<SstProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("sst_epi_kit_projeto_fk");
        issue.Property(row => row.Receiver).HasMaxLength(150);
        issue.Property(row => row.DeliveredOn).HasConversion(date).HasColumnType("date");
        issue.HasOne<SstPpeKit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.KitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        issue.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
