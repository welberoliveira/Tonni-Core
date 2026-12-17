using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using Amazon.Runtime;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

public sealed class IntegrationDiagnostics(IConfiguration configuration, Product product, IDataProtectionProvider protection, IHostEnvironment host)
{
    private sealed record Outcome(string Result, string Message, bool Transient = false);

    public async Task ExecuteAsync(TonniDb db, QueuedJob job, CancellationToken ct)
    {
        var request = await db.IntegrationChecks.IgnoreQueryFilters().SingleOrDefaultAsync(item =>
            item.Id == job.Id && item.CompanyId == job.CompanyId && item.BranchId == job.BranchId, ct);
        if (request is null || request.Finished.HasValue)
        {
            job.Done = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }
        var branchActive = await db.Branches.IgnoreQueryFilters().AnyAsync(row => row.CompanyId == job.CompanyId && row.Id == job.BranchId && row.Active, ct);
        var integration = await db.Integrations.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(item =>
            item.Id == request.IntegrationId && item.CompanyId == job.CompanyId && item.BranchId == job.BranchId, ct);
        var outcome = !branchActive || !await StillAuthorizedAsync(db, request, ct)
            ? new Outcome(IntegrationCatalog.Revoked, "A unidade ou o vínculo administrativo deixou de estar ativo.")
            : integration is null || !integration.Active || integration.Version != request.Version || integration.Environment != request.Environment
                ? new Outcome(IntegrationCatalog.Replaced, "A verificação foi solicitada para outra versão da configuração.")
                : await VerifyAsync(db, integration, request.Id, ct);
        var now = DateTimeOffset.UtcNow;
        job.Attempts++;
        var retry = outcome.Transient && job.Attempts < 3;
        request.Result = retry ? IntegrationCatalog.Retry : outcome.Result;
        db.IntegrationAttempts.Add(new IntegrationAttempt
        {
            CompanyId = job.CompanyId, BranchId = job.BranchId, IntegrationId = request.IntegrationId, CheckId = request.Id,
            Number = job.Attempts, Result = outcome.Result, Message = outcome.Message, Time = now
        });
        if (retry)
        {
            job.Available = now.AddSeconds(job.Attempts * 10);
            job.LastError = "IntegracaoIndisponivel";
            request.NextAttempt = job.Available;
        }
        else
        {
            request.NextAttempt = null;
            request.Finished = now;
            if (outcome.Result == IntegrationCatalog.Failed) job.Failed = now;
            else job.Done = now;
            job.LastError = job.Failed.HasValue ? "IntegracaoIndisponivel" : null;
        }
        await db.SaveChangesAsync(ct);
    }

    private static Task<bool> StillAuthorizedAsync(TonniDb db, IntegrationCheck check, CancellationToken ct) =>
        (from member in db.Memberships.IgnoreQueryFilters()
         join user in db.Accounts.IgnoreQueryFilters() on member.AccountId equals user.Id
         where member.CompanyId == check.CompanyId && member.BranchId == check.BranchId && member.AccountId == check.ActorId
            && member.Active && user.Active && member.Role == Roles.Administrator
         select member.Id).AnyAsync(ct);

