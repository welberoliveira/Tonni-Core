using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstRelationshipsModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var person = model.Entity<SstProfessional>().ToTable("profissional");
        person.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        person.HasIndex(item => new { item.CompanyId, item.BranchId, item.OperationId }).IsUnique();
        person.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        person.HasIndex(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Name });
        person.Property(item => item.Name).HasMaxLength(150);
        person.Property(item => item.Category).HasMaxLength(30);
        person.Property(item => item.Credential).HasMaxLength(80);
        person.Property(item => item.Scope).HasMaxLength(400);
        person.Property(item => item.ExpiresOn).HasConversion(date).HasColumnType("date");
        person.Property(item => item.Version).IsConcurrencyToken();
        person.HasOne<Branch>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.BranchId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        person.HasOne<ClientUnit>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ClientUnitId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var states = model.Entity<SstInstructorState>().ToTable("instrutor_uf");
        states.HasKey(row => new { row.ProfessionalId, row.StateCode });
        states.Property(row => row.StateCode).HasMaxLength(2).IsFixedLength();
        states.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var courses = model.Entity<SstInstructorCourse>().ToTable("instrutor_modelo");
        courses.HasKey(row => new { row.ProfessionalId, row.CourseId });
        courses.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        courses.HasOne<SstTrainingCourse>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.CourseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var project = model.Entity<SstProject>().ToTable("contrato_projeto", table => table.HasCheckConstraint("sst_contrato_vigencia_ck",
            "(starts_on IS NULL OR ends_on IS NULL OR starts_on <= ends_on) AND (monthly_fee IS NULL OR monthly_fee >= 0)"));
        project.HasAlternateKey(item => new { item.CompanyId, item.BranchId, item.Id });
        project.HasIndex(item => new { item.CompanyId, item.BranchId, item.OperationId }).IsUnique();
        project.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        project.HasIndex(item => new { item.CompanyId, item.BranchId, item.Status, item.EndsOn });
        project.Property(item => item.Name).HasMaxLength(150);
        project.Property(item => item.Services).HasMaxLength(2000);
        project.Property(item => item.Responsible).HasMaxLength(150);
        project.Property(item => item.Status).HasMaxLength(24);
        project.Property(item => item.NegotiationStage).HasMaxLength(24);
        project.Property(item => item.FollowUpOn).HasConversion(date).HasColumnType("date");
        project.Property(item => item.StartsOn).HasConversion(date).HasColumnType("date");
        project.Property(item => item.EndsOn).HasConversion(date).HasColumnType("date");
        project.Property(item => item.MonthlyFee).HasPrecision(12, 2);
        project.Property(item => item.Version).IsConcurrencyToken();
        project.HasOne<ClientUnit>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ClientUnitId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        project.HasOne<SstEstablishment>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.EstablishmentId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        project.HasOne<SstProfessional>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ProfessionalId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<SstProjectFile>().ToTable("contrato_projeto_arquivo");
        file.HasIndex(item => new { item.ProjectId, item.OperationId, item.Photo }).HasDatabaseName("sst_contrato_arquivo_operacao_tipo").IsUnique();
        file.Property(item => item.Name).HasMaxLength(120);
        file.Property(item => item.MediaType).HasMaxLength(40).HasDefaultValue("application/pdf");
        file.Property(item => item.ObjectKey).HasMaxLength(180);
        file.Property(item => item.Author).HasMaxLength(150);
        file.HasOne<SstProject>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ProjectId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var negotiation = model.Entity<SstProjectNegotiation>().ToTable("contrato_negociacao");
        negotiation.HasIndex(item => new { item.ProjectId, item.OperationId }).IsUnique();
        negotiation.HasIndex(item => new { item.CompanyId, item.BranchId, item.ProjectId, item.ProposalVersion }).IsUnique();
        negotiation.Property(item => item.Stage).HasMaxLength(24);
        negotiation.Property(item => item.Channel).HasMaxLength(30);
        negotiation.Property(item => item.Notes).HasMaxLength(800);
        negotiation.Property(item => item.Author).HasMaxLength(150);
        negotiation.Property(item => item.AcceptedTerms).HasColumnType("text");
        negotiation.Property(item => item.FollowUpOn).HasConversion(date).HasColumnType("date");
        negotiation.HasOne<SstProject>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ProjectId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var instructor = model.Entity<SstTrainingInstructor>().ToTable("treinamento_instrutor");
        instructor.HasKey(item => item.TrainingId);
        instructor.HasOne<SstTraining>().WithOne().HasForeignKey<SstTrainingInstructor>(item => new { item.CompanyId, item.BranchId, Id = item.TrainingId })
            .HasPrincipalKey<SstTraining>(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        instructor.HasOne<SstProfessional>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ProfessionalId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);

        var grant = model.Entity<SstClinicalGrant>().ToTable("autorizacao_clinica");
        grant.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        grant.HasIndex(item => new { item.CompanyId, item.BranchId, item.AccountId }).IsUnique();
        grant.HasIndex(item => new { item.CompanyId, item.BranchId, item.OperationId }).IsUnique();
        grant.HasIndex(item => new { item.CompanyId, item.BranchId, item.ProfessionalId, item.ExpiresOn });
        grant.Property(item => item.Professional).HasMaxLength(150);
        grant.Property(item => item.Credential).HasMaxLength(80);
        grant.Property(item => item.Scope).HasMaxLength(400);
        grant.Property(item => item.Validator).HasMaxLength(150);
        grant.Property(item => item.ExpiresOn).HasConversion(date).HasColumnType("date");
        grant.Property(item => item.Version).IsConcurrencyToken();
        grant.HasOne<Membership>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.AccountId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.AccountId }).OnDelete(DeleteBehavior.Restrict);
        grant.HasOne<SstProfessional>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, Id = item.ProfessionalId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
