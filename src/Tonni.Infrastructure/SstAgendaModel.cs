using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstAgendaModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var activity = model.Entity<SstAgendaActivity>().ToTable("agenda_atividade");
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        activity.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        activity.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        activity.Property(row => row.Kind).HasMaxLength(35);
        activity.Property(row => row.Title).HasMaxLength(150);
        activity.Property(row => row.Note).HasMaxLength(1200);
        activity.Property(row => row.Responsible).HasMaxLength(150);
        activity.Property(row => row.Worker).HasMaxLength(150);
        activity.Property(row => row.Status).HasMaxLength(20);
        activity.Property(row => row.ClosedBy).HasMaxLength(150);
        activity.Property(row => row.CloseNote).HasMaxLength(400);
        activity.Property(row => row.Version).IsConcurrencyToken();
        activity.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        activity.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        activity.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var dismissal = model.Entity<SstObligationDismissal>().ToTable("agenda_obrigacao_ignorada",
            table => table.HasCheckConstraint("agenda_origem_ck", "source IN ('agenda','acoes','treinamentos','pgr','epis')"));
        dismissal.HasKey(row => new { row.CompanyId, row.BranchId, row.Source, row.SourceId, row.DueOn });
        dismissal.Property(row => row.Source).HasMaxLength(25);
        dismissal.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        dismissal.Property(row => row.Reason).HasMaxLength(400);
        dismissal.Property(row => row.Author).HasMaxLength(150);
        dismissal.Property(row => row.Version).IsConcurrencyToken();
        dismissal.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
