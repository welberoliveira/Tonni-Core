using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterDocumentBrandModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var revision = model.Entity<WaterDocumentBrandRevision>().ToTable("marca_documento_revisao", table =>
            table.HasCheckConstraint(db.Table("marca_doc_versao_valida"), "version > 0"));
        revision.HasKey(row => new { row.CompanyId, row.Version });
        revision.Property(row => row.Logo).HasColumnType("mediumblob");
        revision.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        revision.HasQueryFilter(row => row.CompanyId == db.CompanyId);

        model.Entity<WorkOrder>().Property(row => row.WaterScheduledAt);
        Link<WorkOrder>("ordem");
        Link<WaterCounterSale>("balcao_venda");
        Link<WorkshopReceiptPayment>("conta_receber_baixa");
        Link<WorkshopCashClosing>("caixa_fechamento");
        Link<WaterRouteSettlement>("rota_entrega_fechamento");
        Link<WaterSupplyContract>("contrato_fornecimento");
        Link<WaterVesselLoan>("vasilhame_comodato");

        void Link<T>(string table) where T : class, IWaterBrandDocument
        {
            var document = model.Entity<T>();
            document.Property(row => row.WaterBrandVersion);
            document.HasOne<WaterDocumentBrandRevision>().WithMany()
                .HasForeignKey(row => new { row.CompanyId, row.WaterBrandVersion })
                .HasConstraintName(db.Table(table + "_marca_doc_fk")).OnDelete(DeleteBehavior.Restrict);
        }
    }
}
