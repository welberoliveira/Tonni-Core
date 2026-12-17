using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Application;

public sealed record ClimateMonitoringOfferChannels(bool Email, Func<Guid, WhatsAppWebhook?> WhatsApp)
{
    public static ClimateMonitoringOfferChannels FromConfiguration(IConfiguration config, bool development)
    {
        var section = config.GetSection("Tonni:ClimateMonitoringBilling:Notices");
        var smtp = !string.IsNullOrWhiteSpace(config["Tonni:Smtp:Host"])
            || development && !string.IsNullOrWhiteSpace(config["Tonni:Smtp:PickupDirectory"]);
        return new(section.GetValue<bool>("EmailEnabled") && smtp, branch =>
        {
            var entry = section.GetSection($"Branches:{branch:N}");
            return WhatsAppWebhook.FromSettings(entry["WhatsAppEndpoint"], entry["WhatsAppToken"], development);
        });
    }
}

public sealed record ClimateMonitoringOfferMessage(Guid Job, Guid Branch, bool WhatsApp, string Address, string Subject, string Body);

public sealed class ClimateMonitoringOfferNotices(TonniDb db, Product product, ClimateMonitoringOfferChannels channels, TimeProvider clock)
{
    public const string EmailJob = "clima.cobranca_monitoramento.email";
    public const string WhatsAppJob = "clima.cobranca_monitoramento.whatsapp";

    internal async Task QueueAsync(ClimateMonitoringSubscription proposal, ClimateCustomerAccess payer, CancellationToken ct)
    {
        proposal.OfferEmailJobId = channels.Email ? Add(EmailJob) : null;
        proposal.OfferWhatsAppJobId = channels.WhatsApp(proposal.BranchId) is not null && await PhoneAsync(payer, ct) is not null
            ? Add(WhatsAppJob) : null;

        Guid Add(string kind)
        {
            var job = new QueuedJob
            {
                CompanyId = proposal.CompanyId, BranchId = proposal.BranchId, Kind = kind,
                Available = proposal.OfferedAt, Payload = JsonSerializer.Serialize(proposal.Id)
            };
            db.Jobs.Add(job);
            return job.Id;
        }
    }

    internal async Task<(string? Email, string? WhatsApp)> ReadAsync(Guid company, Guid branch, Guid? email, Guid? whatsapp, CancellationToken ct)
    {
        if (email is null && whatsapp is null) return (null, null);
        var jobs = await db.Jobs.IgnoreQueryFilters().AsNoTracking().Where(row =>
            row.CompanyId == company && row.BranchId == branch && (row.Id == email || row.Id == whatsapp)).ToArrayAsync(ct);
        return (Status(email), Status(whatsapp));

        string? Status(Guid? id)
        {
            if (id is null) return null;
            var job = jobs.SingleOrDefault(row => row.Id == id);
            if (job is null) return "Indisponível";
            if (job.Failed.HasValue) return "Falhou";
            if (job.Done is null) return job.Attempts > 0 ? "Nova tentativa agendada" : "Na fila";
            using var payload = JsonDocument.Parse(job.Payload);
            return payload.RootElement.TryGetProperty("proposta", out var result) && result.ValueKind == JsonValueKind.String
                ? "Enviado" : "Encerrado sem envio";
        }
    }

    public async Task<Guid?> DeliverAsync(QueuedJob job, string? origin, bool development,
        Func<ClimateMonitoringOfferMessage, CancellationToken, Task> send, CancellationToken ct)
    {
        if (product.Slug != "climatizacao" || job.Kind is not (EmailJob or WhatsAppJob)) throw new MissingRecord();
        if (!await DbScope.LockActiveBranchAsync(db, job.CompanyId, job.BranchId, ct, shared: true)) return null;
        var id = JsonSerializer.Deserialize<Guid>(job.Payload);
        var whatsapp = job.Kind == WhatsAppJob;
        var offer = await db.ClimateMonitoringSubscriptions.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == id && row.CompanyId == job.CompanyId && row.BranchId == job.BranchId &&
            row.AcceptedAt == null && row.EndedAt == null && (whatsapp ? row.OfferWhatsAppJobId == job.Id : row.OfferEmailJobId == job.Id), ct);
        if (offer is null || offer.OfferedAt.AddDays(7) <= clock.GetUtcNow()) return null;
        if (!await db.ClientUnits.IgnoreQueryFilters().AnyAsync(row => row.Id == offer.ClientUnitId && row.CompanyId == offer.CompanyId &&
            row.BranchId == offer.BranchId && row.Active, ct)) return null;
        var payer = await db.ClimateCustomerAccesses.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == offer.PayerAccessId && row.CompanyId == offer.CompanyId && row.BranchId == offer.BranchId &&
            row.ClientUnitId == offer.ClientUnitId && row.PlaceId == null && row.ActivatedAt != null && row.RevokedAt == null, ct);
        if (payer is null) return null;
        if (whatsapp ? channels.WhatsApp(job.BranchId) is null : !channels.Email)
            throw new InvalidOperationException("Canal de aviso da proposta indisponível.");
        var address = whatsapp ? await PhoneAsync(payer, ct) : payer.Email;
        if (address is null || !whatsapp && !DocumentShareTokens.IsEmail(address)) return null;
        var url = DocumentShareTokens.Origin(origin, development, "Climatização") + product.Prefix +
            ClimateMonitoringBilling.PortalPath(offer.ClientUnitId);
        var code = RecordCode.Format(offer.Number, ClimateMonitoringBilling.Prefix);
        await send(new(job.Id, job.BranchId, whatsapp, address, "Proposta de monitoramento · Tonni Climatização",
            $"Olá, {payer.Name}. A proposta {code} está disponível no Espaço do Cliente. Acesse Cobranças de monitoramento para conferir os pontos, o valor e responder: {url}"), ct);
        return offer.Id;
    }

    private async Task<string?> PhoneAsync(ClimateCustomerAccess payer, CancellationToken ct)
    {
        var candidates = await db.ClientContacts.IgnoreQueryFilters().AsNoTracking().Where(row => row.CompanyId == payer.CompanyId &&
            row.BranchId == payer.BranchId && row.ClientUnitId == payer.ClientUnitId && row.Active &&
            row.PreferredChannel == ClientDirectory.WhatsApp && row.Email == payer.Email)
            .Select(row => new { row.Email, row.Phone }).ToArrayAsync(ct);
        var numbers = candidates.Where(row => string.Equals(row.Email, payer.Email, StringComparison.OrdinalIgnoreCase))
            .Select(row => ClientDirectory.WhatsAppPhone(row.Phone)).OfType<string>().Distinct().Take(2).ToArray();
        return numbers.Length == 1 ? numbers[0] : null;
    }
}
