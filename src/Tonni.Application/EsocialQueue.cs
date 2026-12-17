using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record EsocialJobView(Guid Id, string Kind, DateTimeOffset? Completed, DateTimeOffset? Failed, string? Protocol, string? Code, string? Note,
    IReadOnlyList<string>? Occurrences = null);
public sealed record EsocialOrderReadiness(string Employer, bool Ready, Guid? ProfileId, bool MayManage);

public sealed class EsocialQueue(TonniDb db, Access access, AccessService security, WorkService operations, Product product, string? schema)
{
    public async Task<IReadOnlyList<EsocialJobView>> ForOrderAsync(Guid order, CancellationToken ct)
    {
        await CheckAsync(order, ct);
        var jobs = await Jobs(order).OrderByDescending(item => item.Available).Take(50).ToListAsync(ct);
        return jobs.Select(item =>
        {
            var result = Result(item);
            return new EsocialJobView(item.Id, item.Kind, item.Done, item.Failed, result?.Protocol, result?.Code,
                item.LastError == nameof(EsocialProfileChanged) ? "A configuração ou autorização mudou. Confira o perfil atual do empregador."
                : item.Failed.HasValue ? "Revise a configuração ou confirme o recebimento na produção restrita antes de reenviar." : result?.Message);
        }).ToArray();
    }

    public async Task<EsocialOrderReadiness> ReadinessAsync(Guid order, CancellationToken ct)
    {
        var work = await CheckAsync(order, ct);
        var (profile, employer, check) = await SstEsocialProfiles.ForEmployerAsync(db, access.CompanyId, access.BranchId, work.Order.ClientUnitId, ct);
        return new(employer.Name, SstEsocialProfiles.IsReady(profile, employer, check, DateTimeOffset.UtcNow), profile?.Id, access.Unit.Administrator);
    }

    public async Task QueueAsync(Guid order, string kind, string input, CancellationToken ct)
    {
        var work = await CheckAsync(order, ct);
        if (!await DbScope.LockActiveBranchAsync(db, access.CompanyId, access.BranchId, ct)) throw new MissingRecord();
        var (profile, employer, check) = await SstEsocialProfiles.ForEmployerAsync(db, access.CompanyId, access.BranchId, work.Order.ClientUnitId, ct);
        if (profile is null || check is null || !SstEsocialProfiles.IsReady(profile, employer, check, DateTimeOffset.UtcNow))
            throw new InvalidData("Conclua a conferência de um perfil vigente de homologação para o empregador desta ordem.");
        if (kind == "esocial.envio")
        {
            if (schema is null || !File.Exists(schema)) throw new ExternalUnavailable("Configure o XSD oficial de envio de lotes.");
            try { Esocial.ReadBatch(input, profile, schema); }
            catch (EsaFormatException error) { throw new InvalidData(error.Message); }
            catch (Exception error) when (error is System.Xml.XmlException or System.Xml.Schema.XmlSchemaException or IOException or UnauthorizedAccessException)
            { throw new ExternalUnavailable("O XSD de envio não pôde ser carregado."); }
        }
        else if (kind == "esocial.consulta")
        {
            if (input.Length is < 4 or > 50 || input.Any(ch => !(char.IsAsciiDigit(ch) || ch == '.')))
                throw new InvalidData("Informe um protocolo eSocial válido.");
            var sent = await Jobs(order).Where(item => item.Kind == "esocial.envio" && item.Done.HasValue).ToArrayAsync(ct);
            if (!sent.Any(item => Result(item)?.Protocol == input))
                throw new InvalidData("Informe um protocolo retornado para um envio desta ordem.");
        }
        else throw new MissingRecord();
        var dispatch = new EsocialDispatch(order, input, new(profile.Id, profile.Version, check.Id), access.User.Id);
        var job = new QueuedJob { CompanyId = access.CompanyId, BranchId = access.BranchId, Kind = kind,
            Payload = JsonSerializer.Serialize(dispatch, JsonSerializerOptions.Web), Available = DateTimeOffset.UtcNow };
        if (kind == "esocial.envio")
        {
            var key = SHA256.HashData(Encoding.UTF8.GetBytes($"{access.CompanyId}/{kind}/{input}"));
            job.Id = new Guid(key.AsSpan(0, 16));
            var existing = await Jobs(order).SingleOrDefaultAsync(item => item.Id == job.Id, ct);
            if (existing?.Failed is not null)
                throw new ConcurrentEdit("Esse lote tem uma tentativa anterior. Confira o histórico antes de preparar outro envio.");
            if (existing is not null) return;
        }
        db.Jobs.Add(job);
        security.Log(order, kind);
        await db.SaveChangesAsync(ct);
    }

    private IQueryable<QueuedJob> Jobs(Guid order) => db.Jobs.AsNoTracking().Where(item => item.CompanyId == access.CompanyId
        && item.BranchId == access.BranchId && (item.Kind == "esocial.envio" || item.Kind == "esocial.consulta")
        && EF.Property<string>(item, "OrderFromPayload") == order.ToString());

    private static EsocialResult? Result(QueuedJob item)
    {
        using var data = JsonDocument.Parse(item.Payload);
        return data.RootElement.TryGetProperty("result", out var element) ? element.Deserialize<EsocialResult>() : null;
    }

    private async Task<WorkView> CheckAsync(Guid order, CancellationToken ct)
    {
        if (product.Slug != "sst") throw new MissingRecord();
        access.Require(Permission.Clinical);
        var work = await operations.GetAsync(order, true, ct);
        if (work.Order.Archived || work.Next?.Key != "eventos-esocial" && work.Order.Closed is null)
            throw new InvalidData("Conclua os registros clínicos e o ASO para preparar o envio.");
        return work;
    }
}
