using System.Data;
using System.Net;
using System.Net.Mail;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;

namespace Tonni.Worker;

public sealed class OutboxWorker(IServiceScopeFactory factory, IConfiguration config, ILogger<OutboxWorker> log, Product product,
    IDataProtectionProvider protection, IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var cleanup = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (DateTimeOffset.UtcNow >= cleanup)
                {
                    await using var scope = factory.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<TonniDb>();
                    var now = DateTimeOffset.UtcNow;
                    await db.LoginLimits.Where(row => row.Until < now).ExecuteDeleteAsync(stoppingToken);
                    await db.IdentityTokens.Where(row => row.Expires < now).ExecuteDeleteAsync(stoppingToken);
                    await db.Sessions.Where(row => row.Expires < now).ExecuteDeleteAsync(stoppingToken);
                    if (product.Slug == "energia-solar")
                        await scope.ServiceProvider.GetRequiredService<SolarCompanyExports>().PurgeExpiredAsync(stoppingToken);
                    cleanup = now.AddMinutes(15);
                }
                var identity = await ConsumeIdentityAsync(stoppingToken);
                if (!await ConsumeAsync(stoppingToken) && !identity) await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                log.LogWarning("Fila {Product} indisponível ({Error}).", product.Slug, error.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task<bool> ConsumeIdentityAsync(CancellationToken ct)
    {
        await using var scope = factory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TonniDb>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var mailTable = db.Table("fila_acesso");
        var available = IdentityModel.ScopesMailByCompany(product.Slug) && CompanyClosureColumn() is { } closedAt
            ? $" AND (expires <= UTC_TIMESTAMP(6) OR company_id IS NULL OR EXISTS (SELECT 1 FROM `{db.Table("empresa")}` e WHERE e.id = `{mailTable}`.company_id AND e.`{closedAt}` IS NULL))"
            : "";
        var select = $"SELECT * FROM `{mailTable}` WHERE done IS NULL AND failed IS NULL AND available <= UTC_TIMESTAMP(6){available} ORDER BY available, id LIMIT 1 FOR UPDATE SKIP LOCKED";
        var job = (await db.IdentityMails.FromSqlRaw(select).ToListAsync(ct)).SingleOrDefault();
        if (job is null) return false;
        var now = DateTimeOffset.UtcNow;
        if (job.CompanyId is { } company && now < job.Expires && !await LockOpenCompanyAsync(db, company, ct)) return false;
        job.Attempts++;
        if (now >= job.Expires)
        {
            job.Failed = now;
            job.LastError = "Expirado";
            job.Payload = "";
        }
        else
        {
            try
            {
                await SendAsync(IdentityOutbox.Read(protection, job.Payload), job.Id, ct);
                job.Done = now;
                job.LastError = null;
                job.Payload = "";
            }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                job.LastError = error.GetType().Name;
                if (job.Attempts >= 6) { job.Failed = now; job.Payload = ""; }
                else job.Available = now.AddSeconds(Math.Pow(2, job.Attempts) * 10);
                log.LogWarning("Falha no e-mail de acesso do segmento {Product}. Tentativa {Attempts}. ID {Job}.",
                    product.Slug, job.Attempts, job.Id);
            }
        }
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return true;
    }

    private async Task<bool> ConsumeAsync(CancellationToken ct)
    {
        await using var scope = factory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TonniDb>();
        await using var transaction = product.Slug is "climatizacao" or "agua-e-gas" or "extintores" or "sst" or "locacao"
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct) : await db.Database.BeginTransactionAsync(ct);
        var queueTable = db.Table("fila");
        var openCompany = CompanyClosureColumn() is { } closedAt
            ? $" AND EXISTS (SELECT 1 FROM `{db.Table("empresa")}` e WHERE e.id = `{queueTable}`.company_id AND e.`{closedAt}` IS NULL)"
            : "";
        var select = $"""
            SELECT * FROM `{queueTable}` WHERE done IS NULL AND failed IS NULL AND available <= UTC_TIMESTAMP(6){openCompany}
            ORDER BY available, id LIMIT 1 FOR UPDATE SKIP LOCKED
            """;
        var queue = await db.Jobs.FromSqlRaw(select).IgnoreQueryFilters().ToListAsync(ct);
        var job = queue.SingleOrDefault();
        if (job is null) return false;
        if (SenderDomain.Supports(product.Slug) && job.Kind == SenderDomain.Job)
        {
            var directory = scope.ServiceProvider.GetRequiredService<ExpansionDirectory>();
            var dns = scope.ServiceProvider.GetRequiredService<ISenderDns>();
            await ConsumeGenerationAsync(db, transaction, job, token => directory.DeliverSenderAsync(job, dns,
                (mail, cancel) => SendWithTimeoutAsync(new(mail.To, mail.Subject, mail.Body), job.Id, cancel, null, mail.From),
                token), "remetente", "configuracao", ct, preservePayload: true);
            return true;
        }
        if (product.Slug == "videoconferencia" && job.Kind == ExpansionMeetingMedia.CloseJob)
        {
            var services = scope.ServiceProvider;
            var media = services.GetRequiredService<ExpansionMeetingMedia>();
            using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("livekit-room");
            await ConsumeGenerationAsync(db, transaction, job, token => media.DisconnectAsync(job, client, token),
                ExpansionMeetingMedia.CloseJob, "reuniao", ct);
            return true;
        }
        if (product.Slug == "locacao" && job.Kind == RentalAccountClosure.JobKind)
        {
            var closure = scope.ServiceProvider.GetRequiredService<RentalAccountClosure>();
            await ConsumeGenerationAsync(db, transaction, job, token => closure.CompleteAsync(job, token),
                RentalAccountClosure.JobKind, "pedido", ct);
            return true;
        }
        if (!await LockOpenCompanyAsync(db, job.CompanyId, ct)) return false;
        if (product.Slug == "extintores" && job.Kind == NfeInvalidations.JobKind)
        {
            var request = await NfeInvalidations.ClaimAsync(db, job, ct);
            await transaction.CommitAsync(ct);
            if (request is not null)
            {
                var transport = scope.ServiceProvider.GetRequiredService<NfeTransport>();
                var outcome = await transport.RunInvalidationAsync(request, async (xml, token) =>
                {
                    request.RequestXml = xml;
                    await db.SaveChangesAsync(token);
                }, ct);
                await NfeInvalidations.FinishAsync(db, job, request, outcome, ct);
            }
            return true;
        }
        if (Nfe.Supports(product.Slug) && job.Kind == Nfe.JobKind(product.Slug))
        {
            var claim = await Nfe.ClaimAsync(db, job, ct);
            await transaction.CommitAsync(ct);
            if (claim is not null)
            {
                var transport = scope.ServiceProvider.GetRequiredService<NfeTransport>();
                var outcome = await transport.RunAsync(claim.Submission, claim.Query, ct);
                await Nfe.FinishAsync(db, job, claim.Submission, outcome, ct);
            }
            return true;
        }
        if (FiscalDocuments.Supports(product.Slug) && job.Kind == Nfse.JobKind(product.Slug))
        {
            var claim = await Nfse.ClaimAsync(db, job, ct);
            await transaction.CommitAsync(ct);
            if (claim is not null)
            {
                var submission = claim.Submission;
                var transport = scope.ServiceProvider.GetRequiredService<NfseTransport>();
                var outcome = await transport.RunAsync(job.CompanyId, job.BranchId, submission.DpsId, submission.Dps, claim.Query, ct);
                await Nfse.FinishAsync(db, job, submission, outcome, ct);
            }
            return true;
        }
        if (job.Kind == IntegrationCatalog.JobKind)
        {
            await scope.ServiceProvider.GetRequiredService<IntegrationDiagnostics>().ExecuteAsync(db, job, ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstEsocialProfiles.CheckJob)
        {
            await scope.ServiceProvider.GetRequiredService<SstEsocialExecution>().ProcessCheckAsync(db, job, ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstEsocialEvents.SignatureJob)
        {
            await scope.ServiceProvider.GetRequiredService<SstEsocialExecution>().ProcessSignatureAsync(db, job, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind is ClimateAutomation.Kind or ClimateMonthlyBills.Kind)
        {
            var services = scope.ServiceProvider;
            if (job.Kind == ClimateMonthlyBills.Kind)
                await ConsumeGenerationAsync(db, transaction, job, token => services.GetRequiredService<ClimateMonthlyBills>().ProcessAsync(job, token),
                    "clima", "bill", ct);
            else await ConsumeGenerationAsync(db, transaction, job, token => services.GetRequiredService<ClimateAutomation>().ProcessAsync(job, token),
                "clima", "order", ct);
            return true;
        }
        if (product.Slug == "extintores" && job.Kind == WorkshopExpenses.JobKind)
        {
            var expenses = scope.ServiceProvider.GetRequiredService<WorkshopExpenses>();
            await ConsumeGenerationAsync(db, transaction, job, token => expenses.ProcessAsync(job, token), WorkshopExpenses.JobKind, "conta", ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind == ClimateBilling.RecurrenceJob)
        {
            var billing = scope.ServiceProvider.GetRequiredService<ClimateBilling>();
            await ConsumeGenerationAsync(db, transaction, job, token => billing.ProcessRecurrenceAsync(job, token), "clima", "bill", ct);
            return true;
        }
        if (product.Slug == "energia-solar" && job.Kind == SolarCompanyExports.JobKind)
        {
            var exports = scope.ServiceProvider.GetRequiredService<SolarCompanyExports>();
            await ConsumeGenerationAsync(db, transaction, job, token => exports.GenerateAsync(job, token), SolarCompanyExports.JobKind, "exportacao", ct);
            return true;
        }
        if (product.Slug == "energia-solar" && job.Kind == SolarHandoverSignatures.JobKind)
        {
            var signatures = scope.ServiceProvider.GetRequiredService<SolarHandoverSignatures>();
            await ConsumeGenerationAsync(db, transaction, job, token => signatures.DeliverAsync(job, SendWithTimeoutAsync, token),
                "solar.assinatura", "convite", ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind == ClimateRenewalSignatures.JobKind)
        {
            var signatures = scope.ServiceProvider.GetRequiredService<ClimateRenewalSignatures>();
            await ConsumeGenerationAsync(db, transaction, job, token => signatures.DeliverAsync(job, SendWithTimeoutAsync, token),
                "clima.assinatura", "convite", ct);
            return true;
        }
        if (product.Slug == "agua-e-gas" && job.Kind == WaterSupplyBilling.Kind)
        {
            var billing = scope.ServiceProvider.GetRequiredService<WaterSupplyBilling>();
            await ConsumeGenerationAsync(db, transaction, job, token => billing.ProcessAsync(job, token), "agua", "receivable", ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind == ClimateReportDelivery.JobKind)
        {
            var reports = scope.ServiceProvider.GetRequiredService<ClimateReportDelivery>();
            var documents = scope.ServiceProvider.GetRequiredService<StageDocuments>();
            await ConsumeGenerationAsync(db, transaction, job, token => reports.PrepareTestAsync(job, documents, token),
                "clima.relatorio_os", "preparação de teste", ct);
            return true;
        }
        if (product.Slug == "seguranca" && job.Kind == SecurityReportDeliveries.JobKind)
        {
            var reports = scope.ServiceProvider.GetRequiredService<SecurityReportDeliveries>();
            await ConsumeGenerationAsync(db, transaction, job, token => reports.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), (email, cancel) => SendWithTimeoutAsync(new(email.Recipient, email.Subject, email.Body), email.Id, cancel), token),
                "seguranca.relatorio", "envio", ct);
            return true;
        }
        if (product.Slug == "agua-e-gas" && job.Kind == WaterDocumentDeliveries.JobKind)
        {
            var services = scope.ServiceProvider;
            var documents = services.GetRequiredService<WaterDocumentDeliveries>();
            await ConsumeGenerationAsync(db, transaction, job, token => documents.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), (outgoing, cancel) => DeliverWaterDocumentAsync(services, outgoing, cancel), token),
                "agua.documento", "envio", ct);
            return true;
        }
        if (product.Slug == "agua-e-gas" && job.Kind == WaterFiscalAccountant.JobKind)
        {
            var accountant = scope.ServiceProvider.GetRequiredService<WaterFiscalAccountant>();
            await ConsumeGenerationAsync(db, transaction, job, token => accountant.DeliverAsync(job, (outgoing, cancel) =>
                SendWithTimeoutAsync(new(outgoing.Recipient, outgoing.Subject, outgoing.Body), job.Id, cancel,
                    new(outgoing.FileName, "application/zip", outgoing.Attachment)), token),
                WaterFiscalAccountant.JobKind, "envio", ct, preservePayload: true);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstSmtpSettings.TestJob)
        {
            var smtp = scope.ServiceProvider.GetRequiredService<SstSmtpJobs>();
            var accepted = await smtp.RunTestAsync(job, ct);
            job.Attempts++;
            job.Done = accepted ? DateTimeOffset.UtcNow : null;
            job.Failed = accepted ? null : DateTimeOffset.UtcNow;
            job.LastError = accepted ? null : SstSmtpSettings.TestJob;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        Task SendSstAsync(IdentityMessage message, Guid id, CancellationToken token) => scope.ServiceProvider
            .GetRequiredService<SstSmtpJobs>().SendForBranchAsync(job, message, id, SendWithTimeoutAsync, token);
        if (product.Slug == "sst" && job.Kind == SstExamNotices.JobKind)
        {
            var notices = scope.ServiceProvider.GetRequiredService<SstExamNotices>();
            await ConsumeGenerationAsync(db, transaction, job, token => notices.DeliverAsync(job, SendSstAsync, token),
                "sst.exame", "convocacao", ct);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstExamNotices.EmployerJobKind)
        {
            var notices = scope.ServiceProvider.GetRequiredService<SstExamNotices>();
            await ConsumeGenerationAsync(db, transaction, job, token => notices.DeliverEmployerAsync(job, SendSstAsync, token),
                "sst.pcmso_empregador", "aviso", ct);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstArchiveMailDelivery.JobKind)
        {
            var delivery = scope.ServiceProvider.GetRequiredService<SstArchiveMailDelivery>();
            await ConsumeGenerationAsync(db, transaction, job, token => delivery.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), SendSstAsync, token), "sst.arquivo", "envio", ct);
            return true;
        }
        if (product.Slug == "sst" && job.Kind == SstPpeSignatures.JobKind)
        {
            var signatures = scope.ServiceProvider.GetRequiredService<SstPpeSignatures>();
            await ConsumeGenerationAsync(db, transaction, job, token => signatures.DeliverAsync(job, SendSstAsync, token),
                "sst.epi_assinatura", "convite", ct);
            return true;
        }
        if (product.Slug == "extintores" && job.Kind is ExtinguisherAgendaDocuments.JobKind or ExtinguisherRechargeDocuments.JobKind)
        {
            var services = scope.ServiceProvider;
            var recharge = job.Kind == ExtinguisherRechargeDocuments.JobKind;
            Task SendAsync(WorkshopDocumentEmail outgoing, CancellationToken cancellation) =>
                SendWithTimeoutAsync(new(outgoing.Recipient, outgoing.Subject, outgoing.Message), outgoing.Id, cancellation,
                    new(outgoing.FileName, "application/pdf", outgoing.Content));
            await ConsumeGenerationAsync(db, transaction, job, token => recharge
                ? services.GetRequiredService<ExtinguisherRechargeDocuments>().DeliverAsync(job, SendAsync, token)
                : services.GetRequiredService<ExtinguisherAgendaDocuments>().DeliverAsync(job, SendAsync, token),
                recharge ? "oficina.plano_recarga" : "oficina.agenda", recharge ? "envio_plano" : "envio_os", ct);
            return true;
        }
        if (product.Slug == "extintores" && job.Kind == WorkshopCertificateLinks.DeliveryJob)
        {
            var services = scope.ServiceProvider;
            var certificates = services.GetRequiredService<WorkshopCertificateLinks>();
            await ConsumeGenerationAsync(db, transaction, job, token => certificates.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), (outgoing, cancellation) => DeliverWorkshopCertificateAsync(services, outgoing, cancellation), token),
                "oficina.certificado", "envio", ct);
            return true;
        }
        if (ReceivableReminders.Supports(product.Slug) && job.Kind is ReceivableReminders.PlanJob or ReceivableReminders.SendJob)
        {
            var services = scope.ServiceProvider;
            var reminders = services.GetRequiredService<ReceivableReminders>();
            if (job.Kind == ReceivableReminders.PlanJob)
                await ConsumeGenerationAsync(db, transaction, job, token => reminders.PlanAsync(job, token), "recebivel.regua", "filial", ct);
            else
                await ConsumeGenerationAsync(db, transaction, job, token => reminders.DeliverAsync(job, (outgoing, cancel) =>
                {
                    if (outgoing.Channel == ReceivableReminders.Email)
                        return SendWithTimeoutAsync(new(outgoing.Address, outgoing.Subject, outgoing.Message), outgoing.Id, cancel);
                    var webhook = services.GetRequiredService<ReceivableReminderChannels>().Webhook(outgoing.Branch) ?? throw new AccessDenied();
                    return SendWhatsAppAsync(services, webhook, outgoing.Id, outgoing.Address, outgoing.Subject, outgoing.Message, cancel);
                }, token), "recebivel.regua", "envio", ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind is ClimateFeedback.EmailJob or ClimateFeedback.WhatsAppJob)
        {
            var services = scope.ServiceProvider;
            var feedback = services.GetRequiredService<ClimateFeedback>();
            await ConsumeGenerationAsync(db, transaction, job, token => feedback.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), (outgoing, cancel) =>
                {
                    if (!outgoing.WhatsApp)
                        return SendWithTimeoutAsync(new(outgoing.Destination, outgoing.Subject, outgoing.Message), outgoing.Id, cancel);
                    var webhook = services.GetRequiredService<ClimateFeedbackChannels>().WhatsApp(outgoing.Branch) ?? throw new AccessDenied();
                    return SendWhatsAppAsync(services, webhook, outgoing.Id, outgoing.Destination, outgoing.Subject, outgoing.Message, cancel);
                }, token), "clima.avaliacao", "convite", ct);
            return true;
        }
        if (product.Slug == "climatizacao" && job.Kind is ClimateMonitoringOfferNotices.EmailJob or ClimateMonitoringOfferNotices.WhatsAppJob)
        {
            var services = scope.ServiceProvider;
            var notices = services.GetRequiredService<ClimateMonitoringOfferNotices>();
            await ConsumeGenerationAsync(db, transaction, job, token => notices.DeliverAsync(job, config["Tonni:PublicOrigin"],
                environment.IsDevelopment(), (outgoing, cancel) =>
                {
                    if (!outgoing.WhatsApp)
                        return SendWithTimeoutAsync(new(outgoing.Address, outgoing.Subject, outgoing.Body), outgoing.Job, cancel);
                    var webhook = services.GetRequiredService<ClimateMonitoringOfferChannels>().WhatsApp(outgoing.Branch) ?? throw new AccessDenied();
                    return SendWhatsAppAsync(services, webhook, outgoing.Job, outgoing.Address, outgoing.Subject, outgoing.Body, cancel);
                }, token), "clima.cobranca_monitoramento", "proposta", ct);
            return true;
        }
        if (product.Slug == "locacao" && job.Kind == RentalReminders.DailyJobKind)
        {
            var reminders = scope.ServiceProvider.GetRequiredService<RentalReminders>();
            await ConsumeGenerationAsync(db, transaction, job, token => reminders.PlanDailyAsync(job, token),
                "locacao.aviso_diario", "filial", ct);
            return true;
        }
        if (product.Slug == "locacao" && job.Kind == RentalReminders.JobKind)
        {
            var services = scope.ServiceProvider;
            var reminders = services.GetRequiredService<RentalReminders>();
            await ConsumeGenerationAsync(db, transaction, job, token => reminders.DeliverAsync(job,
                (outgoing, cancellation) => DeliverRentalAsync(services, outgoing, cancellation), token), "locacao", "reminder", ct);
            return true;
        }
        if (product.Slug == "locacao" && job.Kind is RentalCalendar.ScanJob or RentalCalendar.EventJob)
        {
            var calendar = scope.ServiceProvider.GetRequiredService<RentalCalendar>();
            var remote = scope.ServiceProvider.GetRequiredService<IRentalCalendarRemote>();
            await ConsumeGenerationAsync(db, transaction, job, token => calendar.ProcessAsync(job, remote, token),
                "locacao.agenda_google", "origem", ct);
            return true;
        }
        if (product.Slug == "locacao" && job.Kind is RentalReportSchedules.PlanJob or RentalReportSchedules.SendJob)
        {
            var reports = scope.ServiceProvider.GetRequiredService<RentalReportSchedules>();
            if (job.Kind == RentalReportSchedules.PlanJob)
                await ConsumeGenerationAsync(db, transaction, job, token => reports.PlanAsync(job, token), "locacao.relatorio_agenda", "execucao", ct);
            else
                await ConsumeGenerationAsync(db, transaction, job, token => reports.DeliverAsync(job, (outgoing, cancel) =>
                    SendWithTimeoutAsync(new(outgoing.Recipient, outgoing.Subject, outgoing.Body), outgoing.Id, cancel,
                        new(outgoing.Name, outgoing.MediaType, outgoing.Content)), token), "locacao.relatorio_agenda", "execucao", ct);
            return true;
        }
        job.Attempts++;
        var sendingBatch = job.Kind == "esocial.envio";
        if (sendingBatch)
        {
            job.Failed = DateTimeOffset.UtcNow;
            job.LastError = "EsocialEnvioEmVerificacao";
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        try
        {
            if (job.Kind is "esocial.envio" or "esocial.consulta")
            {
                if (product.Slug != "sst") throw new InvalidOperationException("Envio de SST fora do segmento.");
                job.Payload = await scope.ServiceProvider.GetRequiredService<SstEsocialExecution>().SendAsync(db, job, ct);
            }
            else if (job.Kind is "convite" or "email")
            {
                await SendAsync(job, ct);
                job.Payload = "{}";
            }
            else throw new InvalidOperationException("Tipo de mensagem indisponível.");
            job.Done = DateTimeOffset.UtcNow;
            job.Failed = null;
            job.LastError = null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            if (sendingBatch && product.Slug == "sst")
                await SstEsocialExecution.RecordSendFailureAsync(db, job, error is EsocialProfileChanged, ct);
            job.LastError = error.GetType().Name;
            if (sendingBatch || error is EsocialProfileChanged || job.Attempts >= 6) job.Failed = DateTimeOffset.UtcNow;
            else job.Available = DateTimeOffset.UtcNow.AddSeconds(Math.Pow(2, job.Attempts) * 10);
            log.LogWarning("Falha na ação {Kind} do segmento {Product}. Tentativa {Attempts}. ID {Job}.",
                job.Kind, product.Slug, job.Attempts, job.Id);
        }
        await db.SaveChangesAsync(ct);
        if (!sendingBatch) await transaction.CommitAsync(ct);
        return true;
    }

    private string? CompanyClosureColumn() => product.Slug switch
    {
        "energia-solar" => "solar_closed_at",
        "locacao" => "rental_closed_at",
        _ => null
    };

    private Task<bool> LockOpenCompanyAsync(TonniDb db, Guid company, CancellationToken ct) => product.Slug switch
    {
        "energia-solar" => DbScope.LockOpenSolarCompanyAsync(db, company, ct),
        "locacao" => DbScope.LockOpenRentalCompanyAsync(db, company, ct),
        _ => Task.FromResult(true)
    };

    private async Task ConsumeGenerationAsync(TonniDb db, IDbContextTransaction transaction, QueuedJob job,
        Func<CancellationToken, Task<Guid?>> process, string errorPrefix, string resultKey, CancellationToken ct, bool preservePayload = false)
    {
        const string savepoint = "antes_geracao";
        await transaction.CreateSavepointAsync(savepoint, ct);
        try
        {
            var result = await process(ct);
            var outcome = result.HasValue ? "Gerada" : "Substituída";
            if (!preservePayload)
                job.Payload = JsonSerializer.Serialize(new Dictionary<string, object?> { [resultKey] = result, ["outcome"] = outcome });
            job.Done = DateTimeOffset.UtcNow;
            job.LastError = null;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            await transaction.RollbackToSavepointAsync(savepoint, ct);
            db.ChangeTracker.Clear();
            db.Jobs.Attach(job);
            var now = DateTimeOffset.UtcNow;
            job.LastError = errorPrefix + (error switch
            {
                AccessDenied => ".permissao",
                InvalidData or MissingRecord => ".dados",
                _ => ".falha"
            });
            if (job.LastError != errorPrefix + ".falha" || job.Attempts >= 5) job.Failed = now;
            else job.Available = now.AddSeconds(Math.Pow(2, job.Attempts + 1) * 10);
            var databaseError = error as MySqlException ?? error.InnerException as MySqlException;
            log.LogWarning("A tarefa {Kind} encontrou {Code} na tentativa {Attempt}. ID {Job}. Tipo {ErrorType}. Código MySQL {DatabaseCode}.",
                job.Kind, job.LastError, job.Attempts + 1, job.Id, error.GetType().Name, databaseError?.Number);
        }
        job.Attempts++;
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    private async Task SendAsync(QueuedJob job, CancellationToken ct)
    {
        using var json = JsonDocument.Parse(job.Payload);
        var values = json.RootElement;
        await SendAsync(new IdentityMessage(values.GetProperty("Email").GetString()!, values.GetProperty("Title").GetString()!,
            values.GetProperty("Message").GetString()!), job.Id, ct);
    }

    private Task DeliverWorkshopCertificateAsync(IServiceProvider services, WorkshopCertificateOutgoing outgoing, CancellationToken ct)
    {
        if (outgoing.Channel == WorkshopCertificateLinks.Email)
            return SendWithTimeoutAsync(new(outgoing.Recipient, outgoing.Subject, outgoing.Message), outgoing.Dispatch, ct);
        var configured = services.GetRequiredService<WorkshopCertificateWhatsApp>().Webhook(outgoing.Branch, environment.IsDevelopment())
            ?? throw new InvalidOperationException("Configure o provedor de WhatsApp de Extintores nesta filial.");
        return SendWhatsAppAsync(services, configured, outgoing.Dispatch, outgoing.Recipient, outgoing.Subject, outgoing.Message, ct);
    }

    private Task DeliverWaterDocumentAsync(IServiceProvider services, WaterDocumentOutgoing outgoing, CancellationToken ct)
    {
        if (outgoing.Channel == WaterDocumentDeliveries.Email)
            return SendWithTimeoutAsync(new(outgoing.Address, outgoing.Subject, outgoing.Body), outgoing.Id, ct);
        var configured = services.GetRequiredService<WaterDocumentChannels>().Webhook(outgoing.Branch, environment.IsDevelopment())
            ?? throw new InvalidOperationException("Configure o provedor de WhatsApp de Água e Gás nesta filial.");
        return SendWhatsAppAsync(services, configured, outgoing.Id, outgoing.Address, outgoing.Subject, outgoing.Body, ct);
    }

    private Task DeliverRentalAsync(IServiceProvider services, RentalOutgoingReminder outgoing, CancellationToken ct)
    {
        if (outgoing.Channel == RentalReminders.Email)
            return SendWithTimeoutAsync(new(outgoing.Recipient, outgoing.Subject, outgoing.Message), outgoing.Dispatch, ct);
        var configured = services.GetRequiredService<RentalReminderChannels>().Webhook(outgoing.Branch) ?? throw new AccessDenied();
        return SendWhatsAppAsync(services, configured, outgoing.Dispatch, outgoing.Recipient, outgoing.Subject, outgoing.Message, ct);
    }

    private static async Task SendWhatsAppAsync(IServiceProvider services, WhatsAppWebhook configured, Guid dispatch, string phone,
        string subject, string message, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(14));
        using var request = new HttpRequestMessage(HttpMethod.Post, configured.Endpoint);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", configured.Token);
        request.Headers.Add("Idempotency-Key", dispatch.ToString("D"));
        request.Content = JsonContent.Create(new { id = dispatch, phone, subject, message });
        using var client = services.GetRequiredService<IHttpClientFactory>().CreateClient("whatsapp");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
    }

    private Task SendWithTimeoutAsync(IdentityMessage message, Guid id, CancellationToken ct) => SendWithTimeoutAsync(message, id, ct, null);

    private sealed record MailAttachment(string Name, string MediaType, byte[] Content);

    private async Task SendWithTimeoutAsync(IdentityMessage message, Guid id, CancellationToken ct, MailAttachment? outgoing, string? verifiedSender = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(14));
        await SendAsync(message, id, timeout.Token, outgoing, verifiedSender);
    }

    private async Task SendAsync(IdentityMessage message, Guid id, CancellationToken ct, MailAttachment? outgoing = null, string? verifiedSender = null)
    {
        var options = config.GetSection("Tonni:Smtp");
        using var mail = new MailMessage(verifiedSender ?? options["From"] ?? "noreply@tonni.test", message.Email, message.Title, message.Message);
        mail.Headers["Message-ID"] = $"<{id:N}@tonni>";
        if (outgoing is not null)
            mail.Attachments.Add(new System.Net.Mail.Attachment(new MemoryStream(outgoing.Content, writable: false), outgoing.Name, outgoing.MediaType));
        if (environment.IsDevelopment() && options["PickupDirectory"] is { Length: > 0 } pickup)
        {
            using var local = new SmtpClient { DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory,
                PickupDirectoryLocation = Directory.CreateDirectory(Path.GetFullPath(pickup)).FullName };
            await local.SendMailAsync(mail, ct);
            return;
        }
        using var smtp = new SmtpClient(options["Host"] ?? throw new InvalidOperationException("Servidor SMTP ausente."), options.GetValue("Port", 25))
        { EnableSsl = options.GetValue("Ssl", false), Timeout = 12000 };
        if (options["User"] is { Length: > 0 } user) smtp.Credentials = new NetworkCredential(user, options["Password"]);
        await smtp.SendMailAsync(mail, ct);
    }
}
