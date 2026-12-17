using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record DocumentInput(string? Name, string? Kind, string? Heading, string? Body, string? Note, int Version = 0);
public sealed record DocumentSummary(Guid Id, string Name, string Kind, bool HasDraft, int Published, string? Author);
public sealed record DocumentVersion(int Number, string Name, string Note, string Author, DateTimeOffset Published);
public sealed record DocumentDetail(DocumentTemplate Template, DocumentRevision? Revision, IReadOnlyList<DocumentVersion> History);
public sealed record DocumentOption(Guid Id, string Name, int Revision, bool Active, string? Kind = null);
public sealed record DocumentContent(string Name, string Heading, string Body);

public sealed class DocumentTemplates(TonniDb db, Access access, AccessService audit, Product product)
{
    public static IReadOnlyList<string> Kinds { get; } = ["Relatório", "Certificado", "Termo", "Contrato", "Proposta", "Comprovante", "Atestado"];
    public static IReadOnlyList<string> Fields { get; } = ["segmento", "empresa", "filial", "cliente", "ordem", "protocolo", "conclusao", "etapa", "emissao"];
    private static readonly Regex Placeholder = new(@"\{\{([^{}]+)\}\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private IQueryable<DocumentTemplate> Templates => db.DocumentTemplates.Where(row => row.CompanyId == access.CompanyId);
    private IQueryable<DocumentRevision> Revisions => db.DocumentRevisions.Where(row => row.CompanyId == access.CompanyId);

    public bool MayEdit => access.CanManageSettings(product.Slug, companyOnly: true);

    public void RequireEditor()
    {
        if (!MayEdit) throw new AccessDenied();
    }

    public async Task<IReadOnlyList<DocumentSummary>> ListAsync(string? search, bool archived, int offset, int count, CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var query = Templates.AsNoTracking().Where(row => row.Active != archived);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = CompanyService.Text(search, "Busca", 120);
            query = query.Where(row => row.Name.Contains(term) || row.Kind.Contains(term));
        }
        return await query.OrderBy(row => row.Name).ThenBy(row => row.Id).Skip(offset).Take(count)
            .Select(row => new DocumentSummary(row.Id, row.Name, row.Kind, row.HasDraft, row.Published,
                Revisions.Where(revision => revision.TemplateId == row.Id && revision.Number == row.Published)
                    .Select(revision => revision.Author).FirstOrDefault())).ToListAsync(ct);
    }