    private async Task<Outcome> VerifyAsync(TonniDb db, CompanyIntegration integration, Guid check, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            if (integration.Environment == IntegrationCatalog.Demo)
            {
                if (integration.Connector == IntegrationCatalog.Identity) VerifyProtection();
                if (integration.Connector == IntegrationCatalog.Files) VerifyPdf();
                return new(IntegrationCatalog.Simulated, "O worker processou a verificação local com dados sintéticos.");
            }
            var installed = IntegrationCatalog.For(product).SingleOrDefault(item => item.Key == integration.Connector);
            if (installed is null || integration.Connector is not (IntegrationCatalog.Identity or IntegrationCatalog.Files
                or IntegrationCatalog.Esocial or IntegrationCatalog.Maps or IntegrationCatalog.Solar))
                return new(IntegrationCatalog.PendingAdapter, "O conector externo ainda aguarda implementação ou configuração do piloto.");
            if (!MatchesEnvironment(integration) ||
                integration.Connector == IntegrationCatalog.Esocial && integration.Environment != IntegrationCatalog.Testing)
                return new(IntegrationCatalog.Restricted, "O ambiente escolhido precisa corresponder ao ambiente habilitado para verificação no servidor.");

            return integration.Connector switch
            {
                IntegrationCatalog.Identity => VerifyMail(),
                IntegrationCatalog.Files => await VerifyFilesAsync(integration, check, deadline.Token),
                IntegrationCatalog.Esocial => await VerifyEsocialAsync(db, integration, deadline.Token),
                IntegrationCatalog.Maps => await VerifyProviderAsync(routes: true, deadline.Token),
                _ => await VerifyProviderAsync(routes: false, deadline.Token)
            };
        }
        catch (AmazonServiceException error) when (error.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            return new(IntegrationCatalog.Missing, "O armazenamento recusou a autorização da conta de serviço.");
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is HttpRequestException or OperationCanceledException
            or AmazonServiceException or ExternalUnavailable or IOException or InvalidData or CryptographicException or System.Text.Json.JsonException
            or KeyNotFoundException or InvalidOperationException or ArgumentException)
        {
            return new(IntegrationCatalog.Failed, "O diagnóstico encontrou uma falha temporária ou resposta inválida. Confira a próxima tentativa no histórico.", Transient: true);
        }
    }

    private bool MatchesEnvironment(CompanyIntegration integration)
    {
        if (integration.Environment == configuration["Tonni:IntegrationEnvironment"]) return true;
        return host.IsDevelopment() && integration.Environment == IntegrationCatalog.Testing && integration.Connector == IntegrationCatalog.Files
            && Uri.TryCreate(configuration["Tonni:S3Endpoint"], UriKind.Absolute, out var storage) && storage.IsLoopback;
    }

    private Outcome VerifyMail()
    {
        VerifyProtection();
        var smtp = configuration.GetSection("Tonni:Smtp");
        if (host.IsDevelopment() && !string.IsNullOrWhiteSpace(smtp["PickupDirectory"]))
            return new(IntegrationCatalog.Prerequisites, "Proteção da fila verificada e diretório de coleta local configurado.");
        if (string.IsNullOrWhiteSpace(smtp["Host"]) || !MailAddress.TryCreate(smtp["From"], out _)
            || !int.TryParse(smtp["Port"] ?? "25", out var port) || port is < 1 or > 65535)
            return new(IntegrationCatalog.Missing, "Configure remetente, servidor e porta do serviço de e-mail.");
        return new(IntegrationCatalog.Prerequisites, "Proteção da fila, remetente e parâmetros SMTP verificados localmente.");
    }

    private void VerifyProtection()
    {
        var protector = protection.CreateProtector("Tonni.Integracao.Diagnostico");
        const string sample = "diagnostico-sintetico";
        if (protector.Unprotect(protector.Protect(sample)) != sample) throw new CryptographicException();
    }

    private static byte[] VerifyPdf()
    {
        var bytes = PdfReport.Create("Diagnóstico Tonni", ["Arquivo sintético para verificação do armazenamento privado."]);
        if (!bytes.AsSpan().StartsWith("%PDF-"u8)) throw new IOException();
        return bytes;
    }

    private async Task<Outcome> VerifyFilesAsync(CompanyIntegration integration, Guid check, CancellationToken ct)
    {
        var endpoint = configuration["Tonni:S3Endpoint"];
        var access = configuration["Tonni:S3AccessKey"];
        var secret = configuration["Tonni:S3SecretKey"];
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")
            || string.IsNullOrWhiteSpace(access) || string.IsNullOrWhiteSpace(secret))
            return new(IntegrationCatalog.Missing, "Configure o endereço e a conta de serviço do armazenamento privado.");
        using var store = new S3ObjectStore(endpoint, "tonni-" + product.Slug, access, secret);
        var key = $"{integration.CompanyId:N}/{integration.BranchId:N}/diagnosticos/{check:N}.pdf";
        var sample = VerifyPdf();
        await store.PutAsync(key, sample, "application/pdf", ct);
        try
        {
            var read = await store.GetAsync(key, ct);
            if (read is null || !sample.AsSpan().SequenceEqual(read)) throw new IOException();
        }
        finally { await store.DeleteAsync(key, ct); }
        return new(IntegrationCatalog.Connected, "PDF sintético gerado, gravado, conferido e removido no armazenamento privado.");
    }

    private static async Task<Outcome> VerifyEsocialAsync(TonniDb db, CompanyIntegration integration, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var profiles = await SstEsocialProfiles.Scope(db.SstEsocialProfiles.IgnoreQueryFilters().AsNoTracking(),
            integration.CompanyId, integration.BranchId).Where(row => row.Active && row.Environment == IntegrationCatalog.Testing).ToArrayAsync(ct);
        var employers = SstEsocialProfiles.Employers(db, integration.CompanyId, integration.BranchId);
        foreach (var profile in profiles)
        {
            var employer = await employers.SingleAsync(row => row.Id == profile.EmployerId, ct);
            if (SstEsocialProfiles.IsReady(profile, employer, await SstEsocialProfiles.LatestAsync(db, profile, ct), now))
                return new(IntegrationCatalog.Prerequisites, "A filial possui um perfil de empregador com conferência local vigente para homologação.");
        }
        return new(IntegrationCatalog.Missing, "Abra Empregador e certificado do eSocial e confira um perfil de homologação desta filial.");
    }

    private async Task<Outcome> VerifyProviderAsync(bool routes, CancellationToken ct)
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        if (routes)
        {
            var key = configuration["Tonni:OpenRouteKey"];
            if (string.IsNullOrWhiteSpace(key)) return new(IntegrationCatalog.Missing, "Configure a chave do provedor de mapas no servidor.");
            var path = await ExternalEstimates.EstimateRouteAsync(client, key,
                new(-19.9208, -43.9378, [new(1, "Praça da Liberdade, Belo Horizonte")]), ct);
            if (!path.Sequence.SequenceEqual([1])) throw new IOException();
            return new(IntegrationCatalog.Connected, "O provedor geocodificou um ponto público e devolveu a sequência esperada.");
        }
        var output = await ExternalEstimates.EstimateSolarAsync(client, new(-19.9208, -43.9378, 1, 14), ct);
        if (output.AnnualKwh <= 0) throw new IOException();
        return new(IntegrationCatalog.Connected, "O PVGIS devolveu a geração anual para o ponto de referência.");
    }
}
