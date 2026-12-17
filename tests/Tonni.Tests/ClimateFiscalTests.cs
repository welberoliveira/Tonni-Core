using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ClimateFinancialAndFiscalPermissionsSeparateConsultationConfigurationAndIssue()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var technicianId = (await SignIn(db, "tecnico")).User.Id;
        var branch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fiscal " + stamp, "Belo Horizonte", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, branch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var team = new TeamAdministration(db, admin, audit, product, new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var billing = new ClimateBilling(db, admin, audit, product);
        var work = new WorkService(db, admin, audit, product);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var iso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var client = await company.AddClientAsync(new("Tomador fictício " + stamp, "13333000000100", "Endereço fictício", "", ""), ct);
        var order = await work.CreateAsync(new("Ordem fiscal " + stamp, client, admin.User.Id, today), ct);
        await Register("locais", new() { ["local"] = "Local fictício", ["ambiente"] = "Sala fictícia" });
        await Register("equipamentos", new() { ["equipamento"] = "AT001", ["capacidade"] = "12000" });
        await Register("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" });
        await Register("pmoc", new() { ["responsavel"] = "Técnico", ["atividade"] = "Limpeza", ["revisao"] = iso });
        await Register("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" });
        await Register("ordens", new() { ["servico"] = "Limpeza", ["temperatura"] = "21" });
        await Register("historico", new() { ["conclusao"] = "Manutenção fictícia concluída." });
        var charge = new Dictionary<string, string?> { ["valor"] = "100.00", ["vencimento"] = iso };

        var draftInput = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Services, $"{FiscalDocuments.ClimateOrderSource}:{order:D}",
            FiscalDocuments.Sandbox, ServiceCode: "140101", ServiceDescription: "Limpeza fictícia");
        var issuer = new FiscalIssuerInput("Emitente fictício", "92123456000100", "12345", "3106200", "Rua fictícia, 100", "30000-000", 0);
        var basePermissions = new[] { Permission.Operations, Permission.Finance, ClimatePermissions.FinanceReadOnly, ClimatePermissions.FiscalCustom };
        var profile = new TeamAccessModelInput(branch, "Configuração fiscal " + stamp, "", Roles.Administrator,
            [..basePermissions, ClimatePermissions.FiscalRead, ClimatePermissions.FiscalConfigure]);
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            profile with { Permissions = [..basePermissions, ClimatePermissions.FiscalConfigure] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => team.SaveAccessModelAsync(null,
            profile with { Permissions = [..profile.Permissions!, ClimatePermissions.FinanceDefault] }, ct));
        var model = await team.SaveAccessModelAsync(null, profile, ct);
        var member = new Membership { AccountId = technicianId, CompanyId = admin.CompanyId, BranchId = branch,
            Role = Roles.Technician, Permissions = [Permission.Operations], Active = true };
        db.Memberships.Add(member);
        await db.SaveChangesAsync(ct);
        await team.UpdateMemberAsync(member.Id, new(Roles.Administrator, [], true, member.Version, null, Model: new(model, 1)), ct);

        var configurator = await SignIn(db, "tecnico", matrix.CompanyId, branch);
        var configuration = new FiscalDocuments(db, configurator, new(db, configurator), product);
        await configuration.SaveIssuerAsync(issuer, ct);
        var settings = (await configuration.ClimateConfigurationAsync(ct)).Input;
        await configuration.SaveClimateConfigurationAsync(settings with { ServiceCode = "140101", TestingSeries = 800 }, ct);
        Assert.Equal(800, (await configuration.ClimateConfigurationAsync(ct)).Numbering?.Series);
        await Assert.ThrowsAsync<AccessDenied>(() => configuration.PreviewAsync(null, draftInput, ct));
        var view = await work.GetAsync(order, false, ct);
        var restrictedWork = new WorkService(db, configurator, new(db, configurator), product);
        await Assert.ThrowsAsync<AccessDenied>(() =>
            restrictedWork.AdvanceAsync(order, new(Guid.NewGuid(), view.Order.Version, "recebimentos", charge), false, ct));

        await Register("recebimentos", charge);
        var bill = (await billing.ByOrderAsync(order, ct))!.Value;
        var emitter = await ApplyAsync([ClimatePermissions.FiscalRead, ClimatePermissions.FiscalIssue]);
        var fiscal = new FiscalDocuments(db, emitter, new(db, emitter), product);
        await Assert.ThrowsAsync<AccessDenied>(() => fiscal.SaveIssuerAsync(issuer, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => fiscal.SaveClimateConfigurationAsync(settings, ct));
        var preview = await fiscal.PreviewAsync(null, draftInput, ct);
        var draft = await fiscal.SaveAsync(null, draftInput with { Fingerprint = preview.Fingerprint }, ct);
        Assert.Equal(bill, preview.Snapshot.Item.ClimateBillId);
        var readOnlyBilling = new ClimateBilling(db, emitter, new(db, emitter), product);
        var detail = await readOnlyBilling.GetAsync(bill, ct);
        await Assert.ThrowsAsync<AccessDenied>(() => readOnlyBilling.PayAsync(bill, new(Guid.NewGuid(), detail.Bill.Version, today, 25m, "Pix", null), ct));
        var costs = new ClimateCosts(db, emitter, new(db, emitter), product);
        var rates = await costs.RatesAsync(ct);
        await Assert.ThrowsAsync<AccessDenied>(() => costs.SetRatesAsync(rates, ct));
        var fiscalDetail = await fiscal.GetAsync(draft, 1, ct);
        Assert.Equal(FiscalDocuments.Checked, (await fiscal.SimulateAsync(draft, Guid.NewGuid(), fiscalDetail.Header.Version, ct)).Status);

        var reader = await ApplyAsync([ClimatePermissions.FiscalRead], Roles.Technician);
        var consultation = new FiscalDocuments(db, reader, new(db, reader), product);
        Assert.Single((await consultation.ListAsync(stamp, null, null, 1, ct)).Items);
        Assert.Contains("SEM VALOR FISCAL", Encoding.Latin1.GetString((await consultation.DocumentAsync(draft, null, ct)).Bytes));
        Assert.Equal("140101", (await consultation.ClimateConfigurationAsync(ct)).Input.ServiceCode);
        await Assert.ThrowsAsync<AccessDenied>(() => consultation.SetArchivedAsync(draft, 1, true, "Teste", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => new Nfse(db, reader, new(db, reader), consultation, new NfseTransport((_, _) => throw new InvalidOperationException("O teste deve bloquear o acesso antes do transporte.")))
            .QueueAsync(draft, 1, Guid.NewGuid(), [], ct));
        var withoutFiscal = await ApplyAsync([]);
        await Assert.ThrowsAsync<AccessDenied>(() => new FiscalDocuments(db, withoutFiscal, new(db, withoutFiscal), product).GetAsync(draft, 1, ct));
        await transaction.RollbackAsync(ct);

        async Task Register(string stage, Dictionary<string, string?> fields)
        {
            var current = await work.GetAsync(order, false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, fields), false, ct);
        }

        async Task<Access> ApplyAsync(string[] actions, string role = Roles.Administrator)
        {
            var row = await db.Memberships.AsNoTracking().SingleAsync(row => row.Id == member.Id, ct);
            await team.UpdateMemberAsync(row.Id, new(role, [..basePermissions, ..actions], true, row.Version, null), ct);
            return await SignIn(db, "tecnico", matrix.CompanyId, branch);
        }
    }

    [Fact]
    public async Task ClimateFiscalBindsCompletedOrdersAndMonthlyBillsAndTracksTheDpsInTheQueue()
    {
        var product = Products.Find("climatizacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var matrix = await SignIn(db, "admin");
        var newBranch = await new CompanyService(db, matrix, new(db, matrix)).AddBranchAsync("Filial fictícia de NFS-e", "Belo Horizonte", ct);
        var admin = await SignIn(db, "admin", matrix.CompanyId, newBranch);
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var work = new WorkService(db, admin, audit, product);
        var assets = new ClimateAssets(db, admin, audit, product);
        var plans = new ClimatePlans(db, admin, audit, work, product);
        var billing = new ClimateBilling(db, admin, audit, product);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var marker = Guid.NewGuid().ToString("N")[..8];
        const string clientTaxId = "13333000000100";
        var client = await company.AddClientAsync(new("Tomador fictício " + marker, clientTaxId, "Endereço de demonstração", "", ""), ct);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var iso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var order = await work.CreateAsync(new("Manutenção fictícia " + marker, client, admin.User.Id, today.AddDays(3)), ct);
        var input = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Services, $"{FiscalDocuments.ClimateOrderSource}:{order:D}", FiscalDocuments.Sandbox,
            ServiceCode: "140101", ServiceDescription: "Manutenção de demonstração");
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(null, input, ct));
        await Register("locais", new() { ["local"] = "Local fictício", ["ambiente"] = "Sala fictícia" });
        await Register("equipamentos", new() { ["equipamento"] = "AT001", ["capacidade"] = "12000" });
        await Register("contratos", new() { ["contrato"] = "Avulso", ["frequencia"] = "30" });
        await Register("pmoc", new() { ["responsavel"] = "Técnico fictício", ["atividade"] = "Limpeza", ["revisao"] = iso });
        await Register("agenda", new() { ["visita"] = iso, ["janela"] = "Manhã" });
        await Register("ordens", new() { ["servico"] = "Limpeza", ["temperatura"] = "21" });
        await Register("historico", new() { ["conclusao"] = "Manutenção fictícia concluída." });
        await Register("recebimentos", new() { ["valor"] = "255.50", ["vencimento"] = iso });
        var bill = await db.ClimateBills.AsNoTracking().SingleAsync(row => row.OrderId == order && row.EventId != null, ct);

        var issuer = await fiscal.IssuerAsync(ct);
        var issuerInput = new FiscalIssuerInput("Emitente fictício " + marker, "92123456000100", "12345", "3106200", "Rua fictícia, 100", "30000-000", issuer.Version);
        var initial = await fiscal.ClimateConfigurationAsync(ct);
        Assert.Null(initial.Numbering);
        await fiscal.SaveIssuerAsync(issuerInput, ct);
        Assert.Contains(await fiscal.SourcesAsync(marker, input.Source, ct), row => row.Key == input.Source);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(null, input with { Kind = FiscalDocuments.Goods }, ct));
        var preview = await fiscal.PreviewAsync(null, input, ct);
        Assert.Equal(255.50m, preview.Snapshot.Item.Total);
        Assert.Equal(bill.Id, preview.Snapshot.Item.ClimateBillId);
        Assert.Equal("92123456000100", preview.Snapshot.ClimateService!.Issuer.Cnpj);
        var save = input with { Fingerprint = preview.Fingerprint };
        var draft = await fiscal.SaveAsync(null, save, ct);
        Assert.Equal(draft, await fiscal.SaveAsync(null, save, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveAsync(null, save with { Operation = Guid.NewGuid() }, ct));

        var old = await fiscal.GetAsync(draft, 1, ct);
        var simulation = Guid.NewGuid();
        Assert.Equal(FiscalDocuments.Checked, (await fiscal.SimulateAsync(draft, simulation, old.Header.Version, ct)).Status);
        Assert.Equal(FiscalDocuments.Checked, (await fiscal.SimulateAsync(draft, simulation, old.Header.Version, ct)).Status);
        var issuerCurrent = await fiscal.IssuerAsync(ct);
        await fiscal.SaveIssuerAsync(issuerInput with { Version = issuerCurrent.Version, Address = "Novo endereço fictício" }, ct);
        var changed = await fiscal.GetAsync(draft, 1, ct);
        var rejection = await fiscal.SimulateAsync(draft, Guid.NewGuid(), changed.Header.Version, ct);
        Assert.Equal(FiscalDocuments.Rejected, rejection.Status);
        var newer = await fiscal.GetAsync(draft, 1, ct);
        var edit = input with { Version = newer.Header.Version, ServiceDescription = "Manutenção fictícia revisada" };
        var revision = await fiscal.PreviewAsync(draft, edit, ct);
        await fiscal.SaveAsync(draft, edit with { Fingerprint = revision.Fingerprint }, ct);
        var document = await fiscal.DocumentAsync(draft, null, ct);
        Assert.Contains("SEM VALOR FISCAL", Encoding.Latin1.GetString(document.Bytes));
        Assert.Contains("Novo endereço fictício", Encoding.Latin1.GetString(document.Bytes));
        Assert.Contains("Rua fictícia", Encoding.Latin1.GetString((await fiscal.DocumentAsync(draft, 1, ct)).Bytes));

        var place = await assets.SaveAsync("locais", null, new() { ParentId = client, Name = "Prédio de teste", Address = "Rua fictícia" }, ct);
        var room = await assets.SaveAsync("ambientes", null, new() { ParentId = place, Name = "Sala de teste", Kind = "Escritório" }, ct);
        var model = await assets.SaveAsync("modelos-equipamentos", null, new() { Name = "Modelo " + marker, Manufacturer = "Fictício", Kind = "Split", Capacity = 12000 }, ct);
        var equipment = await assets.SaveAsync("equipamentos", null, new() { ParentId = room, ModelId = model, Code = "QA" + marker, Serial = marker, Capacity = 12000 }, ct);
        var contract = await plans.SaveContractAsync(null, new(Guid.NewGuid(), client, "Contrato " + marker, "Manutenção mensal fictícia", today,
            today.AddMonths(6), 1, 300, [equipment]), ct);
        var due = Assert.IsType<DateOnly>((await billing.StatusAsync(contract, ct)).Next);
        var monthly = await billing.GenerateMonthlyAsync(contract, due, ct);
        var production = input with { Operation = Guid.NewGuid(), Source = $"{FiscalDocuments.ClimateContractSource}:{monthly:D}", Environment = FiscalDocuments.Production };
        var monthlyPreview = await fiscal.PreviewAsync(null, production, ct);
        Assert.Equal(300m, monthlyPreview.Snapshot.Item.Total);
        Assert.Equal(new DateOnly(due.Year, due.Month, 1), monthlyPreview.Snapshot.Item.Period);
        var productionDraft = await fiscal.SaveAsync(null, production with { Fingerprint = monthlyPreview.Fingerprint }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.SimulateAsync(productionDraft, Guid.NewGuid(), 1, ct));

        using var signingKey = RSA.Create(2048);
        using var certificate = new CertificateRequest("CN=Emissor Fictício", signingKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        var testCert = Path.GetTempFileName();
        var testSchema = Path.ChangeExtension(testCert, ".xsd");
        try
        {
            File.WriteAllBytes(testCert, certificate.Export(X509ContentType.Pkcs12));
            File.WriteAllText(testSchema, """
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.sped.fazenda.gov.br/nfse">
                  <xs:element name="DPS" type="xs:anyType"/>
                </xs:schema>
                """);
            var schema = Environment.GetEnvironmentVariable("TONNI_TEST_NFSE_DPS_XSD") ?? testSchema;
            var transport = new NfseTransport((_, _) => new(testCert, null, schema));
            var nfse = new Nfse(db, admin, audit, fiscal, transport);
            var previous = RandomNumberGenerator.GetInt32(100000, 999999);
            const int series = 7626;
            const string nbs = "120066000";
            var rules = (await fiscal.ClimateConfigurationAsync(ct)).Input with
            {
                TestingSeries = series, ExternalLast = previous, ServiceCode = "140101", Nbs = nbs, SimpleOption = 1, SpecialRegime = 0
            };
            await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveClimateConfigurationAsync(rules with { IssuerVersion = initial.Input.IssuerVersion }, ct));
            await Assert.ThrowsAsync<InvalidData>(() => fiscal.SaveClimateConfigurationAsync(rules with { SimpleAssessment = 1 }, ct));
            await fiscal.SaveClimateConfigurationAsync(rules, ct);
            var settings = await fiscal.ClimateConfigurationAsync(ct);
            Assert.Equal(previous + 1L, settings.Numbering?.Next);
            await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveClimateConfigurationAsync(rules, ct));
            await Assert.ThrowsAsync<InvalidData>(() => fiscal.SaveClimateConfigurationAsync(settings.Input with { ExternalLast = previous - 1 }, ct));
            var current = await fiscal.GetAsync(draft, 1, ct);
            var sending = Guid.NewGuid();
            byte[] Dps(long number, string? serviceNbs = nbs, int declaredSeries = series, int idSeries = series) =>
                SignedDps(string.Create(CultureInfo.InvariantCulture, $"DPS3106200292123456000100{idSeries:D5}{number:D15}"),
                    number.ToString(CultureInfo.InvariantCulture), today, clientTaxId, revision.Snapshot.ClimateService!.Description,
                    signingKey, certificate, series: declaredSeries, nbs: serviceNbs);
            var xml = Dps(previous + 1L);
            await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(productionDraft, 1, Guid.NewGuid(), xml, ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => nfse.QueueAsync(draft, current.Header.Version, sending, xml, ct));
            var update = edit with { ServiceCode = null, Version = current.Header.Version };
            var withRules = await fiscal.PreviewAsync(draft, update, ct);
            Assert.Equal("140101", withRules.Snapshot.ClimateService?.Code);
            Assert.Equal(nbs, withRules.Snapshot.ClimateService?.Tax?.Nbs);
            var otherService = await fiscal.PreviewAsync(draft, update with { ServiceCode = "140102" }, ct);
            Assert.Null(otherService.Snapshot.ClimateService?.Tax?.Nbs);
            await fiscal.SaveAsync(draft, update with { Fingerprint = withRules.Fingerprint }, ct);
            current = await fiscal.GetAsync(draft, 1, ct);
            Assert.Contains(nbs, Encoding.Latin1.GetString((await fiscal.DocumentAsync(draft, null, ct)).Bytes));
            Assert.DoesNotContain(nbs, Encoding.Latin1.GetString((await fiscal.DocumentAsync(draft, 1, ct)).Bytes));
            await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(draft, current.Header.Version, sending, Dps(previous + 1L, "111111111"), ct));
            await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(draft, current.Header.Version, sending, Dps(previous + 1L, idSeries: series + 1), ct));
            await Assert.ThrowsAsync<ConcurrentEdit>(() => nfse.QueueAsync(draft, current.Header.Version, sending, Dps(previous), ct));
            var changedAmount = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(xml).Replace("255.50", "255.51", StringComparison.Ordinal));
            await Assert.ThrowsAsync<InvalidData>(() => nfse.QueueAsync(draft, current.Header.Version, sending, changedAmount, ct));
            Assert.Equal(sending, await nfse.QueueAsync(draft, current.Header.Version, sending, xml, ct));
            Assert.Equal(sending, await nfse.QueueAsync(draft, current.Header.Version, sending, xml, ct));
            Assert.Equal(Nfse.Pending, Assert.Single(await nfse.RowsAsync(draft, ct)).Status);
            var queuedNumber = (await fiscal.ClimateConfigurationAsync(ct)).Numbering!;
            Assert.Equal(((long)previous, previous + 1L, (long?)(previous + 2L)), (queuedNumber.ExternalLast, queuedNumber.LocalLast, queuedNumber.Next));
            await fiscal.SaveClimateConfigurationAsync(settings.Input with { TestingSeries = series + 1 }, ct);
            var otherSeries = await fiscal.ClimateConfigurationAsync(ct);
            Assert.Equal(0L, otherSeries.Numbering?.ExternalLast);
            await fiscal.SaveClimateConfigurationAsync(otherSeries.Input with { TestingSeries = series }, ct);
            Assert.Equal(queuedNumber, (await fiscal.ClimateConfigurationAsync(ct)).Numbering);
            await Assert.ThrowsAsync<InvalidData>(() => fiscal.SetArchivedAsync(draft, current.Header.Version + 1, true, "Teste", ct));
            var kind = Nfse.JobKind(product.Slug);
            // O worker atualiza a fila. Este contexto da aplicação persiste apenas o retorno fiscal dentro do teste.
            var job = await db.Jobs.AsNoTracking().SingleAsync(row => row.Kind == kind && row.Payload.Contains(sending.ToString()), ct);
            Assert.Null(job.Done);
            Assert.Equal(new NfseJob(sending, false), System.Text.Json.JsonSerializer.Deserialize<NfseJob>(job.Payload));
            await Assert.ThrowsAsync<MissingRecord>(() => nfse.InvoiceAsync(draft, sending, ct));
            Assert.Equal(0, (await fiscal.ClimateInvoicesAsync(null, null, null, 1, ct)).Total);
            var pending = Assert.Single((await fiscal.ListAsync(marker, FiscalDocuments.Sandbox, FiscalDocuments.Draft, 1, ct)).Items);
            Assert.Equal(Nfse.Pending, pending.SubmissionStatus);
            var claimed = await Nfse.ClaimAsync(db, job, ct);
            Assert.NotNull(claimed);
            const string number = "0000000009801";
            const string issuedBySefin = "2026-09-08T02:19:42Z";
            var issueInBrasilia = new DateOnly(2026, 9, 7);
            var accessKey = new string('7', 50);
            var authorizedXml = Encoding.UTF8.GetBytes($"""
                <NFSe xmlns="http://www.sped.fazenda.gov.br/nfse"><infNFSe Id="NFS{accessKey}">
                  <nNFSe>{number}</nNFSe><dhProc>{issuedBySefin}</dhProc><valores><vLiq>240.38</vLiq></valores>
                  <DPS><infDPS Id="{claimed.Submission.DpsId}"><tpAmb>2</tpAmb><dhEmi>2026-09-06T20:00:00-03:00</dhEmi></infDPS></DPS>
                </infNFSe></NFSe>
                """);
            Assert.Null(NfseXml.ReadInvoiceMetadata(authorizedXml, "DPS-DIFERENTE", accessKey));
            var timestamp = DateTimeOffset.Parse(issuedBySefin, CultureInfo.InvariantCulture);
            Assert.Equal(timestamp, NfseXml.ReadInvoiceMetadata(Encoding.UTF8.GetBytes(
                Encoding.UTF8.GetString(authorizedXml).Replace(issuedBySefin, "2026-09-07T23:19:42-03:00", StringComparison.Ordinal)),
                claimed.Submission.DpsId, accessKey)?.IssuedAt);
            await Nfse.FinishAsync(db, job, claimed.Submission, new(Nfse.Authorized, "Retorno fictício", accessKey, authorizedXml), ct);

            var result = await fiscal.ClimateInvoicesAsync("9801", issueInBrasilia, issueInBrasilia, 1, ct);
            var invoice = Assert.Single(result.Items);
            Assert.Equal(1, result.Total);
            Assert.Equal(sending, invoice.Submission);
            Assert.Equal(number, invoice.Number);
            Assert.Equal(240.38m, invoice.NetTotal);
            Assert.Equal(timestamp, invoice.IssuedAt);
            Assert.Equal(Nfse.Authorized, invoice.Status);
            Assert.Equal(pending.Code, invoice.DocumentCode);
            Assert.Empty((await fiscal.ClimateInvoicesAsync(null, issueInBrasilia.AddDays(1), null, 1, ct)).Items);
            Assert.Empty((await fiscal.ClimateInvoicesAsync(null, null, issueInBrasilia.AddDays(-1), 1, ct)).Items);
            Assert.Equal(invoice, Assert.Single((await fiscal.ClimateInvoicesAsync(accessKey, null, null, 1, ct)).Items));
            Assert.Equal(authorizedXml, (await nfse.InvoiceAsync(draft, sending, ct)).Content);
            Assert.Equal(Nfse.Authorized, Assert.Single((await fiscal.ListAsync(marker, FiscalDocuments.Sandbox, FiscalDocuments.Draft, 1, ct)).Items).SubmissionStatus);

            var outside = await SignIn(db, "admin", matrix.CompanyId, matrix.BranchId);
            var outsider = new FiscalDocuments(db, outside, new(db, outside), product);
            var differentBranch = await outsider.ClimateConfigurationAsync(ct);
            Assert.NotEqual(queuedNumber, differentBranch.Numbering);
            await Assert.ThrowsAsync<MissingRecord>(() => outsider.GetAsync(draft, 1, ct));
            var outsideNfse = new Nfse(db, outside, new(db, outside), outsider, transport);
            await Assert.ThrowsAsync<MissingRecord>(() => outsideNfse.InvoiceAsync(draft, sending, ct));
            Assert.Empty((await outsider.ClimateInvoicesAsync(number, null, null, 1, ct)).Items);
            var technician = await SignIn(db, "tecnico");
            var restricted = new FiscalDocuments(db, technician, new(db, technician), product);
            await Assert.ThrowsAsync<AccessDenied>(() => restricted.ClimateInvoicesAsync(null, null, null, 1, ct));
        }
        finally { File.Delete(testCert); File.Delete(testSchema); }

        await transaction.RollbackAsync(ct);

        async Task Register(string stage, Dictionary<string, string?> values)
        {
            var row = await work.GetAsync(order, false, ct);
            Assert.Equal(stage, row.Next!.Key);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), row.Order.Version, stage, values), false, ct);
        }
    }

    private static byte[] SignedDps(string id, string reference, DateOnly competence, string client, string description, RSA key, X509Certificate2 certificate,
        decimal gross = 255.50m, decimal discount = 0, int series = 1, string? nbs = null, string issuerTaxId = "92123456000100")
    {
        var discountXml = discount == 0 ? "" : $"<vDescCondIncond><vDescIncond>{discount.ToString("0.00", CultureInfo.InvariantCulture)}</vDescIncond></vDescCondIncond>";
        var nbsXml = nbs is null ? "" : $"<cNBS>{nbs}</cNBS>";
        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml($"""
            <DPS xmlns="http://www.sped.fazenda.gov.br/nfse" versao="1.01">
              <infDPS Id="{id}">
                <tpAmb>2</tpAmb><dhEmi>{DateTimeOffset.UtcNow.AddHours(-3).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture)}-03:00</dhEmi>
                <verAplic>TonniTeste</verAplic><serie>{series}</serie><nDPS>{reference}</nDPS><dCompet>{competence:yyyy-MM-dd}</dCompet><tpEmit>1</tpEmit><finNFSe>0</finNFSe>
                <cLocEmi>3106200</cLocEmi><prest><CNPJ>{issuerTaxId}</CNPJ><IM>12345</IM><regTrib><opSimpNac>1</opSimpNac><regEspTrib>0</regEspTrib></regTrib></prest>
                <toma><CNPJ>{client}</CNPJ><xNome>Tomador fictício</xNome></toma><indDest>0</indDest>
                <serv><locPrest><cLocPrestacao>3106200</cLocPrestacao></locPrest><cServ><cTribNac>140101</cTribNac>{nbsXml}<xDescServ>{description}</xDescServ></cServ></serv>
                <valores><vServPrest><vServ>{gross.ToString("0.00", CultureInfo.InvariantCulture)}</vServ></vServPrest>{discountXml}<trib><tribMun><tribISSQN>1</tribISSQN><tpRetISSQN>1</tpRetISSQN></tribMun><totTrib><indTotTrib>0</indTotTrib></totTrib></trib></valores>
              </infDPS>
            </DPS>
            """);
        var signer = new SignedXml(doc) { SigningKey = key, KeyInfo = new KeyInfo() };
        signer.KeyInfo.AddClause(new KeyInfoX509Data(certificate));
        signer.SignedInfo!.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signer.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;
        var referenceNode = new Reference("#" + id) { DigestMethod = SignedXml.XmlDsigSHA256Url };
        referenceNode.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        referenceNode.AddTransform(new XmlDsigC14NTransform());
        signer.AddReference(referenceNode);
        signer.ComputeSignature();
        doc.DocumentElement!.AppendChild(doc.ImportNode(signer.GetXml(), true));
        return Encoding.UTF8.GetBytes(doc.OuterXml);
    }
}
