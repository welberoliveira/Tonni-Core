using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstEncountersModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var encounter = model.Entity<SstEncounter>().ToTable("atendimento_clinico");
        encounter.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        encounter.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        encounter.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        encounter.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Status });
        encounter.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Day });
        encounter.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Day });
        encounter.Property(row => row.Worker).HasMaxLength(150);
        encounter.Property(row => row.Registration).HasMaxLength(50);
        encounter.Property(row => row.Employer).HasMaxLength(180);
        encounter.Property(row => row.Establishment).HasMaxLength(150);
        encounter.Property(row => row.Title).HasMaxLength(150);
        encounter.Property(row => row.Professional).HasMaxLength(150);
        encounter.Property(row => row.Credential).HasMaxLength(80);
        encounter.Property(row => row.Note).HasColumnType("text");
        encounter.Property(row => row.Status).HasMaxLength(25);
        encounter.Property(row => row.Labels).HasMaxLength(250);
        encounter.Property(row => row.CancellationReason).HasMaxLength(400);
        encounter.Property(row => row.ExamType).HasMaxLength(300);
        encounter.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        encounter.Property(row => row.ExamDay).HasConversion(date).HasColumnType("date");
        encounter.Property(row => row.Version).IsConcurrencyToken();
        encounter.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        encounter.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        encounter.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        encounter.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        encounter.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<SstEncounterFile>().ToTable("atendimento_clinico_arquivo");
        file.HasIndex(row => new { row.EncounterId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.MediaType).HasMaxLength(40);
        file.Property(row => row.ObjectKey).HasMaxLength(180);
        file.Property(row => row.Author).HasMaxLength(150);
        file.HasOne<SstEncounter>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EncounterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var bill = model.Entity<SstEncounterBill>().ToTable("atendimento_clinico_cobranca");
        bill.HasKey(row => row.EncounterId);
        bill.HasIndex(row => row.ReceivableId).IsUnique();
        bill.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        bill.HasOne<SstEncounter>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EncounterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        bill.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
