using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstCertificatesModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var entry = model.Entity<SstCertificate>().ToTable("atestado");
        entry.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.RecorderId, row.OperationId }).IsUnique();
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Status, row.StartsOn });
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.EndsOn });
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.AccidentId }).HasDatabaseName("sst_atestado_acidente_consulta");
        entry.Property(row => row.Worker).HasMaxLength(150);
        entry.Property(row => row.Registration).HasMaxLength(50);
        entry.Property(row => row.Employer).HasMaxLength(180);
        entry.Property(row => row.Establishment).HasMaxLength(150);
        entry.Property(row => row.Sector).HasMaxLength(150);
        entry.Property(row => row.OccupationalSnapshot).HasColumnType("json");
        entry.Property(row => row.Kind).HasMaxLength(80);
        entry.Property(row => row.Issuer).HasMaxLength(180);
        entry.Property(row => row.Classification).HasMaxLength(20);
        entry.Property(row => row.ClassificationGroup).HasMaxLength(120);
        entry.Property(row => row.CancellationReason).HasMaxLength(400);
        entry.Property(row => row.Status).HasMaxLength(25);
        entry.Property(row => row.StartsOn).HasConversion(date).HasColumnType("date");
        entry.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        entry.Property(row => row.IssuedOn).HasConversion(date).HasColumnType("date");
        entry.Property(row => row.Version).IsConcurrencyToken();
        entry.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<SstEncounter>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EncounterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<SstAccident>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, Id = row.AccidentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, row.Id })
            .HasConstraintName("sst_atestado_acidente_fk").OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<SstCertificateFile>().ToTable("atestado_arquivo");
        file.HasIndex(row => new { row.CompanyId, row.BranchId, row.CertificateId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.MediaType).HasMaxLength(40);
        file.Property(row => row.ObjectKey).HasMaxLength(180);
        file.Property(row => row.Author).HasMaxLength(150);
        file.HasOne<SstCertificate>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CertificateId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