    public async Task<DocumentDetail> GetAsync(Guid id, int? revision, CancellationToken ct)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var template = await Templates.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();
        var versions = Revisions.AsNoTracking().Where(row => row.TemplateId == id);
        var selected = revision.HasValue ? await versions.SingleOrDefaultAsync(row => row.Number == revision, ct) ?? throw new MissingRecord() : null;
        var history = await versions.OrderByDescending(row => row.Number)
            .Select(row => new DocumentVersion(row.Number, row.Name, row.Note, row.Author, row.Published)).ToListAsync(ct);
        return new(template, selected, history);
    }

    public async Task<Guid> SaveAsync(Guid? id, DocumentInput input, bool publish, CancellationToken ct)
    {
        RequireEditor();
        var document = Validate(input);
        var note = CompanyService.Text(input.Note, "Revisão", 300, false);
        var row = id.HasValue ? await FindAsync(id.Value, ct) : new DocumentTemplate { CompanyId = access.CompanyId, Kind = input.Kind! };
        if (row.Version != input.Version && id.HasValue) throw new ConcurrentEdit();
        if (!row.Active) throw new InvalidData("Restaure o modelo antes de editar ou publicar.");
        if (row.Kind != input.Kind) throw new InvalidData("O tipo do documento é definido no cadastro do modelo.");
        row.Name = document.Name;
        row.Heading = document.Heading;
        row.Body = document.Body;
        row.Note = note;
        row.HasDraft = !publish;
        if (id.HasValue) row.Version++;
        else db.DocumentTemplates.Add(row);
        if (publish)
        {
            row.Published++;
            db.DocumentRevisions.Add(new DocumentRevision { CompanyId = row.CompanyId, TemplateId = row.Id, Number = row.Published,
                Name = row.Name, Heading = row.Heading, Body = row.Body, Note = row.Note, Published = DateTimeOffset.UtcNow,
                AuthorId = access.User.Id, Author = access.User.Name });
        }
        audit.Log(row.Id, publish ? "modelo.publicar" : "modelo.rascunho");
        await SaveChangesAsync(ct);
        return row.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, int version, CancellationToken ct)
    {
        RequireEditor();
        var row = await FindAsync(id, ct);
        if (version != row.Version) throw new ConcurrentEdit();
        if (row.Active == active) return;
        row.Active = active;
        row.Version++;
        audit.Log(id, active ? "modelo.restaurar" : "modelo.arquivar");
        await SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<DocumentOption>> OptionsAsync(Guid? selected, CancellationToken ct)
    {
        access.RequireSettings(product.Slug);
        var canSelect = access.CanReadSettings(product.Slug, companyOnly: true);
        return await (from revision in Revisions.AsNoTracking()
            join template in Templates.AsNoTracking() on revision.TemplateId equals template.Id
            where revision.Id == selected || canSelect && template.Active && revision.Number == template.Published
            orderby revision.Name, revision.Number
            select new DocumentOption(revision.Id, revision.Name, revision.Number, template.Active, template.Kind)).ToListAsync(ct);
    }

    public DocumentContent Preview(DocumentInput input)
    {
        RequireEditor();
        return Validate(input);
    }

    public Task<DocumentRevision?> PublishedAsync(Guid id, CancellationToken ct) => Revisions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);

    public byte[] PreviewPdf(DocumentContent document)
    {
        access.RequireSettings(product.Slug, companyOnly: true);
        var fields = new Dictionary<string, string> { ["segmento"] = product.Name, ["empresa"] = "Empresa de demonstração",
            ["filial"] = "Filial Exemplo", ["cliente"] = "Cliente de teste", ["ordem"] = "Atendimento de exemplo", ["protocolo"] = "OP001",
            ["conclusao"] = "15/01/2027 14:00", ["etapa"] = "Etapa demonstrativa", ["emissao"] = "15/01/2027 14:10" };
        if (product.Slug == "energia-solar")
        {
            fields[SolarEngineering.SellerNameField] = "Marina Exemplo";
            fields[SolarEngineering.SellerTitleField] = "Consultora comercial";
        }
        var rendered = Render(document, fields);
        return PdfReport.Create(rendered.Heading, ["Prévia com dados fictícios", "", rendered.Body]);
    }

    public static DocumentContent Render(DocumentContent document, IReadOnlyDictionary<string, string> values)
    {
        string Insert(string text) => Placeholder.Replace(text, match => values.GetValueOrDefault(match.Groups[1].Value.Trim()) ?? "");
        return document with { Heading = Insert(document.Heading), Body = Insert(document.Body) };
    }

    private DocumentContent Validate(DocumentInput input)
    {
        if (input.Kind is null || !Kinds.Contains(input.Kind)) throw new InvalidData("Selecione um tipo de documento.");
        var name = CompanyService.Text(input.Name, "Nome do modelo", 120);
        var heading = CompanyService.Text(input.Heading, "Cabeçalho", 180, false);
        if (heading == "") heading = name;
        var body = CompanyService.Text(input.Body, "Texto do modelo", 6000);
        if (name.Any(char.IsControl) || heading.Any(char.IsControl)) throw new InvalidData("Informe o nome e o cabeçalho em uma linha.");
        if (body.Any(ch => char.IsControl(ch) && ch is not ('\r' or '\n' or '\t'))) throw new InvalidData("Use apenas texto no conteúdo do modelo.");
        var fields = product.Slug == "energia-solar" && input.Kind == "Proposta" ? SolarEngineering.ProposalModelFields : Fields;
        CheckPlaceholders(heading, fields);
        CheckPlaceholders(body, fields);
        return new(name, heading, body);
    }

    internal static void CheckPlaceholders(string text, IReadOnlyList<string>? fields = null)
    {
        var allowed = fields ?? Fields;
        var reduced = Placeholder.Replace(text, match => allowed.Contains(match.Groups[1].Value.Trim()) ? "" : match.Value);
        if (reduced.Contains("{{", StringComparison.Ordinal) || reduced.Contains("}}", StringComparison.Ordinal))
            throw new InvalidData("Use apenas as variáveis de documento indicadas no formulário.");
    }

    private async Task<DocumentTemplate> FindAsync(Guid id, CancellationToken ct) =>
        await Templates.SingleOrDefaultAsync(row => row.Id == id, ct) ?? throw new MissingRecord();

    private async Task SaveChangesAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new ConcurrentEdit(); }
        catch (DbUpdateException error) when (error.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 })
        { throw new ConcurrentEdit("O modelo foi atualizado ou já existe com o mesmo nome e tipo nesta empresa."); }
    }
}
