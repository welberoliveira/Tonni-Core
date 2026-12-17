using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClientDirectoryModel
{
    public static void Configure(ModelBuilder model, bool sst, bool addressComplement)
    {
        var contact = Entry(model.Entity<ClientContact>(), "cliente_contato");
        contact.Property(item => item.JobTitle).HasMaxLength(100);
        contact.Property(item => item.Email).HasMaxLength(254);
        contact.Property(item => item.Phone).HasMaxLength(30);
        contact.Property(item => item.PreferredChannel).HasMaxLength(12);
        if (sst)
        {
            contact.Property(item => item.ContactType).HasMaxLength(12);
            contact.Property(item => item.Tags).HasMaxLength(300);
            contact.Property(item => item.Favorite).HasDefaultValue(false);
        }
        else
        {
            contact.Ignore(item => item.ContactType);
            contact.Ignore(item => item.Tags);
            contact.Ignore(item => item.Favorite);
            contact.Ignore(item => item.RegisteredAt);
        }

        var address = Entry(model.Entity<ClientAddress>(), "cliente_endereco");
        address.Property(item => item.PostalCode).HasMaxLength(9);
        address.Property(item => item.Street).HasMaxLength(150);
        address.Property(item => item.Number).HasMaxLength(20);
        if (addressComplement) address.Property(item => item.Complement).HasMaxLength(100);
        else address.Ignore(item => item.Complement);
        address.Property(item => item.District).HasMaxLength(100);
        address.Property(item => item.City).HasMaxLength(100);
        address.Property(item => item.State).HasMaxLength(2);
    }

    private static EntityTypeBuilder<T> Entry<T>(EntityTypeBuilder<T> model, string table) where T : class, IClientDirectoryEntry
    {
        model.ToTable(table);
        model.HasIndex(item => new { item.CompanyId, item.BranchId, item.ClientUnitId, item.Active, item.Name });
        model.Property(item => item.Name).HasMaxLength(150);
        model.Property(item => item.Version).IsConcurrencyToken();
        model.HasOne<ClientUnit>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.ClientUnitId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        return model;
    }
}
