using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityVisitModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var template = model.Entity<SecurityChecklist>();
        template.ToTable("checklist_modelo").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        template.HasIndex(item => new { item.CompanyId, item.BranchId, item.SystemKind, item.Name }).IsUnique();
        template.Property(item => item.Name).HasMaxLength(150);
        template.Property(item => item.SystemKind).HasMaxLength(40);
        template.Property(item => item.Version).IsConcurrencyToken();

        var revision = model.Entity<SecurityChecklistRevision>();
        revision.ToTable("checklist_revisao").HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        revision.HasIndex(item => new { item.CompanyId, item.BranchId, item.ChecklistId, item.Revision }).IsUnique();
        revision.Property(item => item.Name).HasMaxLength(150);
        revision.Property(item => item.Questions).HasColumnType("json");
        revision.Property(item => item.Definition).HasColumnType("json");
        revision.HasOne<SecurityChecklist>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ChecklistId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(item => item.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var plan = model.Entity<SecurityMaintenancePlan>();
        plan.ToTable("plano_preventivo", table => table.HasCheckConstraint(db.Table("plano_periodicidade_valida"), "months IN (1,3,12) AND duration BETWEEN 15 AND 480"));
        plan.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        plan.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.NextDate });
        plan.Property(item => item.Name).HasMaxLength(150);
        var calendarDate = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        plan.Property(item => item.NextDate).HasConversion(calendarDate).HasColumnType("date");
        plan.Property(item => item.StartTime).HasConversion(time => time.ToTimeSpan(), value => TimeOnly.FromTimeSpan(value)).HasColumnType("time");
        plan.Property(item => item.Version).IsConcurrencyToken();
        plan.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<InstalledSecurityAsset>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.AssetId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.Id })
            .HasConstraintName(db.Table("plano_preventivo_equipamento_fk")).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<SecurityChecklist>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ChecklistId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<Account>().WithMany().HasForeignKey(item => item.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var visit = model.Entity<SecurityVisit>();
        visit.ToTable("visita_agendada", table =>
        {
            table.HasCheckConstraint(db.Table("visita_periodo_valido"), "ends > starts");
            table.HasCheckConstraint(db.Table("visita_agendada_equipamento_ck"), "asset_id IS NULL OR system_id IS NOT NULL");
        });
        visit.HasIndex(item => new { item.CompanyId, item.BranchId, item.TechnicianId, item.Starts });
        visit.HasIndex(item => new { item.CompanyId, item.BranchId, item.PlanId, item.PlanDate }).IsUnique();
        visit.HasIndex(item => new { item.CompanyId, item.BranchId, item.OrderId }).IsUnique();
        visit.Property(item => item.PlanDate).HasConversion(calendarDate).HasColumnType("date");
        visit.Property(item => item.Kind).HasMaxLength(26);
        visit.Property(item => item.Note).HasMaxLength(2000);
        visit.Property(item => item.Version).IsConcurrencyToken();
        visit.HasOne<SecuritySite>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<InstalledSecurityAsset>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.AssetId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.SiteId, item.SystemId, item.Id })
            .HasConstraintName(db.Table("visita_agendada_equipamento_fk")).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<SecurityChecklistRevision>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ChecklistRevisionId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<SecurityMaintenancePlan>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.PlanId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<WorkOrder>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.OrderId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(item => item.TechnicianId)
            .HasConstraintName(db.Table("visita_tecnico_fk")).OnDelete(DeleteBehavior.Restrict);
    }
}
