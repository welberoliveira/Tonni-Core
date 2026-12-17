using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record SolarCommercialInput(Guid Operation, Guid? BasedOn, string? Name, string? Kind, string? Channel,
    string? Body, DateOnly? ReviewOn, int Version = 0);
public sealed class SolarCommercialView
{
    public Guid Id { get; init; }
    public Guid Asset { get; init; }
    public ushort Sequence { get; init; }
    public string Code => RecordCode.Format(Sequence, "MC");
    public int Number { get; init; }
    public int Version { get; init; }
    public string Name { get; init; } = "";
    public string Kind { get; init; } = "";
    public string Channel { get; init; } = "";
    public string Body { get; init; } = "";
    public DateOnly? ReviewOn { get; init; }
    public string Author { get; init; } = "";
    public DateTimeOffset Created { get; init; }
    public DateTimeOffset? Published { get; init; }
    public string? Publisher { get; init; }
    public bool Archived { get; init; }
    public bool Current { get; init; }
    public bool Available => Current && !Archived;
    public string Status => Archived ? "Arquivado" : Published is null ? "Rascunho" : Current ? "Publicado" : "Substituído";
}
public sealed record SolarCommercialDetail(SolarCommercialView Revision, IReadOnlyList<SolarCommercialView> History);
public sealed record SolarCommercialPreview(string Name, string Kind, string Channel, string Body, DateOnly? ReviewOn);

public sealed partial class SolarEngineering
{
    public const string CommercialTitle = "Campanhas e modelos comerciais";
    public const string Campaign = "Campanha";
    public const string ProposalModel = "Modelo de proposta";
    public const string CommercialPage = "Página comercial";
    public static IReadOnlyList<string> CommercialKinds { get; } = [Campaign, ProposalModel, CommercialPage];
    public static IReadOnlyList<string> CommercialStates { get; } = ["Rascunho", "Publicado", "Substituído", "Arquivado"];

