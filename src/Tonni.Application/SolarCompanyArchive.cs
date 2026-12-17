using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;
using static Tonni.Infrastructure.SpreadsheetExport;

namespace Tonni.Application;

internal sealed record SolarExportUnit(Guid Id, string Name, string City, bool Headquarters, bool Active);

internal sealed class SolarCompanyArchive(TonniDb db, Guid company, SolarExportUnit[] units)
{
    private const int RowsPerSheet = 25_000;
    private const int MaximumSourceBytes = 192 * 1024 * 1024;
    private long sourceBytes;
    private int supplemental;
    private readonly List<object?[]> files = [];
    private readonly List<string> inventory = [];
    private readonly Guid[] unitIds = units.Select(row => row.Id).ToArray();

    public async Task<byte[]> BuildAsync(CancellationToken ct)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            await DirectoryAsync(zip, ct);
            await CommercialAsync(zip, ct);
            await SheetAsync(zip, "faturas-da-assinatura", "Faturas da assinatura", "Identificador|Número|Plano|Valor|Emissão|Vencimento|Pagamento|Referência|Início|Fim exclusivo|Fatura cancelada|Assinatura cancelada|Acesso encerrado|Módulos da fatura|Fatura de origem da troca|Cálculo da troca|Substituída em|Identificador Pix|Recebido via Pix em|Conferência Pix",
                db.SolarPlanInvoices.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company).OrderBy(row => row.Number)
                    .Select(row => new object?[] { row.Id, row.Number, row.PlanName, row.Amount, row.RequestedAt, row.DueOn, row.PaidOn, row.PaymentReference,
                        row.StartsOn, row.EndsBefore, row.CancelledAt, row.RenewalCancelledAt, row.AccessEndedAt, row.Modules,
                        row.UpgradeFromId, row.UpgradeTerms, row.ReplacedAt, row.PixTransactionId, row.PixReceivedAt, row.PixReview }), ct);
            await SheetAsync(zip, "cupons-da-assinatura", "Cupons da assinatura", "Identificador|Campanha|Módulos|Resgate|Fim exclusivo|Acesso encerrado",
                db.SolarCouponRedemptions.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company).OrderBy(row => row.RedeemedAt)
                    .Select(row => new object?[] { row.Id, row.Campaign, row.Modules, row.RedeemedAt, row.EndsBefore, row.AccessEndedAt }), ct);
            await EngineeringAsync(zip, ct);
            await DocumentsAsync(zip, ct);
            Sheet(zip, "arquivos", "Arquivos", "Registro|Filial|Tipo|Nome original|Arquivo no ZIP", files);
            var text = "Exportação da empresa · Tonni Energia Solar\n\n"
                + "As planilhas se relacionam pelos identificadores de registro e filial. "
                + "Os horários nas planilhas usam UTC. A planilha Arquivos indica a origem de cada anexo.\n"
                + "As cópias de proposta são renderizadas a partir de cada revisão salva. "
                + "Os arquivos de documentos, comprovantes e assinaturas são os registrados no sistema.\n"
                + "A exportação inclui matriz, filiais ativas e arquivadas e os dados de negócio listados abaixo.\n\n"
                + string.Join("\n", inventory);
            Add(zip, "Leia-me.txt", Encoding.UTF8.GetBytes(text));
        }
        if (output.Length > SolarCompanyExports.MaximumArchiveBytes) throw Limit();
        return output.ToArray();
    }

    private IQueryable<TEntity> Scoped<TEntity>(IQueryable<TEntity> rows) where TEntity : class, IBranchRecord =>
        rows.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == company && unitIds.Contains(row.BranchId));

    private async Task DirectoryAsync(ZipArchive zip, CancellationToken ct)
    {
        var business = await db.Companies.IgnoreQueryFilters().AsNoTracking().Where(row => row.Id == company)
            .Select(row => new object?[] { row.Id, row.Name, row.TaxId }).SingleAsync(ct);
        Sheet(zip, "empresa", "Empresa", "Identificador|Razão social|CPF ou CNPJ", [business]);
        Sheet(zip, "unidades", "Unidades", "Identificador|Nome|Cidade|É matriz|Ativa",
            units.Select(row => new object?[] { row.Id, row.Name, row.City, row.Headquarters, row.Active }));
        await SheetAsync(zip, "clientes", "Clientes", "Identificador|Nome|CPF ou CNPJ",
            db.Clients.AsNoTracking().Where(row => row.CompanyId == company).OrderBy(row => row.Id)
                .Select(row => new object?[] { row.Id, row.Name, row.TaxId }), ct);
        await SheetAsync(zip, "clientes-por-filial", "Clientes por filial", "Identificador|Filial|Cliente|Endereço|Contato|E-mail|Ativo",
            Scoped(db.ClientUnits).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ClientId,
                row.Address, row.Contact, row.Email, row.Active }), ct);
        await SheetAsync(zip, "contatos", "Contatos", "Identificador|Filial|Cadastro na filial|Nome|Cargo|E-mail|Telefone|Canal|Ativo",
            Scoped(db.ClientContacts).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ClientUnitId,
                row.Name, row.JobTitle, row.Email, row.Phone, row.PreferredChannel, row.Active }), ct);
        await SheetAsync(zip, "enderecos", "Endereços", "Identificador|Filial|Cadastro na filial|Nome|CEP|Rua|Número|Complemento|Bairro|Cidade|UF|Ativo",
            Scoped(db.ClientAddresses).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ClientUnitId,
                row.Name, row.PostalCode, row.Street, row.Number, row.Complement, row.District, row.City, row.State, row.Active }), ct);
        var team = await (from member in Scoped(db.Memberships)
            join user in db.Accounts.IgnoreQueryFilters().AsNoTracking() on member.AccountId equals user.Id
            orderby user.Id, member.BranchId
            select new { user.Id, user.Name, user.Email, AccountActive = user.Active, member.BranchId, member.Role, member.Permissions, member.Active })
            .Take(RowsPerSheet + 1).ToArrayAsync(ct);
        Sheet(zip, "usuarios", "Usuários", "Identificador|Nome|E-mail|Conta ativa|Filial|Perfil|Permissões|Vínculo ativo",
            team.Select(row => new object?[] { row.Id, row.Name, row.Email, row.AccountActive, row.BranchId, row.Role, string.Join(", ", row.Permissions), row.Active }));
    }

    private async Task CommercialAsync(ZipArchive zip, CancellationToken ct)
    {
        await SheetAsync(zip, "unidades-consumidoras", "Unidades consumidoras", "Identificador|Filial|Cadastro na filial|Local|Cidade|UF|Classe",
            Scoped(db.SolarConsumers).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ClientUnitId,
                row.Site, row.City, row.State, row.ConsumerClass }), ct);
        await SheetAsync(zip, "premissas", "Premissas", "Identificador|Filial|Unidade consumidora|Número|Nome|Consumo mensal|Tarifa|Período de|Período até|Data da tarifa|Meta %|Confirmação|Ativa",
            Scoped(db.SolarPremises).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.UnitId, row.Number,
                row.Name, row.MonthlyUsage, row.Tariff, row.ReferenceFrom, row.ReferenceUntil, row.TariffDay, row.TargetPercent, row.Confirmed, row.Active }), ct);
        await SheetAsync(zip, "oportunidades", "Oportunidades", "Identificador|Filial|Unidade consumidora|Número|Título|Origem|Contato|Necessidade|Retorno|Estimativa|Etapa|Responsável|Campanha|Criada em",
            Scoped(db.SolarOpportunities).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.UnitId, row.Number,
                row.Title, row.Origin, row.Contact, row.Need, row.FollowUp, row.Estimate, row.State, row.ResponsibleId, row.CampaignRevisionId, row.Created }), ct);
        await SheetAsync(zip, "historico-oportunidades", "Histórico de oportunidades", "Identificador|Filial|Oportunidade|Autor|Etapa|Nota|Data",
            Scoped(db.SolarOpportunityEvents).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OpportunityId,
                row.ActorId, row.State, row.Note, row.Created }), ct);
        var catalog = await Scoped(db.SolarCatalogItems).OrderBy(row => row.Id)
            .Select(row => new { row.Id, row.BranchId, row.Number, row.Category, row.Name, row.Manufacturer, row.Model, row.Supplier,
                row.PowerWatts, row.AreaSquareMeters, row.ReferencePrice, row.Active }).Take(RowsPerSheet + 1).ToArrayAsync(ct);
        Sheet(zip, "produtos", "Produtos", "Identificador|Filial|Número|Categoria|Nome|Marca|Modelo|Fornecedor|Potência W|Área m²|Preço de referência|Ativo",
            catalog.Select(row => new object?[] { row.Id, row.BranchId, row.Number, row.Category, row.Name, row.Manufacturer, row.Model,
                row.Supplier, row.PowerWatts, row.AreaSquareMeters, row.ReferencePrice, row.Active }));
        Sheet(zip, "marcas", "Marcas", "Marca",
            catalog.Select(row => row.Manufacturer).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().Order().Select(name => new object?[] { name }));
        await SheetAsync(zip, "agenda", "Agenda de instalações", "Identificador|Filial|Projeto|Ordem|Número|Tarefa|Equipe|Técnico|Início|Fim|Checklist|Relatório|Conclusão|Cancelamento|Motivo",
            Scoped(db.SolarInstallationTasks).OrderBy(row => row.Starts).ThenBy(row => row.Id).Select(row => new object?[] { row.Id,
                row.BranchId, row.ProjectId, row.OrderId, row.Number, row.Title, row.Team, row.AssignedId, row.Starts, row.Ends, row.Checklist,
                row.Report, row.Completed, row.Cancelled, row.Cancellation }), ct);
        await SheetAsync(zip, "materiais-comerciais", "Materiais comerciais", "Identificador|Filial|Material|Tipo|Número|Revisão|Nome|Canal|Conteúdo|Autor|Publicação|Arquivado",
            from revision in Scoped(db.SolarCommercialRevisions)
            join asset in Scoped(db.SolarCommercialAssets)
                on new { revision.CompanyId, revision.BranchId, Id = revision.AssetId } equals new { asset.CompanyId, asset.BranchId, asset.Id }
            orderby revision.Id
            select new object?[] { revision.Id, revision.BranchId, asset.Id, asset.Kind, asset.Number, revision.Number, revision.Name, revision.Channel,
                revision.Body, revision.Author, revision.Published, revision.Archived }, ct);
        await ProposalsAsync(zip, ct);
    }

    private async Task ProposalsAsync(ZipArchive zip, CancellationToken ct)
    {
        var proposals = new List<object?[]>();
        var items = new List<object?[]>();
        var revisions = from revision in Scoped(db.SolarProposalRevisions)
            join proposal in Scoped(db.SolarProposals)
                on new { revision.CompanyId, revision.BranchId, Id = revision.ProposalId } equals new { proposal.CompanyId, proposal.BranchId, proposal.Id }
            orderby proposal.Number, revision.Number
            select new { revision.Id, revision.BranchId, revision.OrderId, revision.ProposalId, revision.Number, revision.Title, revision.Snapshot,
                revision.ValidUntil, revision.Total, revision.PublishedAt, revision.RegisteredEventId, revision.AcceptedEventId, revision.Active, Sequence = proposal.Number };
        await foreach (var row in revisions.AsAsyncEnumerable().WithCancellation(ct))
        {
            var snapshot = SolarEngineering.ReadProposalSnapshot(row.Snapshot);
            var code = RecordCode.Format(row.Sequence, "PS");
            var lines = SolarEngineering.PublicProposalLines(code, row.Number, row.Title, row.ValidUntil, snapshot);
            var original = $"{code}-rev{row.Number}.pdf";
            File(zip, "Proposta", row.Id, row.BranchId, original, "application/pdf", PdfReport.Create("Proposta fotovoltaica", lines), original);
            proposals.Add([row.Id, row.BranchId, row.ProposalId, row.OrderId, code, row.Number, row.Title, row.ValidUntil, row.Total, row.PublishedAt,
                row.RegisteredEventId.HasValue, row.AcceptedEventId.HasValue, row.Active, snapshot.Payment, snapshot.Margin, snapshot.SubtotalCost, row.Snapshot]);
            foreach (var item in snapshot.Items)
                items.Add([row.Id, row.BranchId, code, row.Number, item.Item, item.Code, item.Revision, item.Category, item.Name, item.Manufacturer,
                    item.Model, item.Quantity, item.UnitCost, item.SellingTotal]);
            if (proposals.Count > RowsPerSheet || items.Count > RowsPerSheet) throw Limit();
        }
        Sheet(zip, "propostas", "Revisões de proposta", "Identificador|Filial|Proposta|Ordem|Código|Revisão|Título|Validade|Total|Publicada em|Registrada|Aceita|Ativa|Pagamento|Margem|Custo|Dados congelados", proposals);
        Sheet(zip, "itens-propostas", "Itens de propostas", "Revisão da proposta|Filial|Proposta|Revisão|Produto|Código do produto|Revisão do produto|Categoria|Nome|Marca|Modelo|Quantidade|Custo unitário|Total de venda", items);
    }

    private async Task EngineeringAsync(ZipArchive zip, CancellationToken ct)
    {
        await SheetAsync(zip, "ordens", "Ordens", "Identificador|Filial|Cadastro na filial|Número|Título|Etapa|Técnico|Criada em|Prazo|Concluída em|Valor|Arquivada",
            Scoped(db.Orders).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ClientUnitId, row.SequenceNumber,
                row.Title, row.Step, row.AssignedId, row.Created, row.Due, row.Closed, row.Amount, row.Archived }), ct);
        await SheetAsync(zip, "historico-ordens", "Histórico de ordens", "Identificador|Filial|Ordem|Autor|Data|Etapa|Dados|Evidências|Retida",
            Scoped(db.WorkEvents).Where(row => !row.Clinical).OrderBy(row => row.Id)
                .Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.ActorId, row.Created, row.Stage, row.Values, row.Evidence, row.Held }), ct);
        await SheetAsync(zip, "fontes-de-geracao", "Fontes de geração", "Identificador|Filial|Número|Local|Fonte|Revisão|Latitude|Longitude|Irradiação|Produção específica|Inclinação|Azimute|Perdas %|Data|Ativa",
            Scoped(db.SolarGenerationReferences).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.Number, row.Location,
                row.Provider, row.SourceVersion, row.Latitude, row.Longitude, row.Irradiation, row.SpecificYield, row.Tilt, row.Azimuth, row.Loss, row.ReferenceDay, row.Active }), ct);
        await SheetAsync(zip, "dimensionamentos", "Dimensionamentos", "Identificador|Filial|Ordem|Número|Nome|Produto|Fonte|Área disponível|Dados congelados|Confirmado em|Selecionado|Ativo",
            Scoped(db.SolarSizingScenarios).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.Number,
                row.Name, row.ModuleId, row.ResourceId, row.AvailableArea, row.Snapshot, row.Confirmed, row.Selected, row.Active }), ct);
        await SheetAsync(zip, "arranjos", "Arranjos", "Identificador|Filial|Ordem|Número|Nome|Dimensionamento|Inversor|Dados congelados|Aprovação|Selecionado|Ativo",
            Scoped(db.SolarLayouts).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.Number,
                row.Name, row.SizingId, row.InverterId, row.Snapshot, row.ApprovedAt, row.Selected, row.Active }), ct);
        await SheetAsync(zip, "comparativos", "Comparativos", "Identificador|Filial|Ordem|Número|Nome|Dimensionamento|Dados congelados|Confirmação|Selecionado|Ativo",
            Scoped(db.SolarComparisons).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.Number,
                row.Name, row.ChosenSizingId, row.Snapshot, row.Confirmed, row.Selected, row.Active }), ct);
        await SheetAsync(zip, "aceites", "Aceites", "Identificador|Filial|Ordem|Revisão da proposta|Número|Responsável|Data|Observações|Evento",
            Scoped(db.SolarAcceptances).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.ProposalRevisionId,
                row.Number, row.Responsible, row.Day, row.Notes, row.EventId }), ct);
        await SheetAsync(zip, "projetos", "Projetos", "Identificador|Filial|Ordem|Aceite|Número|Título|Responsável|Início|Prazo|Escopo|Tarefas|Evento",
            Scoped(db.SolarProjects).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.AcceptanceId,
                row.Number, row.Title, row.Responsible, row.Start, row.Due, row.Scope, row.Tasks, row.RegisteredEventId }), ct);
        await SheetAsync(zip, "homologacoes", "Homologações", "Identificador|Filial|Projeto|Número|Distribuidora|Protocolo|Data|Situação|Observações|Evento",
            Scoped(db.SolarConnections).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ProjectId, row.Number,
                row.Distributor, row.Protocol, row.Day, row.Status, row.Notes, row.RegisteredEventId }), ct);
        await SheetAsync(zip, "historico-homologacoes", "Histórico de homologações", "Identificador|Filial|Homologação|Tentativa|Ação|Protocolo|Data|Autor|Observações|Documentos",
            Scoped(db.SolarConnectionEntries).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.ConnectionId, row.Attempt,
                row.Action, row.Protocol, row.Day, row.Author, row.Notes, row.Documents }), ct);
        await SheetAsync(zip, "entregas", "Entregas técnicas", "Identificador|Filial|Ordem|Projeto|Número|Termo|Data|Responsável|Recebedor|Observações|Documentos|Ativa",
            Scoped(db.SolarHandovers).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.ProjectId,
                row.Number, row.TermCode, row.Day, row.Responsible, row.Recipient, row.Notes, row.Documents, row.Active }), ct);
    }

    private async Task DocumentsAsync(ZipArchive zip, CancellationToken ct)
    {
        await SheetAsync(zip, "documentos-tecnicos", "Documentos técnicos", "Identificador|Filial|Documento|Ordem|Projeto|Número|Revisão|Título|Tipo|Responsável|Revisão externa|Observações|Autor|Criação|Publicação|Arquivado",
            from revision in Scoped(db.SolarTechnicalRevisions)
            join document in Scoped(db.SolarTechnicalDocuments)
                on new { revision.CompanyId, revision.BranchId, Id = revision.DocumentId } equals new { document.CompanyId, document.BranchId, document.Id }
            orderby revision.Id
            select new object?[] { revision.Id, revision.BranchId, document.Id, revision.OrderId, document.ProjectId, document.Number, revision.Number,
                revision.Title, revision.Kind, revision.Responsible, revision.ExternalRevision, revision.Notes, revision.Author,
                revision.Created, revision.Published, revision.Archived }, ct);
        await SheetAsync(zip, "documentos-emitidos", "Documentos emitidos", "Identificador|Filial|Ordem|Evento|Revisão|Tipo|Nome|Autor|Emitido em",
            Scoped(db.IssuedStageDocuments).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId, row.EventId,
                row.RevisionId, row.Kind, row.Name, row.Author, row.Issued }), ct);
        await SheetAsync(zip, "assinaturas", "Assinaturas", "Identificador|Filial|Ordem|Documento|Signatário|Criada em|Assinada em|Revogada em|Consentimento",
            Scoped(db.SolarTermSignatures).OrderBy(row => row.Id).Select(row => new object?[] { row.Id, row.BranchId, row.OrderId,
                row.DocumentId, row.Signer, row.Created, row.SignedAt, row.RevokedAt, row.Consent }), ct);
        await FilesAsync(zip, "Documento técnico", Scoped(db.SolarTechnicalRevisions).Where(row => row.FileContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.FileName, row.FileMedia, row.FileContent)), ct);
        var mandates = from revision in Scoped(db.SolarTechnicalRevisions)
                       join document in Scoped(db.SolarTechnicalDocuments)
                           on new { revision.CompanyId, revision.BranchId, Id = revision.DocumentId }
                           equals new { document.CompanyId, document.BranchId, document.Id }
                       where revision.MandateSignature != null
                       orderby revision.Id
                       select new { revision.Id, revision.BranchId, revision.Title, revision.MandateSignature, revision.Number, DocumentNumber = document.Number };
        await foreach (var mandate in mandates.AsAsyncEnumerable().WithCancellation(ct))
        {
            var receipt = SolarEngineering.CreateMandateReceipt(RecordCode.Format(mandate.DocumentNumber, "DT"), mandate.Number,
                mandate.Title, mandate.MandateSignature!);
            File(zip, "Comprovante de procuração", mandate.Id, mandate.BranchId, receipt.Name, receipt.Media, receipt.Content);
        }
        await FilesAsync(zip, "Documento emitido", Scoped(db.IssuedStageDocuments).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.Name, "application/pdf", row.Content)), ct);
        await FilesAsync(zip, "Assinatura", Scoped(db.SolarTermSignatures).Where(row => row.ReceiptPdf != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, "Recibo de assinatura.pdf", "application/pdf", row.ReceiptPdf)), ct);
        await FilesAsync(zip, "Conta de consumo", Scoped(db.SolarReferenceBills).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.UnitId, row.BranchId, row.Name, row.MediaType, row.Content)), ct);
        await FilesAsync(zip, "Planta", Scoped(db.SolarLayouts).Where(row => row.PlanContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.PlanName, row.PlanMedia, row.PlanContent)), ct);
        await FilesAsync(zip, "Aceite", Scoped(db.SolarAcceptances).Where(row => row.ProofContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.ProofName, row.ProofMedia, row.ProofContent)), ct);
        await FilesAsync(zip, "Foto da instalação", Scoped(db.SolarInstallationPhotos).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.TaskId, row.BranchId, row.Name, row.Media, row.Content)), ct);
        await FilesAsync(zip, "Homologação", Scoped(db.SolarConnections).Where(row => row.FileContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.FileName, row.FileMedia, row.FileContent)), ct);
        await FilesAsync(zip, "Histórico da homologação", Scoped(db.SolarConnectionEntries).Where(row => row.FileContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.FileName, row.FileMedia, row.FileContent)), ct);
        await FilesAsync(zip, "Comprovante de entrega", Scoped(db.SolarHandovers).Where(row => row.ProofContent != null).OrderBy(row => row.Id)
            .Select(row => new ArchiveFile(row.Id, row.BranchId, row.ProofName, row.ProofMedia, row.ProofContent)), ct);
    }

    private async Task SheetAsync(ZipArchive zip, string name, string title, string headers, IQueryable<object?[]> rows, CancellationToken ct) =>
        Sheet(zip, name, title, headers, await rows.Take(RowsPerSheet + 1).ToArrayAsync(ct));

    private void Sheet(ZipArchive zip, string name, string title, string headers, IEnumerable<object?[]> rows)
    {
        var columns = headers.Split('|');
        var count = 0;
        var data = rows.Select(row =>
        {
            if (++count > RowsPerSheet) throw Limit();
            if (row.Length != columns.Length) throw new InvalidOperationException("A exportação contém colunas inconsistentes.");
            return Row(row.Select(value => Cell(zip, value)).ToArray());
        });
        Add(zip, $"planilhas/{name}.xlsx", Write(title, columns, columns.Select(text => Math.Max(22, text.Length + 2)).ToArray(), data));
        inventory.Add($"{title} · {count} registro(s)");
    }

    private XElement Cell(ZipArchive zip, object? value)
    {
        if (value is decimal amount) return Number(amount);
        if (value is int count) return Number(count);
        if (value is ushort number) return Number(number);
        if (value is DateTimeOffset timestamp) return Text(timestamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture));
        if (value is DateOnly date) return Day(date);
        if (value is bool flag) return Text(flag ? "Sim" : "Não");
        var content = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        sourceBytes += Encoding.UTF8.GetByteCount(content);
        if (sourceBytes > MaximumSourceBytes) throw Limit();
        if (content.Length <= 32_000) return Text(content);
        var name = $"conteudo-longo/CT{++supplemental:D3}.txt";
        Add(zip, name, Encoding.UTF8.GetBytes(content));
        return Text(name);
    }

    private async Task FilesAsync(ZipArchive zip, string kind, IQueryable<ArchiveFile> rows, CancellationToken ct)
    {
        await foreach (var row in rows.AsAsyncEnumerable().WithCancellation(ct))
            if (row.Content is { Length: > 0 }) File(zip, kind, row.Record, row.Unit, row.Name, row.Media, row.Content);
    }

    private void File(ZipArchive zip, string kind, Guid record, Guid unit, string? original, string? media, byte[] content, string? proposal = null)
    {
        if (files.Count >= RowsPerSheet) throw Limit();
        var extension = media switch
        {
            "application/pdf" => ".pdf", "image/png" => ".png", "image/jpeg" => ".jpg", "image/webp" => ".webp", _ => ".bin"
        };
        var path = proposal is null ? $"arquivos/AR{files.Count + 1:D3}{extension}" : $"propostas/{proposal}";
        Add(zip, path, content);
        files.Add([record, unit, kind, original, path]);
    }

    private void Add(ZipArchive zip, string name, byte[] bytes)
    {
        sourceBytes += bytes.LongLength;
        if (sourceBytes > MaximumSourceBytes) throw Limit();
        using var entry = zip.CreateEntry(name).Open();
        entry.Write(bytes);
    }

    private static InvalidData Limit() => new("A cópia ultrapassa o limite de geração em uma única exportação.");
    private sealed record ArchiveFile(Guid Record, Guid Unit, string? Name, string? Media, byte[]? Content);
}