    internal static IQueryable<SolarCommercialView> CommercialRows(TonniDb db, Guid company, Guid branch)
    {
        var revisions = db.SolarCommercialRevisions.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch);
        return from revision in revisions
               join asset in db.SolarCommercialAssets.AsNoTracking().Where(row => row.CompanyId == company && row.BranchId == branch)
                   on revision.AssetId equals asset.Id
               select new SolarCommercialView
               {
                   Id = revision.Id, Asset = asset.Id, Sequence = asset.Number, Kind = asset.Kind, Number = revision.Number,
                   Version = revision.Version, Name = revision.Name, Channel = revision.Channel, Body = revision.Body,
                   ReviewOn = revision.ReviewOn, Author = revision.Author, Created = revision.Created, Published = revision.Published,
                   Publisher = revision.Publisher, Archived = revision.Archived, Current = revision.Published != null
                       && !revisions.Any(row => row.AssetId == revision.AssetId && row.Published != null && row.Number > revision.Number)
               };
    }

    internal static IQueryable<SolarCommercialView> PublishedCommercial(TonniDb db, Guid company, Guid branch, string kind, Guid? historical) =>
        CommercialRows(db, company, branch).Where(row => row.Kind == kind && row.Published != null
            && (row.Id == historical || row.Current && !row.Archived));

    public async Task<SolarPage<SolarCommercialView>> ListCommercialAsync(string? search, string? kind, string? status, int page, CancellationToken ct)
    {
        Require();
        if (!string.IsNullOrEmpty(kind) && !CommercialKinds.Contains(kind) || !string.IsNullOrEmpty(status) && !CommercialStates.Contains(status))
            throw new InvalidData("Selecione um tipo e uma situação disponíveis.");
        var rows = CommercialRows(db, Company, Branch);
        if (!string.IsNullOrEmpty(kind)) rows = rows.Where(row => row.Kind == kind);
        rows = status switch
        {
            "Rascunho" => rows.Where(row => !row.Archived && row.Published == null),
            "Publicado" => rows.Where(row => !row.Archived && row.Current),
            "Substituído" => rows.Where(row => !row.Archived && row.Published != null && !row.Current),
            "Arquivado" => rows.Where(row => row.Archived),
            _ => rows.Where(row => !row.Archived && (row.Published == null || row.Current))
        };
        var term = CompanyService.Text(search, "Busca", 150, false);
        if (term.Length != 0)
        {
            var sequence = RecordCode.Parse(term, "MC");
            rows = rows.Where(row => row.Sequence == sequence || row.Name.Contains(term) || row.Channel.Contains(term));
        }
        return await PageAsync(rows.OrderByDescending(row => row.Sequence).ThenByDescending(row => row.Number), page, ct);
    }

    public async Task<SolarCommercialDetail> ReadCommercialAsync(Guid id, CancellationToken ct)
    {
        Require();
        var rows = CommercialRows(db, Company, Branch);
        var row = await rows.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var history = await rows.Where(item => item.Asset == row.Asset).OrderByDescending(item => item.Number).ToListAsync(ct);
        return new(row, history);
    }

    public static SolarCommercialPreview CommercialExample(string kind) => kind switch
    {
        Campaign => new("Energia solar para comércios", Campaign, "E-mail", "Conheça o potencial solar do seu comércio. Agende uma conversa para avaliar o consumo e a área disponível.", null),
        ProposalModel => new("Proposta fotovoltaica", ProposalModel, "PDF", "Olá, {{cliente}}. Esta proposta foi preparada para a operação {{protocolo}} da {{empresa}}.", null),
        CommercialPage => new("Seu projeto de energia solar", CommercialPage, "Página comercial", "Veja as etapas do seu projeto, da estimativa de geração à instalação. Solicite uma avaliação do seu imóvel.", null),
        _ => throw new InvalidData("Selecione o tipo de material comercial.")
    };

    public static SolarCommercialPreview PreviewCommercial(SolarCommercialInput input)
    {
        if (input.Kind is not string kind || !CommercialKinds.Contains(kind)) throw new InvalidData("Selecione o tipo de material comercial.");
        var name = CompanyService.Text(input.Name, "Nome", 150);
        var channel = CompanyService.Text(input.Channel, "Canal", 100, false);
        var body = CompanyService.Text(input.Body, "Conteúdo", 6000, false);
        if (name.Any(char.IsControl) || channel.Any(char.IsControl) || body.Any(ch => char.IsControl(ch) && ch is not ('\r' or '\n' or '\t')))
            throw new InvalidData("Informe nome e canal em uma linha e use texto no conteúdo.");
        if (kind == ProposalModel) DocumentTemplates.CheckPlaceholders(body, ProposalModelFields);
        if (input.ReviewOn is { Year: < 2000 or > 2100 }) throw new InvalidData("Informe uma data de revisão entre 2000 e 2100.");
        return new(name, kind, channel, body, input.ReviewOn);
    }

    public async Task<Guid> SaveCommercialAsync(Guid? id, SolarCommercialInput input, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var key = Key(id ?? input.Operation);
        var clean = PreviewCommercial(input);
        var hash = Fingerprint(new { input.BasedOn, clean });
        var revisions = Within(db.SolarCommercialRevisions);
        var row = await revisions.SingleOrDefaultAsync(item => item.Id == key, ct);
        if (row is not null && !id.HasValue) return Replay(key, hash, row.CreateHash);
        if (id.HasValue)
        {
            if (row is null) throw new MissingRecord();
            CheckVersion(row.Version, input.Version);
            var kind = await Within(db.SolarCommercialAssets).Where(item => item.Id == row.AssetId).Select(item => item.Kind).SingleAsync(ct);
            if (row.Archived || row.Published.HasValue || kind != clean.Kind || input.BasedOn.HasValue)
                throw new InvalidData("Edite um rascunho ativo mantendo seu tipo original.");
            row.Version++;
        }
        else
        {
            var root = key;
            var number = 1;
            if (input.BasedOn is Guid source)
            {
                var basis = (await ReadCommercialAsync(source, ct)).Revision;
                if (!basis.Current || basis.Kind != clean.Kind)
                    throw new InvalidData("Use a última revisão publicada e mantenha o tipo original.");
                root = basis.Asset;
                var related = revisions.Where(item => item.AssetId == root);
                if (await related.AnyAsync(item => item.Published == null && !item.Archived, ct))
                    throw new InvalidData("Conclua ou arquive o rascunho atual antes de criar outra revisão.");
                number = await related.MaxAsync(item => item.Number, ct) + 1;
            }
            else db.SolarCommercialAssets.Add(new() { Id = root, CompanyId = Company, BranchId = Branch, Kind = clean.Kind });
            row = new() { Id = key, CompanyId = Company, BranchId = Branch, AssetId = root, Number = number,
                Author = access.User.Name, Created = DateTimeOffset.UtcNow, CreateHash = hash };
            db.SolarCommercialRevisions.Add(row);
        }
        row.Name = clean.Name;
        row.Channel = clean.Channel;
        row.Body = clean.Body;
        row.ReviewOn = clean.ReviewOn;
        audit.Log(key, id.HasValue ? "solar.material_comercial_editar" : "solar.material_comercial_cadastrar");
        await db.SaveChangesAsync(ct);
        return key;
    }

    public async Task ChangeCommercialAsync(Guid id, int version, string? action, CancellationToken ct)
    {
        await LockAsync(ct, manage: true);
        var rows = Within(db.SolarCommercialRevisions);
        var row = await rows.SingleOrDefaultAsync(item => item.Id == id, ct) ?? throw new MissingRecord();
        CheckVersion(row.Version, version);
        var siblings = rows.Where(item => item.AssetId == row.AssetId && item.Id != id);
        switch (action)
        {
            case "publicar" when !row.Archived && row.Published is null && row.Body.Length != 0:
                row.Published = DateTimeOffset.UtcNow;
                row.Publisher = access.User.Name;
                break;
            case "publicar":
                throw new InvalidData("Preencha o conteúdo de um rascunho ativo para publicar.");
            case "arquivar" when !row.Archived:
                row.Archived = true;
                break;
            case "restaurar" when row.Archived:
                if (await siblings.AnyAsync(item => item.Published != null && item.Number > row.Number, ct)
                    || row.Published is null && await siblings.AnyAsync(item => item.Published == null && !item.Archived, ct))
                    throw new InvalidData("Há uma revisão mais recente publicada ou um rascunho ativo.");
                row.Archived = false;
                break;
            default:
                throw new InvalidData("Selecione uma ação disponível para esta revisão.");
        }
        row.Version++;
        audit.Log(id, "solar.material_comercial_" + action);
        await db.SaveChangesAsync(ct);
    }
}
