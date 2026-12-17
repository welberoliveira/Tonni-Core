using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

[Trait("Category", "MySQL")]
public sealed partial class MySqlTests
{
    // Os testes administrativos obtêm a conexão diretamente destas variáveis,
    // sem passar por Open. A configuração fica restrita ao processo de testes.
    static MySqlTests()
    {
        foreach (var key in new[] { "TONNI_TEST_BILLING_DATABASE", "TONNI_TEST_CALENDAR_DATABASE", "TONNI_TEST_COLLECTION_DATABASE" })
        {
            var value = Environment.GetEnvironmentVariable(key);
            if (!string.IsNullOrWhiteSpace(value))
                Environment.SetEnvironmentVariable(key, TestConnection(value), EnvironmentVariableTarget.Process);
        }
    }

    // Cada caso desfaz a sua transação. O login seguinte deve iniciar com uma conexão nova.
    private static string TestConnection(string value) =>
        new MySqlConnectionStringBuilder(value) { Pooling = false }.ConnectionString;

    public static IEnumerable<object[]> Slugs => Products.All.Select(product => new object[] { product.Slug });

    [Theory]
    [MemberData(nameof(Slugs))]
    public async Task CompletesAnOperationalCaseForEachProduct(string slug)
    {
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var tx = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var identity = new AccessService(db, access);
        if (slug == "sst")
        {
            // Validate the denial with the real administrator before using the designated clinical test account.
            Assert.False(access.Unit.Can(Permission.Clinical));
            Assert.Empty(await db.WorkEvents.Where(item => item.Clinical).ToListAsync());
            access = await TestWithClinicalGrant(db, access);
            identity = new AccessService(db, access);
        }
        var clients = new CompanyService(db, access, identity);
        var work = new WorkService(db, access, identity, product);
        var templates = new DocumentTemplates(db, access, identity, product);
        var draft = new DocumentInput("Modelo de teste " + Guid.NewGuid().ToString("N"), "Relatório", "Relatório {{protocolo}}",
            "Primeira revisão: {{cliente}}", "Publicação de teste");
        var modelId = await templates.SaveAsync(null, draft, true, CancellationToken.None);
        var initial = (await templates.GetAsync(modelId, 1, CancellationToken.None)).Revision!;
        await work.ConfigureAsync(new ConfigInput([], "Documento de teste", initial.Id), CancellationToken.None);
        var branchClient = (await clients.ClientsAsync(null, 0, 100, CancellationToken.None)).First();
        var id = await work.CreateAsync(new NewWork("Operação de teste isolada", branchClient.LocalId, access.User.Id,
            DateOnly.FromDateTime(DateTime.Today.AddDays(4))), CancellationToken.None);
        var saved = await work.GetAsync(id, false, CancellationToken.None);
        var application = slug == "dedetizacao" ? await PreparePestApplicationAsync(db, access, identity, product, work, branchClient.LocalId) : null;
        Assert.Equal(initial.Id, saved.DocumentRevisionId);
        var currentModel = (await templates.GetAsync(modelId, null, CancellationToken.None)).Template;
        await templates.SaveAsync(modelId, draft with { Version = currentModel.Version, Body = "Segunda revisão: {{ordem}}" }, true, CancellationToken.None);
        var newer = (await templates.GetAsync(modelId, 2, CancellationToken.None)).Revision!;
        await work.ConfigureAsync(new ConfigInput([], "Documento de teste atualizado", newer.Id), CancellationToken.None);
        Assert.Matches(@"^[A-Z]{2}[0-9]{3}$", saved.Order.Number);
        Assert.Contains(await work.ListAsync(saved.Order.Number.ToLowerInvariant(), 0, 10, CancellationToken.None), row => row.Id == id);
        WorkAction? first = null;
        WorkResult? firstResult = null;
        DateOnly? asoExpiry = null;
        foreach (var stage in product.Stages)
        {
            var detail = await work.GetAsync(id, false, CancellationToken.None);
            Assert.Equal(stage.Key, detail.Next?.Key);
            var submitted = stage.Key == PestInventory.ApplicationStage && application is not null ? application : Values(slug, stage);
            if (slug == "sst" && stage.Key == "aso")
            {
                var issue = DateOnly.ParseExact(submitted["emissao"]!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                submitted[StageDocumentCatalog.AsoValidityField] = issue.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var invalid = new WorkAction(Guid.NewGuid(), detail.Order.Version, stage.Key, submitted);
                await Assert.ThrowsAsync<InvalidData>(() => work.AdvanceAsync(id, invalid, false, CancellationToken.None));
                Assert.Equal(detail.Order.Version, (await work.GetAsync(id, false, CancellationToken.None)).Order.Version);
                asoExpiry = issue.AddMonths(9);
                submitted[StageDocumentCatalog.AsoValidityField] = asoExpiry.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            if (slug == "extintores" && stage.Key == WorkshopQuotes.Stage)
                await PrepareWorkshopQuoteAsync(db, access, identity, product, work, id, submitted["valor"]!, CancellationToken.None);
            var command = new WorkAction(Guid.NewGuid(), detail.Order.Version, stage.Key, submitted);
            var result = await work.AdvanceAsync(id, command, false, CancellationToken.None);
            first ??= command;
            firstResult ??= result;
            var duplicate = await work.AdvanceAsync(id, command, false, CancellationToken.None);
            Assert.True(duplicate.Repeated);
            Assert.Equal(result.Version, duplicate.Version);
        }
        var finished = await work.GetAsync(id, false, CancellationToken.None);
        Assert.NotNull(finished.Order.Closed);
        Assert.Equal(product.Stages.Length, finished.History.Count);
        if (asoExpiry is { } expires)
        {
            var source = finished.History.Single(row => row.Stage == "aso");
            var documents = new StageDocuments(db, work, templates, access, identity, product);
            var issued = await documents.IssueAsync(id, new("aso", source.Id), CancellationToken.None);
            var pdf = await documents.DownloadAsync(id, issued.Id, CancellationToken.None);
            Assert.Contains($"Vencimento do ASO: {expires:dd/MM/yyyy}", System.Text.Encoding.Latin1.GetString(pdf.Content));
        }
        if (application is not null)
        {
            var movement = await db.PestStockMovements.SingleAsync(row => row.OrderId == id);
            Assert.Equal(-1.25m, movement.Quantity);
            Assert.Equal(3.75m, movement.Balance);
            Assert.Equal(finished.History.Single(row => row.Stage == PestInventory.ApplicationStage).Id, movement.EventId);
        }
        Assert.Equal(initial.Id, finished.DocumentRevisionId);
        var pinned = await templates.PublishedAsync(initial.Id, CancellationToken.None);
        Assert.Equal(draft.Body, pinned!.Body);
        var rendered = DocumentTemplates.Render(new(pinned.Name, pinned.Heading, pinned.Body), new Dictionary<string, string>
        { ["protocolo"] = finished.Order.Number, ["cliente"] = finished.Client });
        Assert.Equal("Relatório " + finished.Order.Number, rendered.Heading);
        Assert.Equal("Primeira revisão: " + finished.Client, rendered.Body);
        var retried = await work.AdvanceAsync(id, first!, false, CancellationToken.None);
        Assert.Equal(firstResult! with { Repeated = true }, retried);
        await tx.RollbackAsync();
    }

    [Theory]
    [MemberData(nameof(Slugs))]
    public async Task AssignsSearchableShortProtocolsToSupportTickets(string slug)
    {
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var service = new SupportService(db, access, new AccessService(db, access), storage, new FileVerification(null, 0, false));
        var existing = await service.ListAsync(false, null, null, 0, 100, CancellationToken.None);
        Assert.NotEmpty(existing);
        Assert.All(existing, item => Assert.Matches(@"^[A-Z]{2}[0-9]{3}$", item.Ticket.Protocol));

        var id = await service.OpenAsync(new NewTicket("Busca por protocolo de teste", SupportService.Categories[0], "Normal",
            "Teste local do protocolo de suporte."), [], CancellationToken.None);
        var detail = await service.GetAsync(id, false, CancellationToken.None);
        var protocol = detail.Header.Ticket.Protocol;
        Assert.Matches(@"^[A-Z]{2}[0-9]{3}$", protocol);
        Assert.DoesNotContain(existing, item => item.Ticket.Protocol == protocol);
        var found = await service.ListAsync(false, protocol.ToLowerInvariant(), null, 0, 10, CancellationToken.None);
        Assert.Equal(id, Assert.Single(found).Ticket.Id);
    }

    [Fact]
    public async Task RetainedRentalReturnDoesNotReduceRemainingQuantity()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var identity = new AccessService(db, access);
        var work = new WorkService(db, access, identity, product);
        var condition = new StageTransition(StageTransitions.Authorized, StageTransitions.Stay, ApprovalPolicies.EqualsValue, "quantidade", "1");
        await work.ConfigureAsync(new(new() { ["devolucoes"] = new(null, [], false, Transition: condition) }, product.CaseName), CancellationToken.None);
        var client = (await new CompanyService(db, access, identity).ClientsAsync(null, 0, 1, CancellationToken.None)).First();
        var id = await work.CreateAsync(new("Devolução retida de teste", client.LocalId, access.User.Id,
            DateOnly.FromDateTime(DateTime.Today.AddDays(4))), CancellationToken.None);
        foreach (var stage in product.Stages.TakeWhile(stage => stage.Key != "devolucoes"))
        {
            var view = await work.GetAsync(id, false, CancellationToken.None);
            var values = Values(product.Slug, stage);
            if (stage.Key == "acervo") values["equipamento"] = $"QA-{Guid.NewGuid():N},QA-{Guid.NewGuid():N}";
            if (stage.Key == "reservas") values["quantidade"] = "2";
            await work.AdvanceAsync(id, new(Guid.NewGuid(), view.Order.Version, stage.Key, values), false, CancellationToken.None);
        }
        var current = await work.GetAsync(id, false, CancellationToken.None);
        var returned = Values(product.Slug, current.Next!);
        var retainedInput = new WorkAction(Guid.NewGuid(), current.Order.Version, "devolucoes", returned);
        var held = await work.AdvanceAsync(id, retainedInput, false, CancellationToken.None);
        Assert.True(held.Held);
        Assert.Equal(current.Order.Step, held.Step);
        Assert.True((await work.AdvanceAsync(id, retainedInput, false, CancellationToken.None)).Held);
        returned["quantidade"] = "2";
        var applied = await work.AdvanceAsync(id, new(Guid.NewGuid(), held.Version, "devolucoes", returned), false, CancellationToken.None);
        Assert.False(applied.Held);
        Assert.Equal(held.Step + 1, applied.Step);
        Assert.Equal("vistorias", (await work.GetAsync(id, false, CancellationToken.None)).Next!.Key);
    }

    [Theory]
    [InlineData("climatizacao", "pmoc", "ordens")]
    [InlineData("seguranca", "equipamentos", "ordens")]
    [InlineData("dedetizacao", "certificados", "recebiveis")]
    public async Task ConfiguredAlternativeContinuesAtSupportedDestination(string slug, string source, string destination)
    {
        var product = Products.Find(slug)!;
        await using var db = Open(slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var identity = new AccessService(db, access);
        var work = new WorkService(db, access, identity, product);
        var transition = new StageTransition(StageTransitions.Authorized, destination, ApprovalPolicies.Always, null, null);
        await work.ConfigureAsync(new(new() { [source] = new(null, [], false, Transition: transition) }, product.CaseName), CancellationToken.None);
        var client = (await new CompanyService(db, access, identity).ClientsAsync(null, 0, 1, CancellationToken.None)).First();
        var id = await work.CreateAsync(new("Destino alternativo de teste", client.LocalId, access.User.Id,
            DateOnly.FromDateTime(DateTime.Today.AddDays(4))), CancellationToken.None);
        var application = slug == "dedetizacao" ? await PreparePestApplicationAsync(db, access, identity, product, work, client.LocalId) : null;
        foreach (var stage in product.Stages)
        {
            var view = await work.GetAsync(id, false, CancellationToken.None);
            Assert.Equal(stage.Key, view.Next?.Key);
            var submitted = stage.Key == PestInventory.ApplicationStage && application is not null ? application : Values(slug, stage);
            await work.AdvanceAsync(id, new(Guid.NewGuid(), view.Order.Version, stage.Key, submitted), false, CancellationToken.None);
            if (stage.Key == source) break;
        }
        Assert.Equal(destination, (await work.GetAsync(id, false, CancellationToken.None)).Next?.Key);
    }

    [Fact]
    public async Task AdministratorCannotApproveOwnSubmission()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var identity = new AccessService(db, access);
        var work = new WorkService(db, access, identity, product);
        var stage = product.Stages[0];
        var rule = new ApprovalRule(Guid.NewGuid(), "Revisão independente", stage.Key, ApprovalPolicies.BranchAdministrator, ApprovalPolicies.Always, null, null, null);
        await work.ConfigureAsync(new ConfigInput(new() { [stage.Key] = new(null, [], false, [rule]) }, product.CaseName), CancellationToken.None);
        var client = (await new CompanyService(db, access, identity).ClientsAsync(null, 0, 1, CancellationToken.None)).First();
        var orderId = await work.CreateAsync(new("Ordem fictícia para aprovação", client.LocalId, access.User.Id,
            DateOnly.FromDateTime(DateTime.Today.AddDays(2))), CancellationToken.None);
        var original = await work.GetAsync(orderId, false, CancellationToken.None);
        var action = new WorkAction(Guid.NewGuid(), original.Order.Version, stage.Key, Values(product.Slug, stage));
        var received = await work.AdvanceAsync(orderId, action, false, CancellationToken.None);
        Assert.True(received.AwaitingApproval);
        var pending = Assert.Single((await work.GetAsync(orderId, false, CancellationToken.None)).Approvals!);
        Assert.False(pending.CanDecide);
        Assert.DoesNotContain(await work.ApprovalQueueAsync(0, 100, CancellationToken.None), item => item.Order == orderId);
        await Assert.ThrowsAsync<AccessDenied>(() => work.DecideApprovalAsync(orderId, pending.Id, new(received.Version, true, "Autorizado"), CancellationToken.None));
    }

    [Fact]
    public async Task ReusedConnectionLosesScopeAndProtectsOtherProducts()
    {
        await using var db = Open("seguranca");
        Assert.Equal(0, await db.Orders.CountAsync());
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var access = await SignIn(db, "tecnico");
            Assert.Single(access.Units);
            Assert.All(await db.Orders.ToListAsync(), item => Assert.Equal(access.BranchId, item.BranchId));
            await tx.CommitAsync();
        }
        await using var next = Open("seguranca");
        Assert.Equal(0, await next.Orders.CountAsync());
        await using var other = new MySqlConnection(Connection("seguranca", "App"));
        await other.OpenAsync();
        await using var query = new MySqlCommand("SELECT COUNT(*) FROM sst_ordem", other);
        var error = await Assert.ThrowsAsync<MySqlException>(() => query.ExecuteScalarAsync());
        Assert.Equal(1142, error.Number);
    }

    [Fact]
    public async Task TechnicianListAndDirectAccessUseAssignment()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "tecnico");
        var service = new WorkService(db, access, new AccessService(db, access), product);
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<MissingRecord>(() => service.GetAsync(id, false, CancellationToken.None));
        var visible = await service.ListAsync(null, 0, 100, CancellationToken.None);
        Assert.NotEmpty(visible);
        var assigned = await db.Orders.Where(item => item.AssignedId == access.User.Id).Select(item => item.Id).ToListAsync();
        Assert.All(visible, item => Assert.Contains(item.Id, assigned));
    }

    [Fact]
    public async Task DatabaseRejectsOverlappingReservationsAndNegativeStock()
    {
        var product = Products.Find("locacao")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var work = await db.Orders.FirstAsync(item => item.BranchId == access.BranchId);
        var period = DateOnly.FromDateTime(DateTime.Today.AddDays(15));
        var code = Guid.NewGuid().ToString("N");
        Reservation New(DateOnly start, DateOnly end) => new()
            { CompanyId = work.CompanyId, BranchId = work.BranchId, OrderId = work.Id, Asset = code, Starts = start, Ends = end };
        db.Reservations.Add(New(period, period.AddDays(4)));
        await db.SaveChangesAsync();
        await DbScope.LockReservationBranchAsync(db, work.CompanyId, work.BranchId, CancellationToken.None);
        Assert.True(await DbScope.ReservationOverlapsAsync(db, work.CompanyId, work.BranchId, code, period.AddDays(2), period.AddDays(5), CancellationToken.None));
        Assert.False(await DbScope.ReservationOverlapsAsync(db, work.CompanyId, work.BranchId, code, period.AddDays(4), period.AddDays(5), CancellationToken.None));
        db.Stock.Add(new StockItem { CompanyId = work.CompanyId, BranchId = work.BranchId, Code = code, Balance = -1 });
        var stockError = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(3819, Assert.IsType<MySqlException>(stockError.InnerException).Number);
    }

    private static async Task<Access> SignIn(TonniDb db, string user, Guid? company = null, Guid? branch = null)
    {
        var access = new Access();
        var account = await db.Credentials.AsNoTracking().Where(row => row.Login == user && row.Email == user + "@tonni.test")
            .Select(row => row.AccountId).SingleAsync();
        await new AccessService(db, access).ResolveLocalAsync(account, true, company, branch, CancellationToken.None);
        return access;
    }

    private static async Task PrepareWorkshopQuoteAsync(TonniDb db, Access access, AccessService audit, Product product, WorkService work,
        Guid order, string amount, CancellationToken ct, Guid? asset = null)
    {
        var quotes = new WorkshopQuotes(db, access, audit, product, work);
        var id = await quotes.SaveAsync(null, new(Guid.NewGuid(), order, WorkshopPayables.Today.AddDays(15),
            [new(asset, asset.HasValue ? WorkshopQuotes.Maintenance : null, "Serviço fictício", amount)]), ct);
        await quotes.PresentAsync(id, 1, ct);
        await quotes.DecideAsync(id, new(2, true, "Cliente fictício", "Presencial", null), ct);
    }

    [Fact]
    public async Task WorkshopQuoteRevisionAndTwoApprovalsControlTheApprovedServiceAndCharge()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var quotes = new WorkshopQuotes(db, admin, audit, product, work);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var client = await new CompanyService(db, admin, audit).AddClientAsync(new("Cliente fictício " + stamp, null, "Rua de teste, 1", "31999990000", "cliente@example.invalid"), ct);
        var directory = new ClientDirectory(db, admin, audit);
        await directory.SaveAddressAsync(null, new(client, "Almoxarifado", null, "Rua fictícia", "1", "Centro", "Contagem", "MG"), ct);
        var address = await directory.SaveAddressAsync(null,
            new(client, "Oficina central", null, "Rua de teste", "2", "Centro", "Belo Horizonte", "MG"), ct);
        var today = WorkshopPayables.Today;
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var rule = new ApprovalRule(Guid.NewGuid(), "Revisão interna", "orcamentos", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.Always, null, null, null);
        await work.ConfigureAsync(new(new() { ["orcamentos"] = new(null, [], false, [rule]) }, "Ordem fictícia"), ct);
        var serial = "QA-" + stamp;
        var asset = await new CatalogService(db, admin, audit, product).CreateAsync(new(serial, "Extintor fictício", "Oficina fictícia", null, null), ct);
        var order = await work.CreateAsync(new("Recarga fictícia " + stamp, client, technician.User.Id, today,
            WorkshopOpening: new("Revisão fictícia", null, address)), ct);
        Assert.Empty(await quotes.ChoicesAsync(stamp, ct));

        async Task<WorkResult> Advance(WorkService service, string stage, Dictionary<string, string?> values)
        {
            var current = await service.GetAsync(order, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            return await service.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
        }
        await Advance(work, "recebimentos", new() { ["ponto"] = "Oficina", ["data"] = date, ["origem"] = "Balcão",
            ["responsavel_entrada"] = "Recepção fictícia", ["equipamentos"] = serial });
        await Advance(work, "lotes", []);
        await Advance(work, "inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Não", [$"inspecao_{asset:N}_visual"] = "Requer revisão",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Recarga indicada"
        });
        await Assert.ThrowsAsync<InvalidData>(() => Advance(work, "orcamentos", new() { ["aceito"] = "true", ["valor"] = "90" }));
        Assert.Equal(order, Assert.Single(await quotes.ChoicesAsync(stamp, ct)).Id);

        var settings = new WorkshopCommercialSettings(db, admin, audit, product);
        var initial = await settings.GetAsync(ct);
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(initial with { ValidityDays = 0 }, ct));
        const string bank = "Banco fictício · agência 9999 · conta 0000-0";
        var contacts = new WorkshopCommercialContacts(bank, "(31) 99999-0000", "Orcamentos@example.invalid");
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(initial with
        {
            ValidityDays = 23, Contacts = contacts with { QuoteEmail = "invalido" }
        }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(initial with
        {
            Contacts = contacts with { NoticeWhatsApp = "letras 31999990000" }
        }, ct));
        Assert.Equal(initial, await settings.GetAsync(ct));
        await settings.SaveAsync(initial with { ValidityDays = 23, Contacts = contacts }, ct);
        var configured = await settings.GetAsync(ct);
        Assert.Equal(new WorkshopCommercialContacts(bank, "5531999990000", "orcamentos@example.invalid"), configured.Contacts);
        await settings.SaveAsync(configured with { Contacts = null }, ct);
        Assert.Equal(configured.Contacts, (await settings.GetAsync(ct)).Contacts);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => settings.SaveAsync(initial, ct));
        var request = new WorkshopQuoteInput(Guid.NewGuid(), order, null, [new(asset, WorkshopQuotes.Recharge, "Recarga de teste", "80")]);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.SaveAsync(null, request with { Items = [new(Guid.NewGuid(), WorkshopQuotes.Recharge, "Fora do lote", "80")] }, ct));
        var firstId = await quotes.SaveAsync(null, request, ct);
        Assert.Empty(await quotes.ChoicesAsync(stamp, ct));
        Assert.Equal(firstId, await quotes.SaveAsync(null, request, ct));
        var draft = await quotes.DetailAsync(firstId, ct);
        Assert.Equal(today.AddDays(23), draft.Quote.ValidUntil);
        var changed = await settings.GetAsync(ct);
        await settings.SaveAsync(changed with { ValidityDays = 7, Contacts = contacts with { QuoteEmail = "novo@example.invalid" } }, ct);
        Assert.Equal(firstId, await quotes.SaveAsync(null, request, ct));
        Assert.Equal(today.AddDays(23), (await quotes.DetailAsync(firstId, ct)).Quote.ValidUntil);
        var quoteSequence = await db.WorkshopQuotes.Where(row => row.Id == firstId).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(quoteSequence, "OR"), draft.Quote.Code);
        Assert.Equal(serial, Assert.Single(draft.Items).Serial);
        var orderSequence = await db.Orders.Where(row => row.Id == order).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(orderSequence, WorkService.WorkshopBatchPrefix), draft.Quote.Batch);
        var edit = request with { Version = 1, ValidUntil = today.AddDays(9), Items = [new(asset, WorkshopQuotes.Recharge, "Recarga com válvula", "85")] };
        await Assert.ThrowsAsync<InvalidData>(() => quotes.SaveAsync(firstId, edit with { ValidUntil = null }, ct));
        Assert.Equal(firstId, await quotes.SaveAsync(firstId, edit, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => quotes.SaveAsync(firstId, edit, ct));
        Assert.Equal(draft.Quote.Code, (await quotes.DetailAsync(firstId, ct)).Quote.Code);
        await quotes.PresentAsync(firstId, 2, ct);
        await Assert.ThrowsAsync<InvalidData>(() => quotes.DecideAsync(firstId, new(3, false, "Cliente de teste", "E-mail", null), ct));
        await quotes.DecideAsync(firstId, new(3, false, "Cliente de teste", "E-mail", "Solicitou nova proposta."), ct);
        Assert.Equal(order, Assert.Single(await quotes.ChoicesAsync(stamp, ct)).Id);
        await Assert.ThrowsAsync<InvalidData>(() => Advance(work, "orcamentos", []));
        var secondId = await quotes.SaveAsync(null, request with { Operation = Guid.NewGuid(), Items = [new(asset, WorkshopQuotes.Recharge, "Recarga revisada", "90")] }, ct);
        await quotes.PresentAsync(secondId, 1, ct);
        await quotes.DecideAsync(secondId, new(2, true, "Cliente de teste", "Presencial", null), ct);
        var approved = await quotes.DetailAsync(secondId, ct);
        Assert.Empty(await quotes.ChoicesAsync(stamp, ct));
        var previousLocalDay = today.AddDays(-1);
        var midnight = new DateTimeOffset(today.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3));
        await db.WorkshopQuotes.Where(row => row.Id == firstId).ExecuteUpdateAsync(
            update => update.SetProperty(row => row.Created, midnight.AddMinutes(-1)), ct);
        var commercial = await quotes.DirectoryAsync(new(stamp, City: "Horizonte", Sort: "valor-desc"), ct);
        Assert.Equal((2, 175m, 87.5m), (commercial.Count, commercial.Total, commercial.Average!.Value));
        Assert.Equal(new[] { secondId, firstId }, commercial.Rows.Select(row => row.Quote.Id));
        Assert.All(commercial.Rows, row => Assert.Equal("Belo Horizonte", row.City));
        var validity = await quotes.DirectoryAsync(new(stamp, CreatedTo: previousLocalDay,
            BusinessFrom: today.AddDays(9), BusinessTo: today.AddDays(9), Sort: "cidade"), ct);
        var matching = Assert.Single(validity.Rows);
        Assert.Equal((firstId, previousLocalDay, 85m), (matching.Quote.Id, matching.CreatedOn, validity.Total));
        Assert.Empty((await quotes.DirectoryAsync(new(stamp, City: "Contagem"), ct)).Rows);
        Assert.Equal(2, approved.History.Count);
        Assert.Equal(today.AddDays(7), approved.Quote.ValidUntil);
        Assert.Equal("novo@example.invalid", approved.ContactEmail);
        Assert.Equal(today.AddDays(9), approved.History[1].ValidUntil);
        Assert.Equal(WorkshopQuotes.Rejected, approved.History[1].Status);
        var originalPdf = System.Text.Encoding.Latin1.GetString((await quotes.DocumentAsync(firstId, ct)).Content);
        Assert.Contains("Solicitou nova proposta", originalPdf);
        Assert.Contains("orcamentos@example.invalid", originalPdf);
        Assert.DoesNotContain("novo@example.invalid", originalPdf);
        await Assert.ThrowsAsync<InvalidData>(() => Advance(work, "orcamentos", new() { ["valor"] = "91" }));

        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId
            && row.AccountId == technician.User.Id, ct);
        membership.Permissions = [.. membership.Permissions, Permission.Finance];
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, fieldAudit, product);
        var submitted = await Advance(field, "orcamentos", []);
        Assert.True(submitted.AwaitingApproval);
        Assert.False((await new WorkshopQuotes(db, technician, fieldAudit, product, field).DetailAsync(secondId, ct)).Quote.Applied);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var awaiting = await work.GetAsync(order, false, ct);
        var verification = Assert.Single(awaiting.Approvals!);
        await work.DecideApprovalAsync(order, verification.Id, new(awaiting.Order.Version, true, null), ct);
        var released = await work.GetAsync(order, false, ct);
        Assert.Equal("recargas", released.Next?.Key);
        Assert.Equal(new[] { WorkshopQuotes.Recharge }, released.Next!.Fields.Single(row => row.Key == $"oficina_{asset:N}_tipo").Options);
        Assert.True((await quotes.DetailAsync(secondId, ct)).Quote.Applied);
        await Assert.ThrowsAsync<InvalidData>(() => Advance(work, "recargas", new()
        {
            [$"oficina_{asset:N}_tipo"] = WorkshopQuotes.Maintenance, [$"oficina_{asset:N}_servico"] = "Trabalho divergente",
            [$"oficina_{asset:N}_data"] = date
        }));
        await Advance(work, "recargas", new()
        {
            [$"oficina_{asset:N}_tipo"] = WorkshopQuotes.Recharge, [$"oficina_{asset:N}_servico"] = "Recarga revisada",
            [$"oficina_{asset:N}_data"] = date, [$"oficina_{asset:N}_agente"] = "ABC", [$"oficina_{asset:N}_massa"] = "6"
        });
        var seal = "SEL-" + stamp;
        await new WorkshopInventory(db, admin, audit, product).SaveAsync(null, new(seal, "Selo fictício", "Selo", "Lote",
            "un.", "Oficina", null, 1), ct);
        await Advance(work, "selos", new() { [$"selo_{asset:N}_situacao"] = "Aplicado", [$"selo_{asset:N}_numero"] = seal,
            [$"selo_{asset:N}_material"] = seal, [$"selo_{asset:N}_data"] = date });
        await Advance(work, "certificados", new() { ["responsavel"] = "Técnico de teste", ["validade"] = date });
        await Advance(work, "expedicao", new() { ["recebedor"] = "Cliente fictício", ["data"] = date });
        await Assert.ThrowsAsync<InvalidData>(() => Advance(work, "cobranca", new() { ["valor"] = "80", ["vencimento"] = date }));
        await Advance(work, "cobranca", new() { ["vencimento"] = date });
        var charge = await receivables.FindByOrderAsync(order, ct);
        var chargeDetail = await receivables.GetAsync(charge!.Value, ct);
        Assert.Equal(90m, chargeDetail.Header.Amount);
        Assert.Equal(bank, chargeDetail.BankDeposit);
        await receivables.ReceiveAsync(charge.Value, new(Guid.NewGuid(), chargeDetail.Header.Version, today, 90m, "Dinheiro", null), ct);
        Assert.Null((await receivables.GetAsync(charge.Value, ct)).BankDeposit);
        var alternate = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var elsewhere = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var elsewhereAudit = new AccessService(db, elsewhere);
        var otherQuotes = new WorkshopQuotes(db, elsewhere, elsewhereAudit, product, new WorkService(db, elsewhere, elsewhereAudit, product));
        await Assert.ThrowsAsync<MissingRecord>(() => otherQuotes.DocumentAsync(secondId, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => new WorkshopReceivables(db, elsewhere, elsewhereAudit, product).GetAsync(charge.Value, ct));
        Assert.NotEqual(bank, (await new WorkshopCommercialSettings(db, elsewhere, elsewhereAudit, product).GetAsync(ct)).Contacts?.BankDeposit);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ExtinguisherAssistedQueryReusesScopedReviewsChargesAndBudgets()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var catalog = new CatalogService(db, admin, audit, product);
        var charges = new WorkshopReceivables(db, admin, audit, product);
        var validity = new ExtinguisherValidity(db, admin, audit, product);
        var queries = new WorkshopQueries(product, admin, validity, charges, work);
        var client = (await charges.ClientsAsync(ct)).First();
        var stamp = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var review = today.AddDays(7);
        string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await work.ConfigureAsync(new([], "Ordem fictícia de consulta"), ct);

        async Task<string> Inspect(Guid assigned, DateOnly next, string suffix)
        {
            var serial = "CX-" + stamp + suffix;
            var asset = await catalog.CreateAsync(new(serial, "Extintor fictício " + suffix, "Oficina fictícia", null, null), ct);
            var order = await work.CreateAsync(new("Inspeção fictícia " + stamp, client.LocalId, assigned, today.AddDays(1)), ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), 1, "recebimentos", new()
            {
                ["ponto"] = "Oficina fictícia", ["data"] = Iso(today), ["origem"] = "Balcão",
                ["responsavel_entrada"] = "Recepção fictícia", ["equipamentos"] = serial
            }), false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), 2, "lotes", []), false, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), 3, "inspecoes", new()
            {
                [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
                [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado",
                [$"inspecao_{asset:N}_revisao"] = Iso(next)
            }), false, ct);
            return serial;
        }
        var ownSerial = await Inspect(technician.User.Id, review, "A");
        var otherSerial = await Inspect(admin.User.Id, today.AddDays(70), "B");

        var billed = await work.CreateAsync(new("Cobrança da oficina " + stamp, client.LocalId, admin.User.Id, today), ct);
        foreach (var stage in product.Stages)
        {
            var current = await work.GetAsync(billed, false, ct);
            var values = Values(product.Slug, stage);
            if (stage.Key == WorkshopQuotes.Stage)
                await PrepareWorkshopQuoteAsync(db, admin, audit, product, work, billed, values["valor"]!, ct);
            if (stage.Key == "cobranca") values["vencimento"] = Iso(today.AddDays(2));
            await work.AdvanceAsync(billed, new(Guid.NewGuid(), current.Order.Version, stage.Key, values), false, ct);
        }
        var parts = Enumerable.Range(1, 13).Select(day => new PayablePartInput(today.AddDays(day), 10)).ToArray();
        var manual = await charges.SaveAsync(null, new(client.LocalId, "Cobrança avulsa fictícia " + stamp, stamp, "Pix",
            today, parts[0].DueOn, 130, Parts: parts), ct);
        var manualDetail = await charges.GetAsync(manual, ct);
        await charges.ReceiveAsync(manual, new(Guid.NewGuid(), manualDetail.Header.Version, today, 5, "Pix", "Baixa de teste", 1), ct);

        var question = "Quais extintores vencem e quais cobranças da oficina estão em aberto?";
        var combined = await queries.RunAsync(new(question, today, review, stamp), ct);
        Assert.Equal(2, combined.Sections.Count);
        var reviews = combined.Sections[0];
        Assert.Equal(ownSerial, Assert.Single(reviews.Rows).Code);
        Assert.Equal(review, reviews.Rows[0].Date);
        Assert.Equal(1, reviews.Count);
        Assert.Equal("/validade", reviews.SourcePath);
        Assert.Equal(Iso(review), reviews.SourceFilters["fim"]);
        var sourceReport = await validity.ReadAsync(new(admin.BranchId, stamp, today, 30, "todos", From: today, To: review), 1, 25, false, ct);
        Assert.Equal(sourceReport.Total, reviews.Count);
        var billedRows = combined.Sections[1];
        Assert.Equal(1, billedRows.Count);
        Assert.Equal(20m, billedRows.Balance);
        Assert.Contains("Cobrança da oficina", Assert.Single(billedRows.Rows).Description);
        Assert.Equal(WorkshopReceivables.WorkshopOrder, billedRows.SourceFilters["origem"]);

        var openManual = new WorkshopQueryInput("Quais cobranças avulsas emitidas hoje estão em aberto?", Search: stamp);
        var firstPage = await queries.RunAsync(openManual, ct);
        var manualRows = Assert.Single(firstPage.Sections);
        Assert.Equal(13, manualRows.Count);
        Assert.Equal(12, manualRows.Rows.Count);
        Assert.True(firstPage.More);
        Assert.Equal(130m, manualRows.Total);
        Assert.Equal(125m, manualRows.Balance);
        Assert.Equal("true", manualRows.SourceFilters["emissao"]);
        Assert.Equal(today, manualRows.From);
        var last = await queries.RunAsync(openManual with { Page = 2 }, ct);
        Assert.False(last.More);
        Assert.Single(Assert.Single(last.Sections).Rows);

        var budgets = (await queries.RunAsync(new("Quais orçamentos foram registrados hoje?", Search: stamp), ct)).Sections.Single();
        Assert.Equal(20m, Assert.Single(budgets.Rows).Amount);
        Assert.Equal("true", budgets.SourceFilters["registradas"]);
        var pending = (await queries.RunAsync(new("Quais orçamentos estão pendentes?", Search: stamp), ct)).Sections.Single();
        Assert.Equal(2, pending.Count);
        Assert.All(pending.Rows, row => Assert.Null(row.Amount));
        var month = review.ToString("MMMM 'de' yyyy", CultureInfo.GetCultureInfo("pt-BR"));
        var monthRows = (await queries.RunAsync(new($"Quais extintores vencem em {month}?", Search: stamp), ct)).Sections.Single();
        Assert.Equal(new DateOnly(review.Year, review.Month, 1), monthRows.From);
        Assert.Equal(ownSerial, Assert.Single(monthRows.Rows).Code);
        await Assert.ThrowsAsync<InvalidData>(() => queries.RunAsync(new("Quais cobranças do trimestre passado?"), ct));
        await Assert.ThrowsAsync<InvalidData>(() => queries.RunAsync(new("Quais extintores vencem?", review, today), ct));
        await Assert.ThrowsAsync<InvalidData>(() => queries.RunAsync(new("Altere as cobranças do cliente."), ct));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var fieldAudit = new AccessService(db, technician);
        var fieldQuery = new WorkshopQueries(product, technician, new ExtinguisherValidity(db, technician, fieldAudit, product),
            new WorkshopReceivables(db, technician, fieldAudit, product), new WorkService(db, technician, fieldAudit, product));
        var fieldRows = (await fieldQuery.RunAsync(new("Quais extintores foram inspecionados?", Search: stamp), ct)).Sections.Single();
        Assert.Equal(ownSerial, Assert.Single(fieldRows.Rows).Code);
        Assert.DoesNotContain(fieldRows.Rows, row => row.Code == otherSerial);
        await Assert.ThrowsAsync<AccessDenied>(() => fieldQuery.RunAsync(new(question, Search: stamp), ct));

        var alternate = admin.Units.First(row => row.Active && row.BranchId != admin.BranchId && row.CompanyId == admin.CompanyId);
        var elsewhere = await SignIn(db, "admin", alternate.CompanyId, alternate.BranchId);
        var alternateAudit = new AccessService(db, elsewhere);
        var alternateQuery = new WorkshopQueries(product, elsewhere, new ExtinguisherValidity(db, elsewhere, alternateAudit, product),
            new WorkshopReceivables(db, elsewhere, alternateAudit, product), new WorkService(db, elsewhere, alternateAudit, product));
        Assert.All((await alternateQuery.RunAsync(new(question, Search: stamp), ct)).Sections, section => Assert.Empty(section.Rows));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ExtinguisherFiscalUsesVerifiedSalesAndOrderChargesWithImmutableReturns()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var stock = new WorkshopInventory(db, admin, audit, product);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var receivables = new WorkshopReceivables(db, admin, audit, product);
        var client = (await receivables.ClientsAsync(ct)).First();
        var stamp = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var code = "PF-" + stamp;
        await stock.SaveAsync(null, new(code, "Mangueira fictícia", "Peça", "Lote fictício", "un.", "Estoque", null, 5), ct);
        var saleId = await counter.SaveAsync(null, new(Guid.NewGuid(), client.LocalId, stamp, "Pix", "7,37",
            [new(code, null, "2", "19,90"), new(null, "Serviço fiscal fictício", "1,5", "60")]), ct);
        var saleOrigin = $"balcao:{saleId:D}";
        var goods = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Goods, saleOrigin, FiscalDocuments.Sandbox);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(null, goods, ct));
        Assert.DoesNotContain(await fiscal.SourcesAsync(stamp, null, ct), row => row.Key == saleOrigin);
        await counter.PostAsync(saleId, 1, ct);
        var choice = Assert.Single(await fiscal.SourcesAsync(stamp, null, ct));
        Assert.Equal(saleOrigin, choice.Key);
        Assert.Equal(FiscalDocuments.Goods, choice.DocumentKind);
        var goodsPreview = await fiscal.PreviewAsync(null, goods, ct);
        var services = goods with { Kind = FiscalDocuments.Services, Operation = Guid.NewGuid() };
        var servicePreview = await fiscal.PreviewAsync(null, services, ct);
        Assert.Equal(2.26m, goodsPreview.Snapshot.Item.Discount);
        Assert.Equal(5.11m, servicePreview.Snapshot.Item.Discount);
        Assert.Equal(122.43m, goodsPreview.Snapshot.Item.Total + servicePreview.Snapshot.Item.Total);
        Assert.Equal(2m, Assert.Single(goodsPreview.Snapshot.Item.Lines!).Quantity);
        Assert.Equal(1.5m, Assert.Single(servicePreview.Snapshot.Item.Lines!).Quantity);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveAsync(null, goods with { Fingerprint = new string('0', 64) }, ct));
        var prepared = goods with { Fingerprint = goodsPreview.Fingerprint };
        var goodsId = await fiscal.SaveAsync(null, prepared, ct);
        Assert.Equal(goodsId, await fiscal.SaveAsync(null, prepared, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => fiscal.SaveAsync(null, prepared with { Operation = Guid.NewGuid() }, ct));
        var serviceId = await fiscal.SaveAsync(null, services with { Fingerprint = servicePreview.Fingerprint }, ct);
        Assert.NotEqual(goodsId, serviceId);
        Assert.Equal(2, (await fiscal.ListAsync(choice.Code, FiscalDocuments.Sandbox, FiscalDocuments.Draft, 1, ct)).Items.Count);
        var production = goods with { Environment = FiscalDocuments.Production, Operation = Guid.NewGuid() };
        var productionPreview = await fiscal.PreviewAsync(null, production, ct);
        var productionId = await fiscal.SaveAsync(null, production with { Fingerprint = productionPreview.Fingerprint }, ct);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.SimulateAsync(productionId, Guid.NewGuid(), 1, ct));

        var original = await fiscal.GetAsync(goodsId, 1, ct);
        Assert.Matches(@"^[A-Z]{2}[0-9]{3}$", original.Header.Code);
        var operation = Guid.NewGuid();
        var first = await fiscal.SimulateAsync(goodsId, operation, original.Header.Version, ct);
        Assert.Equal(first, await fiscal.SimulateAsync(goodsId, operation, original.Header.Version, ct));
        Assert.Equal(FiscalDocuments.Checked, first.Status);
        var originalPdf = await fiscal.DocumentAsync(goodsId, first.Number, ct);
        Assert.Contains("SEM VALOR FISCAL", System.Text.Encoding.Latin1.GetString(originalPdf.Bytes));
        Assert.Contains(code, System.Text.Encoding.Latin1.GetString(originalPdf.Bytes));
        var checkedDraft = await fiscal.GetAsync(goodsId, 1, ct);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(goodsId, production with { Version = checkedDraft.Header.Version }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(goodsId, services with { Version = checkedDraft.Header.Version }, ct));
        await fiscal.SetArchivedAsync(goodsId, checkedDraft.Header.Version, true, "Arquivo de teste", ct);
        var archived = await fiscal.GetAsync(goodsId, 1, ct);
        Assert.Equal(FiscalDocuments.Archived, archived.Header.Status);
        await fiscal.SetArchivedAsync(goodsId, archived.Header.Version, false, null, ct);

        var other = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var foreign = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherFiscal = new FiscalDocuments(db, foreign, new AccessService(db, foreign), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherFiscal.DocumentAsync(goodsId, first.Number, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherFiscal.PreviewAsync(null, goods, ct));
        var technician = await SignIn(db, "tecnico");
        var techFiscal = new FiscalDocuments(db, technician, new AccessService(db, technician), product);
        await Assert.ThrowsAsync<AccessDenied>(() => techFiscal.ListAsync(null, null, null, 1, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        await counter.CancelAsync(saleId, 2, "Estorno de teste", ct);
        var restored = await fiscal.GetAsync(goodsId, 1, ct);
        var rejected = await fiscal.SimulateAsync(goodsId, Guid.NewGuid(), restored.Header.Version, ct);
        Assert.Equal(FiscalDocuments.Rejected, rejected.Status);
        Assert.Equal(2, rejected.Number);
        Assert.Equal(originalPdf.Bytes, (await fiscal.DocumentAsync(goodsId, first.Number, ct)).Bytes);

        var work = new WorkService(db, admin, audit, product);
        await work.ConfigureAsync(new([], "Ordem fictícia"), ct);
        var order = await work.CreateAsync(new("Serviço fictício " + stamp, client.LocalId, admin.User.Id, WorkshopPayables.Today), ct);
        foreach (var stage in product.Stages)
        {
            var current = await work.GetAsync(order, false, ct);
            var values = Values(product.Slug, stage);
            if (stage.Key == WorkshopQuotes.Stage)
                await PrepareWorkshopQuoteAsync(db, admin, audit, product, work, order, values["valor"]!, ct);
            await work.AdvanceAsync(order, new(Guid.NewGuid(), current.Order.Version, stage.Key, values), false, ct);
        }
        var chargeId = await receivables.FindByOrderAsync(order, ct);
        Assert.NotNull(chargeId);
        var billingOrigin = $"cobranca:{chargeId:D}";
        var fromOrder = services with { Source = billingOrigin, Operation = Guid.NewGuid() };
        var billingPreview = await fiscal.PreviewAsync(null, fromOrder, ct);
        Assert.Equal(20m, billingPreview.Snapshot.Item.Total);
        Assert.Equal(FiscalDocuments.Services, (await fiscal.SourcesAsync(stamp, billingOrigin, ct)).Single(row => row.Key == billingOrigin).DocumentKind);
        await Assert.ThrowsAsync<InvalidData>(() => fiscal.PreviewAsync(null, fromOrder with { Kind = FiscalDocuments.Goods }, ct));
        var bill = await fiscal.SaveAsync(null, fromOrder with { Fingerprint = billingPreview.Fingerprint }, ct);
        Assert.Equal(billingOrigin, (await fiscal.GetAsync(bill, 1, ct)).Snapshot.Item.Source);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task WaterFiscalPreservesPreviousSnapshotFormatAndSimulation()
    {
        var product = Products.Find("agua-e-gas")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var inventory = new WaterInventory(db, admin, audit, product);
        var counter = new WaterCounterSales(db, admin, audit, inventory, new WaterVessels(db, admin, audit, inventory));
        var catalog = new CatalogService(db, admin, audit, product);
        var stock = await catalog.CreateAsync(new("PG-" + Guid.NewGuid().ToString("N"), "Galão fictício", null, 10, 18), ct);
        var input = new WaterCounterInput(Guid.NewGuid(), stock, null, 2, "18", "Pix", null);
        var price = await counter.PreviewAsync(input, ct);
        var saleId = await counter.ConfirmAsync(input with { Confirmation = price.Signature }, ct);
        var fiscal = new FiscalDocuments(db, admin, audit, product);
        var draft = new FiscalInput(Guid.NewGuid(), FiscalDocuments.Goods, $"balcao:{saleId:D}", FiscalDocuments.Sandbox);
        var preview = await fiscal.PreviewAsync(null, draft, ct);
        var snapshot = preview.Snapshot;
        var item = snapshot.Item;
        var previousJson = JsonSerializer.Serialize(new
        {
            snapshot.Kind, snapshot.Environment, snapshot.Company, snapshot.Branch, snapshot.City, snapshot.CompanyTaxId,
            Item = new { item.Source, item.SourceCode, item.Date, item.Client, item.ClientTaxId, item.Product, item.Quantity,
                item.UnitPrice, item.DeliveryFee, item.Total, item.DeliveryAddress, item.Period }
        });
        Assert.Equal(AccessService.Hash(previousJson), preview.Fingerprint);
        Assert.Equal(36m, item.Total);
        var id = await fiscal.SaveAsync(null, draft with { Fingerprint = preview.Fingerprint }, ct);
        Assert.Equal(previousJson, await db.FiscalDrafts.Where(row => row.Id == id).Select(row => row.Snapshot).SingleAsync(ct));
        Assert.Equal(FiscalDocuments.Checked, (await fiscal.SimulateAsync(id, Guid.NewGuid(), 1, ct)).Status);
        Assert.Null((await fiscal.GetAsync(id, 1, ct)).Snapshot.Item.Lines);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ExtinguisherCounterKeepsDraftStockCashAndRefundInSync()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var counter = new WorkshopCounter(db, admin, audit, product);
        var inventory = new WorkshopInventory(db, admin, audit, product);
        var cash = new WorkshopCash(db, admin, audit, product);
        var client = (await new WorkshopReceivables(db, admin, audit, product).ClientsAsync(ct)).First();
        var stamp = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var stockCode = "PV-" + stamp;
        var stock = await inventory.SaveAsync(null, new(stockCode, "Mangueira fictícia", "Peça", "Lote fictício",
            "un.", "Estoque fictício", null, 5), ct);
        var line = new WorkshopCounterItemInput(stockCode, null, "3", "12,30");
        var service = new WorkshopCounterItemInput(null, "Serviço fictício de teste", "1,5", "20,04");
        var input = new WorkshopCounterInput(Guid.NewGuid(), client.LocalId, "Pedido de teste " + stamp, "Pix", "2,50", [line, service]);
        var today = WorkshopPayables.Today;
        var preview = await counter.PreviewAsync(null, input, ct);
        Assert.Equal(66.96m, preview.Subtotal);
        Assert.Equal(64.46m, preview.Total);
        Assert.Null(preview.Items[1].MaterialId);
        Assert.Equal(5m, preview.Items[0].Available);
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, input with { Discount = "66,96" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, input with { Items = [line, line] }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, input with { Client = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => counter.PreviewAsync(null, input with { Items = [line with { Quantity = "3,1234" }] }, ct));

        var id = await counter.SaveAsync(null, input, ct);
        Assert.Equal(id, await counter.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => counter.SaveAsync(null, input with { Discount = "0" }, ct));
        var saved = await counter.DetailAsync(id, ct);
        var saleSequence = await db.WorkshopCounterSales.Where(row => row.Id == id).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(saleSequence, "VB"), saved.Sale.Code);
        Assert.Equal(WorkshopCounter.Draft, saved.Sale.Status);
        var listed = Assert.Single((await counter.ListAsync(saved.Sale.Code, WorkshopCounter.Draft, 1, ct)).Items);
        Assert.Equal(id, listed.Id);
        Assert.Equal(2, listed.ItemCount);
        Assert.DoesNotContain((await cash.ReportAsync(today, today, null, null, false, ct)).Lines, row => row.Source == id);
        Assert.Equal(5m, (await inventory.GetAsync(stock, ct)).Balance);
        await Assert.ThrowsAsync<InvalidData>(() => counter.ReceiptAsync(id, ct));

        var competing = await counter.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct);
        var edited = input with { Items = [line with { Quantity = "4" }, service], Version = saved.Sale.Version };
        Assert.Equal(id, await counter.SaveAsync(id, edited, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => counter.SaveAsync(id, edited, ct));
        var updated = await counter.DetailAsync(id, ct);
        Assert.Equal(saved.Sale.Code, updated.Sale.Code);
        Assert.Equal(76.76m, updated.Sale.Total);
        Assert.Equal(client.LocalId, updated.ClientId);
        var settings = new WorkshopCommercialSettings(db, admin, audit, product);
        var initial = await settings.GetAsync(ct);
        const string footer = "  Obrigado pela preferência.  ";
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(initial with { ReceiptFooter = "Linha 1\nLinha 2" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => settings.SaveAsync(initial with { ReceiptFooter = new string('a', 181) }, ct));
        await settings.SaveAsync(initial with { ReceiptFooter = footer }, ct);
        await counter.PostAsync(id, updated.Sale.Version, ct);
        var issuing = await settings.GetAsync(ct);
        await settings.SaveAsync(issuing with { ReceiptFooter = null }, ct);
        await counter.PostAsync(id, updated.Sale.Version, ct);
        await Assert.ThrowsAsync<InvalidData>(() => counter.PostAsync(competing, 1, ct));
        Assert.Equal(WorkshopCounter.Draft, (await counter.DetailAsync(competing, ct)).Sale.Status);
        Assert.Equal(1m, (await inventory.GetAsync(stock, ct)).Balance);
        var posted = await counter.DetailAsync(id, ct);
        Assert.Equal(WorkshopCounter.Posted, posted.Sale.Status);
        Assert.Equal(admin.User.Name, posted.Cashier);
        await Assert.ThrowsAsync<InvalidData>(() => counter.SaveAsync(id, edited with { Version = posted.Sale.Version }, ct));
        var receipt = await counter.ReceiptAsync(id, ct);
        Assert.Equal(posted.Sale.Code + ".pdf", receipt.Name);
        var text = System.Text.Encoding.Latin1.GetString(receipt.Content);
        Assert.StartsWith("%PDF", text);
        Assert.Contains(footer.Trim(), text);
        Assert.Equal(footer.Trim(), posted.ReceiptFooter);
        Assert.Null((await settings.GetAsync(ct)).ReceiptFooter);
        var sale = Assert.Single((await cash.ReportAsync(today, today, WorkshopCash.CounterPayment, posted.Sale.Code, false, ct)).Lines);
        Assert.Equal(id, sale.Source);
        Assert.Equal(76.76m, sale.Amount);
        Assert.Equal("Pix", sale.Method);

        var other = admin.Units.First(row => row.Active && row.CompanyId != admin.CompanyId);
        var otherAccess = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherCounter = new WorkshopCounter(db, otherAccess, new AccessService(db, otherAccess), product);
        await Assert.ThrowsAsync<MissingRecord>(() => otherCounter.DetailAsync(id, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => otherCounter.ReceiptAsync(id, ct));
        var tech = await SignIn(db, "tecnico");
        var techCounter = new WorkshopCounter(db, tech, new AccessService(db, tech), product);
        await Assert.ThrowsAsync<AccessDenied>(() => techCounter.PostAsync(id, posted.Sale.Version, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => new WorkshopCommercialSettings(db, tech, new AccessService(db, tech), product).GetAsync(ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        await counter.CancelAsync(id, posted.Sale.Version, "Estorno fictício", ct);
        await counter.CancelAsync(id, posted.Sale.Version, "Estorno fictício", ct);
        Assert.Equal(5m, (await inventory.GetAsync(stock, ct)).Balance);
        var movements = await db.WorkshopMaterialMovements.AsNoTracking().Where(row => row.MaterialId == stock).ToArrayAsync(ct);
        Assert.Equal(-4m, Assert.Single(movements, row => row.Kind == "Saída de balcão").Quantity);
        Assert.Equal(4m, Assert.Single(movements, row => row.Kind == "Retorno de balcão").Quantity);
        var report = await cash.ReportAsync(today, today, null, posted.Sale.Code, false, ct);
        Assert.Equal(2, report.Lines.Count);
        Assert.Equal(0m, report.Lines.Sum(row => row.Amount));
        Assert.Equal(-76.76m, Assert.Single(report.Lines, row => row.Kind == WorkshopCash.CounterRefund).Amount);
        Assert.Contains("Estorno fictício", System.Text.Encoding.Latin1.GetString((await counter.ReceiptAsync(id, ct)).Content));
        await counter.CancelAsync(competing, 1, "Rascunho descartado", ct);
        Assert.DoesNotContain((await cash.ReportAsync(today, today, null, null, false, ct)).Lines, row => row.Source == competing);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task ExtinguisherMixedRouteConfirmsOnlyRegisteredWorkshopStages()
    {
        var product = Products.Find("extintores")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var technician = await SignIn(db, "tecnico");
        var admin = await SignIn(db, "admin", technician.CompanyId, technician.BranchId);
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var protection = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        var routes = new ExtinguisherRouting(db, product, admin, audit, new TeamAdministration(db, admin, audit, product, protection), work);
        var client = (await new CompanyService(db, admin, audit).OperationClientsAsync(ct)).First();
        var catalog = new CatalogService(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        const string address = "Rua fictícia, 20";
        var rule = new ApprovalRule(Guid.NewGuid(), "Revisão da coleta", "recebimentos", ApprovalPolicies.BranchAdministrator,
            ApprovalPolicies.EqualsValue, "origem", "Coleta externa", null);
        await work.ConfigureAsync(new ConfigInput(new() { ["recebimentos"] = new(null, [], false, [rule]) }, "Ordem de teste"), ct);

        var deliverSerial = "TE-" + stamp;
        var asset = await catalog.CreateAsync(new(deliverSerial, "Extintor fictício para entrega", address, null, null), ct);
        var deliver = await work.CreateAsync(new("Entrega fictícia", client.LocalId, technician.User.Id, today), ct);
        Dictionary<string, string?> Intake(string serial, string origin, string where = address) => new()
        {
            ["equipamentos"] = serial, ["origem"] = origin, ["ponto"] = where, ["data"] = date, ["responsavel_entrada"] = "Recepção de teste"
        };
        async Task<WorkResult> Advance(Guid id, string stage, Dictionary<string, string?> values)
        {
            var row = await work.GetAsync(id, false, ct);
            Assert.Equal(stage, row.Next?.Key);
            return await work.AdvanceAsync(id, new(Guid.NewGuid(), row.Order.Version, stage, values), false, ct);
        }
        await Advance(deliver, "recebimentos", Intake(deliverSerial, "Balcão"));
        await Advance(deliver, "lotes", []);
        await Advance(deliver, "inspecoes", new()
        {
            [$"inspecao_{asset:N}_lacre"] = "Sim", [$"inspecao_{asset:N}_visual"] = "Adequada",
            [$"inspecao_{asset:N}_manometro"] = "Não se aplica", [$"inspecao_{asset:N}_resultado"] = "Aprovado"
        });
        await PrepareWorkshopQuoteAsync(db, admin, audit, product, work, deliver, "20", ct, asset);
        await Advance(deliver, "orcamentos", new() { ["valor"] = "20", ["aceito"] = "true" });
        await Advance(deliver, "recargas", new()
        {
            [$"oficina_{asset:N}_tipo"] = "Manutenção", [$"oficina_{asset:N}_servico"] = "Serviço de teste",
            [$"oficina_{asset:N}_data"] = date
        });
        var sealCode = "ST-" + stamp;
        await new WorkshopInventory(db, admin, audit, product).SaveAsync(null,
            new(sealCode, "Selo de teste", "Selo", "Lote de teste", "un.", "Oficina", null, 1), ct);
        await Advance(deliver, "selos", new()
        {
            [$"selo_{asset:N}_situacao"] = "Aplicado", [$"selo_{asset:N}_numero"] = sealCode,
            [$"selo_{asset:N}_material"] = sealCode, [$"selo_{asset:N}_data"] = date
        });
        await Advance(deliver, "certificados", new() { ["responsavel"] = "Técnico de teste", ["validade"] = date });

        var collectSerial = "TC-" + stamp;
        await catalog.CreateAsync(new(collectSerial, "Extintor fictício para coleta", address, null, null), ct);
        var collect = await work.CreateAsync(new("Coleta fictícia", client.LocalId, null, today), ct);
        var collectOrder = (await work.GetAsync(collect, false, ct)).Order;
        var deliverOrder = (await work.GetAsync(deliver, false, ct)).Order;
        var lines = $"Coleta | {collectOrder.Number} | 09:00-10:00 | {address}\nEntrega | {deliverOrder.Number} | | {address}";
        var input = new ExtinguisherRouteInput(Guid.NewGuid(), today, technician.User.Id, "18,750", lines);
        var id = await routes.SaveAsync(null, input, ct);
        Assert.Equal(id, await routes.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => routes.SaveAsync(null, input with { Distance = "20" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => routes.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => routes.DispatchAsync(id, 1, ct));
        await Assert.ThrowsAsync<InvalidData>(() => Advance(collect, "recebimentos", Intake(collectSerial, "Coleta externa")));
        await work.EditAsync(collect, new(collectOrder.Title, client.LocalId, technician.User.Id, today, collectOrder.Version), ct);
        await routes.SaveAsync(id, input with { Version = 1, Distance = "19,5" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => routes.DispatchAsync(id, 1, ct));
        var draft = await routes.DetailAsync(id, ct);
        var routeSequence = await db.ExtinguisherRoutes.Where(row => row.Id == id).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(routeSequence, "RT"), draft.Route.Code);
        Assert.Equal(19.5m, draft.Route.Distance);
        Assert.Equal(new[] { "recebimentos", "expedicao" }, draft.Stops.Select(row => row.Stage));
        Assert.Equal(id, (await routes.ListAsync(today, ExtinguisherRouting.Planned, draft.Route.Code, 1, ct)).Items.Single().Id);
        await routes.DispatchAsync(id, draft.Route.Version, ct);
        var dispatched = await routes.DetailAsync(id, ct);
        await Assert.ThrowsAsync<InvalidData>(() => routes.CompleteAsync(id, dispatched.Route.Version, ct));

        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicianAudit = new AccessService(db, technician);
        var field = new WorkService(db, technician, technicianAudit, product);
        var assigned = new ExtinguisherRouting(db, product, technician, technicianAudit,
            new TeamAdministration(db, technician, technicianAudit, product, protection), field);
        Assert.Equal(id, (await assigned.DetailAsync(id, ct)).Route.Id);
        await Assert.ThrowsAsync<AccessDenied>(() => assigned.CancelAsync(id, dispatched.Route.Version, "Teste", ct));
        var collectView = await field.GetAsync(collect, false, ct);
        var entry = new WorkAction(Guid.NewGuid(), collectView.Order.Version, "recebimentos", Intake(collectSerial, "Coleta externa"));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(collect, entry with { Values = Intake(collectSerial, "Balcão") }, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => field.AdvanceAsync(collect, entry with { Values = Intake(collectSerial, "Coleta externa", "Outro endereço") }, false, ct));
        Assert.True((await field.AdvanceAsync(collect, entry, false, ct)).AwaitingApproval);
        Assert.Null(await field.WorkshopAsync(collect, ct));
        Assert.Equal(0, (await assigned.DetailAsync(id, ct)).Route.Confirmed);

        var other = admin.Units.First(row => row.Active && row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId);
        var otherAccess = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        var otherAudit = new AccessService(db, otherAccess);
        var otherRoutes = new ExtinguisherRouting(db, product, otherAccess, otherAudit,
            new TeamAdministration(db, otherAccess, otherAudit, product, protection), new WorkService(db, otherAccess, otherAudit, product));
        await Assert.ThrowsAsync<MissingRecord>(() => otherRoutes.DetailAsync(id, ct));

        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var pending = await work.GetAsync(collect, false, ct);
        var approval = Assert.Single(pending.Approvals!);
        await work.DecideApprovalAsync(collect, approval.Id, new(pending.Order.Version, true, null), ct);
        await Advance(deliver, "expedicao", new() { ["recebedor"] = "Cliente fictício", ["data"] = date });
        var confirmed = await routes.DetailAsync(id, ct);
        Assert.Equal(2, confirmed.Route.Confirmed);
        Assert.All(confirmed.Stops, row => Assert.Equal(today, row.ConfirmedOn));
        Assert.Equal((await work.GetAsync(collect, false, ct)).History.Single().Id, confirmed.Stops[0].EventId);
        Assert.Equal((await work.GetAsync(deliver, false, ct)).History.Last(row => row.Stage == "expedicao").Id, confirmed.Stops[1].EventId);
        Assert.Equal(today, (await work.WorkshopAsync(deliver, ct))!.ReleasedOn);
        await routes.CompleteAsync(id, confirmed.Route.Version, ct);
        Assert.Equal(ExtinguisherRouting.Completed, (await routes.DetailAsync(id, ct)).Route.Status);

        var third = await work.CreateAsync(new("Coleta a reprogramar", client.LocalId, technician.User.Id, today), ct);
        var number = (await work.GetAsync(third, false, ct)).Order.Number;
        var replacement = input with { Operation = Guid.NewGuid(), Stops = $"Coleta | {number} | | {address}" };
        var cancelled = await routes.SaveAsync(null, replacement, ct);
        await routes.CancelAsync(cancelled, 1, "Reprogramação de teste", ct);
        Assert.Equal(ExtinguisherRouting.Cancelled, (await routes.DetailAsync(cancelled, ct)).Route.Status);
        Assert.NotEqual(cancelled, await routes.SaveAsync(null, replacement with { Operation = Guid.NewGuid() }, ct));
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task SecurityBillingKeepsOrderAndContractOriginsThroughSettlement()
    {
        var product = Products.Find("seguranca")!;
        await using var db = Open(product.Slug);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var access = await SignIn(db, "admin");
        var audit = new AccessService(db, access);
        var companies = new CompanyService(db, access, audit);
        var work = new WorkService(db, access, audit, product);
        var operations = new SecurityOperations(db, access, audit, work, product);
        var contracts = new SecurityContracts(db, access, audit, operations);
        var receivables = new WorkshopReceivables(db, access, audit, product);
        var today = WorkshopPayables.Today;
        var baseline = Assert.Single(await companies.ReportAsync(today, today, null, false, false, ct));
        var client = await companies.AddClientAsync(new("Cliente fictício de cobrança " + Guid.NewGuid().ToString("N"),
            null, "Rua de teste", "", ""), ct);
        var site = await operations.SaveSiteAsync(null, new(client, "Unidade ficticia", "Rua de teste", null, null, null), ct);
        var created = await work.CreateAsync(new("Ordem fictícia para cobrança", client, null, today), ct);
        var order = await db.Orders.SingleAsync(item => item.Id == created, ct);
        var input = new ReceivableInput(client, "Atendimento de teste", null, "Pix", today, today.AddDays(7), 120m,
            Operation: Guid.NewGuid(), SecurityOrigin: new(order.Id, null, site));
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => receivables.PreviewSecurityChargeAsync(null, input, ct));
        order.Closed = DateTimeOffset.UtcNow;
        order.Amount = 120m;
        await db.SaveChangesAsync(ct);
        var preview = await receivables.PreviewSecurityChargeAsync(null, input, ct);
        Assert.Equal(site, preview.Origin.SiteId);
        Assert.False(await db.WorkshopReceivables.AnyAsync(item => item.OrderId == created, ct));
        var charge = await receivables.SaveAsync(null, input, ct);
        Assert.Equal(charge, await receivables.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => receivables.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var detail = await receivables.GetAsync(charge, ct);
        Assert.Equal(created, detail.Header.OrderId);
        Assert.Equal(order.Number, detail.Header.SecurityOrigin?.Code);
        await receivables.SaveAsync(charge, input with { Amount = 125m, Version = detail.Header.Version }, ct);

        var contract = await contracts.SaveAsync(null, new(Guid.NewGuid(), client, site, null, "Manutenção fictícia", "Cobertura de teste",
            1, today, today.AddDays(30)), ct);
        var recurring = input with { Amount = 150m, Operation = Guid.NewGuid(), SecurityOrigin = new(null, contract) };
        await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => receivables.SaveAsync(null, recurring, ct));
        await contracts.DecideAsync(contract, new(1, SecurityContracts.Active, "Ativação de teste"), ct);
        var contractCharge = await receivables.SaveAsync(null, recurring, ct);
        Assert.Equal(contract, (await receivables.GetAsync(contractCharge, ct)).Header.SecurityOrigin?.ContractId);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => receivables.SaveAsync(null, recurring with { Operation = Guid.NewGuid() }, ct));

        var current = (await receivables.GetAsync(charge, ct)).Header;
        var payment = new ReceivablePaymentInput(Guid.NewGuid(), current.Version, today, 50m, "Pix", null);
        Assert.Equal(75m, (await receivables.PreviewPaymentAsync(charge, payment, ct)).RemainingBalance);
        var received = await receivables.ReceiveAsync(charge, payment, ct);
        Assert.True((await receivables.ReceiveAsync(charge, payment, ct)).Repeated);
        var receipt = await receivables.ReceiptAsync(charge, received.Id, ct);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(receipt.Content));
        var report = Assert.Single(await companies.ReportAsync(today, today, null, false, false, ct));
        Assert.Equal(baseline.Revenue + 275m, report.Revenue);
        Assert.Equal(baseline.NetReceipts + 50m, report.NetReceipts);
        await receivables.ReverseAsync(charge, received.Id, new(Guid.NewGuid(), current.Version + 1, "Estorno fictício"), ct);
        var corrected = Assert.Single(await companies.ReportAsync(today, today, null, false, false, ct));
        Assert.Equal(baseline.NetReceipts, corrected.NetReceipts);
        await tx.RollbackAsync(ct);
    }

    [Fact]
    public async Task PestReturnOnClosedOrderKeepsBranchAvailable()
    {
        await using var db = Open("dedetizacao");
        await using var tx = await db.Database.BeginTransactionAsync();
        var access = await SignIn(db, "admin");
        var service = new CompanyService(db, access, new AccessService(db, access));
        var name = "Filial de teste " + Guid.NewGuid().ToString("N");
        await service.AddBranchAsync(name, "Contagem", CancellationToken.None);
        access = await SignIn(db, "admin", access.CompanyId, access.BranchId);
        service = new CompanyService(db, access, new AccessService(db, access));
        var branch = await db.Branches.SingleAsync(row => row.Name == name);
        var companyClient = new Client { CompanyId = branch.CompanyId, Name = "Cliente fictício" };
        var client = new ClientUnit { CompanyId = branch.CompanyId, BranchId = branch.Id, ClientId = companyClient.Id };
        var closed = new WorkOrder { CompanyId = branch.CompanyId, BranchId = branch.Id, ClientUnitId = client.Id,
            Title = "Atendimento concluído", Created = DateTimeOffset.UtcNow.AddDays(-1), Closed = DateTimeOffset.UtcNow, Due = DateTimeOffset.UtcNow };
        var visit = new PestVisit { CompanyId = branch.CompanyId, BranchId = branch.Id, ClientUnitId = client.Id, OrderId = closed.Id,
            TechnicianId = access.User.Id, Number = 1, OperationId = Guid.NewGuid(), Kind = PestVisits.Return,
            Starts = DateTimeOffset.UtcNow.AddDays(1), Ends = DateTimeOffset.UtcNow.AddDays(1).AddHours(1) };
        db.AddRange(companyClient, client, closed, visit);
        await db.SaveChangesAsync();
        var denied = await Assert.ThrowsAsync<Tonni.Application.InvalidData>(() => service.SetBranchActiveAsync(branch.Id, false, branch.Version, CancellationToken.None));
        Assert.Contains("visitas agendadas", denied.Message);
        visit.Cancelled = DateTimeOffset.UtcNow;
        visit.Version++;
        await db.SaveChangesAsync();
        await service.SetBranchActiveAsync(branch.Id, false, branch.Version, CancellationToken.None);
        Assert.False(branch.Active);
    }

    [Fact]
    public async Task SstArchivePreservesPrivateRevisionsAndEnforcesAccessOnEveryRead()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        Assert.False(admin.Unit.Can(Permission.Clinical));
        var audit = new AccessService(db, admin);
        var structure = new SstStructure(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        SstArchive For(Access actor) => new(db, actor, new(db, actor), new(db, actor, new(db, actor), product), storage, verifier);
        var library = For(admin);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employer = await company.AddClientAsync(new("Empregador fictício " + stamp, null, "Endereço de demonstração", "", ""), ct);
        var anotherEmployer = await company.AddClientAsync(new("Outro empregador fictício " + stamp, null, "Endereço de demonstração", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
        { Parent = employer, Name = "Estabelecimento sintético", Responsible = "Pessoa fictícia" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new()
        { Parent = site, Name = "Função fictícia", Sector = "Setor de demonstração" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
        { Parent = site, Role = role, Name = "Trabalhador fictício", Code = stamp, Employment = "Próprio" }, ct);
        var initial = PdfReport.Create("Registro de demonstração", ["Primeiro arquivo sintético"]);
        var replaced = PdfReport.Create("Registro de demonstração", ["Segundo arquivo sintético"]);
        static Upload Wrap(byte[] bytes, string name = "demonstracao.pdf") => new(name, new MemoryStream(bytes), bytes.Length);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var input = new SstArchiveInput(Guid.NewGuid(), employer, site, worker, "Laudo de demonstração " + stamp, "Laudo",
            today.AddDays(-10), today.AddDays(10));
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(null, input, null, ct));
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(null, input with { Employer = anotherEmployer }, Wrap(initial), ct));
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(null, input with { Site = null }, Wrap(initial), ct));
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(null, input with { EndsOn = today.AddDays(-15) }, Wrap(initial), ct));
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(null, input, Wrap("Apenas texto"u8.ToArray()), ct));
        await Assert.ThrowsAsync<AccessDenied>(() => library.SaveAsync(null, input with { Clinical = true }, Wrap(initial), ct));
        Assert.Empty(storage.Files);

        var id = await library.SaveAsync(null, input, Wrap(initial), ct);
        Assert.Equal(id, await library.SaveAsync(null, input, Wrap(initial), ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => library.SaveAsync(null, input with { Title = "Título divergente" }, Wrap(initial), ct));
        Assert.Single(storage.Files);
        var one = await library.DetailAsync(id, ct);
        Assert.Equal((ushort?)one.Record.Number, RecordCode.Parse(one.Record.Code, "AD"));
        Assert.Equal((employer, site, worker), (one.Record.EmployerId, one.Record.SiteId, one.Record.WorkerId));
        Assert.Equal(id, Assert.Single((await library.ListAsync(new(one.Record.Code, employer, site, worker, "Laudo", SstArchive.Current, today),
            1, ct)).Rows).Id);
        Assert.Empty((await library.ListAsync(new(one.Record.Code, At: today.AddDays(11)), 1, ct)).Rows);

        var refresh = one.Record.Input(Guid.NewGuid()) with { Title = "Laudo revisado " + stamp, EndsOn = today.AddDays(30) };
        Assert.Equal(id, await library.SaveAsync(id, refresh, null, ct));
        Assert.Equal(id, await library.SaveAsync(id, refresh, null, ct));
        Assert.Single(storage.Files);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => library.SaveAsync(id, refresh with { Operation = Guid.NewGuid() }, Wrap(replaced), ct));
        var two = await library.DetailAsync(id, ct);
        var replace = two.Record.Input(Guid.NewGuid());
        await library.SaveAsync(id, replace, Wrap(replaced, "demonstracao-revisada.pdf"), ct);
        var three = await library.DetailAsync(id, ct);
        Assert.Equal(new[] { 3, 2, 1 }, three.Versions.Select(row => row.Revision));
        Assert.Equal(input.Title, three.Versions[2].Title);
        Assert.Equal(initial, (await library.FileAsync(id, 1, true, ct)).Bytes);
        Assert.Equal(initial, (await library.FileAsync(id, 2, false, ct)).Bytes);
        Assert.Equal(replaced, (await library.FileAsync(id, 3, false, ct)).Bytes);
        Assert.Equal(2, storage.Files.Count);
        await library.SetActiveAsync(id, three.Record.Version, false, ct);
        Assert.Empty((await library.ListAsync(new(three.Record.Code), 1, ct)).Rows);
        var archived = await library.DetailAsync(id, ct);
        Assert.Equal(SstArchive.Archived, archived.Record.Status);
        Assert.Equal(id, Assert.Single((await library.ListAsync(new(three.Record.Code, Status: SstArchive.Archived), 1, ct)).Rows).Id);
        await Assert.ThrowsAsync<InvalidData>(() => library.SaveAsync(id, archived.Record.Input(Guid.NewGuid()), null, ct));
        Assert.Equal(initial, (await library.FileAsync(id, 1, false, ct)).Bytes);
        await library.SetActiveAsync(id, archived.Record.Version, true, ct);
        Assert.Equal(2, (await library.DetailAsync(id, ct)).StatusHistory.Count);

        var financeDocument = await library.SaveAsync(null, input with { Operation = Guid.NewGuid(), Category = SstArchive.Financial }, Wrap(initial), ct);
        var financialCode = (await library.DetailAsync(financeDocument, ct)).Record.Code;
        var technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var technicalAccess = await db.Memberships.SingleOrDefaultAsync(row => row.AccountId == technician.User.Id && row.BranchId == admin.BranchId, ct);
        if (technicalAccess is null)
        {
            technicalAccess = new() { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = technician.User.Id };
            db.Memberships.Add(technicalAccess);
        }
        technicalAccess.Active = true;
        technicalAccess.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        technician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        var technicalArchive = For(technician);
        Assert.True(SstArchive.CanUse(technician.Unit));
        Assert.False((await technicalArchive.DetailAsync(id, ct)).CanEdit);
        Assert.Empty((await technicalArchive.ListAsync(new(financialCode), 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => technicalArchive.FileAsync(financeDocument, 1, false, ct));
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        var withoutClinical = admin;
        var clinician = await TestWithClinicalGrant(db, admin);
        var clinicalLibrary = For(clinician);
        var clinicalInput = input with { Operation = Guid.NewGuid(), Category = SstArchive.Health, Clinical = true, Title = "Arquivo clínico fictício " + stamp };
        var confidential = await clinicalLibrary.SaveAsync(null, clinicalInput, Wrap(initial), ct);
        var confidentialRecord = (await clinicalLibrary.DetailAsync(confidential, ct)).Record;
        await Assert.ThrowsAsync<InvalidData>(() => clinicalLibrary.SaveAsync(confidential,
            confidentialRecord.Input(Guid.NewGuid()) with { Clinical = false, Category = "Laudo" }, null, ct));
        Assert.Empty((await For(withoutClinical).ListAsync(new(confidentialRecord.Code), 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => For(withoutClinical).DetailAsync(confidential, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => For(withoutClinical).FileAsync(confidential, 1, false, ct));
        var expiredId = await clinicalLibrary.SaveAsync(null, input with
        {
            Operation = Guid.NewGuid(), Site = null, Worker = null, Title = "Programa vencido " + stamp,
            Category = "Programa", EndsOn = today.AddDays(-1)
        }, Wrap(initial), ct);
        await clinicalLibrary.SaveAsync(null, input with
        {
            Operation = Guid.NewGuid(), Worker = null, Title = "Vigência futura " + stamp, StartsOn = today.AddDays(1)
        }, Wrap(initial), ct);
        var removedId = await clinicalLibrary.SaveAsync(null, input with
        {
            Operation = Guid.NewGuid(), Title = "Documento arquivado " + stamp
        }, Wrap(initial), ct);
        await clinicalLibrary.SetActiveAsync(removedId, (await clinicalLibrary.DetailAsync(removedId, ct)).Record.Version, false, ct);

        var dashboardFilter = new SstArchiveFilter(stamp, employer);
        var dashboard = await clinicalLibrary.DashboardAsync(dashboardFilter, ct);
        Assert.Equal(6, dashboard.Total);
        Assert.Contains(new SstArchiveCount(SstArchive.EmployerScope, SstArchive.Expired, 1), dashboard.Counts);
        Assert.Contains(new SstArchiveCount(SstArchive.SiteScope, SstArchive.Future, 1), dashboard.Counts);
        Assert.Contains(new SstArchiveCount(SstArchive.WorkerScope, SstArchive.Current, 3), dashboard.Counts);
        Assert.Contains(new SstArchiveCount(SstArchive.WorkerScope, SstArchive.Archived, 1), dashboard.Counts);
        foreach (var cell in dashboard.Counts)
        {
            var drilldown = await clinicalLibrary.ListAsync(dashboardFilter with { Scope = cell.Scope, Status = cell.Status }, 1, ct);
            Assert.Equal(cell.Count, drilldown.Rows.Count);
            Assert.All(drilldown.Rows, row => Assert.Equal((cell.Scope, cell.Status), (row.Scope, row.Status)));
        }
        var expiredRow = Assert.Single((await clinicalLibrary.ListAsync(dashboardFilter with
        { Scope = SstArchive.EmployerScope, Status = SstArchive.Expired }, 1, ct)).Rows);
        Assert.Equal(expiredId, expiredRow.Id);
        Assert.Equal(4, (await clinicalLibrary.DashboardAsync(dashboardFilter with { At = today }, ct)).Total);
        Assert.Equal(1, (await clinicalLibrary.DashboardAsync(dashboardFilter with { Status = SstArchive.Archived }, ct)).Total);
        Assert.Equal(5, (await clinicalLibrary.ListAsync(dashboardFilter, 1, ct)).Rows.Count);
        Assert.Equal(6, (await clinicalLibrary.ListAsync(dashboardFilter with { Status = SstArchive.All }, 1, ct)).Rows.Count);
        Assert.Equal(5, (await For(withoutClinical).DashboardAsync(dashboardFilter, ct)).Total);
        Assert.Equal(0, (await For(withoutClinical).DashboardAsync(new(confidentialRecord.Code), ct)).Total);
        Assert.Equal(0, (await technicalArchive.DashboardAsync(new(financialCode), ct)).Total);
        technicalAccess.Permissions = [Permission.Operations, Permission.Reports, Permission.Clinical];
        await db.SaveChangesAsync(ct);
        var clinicalTechnician = await SignIn(db, "tecnico", admin.CompanyId, admin.BranchId);
        Assert.Equal(0, (await For(clinicalTechnician).DashboardAsync(new(confidentialRecord.Code), ct)).Total);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);

        var grant = await db.Memberships.SingleAsync(row => row.AccountId == admin.User.Id && row.BranchId == admin.BranchId, ct);
        grant.Permissions = grant.Permissions.Where(permission => permission != Permission.Clinical).ToArray();
        await db.SaveChangesAsync(ct);
        var revoked = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => For(revoked).FileAsync(confidential, 1, true, ct));
        var other = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && SstArchive.CanUse(row));
        var otherAccess = await SignIn(db, "admin", other.CompanyId, other.BranchId);
        await Assert.ThrowsAsync<MissingRecord>(() => For(otherAccess).FileAsync(id, 1, false, ct));
        Assert.Empty((await For(otherAccess).ListAsync(new(three.Record.Code), 1, ct)).Rows);
        Assert.Equal(0, (await For(otherAccess).DashboardAsync(dashboardFilter, ct)).Total);
        await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var logs = await db.Audit.Where(row => row.EntityId == id && row.Action.StartsWith("sst.arquivo_")).ToArrayAsync(ct);
        Assert.Contains(logs, row => row.Action == "sst.arquivo_prever");
        Assert.Contains(logs, row => row.Action == "sst.arquivo_baixar");
        Assert.All(logs, row => Assert.Null(row.Detail));
        await transaction.RollbackAsync(ct);
    }

    [Fact]
    public async Task SstTechnicalReportsPinInventoriesAndPublishImmutableArchiveRevisions()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var actor = await SignIn(db, "admin");
        var audit = new AccessService(db, actor);
        var structure = new SstStructure(db, actor, audit, product);
        var storage = new ArchiveTestStore();
        var verifier = new FileVerification(null, 0, false);
        var relationships = new SstRelationships(db, structure, actor, audit, storage, verifier);
        var archive = new SstArchive(db, actor, audit, structure, storage, verifier);
        var templates = new DocumentTemplates(db, actor, audit, product);
        var reports = new SstTechnicalReports(db, actor, audit, archive, templates, verifier);
        var prevention = new SstPrevention(db, actor, audit, product, storage, verifier);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var employerDocument = $"Q{stamp.ToUpperInvariant()}00199";
        var employer = await new CompanyService(db, actor, audit).AddClientAsync(new("Empregador fictício de laudo " + stamp,
            employerDocument, "Endereço de demonstração", "", ""), ct);
        var site = await structure.SaveAsync(SstStructure.Establishments, null, new()
        { Parent = employer, Name = "Estabelecimento de laudo", Responsible = "Responsável de teste" }, ct);
        var role = await structure.SaveAsync(SstStructure.Roles, null, new()
        { Parent = site, Name = "Função fictícia", Sector = "Setor de teste" }, ct);
        var worker = await structure.SaveAsync(SstStructure.Workers, null, new()
        { Parent = site, Role = role, Code = stamp, Name = "Trabalhador fictício de laudo", Employment = "Próprio" }, ct);
        var group = await structure.SaveAsync(SstStructure.Groups, null, new()
        { Parent = site, Name = "GHE fictício de laudo", Environment = "Ambiente de teste", Roles = [role], Workers = [worker] }, ct);
        var riskInput = new SstPreventionInput { Source = group, Operation = Guid.NewGuid(), Name = "Ruído fictício",
            Category = "Físico", Exposure = "Observação inicial", Probability = 2, Severity = 2, Control = "Conferência documental" };
        var risk = await prevention.SaveAsync(SstPrevention.Risks, null, riskInput, ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3));
        var professional = await relationships.SavePersonAsync(null, new("Responsável técnico fictício", "Engenharia",
            "Inscrição fictícia " + stamp, "Segurança do trabalho", today.AddDays(60), employer, Operation: Guid.NewGuid()), ct);
        var expired = await relationships.SavePersonAsync(null, new("Responsável expirado", "Engenharia",
            "Inscrição vencida " + stamp, "Segurança do trabalho", today.AddDays(-1), employer, Operation: Guid.NewGuid()), ct);
        var templateInput = new DocumentInput("Modelo para laudo " + stamp, "Relatório", "Laudo de {{cliente}}",
            "Protocolo {{protocolo}} · texto de teste anterior", null);
        var templateId = await templates.SaveAsync(null, templateInput, true, ct);
        var templateRevision = (await templates.GetAsync(templateId, 1, ct)).Revision!;
        var input = new SstTechnicalInput { Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Ltcat, Title = "Laudo fictício " + stamp,
            Employer = employer, Site = site, Group = group, Professional = professional, Template = templateRevision.Id, Day = today,
            IncludeWorkerCount = true, Representative = "Representante de teste", Method = "Medição fictícia da primeira visita",
            Conclusion = "Conclusão de demonstração da primeira visita" };
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, input with { Professional = expired }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, input with { Group = Guid.NewGuid() }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, input with { Kind = SstTechnicalReports.Ppp }, ct));

        var id = await reports.SaveAsync(null, input, ct);
        Assert.Equal(id, await reports.SaveAsync(null, input, ct));
        var draft = await reports.DetailAsync(id, ct);
        var reportSequence = await db.SstTechnicalReports.Where(row => row.Id == id).Select(row => row.SequenceNumber).SingleAsync(ct);
        Assert.Equal(RecordCode.Format(reportSequence, "LT"), draft.Code);
        Assert.Equal(id, Assert.Single((await reports.ListAsync(new(draft.Code, Employer: employer, Status: "Rascunho"), 1, ct)).Rows).Id);
        var old = await reports.PreviewAsync(id, ct);
        Assert.Null(old.Snapshot.GroupAppearance);
        Assert.Equal(1, old.Snapshot.WorkerCount);
        Assert.Equal(templateRevision.Id, old.Snapshot.TemplateRevision);
        Assert.Equal(risk, Assert.Single(old.Snapshot.Risks).Id);
        Assert.Contains(old.Snapshot.Lines, line => line.Contains("texto de teste anterior"));
        var attempt = new SstTechnicalPublish(Guid.NewGuid(), old.Version, old.Fingerprint, true);
        await Assert.ThrowsAsync<InvalidData>(() => reports.PublishAsync(id, attempt with { Confirmed = false }, ct));
        await prevention.SaveAsync(SstPrevention.Risks, risk, riskInput with { Version = 1, Exposure = "Origem atualizada para a publicação" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.PublishAsync(id, attempt, ct));
        var current = await reports.PreviewAsync(id, ct);
        Assert.Equal(2, Assert.Single(current.Snapshot.Risks).Version);
        var confirmation = new SstTechnicalPublish(Guid.NewGuid(), current.Version, current.Fingerprint, true);
        Assert.Equal(1, await reports.PublishAsync(id, confirmation, ct));
        Assert.Equal(1, await reports.PublishAsync(id, confirmation, ct));
        var first = await reports.DetailAsync(id, ct);
        var stored = await archive.DetailAsync(Assert.Single(first.Revisions).ArchiveId, ct);
        Assert.Equal(id, stored.TechnicalReport);
        Assert.False(stored.CanEdit);
        await Assert.ThrowsAsync<InvalidData>(() => archive.SaveAsync(stored.Record.Id, stored.Record.Input(Guid.NewGuid()), null, ct));
        var pdf = await reports.ExportAsync(id, 1, false, ct);
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(pdf.Content));
        Assert.Equal(pdf.Content, (await archive.FileAsync(stored.Record.Id, 1, true, ct)).Bytes);
        var word = await reports.ExportAsync(id, 1, true, ct);
        using var package = new System.IO.Compression.ZipArchive(new MemoryStream(word.Content));
        using var xml = new StreamReader(package.GetEntry("word/document.xml")!.Open());
        Assert.Contains("Origem atualizada para a publicação", await xml.ReadToEndAsync(ct));

        var template = (await templates.GetAsync(templateId, null, ct)).Template;
        await templates.SaveAsync(templateId, templateInput with { Version = template.Version, Body = "Modelo da segunda revisão" }, true, ct);
        var newer = (await templates.GetAsync(templateId, 2, ct)).Revision!;
        var appearance = await db.CompanyAppearances.SingleOrDefaultAsync(row => row.CompanyId == actor.CompanyId, ct);
        if (appearance is null)
        {
            appearance = new CompanyAppearance { CompanyId = actor.CompanyId };
            db.CompanyAppearances.Add(appearance);
        }
        appearance.Logo = TestImage(SkiaSharp.SKColors.Navy);
        await db.SaveChangesAsync(ct);
        var updated = input with { Operation = Guid.NewGuid(), Version = first.Record.Version, Template = newer.Id,
            Note = "Atualização após conferência", Conclusion = "Conclusão fictícia revisada", IncludeCompanyLogo = true };
        var cover = TestImage(SkiaSharp.SKColors.Orange);
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, updated with { Kind = SstTechnicalReports.Insalubrity },
            new("capa.png", new MemoryStream(cover), cover.Length), ct));
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(id, updated,
            new("capa.png", new MemoryStream(cover[..19]), 19), ct));
        await reports.SaveAsync(id, updated, new("capa.png", new MemoryStream(cover), cover.Length), ct);
        var beforeLogoChange = await reports.PreviewAsync(id, ct);
        Assert.Equal("capa.png", beforeLogoChange.Snapshot.Presentation!.CoverName);
        Assert.NotNull(beforeLogoChange.Cover!.Logo);
        Assert.NotNull(beforeLogoChange.Cover.Artwork);
        appearance.Logo = TestImage(SkiaSharp.SKColors.Teal);
        await db.SaveChangesAsync(ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.PublishAsync(id,
            new(Guid.NewGuid(), beforeLogoChange.Version, beforeLogoChange.Fingerprint, true), ct));
        var second = await reports.PreviewAsync(id, ct);
        Assert.Equal(2, second.Revision);
        Assert.Equal(newer.Id, second.Snapshot.TemplateRevision);
        Assert.Equal(2, await reports.PublishAsync(id, new(Guid.NewGuid(), second.Version, second.Fingerprint, true), ct));
        Assert.Equal(pdf.Content, (await reports.ExportAsync(id, 1, false, ct)).Content);
        var illustratedPdf = await reports.ExportAsync(id, 2, false, ct);
        Assert.Contains("/Subtype /Image", System.Text.Encoding.Latin1.GetString(illustratedPdf.Content));
        var illustratedWord = await reports.ExportAsync(id, 2, true, ct);
        using (var branded = new System.IO.Compression.ZipArchive(new MemoryStream(illustratedWord.Content)))
        {
            using var firstImage = branded.GetEntry("word/media/capa-1.jpg")!.Open();
            using var logoBytes = new MemoryStream();
            await firstImage.CopyToAsync(logoBytes, ct);
            Assert.Equal(second.Cover!.Logo!.Jpeg, logoBytes.ToArray());
            Assert.NotNull(branded.GetEntry("word/media/capa-2.jpg"));
        }
        var brandedEdition = await reports.DetailAsync(id, ct);
        await reports.SaveAsync(id, updated with { Version = brandedEdition.Record.Version, RemoveCover = true, IncludeCompanyLogo = false }, ct);
        Assert.Null((await reports.PreviewAsync(id, ct)).Cover);
        Assert.Equal(illustratedPdf.Content, (await reports.ExportAsync(id, 2, false, ct)).Content);
        Assert.Equal(illustratedWord.Content, (await reports.ExportAsync(id, 2, true, ct)).Content);
        Assert.Equal(2, storage.Files.Count);

        var colored = input with { Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Insalubrity,
            Title = "Laudo de insalubridade fictício " + stamp, Template = newer.Id, GroupColor = "#11223a" };
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, colored with { GroupColor = "#12x45z" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, colored with { Kind = SstTechnicalReports.Hazard }, ct));
        var coloredId = await reports.SaveAsync(null, colored, ct);
        var coloredDraft = await reports.DetailAsync(coloredId, ct);
        Assert.Equal("#11223A", coloredDraft.Record.GroupColor);
        var firstColor = await reports.PreviewAsync(coloredId, ct);
        var highlighted = firstColor.Snapshot.StyledLines().Where(line => line.Background is not null).ToArray();
        Assert.Equal(2, highlighted.Length);
        Assert.All(highlighted, line => Assert.Equal("11223A", line.Background!.Value.Hex));
        Assert.StartsWith("Inventário de origem:", highlighted[0].Text);
        Assert.Contains("GHE fictício de laudo", highlighted[1].Text);
        var previewWord = await reports.ExportAsync(coloredId, null, true, ct);
        var previewPdf = await reports.ExportAsync(coloredId, null, false, ct);
        Assert.Contains("fill=\"11223A\"", await WordBodyAsync(previewWord.Content));
        Assert.Contains("0.0667 0.1333 0.2275 rg", System.Text.Encoding.Latin1.GetString(previewPdf.Content));
        var publishColor = new SstTechnicalPublish(Guid.NewGuid(), firstColor.Version, firstColor.Fingerprint, true);
        Assert.Equal(1, await reports.PublishAsync(coloredId, publishColor, ct));
        var frozenPdf = await reports.ExportAsync(coloredId, 1, false, ct);
        var frozenWord = await reports.ExportAsync(coloredId, 1, true, ct);

        var publishedColor = await reports.DetailAsync(coloredId, ct);
        var colorEdit = colored with { Version = publishedColor.Record.Version, Note = "Atualização do destaque", GroupColor = "#aabbcc" };
        await reports.SaveAsync(coloredId, colorEdit, ct);
        var secondColor = await reports.PreviewAsync(coloredId, ct);
        Assert.Equal("#AABBCC", secondColor.Snapshot.GroupAppearance?.Color);
        Assert.NotEqual(firstColor.Fingerprint, secondColor.Fingerprint);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => reports.PublishAsync(coloredId,
            new(Guid.NewGuid(), secondColor.Version, firstColor.Fingerprint, true), ct));
        Assert.Equal(2, await reports.PublishAsync(coloredId,
            new(Guid.NewGuid(), secondColor.Version, secondColor.Fingerprint, true), ct));
        Assert.Equal(frozenPdf.Content, (await reports.ExportAsync(coloredId, 1, false, ct)).Content);
        Assert.Equal(frozenWord.Content, (await reports.ExportAsync(coloredId, 1, true, ct)).Content);
        Assert.Contains("fill=\"AABBCC\"", await WordBodyAsync((await reports.ExportAsync(coloredId, 2, true, ct)).Content));

        var internalPpp = await reports.SaveAsync(null, input with { Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Ppp,
            Worker = worker, ExposureFrom = today.AddDays(-30), ExposureTo = today, Template = newer.Id }, ct);
        var ppp = await reports.PreviewAsync(internalPpp, ct);
        Assert.Equal("Trabalhador fictício de laudo", ppp.Snapshot.Worker);
        Assert.Null(ppp.Snapshot.Ppp);
        Assert.Contains(ppp.Snapshot.Lines, line => line.Contains("Meu INSS"));
        await reports.PublishAsync(internalPpp, new(Guid.NewGuid(), ppp.Version, ppp.Fingerprint, true), ct);
        var olderPppPdf = (await reports.ExportAsync(internalPpp, 1, false, ct)).Content;
        var olderPppWord = await WordBodyAsync((await reports.ExportAsync(internalPpp, 1, true, ct)).Content);
        var exposureSource = await new SstEsocialSources(db, actor).ReadAsync(SstEsocialSources.Exposure, internalPpp, ct);
        Assert.Equal(employer, exposureSource.Employer);
        Assert.Equal(today.AddDays(-30), exposureSource.EventDay);
        Assert.Equal(ppp.Snapshot.Worker, exposureSource.Worker);
        Assert.Equal(ppp.Revision, exposureSource.Version);
        var provider = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        await Assert.ThrowsAsync<AccessDenied>(() => structure.ExposureReviewsAsync(SstStructure.Workers, worker, null, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => structure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct, exposureReview: true));
        var clinician = await TestWithClinicalGrant(db, actor);
        var reviewedStructure = new SstStructure(db, clinician, new(db, clinician), product, provider);
        var contractor = await reviewedStructure.SaveAsync(SstStructure.Workers, null, new()
        { Parent = site, Role = role, Code = stamp + "T", Name = "Terceiro fictício", Employment = "Terceiro" }, ct);
        Assert.Equal(contractor, Assert.Single(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct,
            employment: "Terceiro")).Id);
        await Assert.ThrowsAsync<InvalidData>(() => reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct, employment: "Outro"));
        await Assert.ThrowsAsync<InvalidData>(() => reviewedStructure.ExposureReviewsAsync(SstStructure.Workers, worker, "Outro", ct));
        Assert.Empty(await reviewedStructure.ExposureReviewsAsync(SstStructure.Workers, contractor, null, ct));
        var open = Assert.Single(await reviewedStructure.ExposureReviewsAsync(SstStructure.Workers, worker, null, ct));
        Assert.Equal("Sem aceite registrado", open.Status);
        Assert.Equal(internalPpp, open.ReportId);
        Assert.Null(open.EventId);
        Assert.Equal(worker, Assert.Single(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct,
            employment: "Próprio", exposureReview: true)).Id);
        Assert.Empty(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct, employment: "Terceiro", exposureReview: true));

        var esocialAudit = new AccessService(db, clinician);
        var profiles = new SstEsocialProfiles(db, clinician, esocialAudit, product);
        await profiles.SaveAsync(null, new(Guid.NewGuid(), employer, IntegrationCatalog.Testing, employerDocument[..8],
            employerDocument, "ref-laudo-" + stamp, "Representante fictício", today.AddDays(2)), ct);
        var events = new SstEsocialEvents(db, clinician, esocialAudit, product, new(db, clinician), new(null), provider, null);
        var signalFilter = new SstExposureSignalFilter(employer, site, group, IntegrationCatalog.Testing);
        var initialSignal = Assert.Single((await events.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        Assert.Equal(internalPpp, initialSignal.ReportId);
        Assert.Equal(SstEsocialEvents.NewExposureDraft, initialSignal.Action);
        Assert.Equal("Sem aceite registrado", initialSignal.Reason);
        Assert.Empty((await events.ExposureSignalsAsync(signalFilter with { Group = Guid.NewGuid() }, 1, ct)).Rows);
        Assert.Empty((await events.ExposureSignalsAsync(signalFilter with { Employer = Guid.NewGuid() }, 1, ct)).Rows);
        Assert.Empty((await events.ExposureSignalsAsync(signalFilter with { Site = Guid.NewGuid() }, 1, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => events.ExposureSignalsAsync(signalFilter with { Environment = "Outro" }, 1, ct));

        var secondPpp = await reports.SaveAsync(null, input with { Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Ppp, Worker = worker,
            Title = "Segundo PPP fictício " + stamp, ExposureFrom = today.AddDays(-5), ExposureTo = today, Template = newer.Id }, ct);
        var secondPreview = await reports.PreviewAsync(secondPpp, ct);
        await reports.PublishAsync(secondPpp, new(Guid.NewGuid(), secondPreview.Version, secondPreview.Fingerprint, true), ct);
        var selection = new SstExposureSignalSelection(internalPpp, initialSignal.Published, null, "12345678909");
        var batch = new SstExposureSignalBatch(Guid.NewGuid(), IntegrationCatalog.Testing, [selection]);
        await Assert.ThrowsAsync<InvalidData>(() => events.PrepareExposureSignalsAsync(batch with
            { Selection = [selection, new(secondPpp, 1, null, "inválido")] }, ct));
        Assert.False(await db.SstEsocialEvents.AnyAsync(row => row.SourceId == internalPpp || row.SourceId == secondPpp, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => events.PrepareExposureSignalsAsync(batch with
            { Selection = [selection with { Published = 2 }] }, ct));
        var prepared = Assert.Single(await events.PrepareExposureSignalsAsync(batch, ct));
        Assert.True(prepared.Changed);
        var eventId = prepared.EventId;
        var repeated = Assert.Single(await events.PrepareExposureSignalsAsync(batch, ct));
        Assert.Equal(eventId, repeated.EventId);
        Assert.False(repeated.Changed);
        Assert.Empty(await db.SstEsocialEventJobs.Where(row => row.CompanyId == actor.CompanyId && row.BranchId == actor.BranchId
            && db.SstEsocialEventRevisions.Any(revision => revision.Id == row.RevisionId && revision.EventId == eventId)).ToArrayAsync(ct));
        var secondDetail = await reports.DetailAsync(secondPpp, ct);
        await reports.SetActiveAsync(secondPpp, secondDetail.Record.Version, false, ct);
        var testingDraft = Assert.Single((await events.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        Assert.Equal(SstEsocialEvents.ReadyExposureDraft, testingDraft.Action);
        Assert.Equal(eventId, testingDraft.EventId);
        var productionDraft = Assert.Single(await events.PrepareExposureSignalsAsync(batch with { Environment = IntegrationCatalog.Production }, ct));
        Assert.NotEqual(eventId, productionDraft.EventId);
        var esocial = await db.SstEsocialEvents.SingleAsync(row => row.Id == eventId, ct);
        var accepted = await db.SstEsocialEventRevisions.SingleAsync(row => row.EventId == eventId, ct);
        accepted.Status = SstEsocialEvents.Accepted;
        accepted.Receipt = "1.2.0000000000000000001";
        await db.SaveChangesAsync(ct);
        var exposureFilter = new EsocialEventFilter(Kind: SstEsocialSources.Exposure, Employer: employer, Environment: IntegrationCatalog.Testing, Establishment: "estabelecimento de laudo",
            Worker: "trabalhador ficticio", Group: "ghe ficticio", From: today.AddDays(-30), Through: today, PageSize: 5);
        var exposurePage = await events.ListAsync(exposureFilter, 1, false, ct);
        Assert.False(exposurePage.HasNext);
        var exposureRow = Assert.Single(exposurePage.Rows);
        Assert.Equal(eventId, exposureRow.Id);
        Assert.Contains("GHE fictício", exposureRow.Origin!.Group);
        Assert.Equal(exposureRow.Origin.Day, exposureRow.Deadline?.ReferenceDay);
        Assert.Contains("Ruído fictício", exposureRow.Origin.Hazards);
        Assert.Equal(exposureRow, Assert.Single(await events.ExportExposureAsync(exposureFilter, ct)));
        Assert.Empty((await events.ListAsync(exposureFilter with { Group = "Outro ambiente" }, 1, false, ct)).Rows);
        var ordinaryEvents = new SstEsocialEvents(db, actor, audit, product, new(db, actor), new(null), provider, null);
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryEvents.ExportExposureAsync(exposureFilter, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryEvents.ExposureSignalsAsync(signalFilter, 1, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => ordinaryEvents.PrepareExposureSignalsAsync(batch, ct));
        Assert.Empty((await events.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        Assert.Equal(eventId, Assert.Single((await events.ExposureSignalsAsync(signalFilter with { IncludeConfirmed = true }, 1, ct)).Rows).EventId);
        Assert.Equal("Revisão com aceite", Assert.Single(await reviewedStructure.ExposureReviewsAsync(SstStructure.Workers, worker,
            IntegrationCatalog.Testing, ct)).Status);
        Assert.Empty(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct,
            exposureReview: true, exposureEnvironment: IntegrationCatalog.Testing));
        Assert.Equal(worker, Assert.Single(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct,
            exposureReview: true, exposureEnvironment: IntegrationCatalog.Production)).Id);

        var pppDetail = await reports.DetailAsync(internalPpp, ct);
        var pppEdit = input with { Operation = Guid.NewGuid(), Kind = SstTechnicalReports.Ppp, Worker = worker,
            ExposureFrom = today.AddDays(-30), ExposureTo = today, Template = newer.Id, Version = pppDetail.Record.Version,
            Note = "Conferência fictícia da segunda revisão" };
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(internalPpp, pppEdit with { Ppp = new("Outro tipo") }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => reports.SaveAsync(null, input with
            { Operation = Guid.NewGuid(), Ppp = new("Não se aplica") }, ct));
        var declared = new SstPppFields("Beneficiário reabilitado", "Escala fictícia de revezamento");
        await reports.SaveAsync(internalPpp, pppEdit with { Ppp = declared }, ct);
        pppDetail = await reports.DetailAsync(internalPpp, ct);
        await reports.SaveAsync(internalPpp, pppEdit with { Version = pppDetail.Record.Version }, ct);
        var nextPpp = await reports.PreviewAsync(internalPpp, ct);
        Assert.Equal(declared, nextPpp.Snapshot.Ppp);
        Assert.Contains("Regime de revezamento: Escala fictícia de revezamento", nextPpp.Snapshot.Lines);
        Assert.Equal(2, await reports.PublishAsync(internalPpp, new(Guid.NewGuid(), nextPpp.Version, nextPpp.Fingerprint, true), ct));
        Assert.Equal(olderPppPdf, (await reports.ExportAsync(internalPpp, 1, false, ct)).Content);
        Assert.Equal(olderPppWord, await WordBodyAsync((await reports.ExportAsync(internalPpp, 1, true, ct)).Content));
        Assert.Contains("Escala fictícia de revezamento", await WordBodyAsync((await reports.ExportAsync(internalPpp, 2, true, ct)).Content));
        var outdated = Assert.Single(await reviewedStructure.ExposureReviewsAsync(SstStructure.Workers, worker, IntegrationCatalog.Testing, ct));
        Assert.Equal(2, outdated.Published);
        Assert.Equal(esocial.Id, outdated.EventId);
        Assert.Equal("Aceite de revisão anterior", outdated.Status);
        var signalFromReceipt = Assert.Single((await events.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        Assert.Equal(SstEsocialEvents.ReviewExposureEvent, signalFromReceipt.Action);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => events.PrepareExposureSignalsAsync(batch with
            { Selection = [selection with { Published = 2, EventVersion = esocial.Version }] }, ct));
        var signalFromDraft = Assert.Single((await events.ExposureSignalsAsync(signalFilter with { Environment = IntegrationCatalog.Production }, 1, ct)).Rows);
        Assert.Equal(SstEsocialEvents.UpdateExposureDraft, signalFromDraft.Action);
        var updatedDraft = Assert.Single(await events.PrepareExposureSignalsAsync(batch with
        {
            Operation = Guid.NewGuid(), Environment = IntegrationCatalog.Production,
            Selection = [selection with { Published = 2, EventVersion = signalFromDraft.EventVersion, WorkerDocument = null }]
        }, ct));
        Assert.Equal(productionDraft.EventId, updatedDraft.EventId);
        Assert.Equal(2, (await events.DetailAsync(updatedDraft.EventId, ct)).Source.Version);
        Assert.Equal(SstEsocialEvents.Draft, (await events.DetailAsync(updatedDraft.EventId, ct)).Row.Status);
        var localRevision = await db.SstEsocialEventRevisions.SingleAsync(row => row.EventId == productionDraft.EventId, ct);
        var signature = new QueuedJob { CompanyId = actor.CompanyId, BranchId = actor.BranchId,
            Kind = SstEsocialEvents.SignatureJob, Available = DateTimeOffset.UtcNow };
        db.Jobs.Add(signature);
        db.SstEsocialEventJobs.Add(new() { Id = signature.Id, CompanyId = actor.CompanyId, BranchId = actor.BranchId, RevisionId = localRevision.Id });
        await db.SaveChangesAsync(ct);
        var signing = Assert.Single((await events.ExposureSignalsAsync(signalFilter with { Environment = IntegrationCatalog.Production }, 1, ct)).Rows);
        Assert.Equal(SstEsocialEvents.ReviewExposureEvent, signing.Action);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => events.PrepareExposureSignalsAsync(batch with
        {
            Operation = Guid.NewGuid(), Environment = IntegrationCatalog.Production,
            Selection = [selection with { Published = 2, EventVersion = signing.EventVersion, WorkerDocument = null }]
        }, ct));
        await events.CorrectAsync(eventId, new(Guid.NewGuid(), esocial.Version, true, "Conferência fictícia"), true, ct);
        var latest = await db.SstEsocialEventRevisions.SingleAsync(row => row.EventId == eventId && row.Number == 2, ct);
        latest.Status = SstEsocialEvents.Accepted;
        latest.Receipt = "1.2.0000000000000000002";
        await db.SaveChangesAsync(ct);
        Assert.Empty(await reviewedStructure.ListAsync(SstStructure.Workers, stamp, site, false, 1, ct,
            exposureReview: true, exposureEnvironment: IntegrationCatalog.Testing));
        var otherKeys = new SstStructure(db, clinician, new(db, clinician), product, new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        Assert.Equal("Aceite a conferir", Assert.Single(await otherKeys.ExposureReviewsAsync(SstStructure.Workers, worker, IntegrationCatalog.Testing, ct)).Status);
        var later = await reports.DetailAsync(internalPpp, ct);
        await reports.SaveAsync(internalPpp, pppEdit with { Version = later.Record.Version, ExposureFrom = today.AddDays(-20) }, ct);
        var laterPreview = await reports.PreviewAsync(internalPpp, ct);
        await reports.PublishAsync(internalPpp, new(Guid.NewGuid(), laterPreview.Version, laterPreview.Fingerprint, true), ct);
        var newPeriod = Assert.Single((await events.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        Assert.Equal(SstEsocialEvents.NewExposurePeriod, newPeriod.Action);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => events.PrepareExposureSignalsAsync(batch with
            { Selection = [selection with { Published = 3, EventVersion = newPeriod.EventVersion }] }, ct));
        var complete = await reports.DetailAsync(id, ct);
        await reports.SetActiveAsync(id, complete.Record.Version, false, ct);
        Assert.Equal(id, Assert.Single((await reports.ListAsync(new(complete.Code, Status: "Arquivado"), 1, ct)).Rows).Id);
        var completePpp = await reports.DetailAsync(internalPpp, ct);
        await reports.SetActiveAsync(internalPpp, completePpp.Record.Version, false, ct);
        Assert.Empty((await events.ListAsync(exposureFilter, 1, false, ct)).Rows);
        Assert.Empty(await events.ExportExposureAsync(exposureFilter, ct));
        var inactive = Assert.Single(await events.ExportExposureAsync(exposureFilter with { IncludeInactive = true }, ct));
        Assert.Equal(eventId, inactive.Id);
        Assert.False(inactive.Origin!.Active);
        Assert.Equal(eventId, Assert.Single((await events.ListAsync(exposureFilter, 1, true, ct)).Rows).Id);
        var membership = await db.Memberships.SingleAsync(item => item.AccountId == clinician.User.Id && item.BranchId == clinician.BranchId, ct);
        membership.Permissions = membership.Permissions.Where(permission => permission != Permission.Reports).ToArray();
        await db.SaveChangesAsync(ct);
        var withoutReports = await SignIn(db, "admin", clinician.CompanyId, clinician.BranchId);
        var restrictedEvents = new SstEsocialEvents(db, withoutReports, new(db, withoutReports), product, new(db, withoutReports), new(null), provider, null);
        Assert.Empty((await restrictedEvents.ListAsync(exposureFilter with { IncludeInactive = true }, 1, false, ct)).Rows);
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedEvents.ExportExposureAsync(exposureFilter, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedEvents.ExposureSignalsAsync(signalFilter, 1, ct));

        var another = actor.Units.First(unit => unit.CompanyId == actor.CompanyId && unit.BranchId != actor.BranchId && SstArchive.CanUse(unit));
        var outside = await SignIn(db, "admin", another.CompanyId, another.BranchId);
        var outsideAudit = new AccessService(db, outside);
        var outsideArchive = new SstArchive(db, outside, outsideAudit, new(db, outside, outsideAudit, product), storage, verifier);
        var outsideReports = new SstTechnicalReports(db, outside, outsideAudit, outsideArchive, new(db, outside, outsideAudit, product), verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideReports.ExportAsync(id, 1, false, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideReports.ExportAsync(id, 2, true, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideReports.ExportAsync(internalPpp, 2, true, ct));
        var outsideClinician = await TestWithClinicalGrant(db, outside);
        var outsideEvents = new SstEsocialEvents(db, outsideClinician, new(db, outsideClinician), product, new(db, outsideClinician), new(null), provider, null);
        Assert.Empty(await outsideEvents.ExportExposureAsync(exposureFilter with { IncludeInactive = true }, ct));
        Assert.Empty((await outsideEvents.ExposureSignalsAsync(signalFilter, 1, ct)).Rows);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideEvents.PrepareExposureSignalsAsync(batch, ct));
        var outsideStructure = new SstStructure(db, outsideClinician, new(db, outsideClinician), product, provider);
        Assert.Empty(await outsideStructure.ListAsync(SstStructure.Workers, stamp, null, false, 1, ct, exposureReview: true));
        await Assert.ThrowsAsync<MissingRecord>(() => outsideStructure.ExposureReviewsAsync(SstStructure.Workers, worker, null, ct));
        await transaction.RollbackAsync(ct);

        async Task<string> WordBodyAsync(byte[] content)
        {
            using var document = new System.IO.Compression.ZipArchive(new MemoryStream(content));
            using var body = new StreamReader(document.GetEntry("word/document.xml")!.Open());
            return await body.ReadToEndAsync(ct);
        }
    }

    private static byte[] TestImage(SkiaSharp.SKColor color)
    {
        using var bitmap = new SkiaSharp.SKBitmap(48, 32);
        bitmap.Erase(color);
        using var image = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return image.ToArray();
    }

    [Fact]
    public async Task SstEsocialProfilesBindEmployerEnvironmentAndCertificateBeforeQueueing()
    {
        var product = Products.Find("sst")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var ct = CancellationToken.None;
        var admin = await TestWithClinicalGrant(db, await SignIn(db, "admin"));
        var audit = new AccessService(db, admin);
        var company = new CompanyService(db, admin, audit);
        var profiles = new SstEsocialProfiles(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var fullDocument = $"Q{stamp}00199";
        var employer = await company.AddClientAsync(new("Empregador fictício eSocial " + stamp, fullDocument, "Endereço de teste", "", ""), ct);
        var otherEmployer = await company.AddClientAsync(new("Outro empregador eSocial " + stamp, "12345678901", "Endereço de teste", "", ""), ct);
        var input = new EsocialProfileInput(Guid.NewGuid(), employer, IntegrationCatalog.Testing, fullDocument[..8], fullDocument,
            "ref-esocial-" + stamp, "Representante fictício", SstEsocialProfiles.Today.AddDays(5));
        var preview = await profiles.PreviewAsync(null, input, ct);
        Assert.Equal(fullDocument, preview.Employer.Document);
        Assert.Equal("Produção restrita do eSocial", preview.Destination);
        await Assert.ThrowsAsync<InvalidData>(() => profiles.SaveAsync(null, input with { Employer = otherEmployer }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => profiles.SaveAsync(null, input with { Reference = "../arquivo.pfx" }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => profiles.SaveAsync(null, input with { ValidUntil = SstEsocialProfiles.Today.AddDays(-1) }, ct));
        var id = await profiles.SaveAsync(null, input, ct);
        Assert.Equal(id, await profiles.SaveAsync(null, input, ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => profiles.SaveAsync(null, input with { Operation = Guid.NewGuid() }, ct));
        var production = await profiles.SaveAsync(null, input with { Operation = Guid.NewGuid(), Environment = IntegrationCatalog.Production }, ct);
        Assert.NotEqual(id, production);
        var detail = await profiles.DetailAsync(id, 1, ct);
        Assert.Equal(id, Assert.Single((await profiles.ListAsync(detail.Row.Code, IntegrationCatalog.Testing, false, 1, ct)).Rows).Record.Id);
        var checkInput = new EsocialProfileCheckInput(Guid.NewGuid(), detail.Row.Record.Version);
        var pendingId = await profiles.QueueCheckAsync(id, checkInput, ct);
        Assert.Equal(pendingId, await profiles.QueueCheckAsync(id, checkInput, ct));
        Assert.Equal(SstEsocialProfiles.CheckJob, (await db.Jobs.SingleAsync(row => row.Id == pendingId, ct)).Kind);
        Assert.False(SstEsocialProfiles.IsReady(detail.Row.Record, preview.Employer, null, DateTimeOffset.UtcNow));
        Assert.Equal(IntegrationCatalog.Queued, (await profiles.DetailAsync(id, 1, ct)).Row.Latest!.Result);

        using var key = System.Security.Cryptography.RSA.Create(2048);
        var request = new System.Security.Cryptography.X509Certificates.CertificateRequest("CN=Certificado fictício eSocial", key,
            System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(20));
        var path = Path.Combine(Path.GetTempPath(), $"tonni-certificado-teste-{Guid.NewGuid():N}.pfx");
        var schema = Path.Combine(Path.GetTempPath(), $"tonni-xsd-teste-{Guid.NewGuid():N}.xsd");
        const string accessCode = "Segredo-ficticio-apenas-no-teste";
        try
        {
            await File.WriteAllBytesAsync(path, certificate.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, accessCode), ct);
            await File.WriteAllTextAsync(schema, """
                <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1">
                  <xs:element name="eSocial"><xs:complexType><xs:sequence><xs:any processContents="skip"/></xs:sequence></xs:complexType></xs:element>
                </xs:schema>
                """, ct);
            var wrongTransmitter = new SstEsocialExecution(_ => new(path, accessCode, "12345678901"), schema);
            Assert.Equal(IntegrationCatalog.Missing, wrongTransmitter.Inspect(detail.Row.Record, now).Result);
            var execution = new SstEsocialExecution(_ => new(path, accessCode, fullDocument), schema);
            var outcome = execution.Inspect(detail.Row.Record, now);
            Assert.Equal(SstEsocialProfiles.LocalReady, outcome.Result);
            Assert.Equal(64, outcome.Fingerprint.Length);
            Assert.Equal(fullDocument[..8], preview.Registration);
            var checkedRow = new SstEsocialCheck
            {
                CompanyId = admin.CompanyId, BranchId = admin.BranchId, ProfileId = id, ProfileVersion = 1,
                ActorId = admin.User.Id, OperationId = Guid.NewGuid(), Actor = "Teste", Requested = now.AddSeconds(1), Finished = now.AddSeconds(2),
                Result = outcome.Result, Detail = outcome.Detail, Fingerprint = outcome.Fingerprint, CertificateExpiry = outcome.Expires
            };
            db.SstEsocialChecks.Add(checkedRow);
            await db.SaveChangesAsync(ct);
            var view = await profiles.DetailAsync(id, 1, ct);
            Assert.Equal(SstEsocialProfiles.LocalReady, view.Row.Status);
            Assert.DoesNotContain(outcome.Fingerprint, JsonSerializer.Serialize(view));
            Assert.DoesNotContain(path, JsonSerializer.Serialize(view));
            var xml = $"""
                <eSocial xmlns="http://www.esocial.gov.br/schema/lote/eventos/envio/v1_1_1"><envioLoteEventos>
                <ideEmpregador><tpInsc>1</tpInsc><nrInsc>{input.Registration}</nrInsc></ideEmpregador>
                <ideTransmissor><tpInsc>1</tpInsc><nrInsc>{fullDocument}</nrInsc></ideTransmissor>
                <eventos><evento><eSocial xmlns="http://www.esocial.gov.br/schema/evt/evtExpRisco/v_S_01_03_00"><evtExpRisco>
                <ideEvento><tpAmb>2</tpAmb></ideEvento><ideEmpregador><tpInsc>1</tpInsc><nrInsc>{input.Registration}</nrInsc></ideEmpregador>
                </evtExpRisco><Signature xmlns="http://www.w3.org/2000/09/xmldsig#"/></eSocial></evento></eventos>
                </envioLoteEventos></eSocial>
                """;
            var work = new WorkService(db, admin, audit, product);
            var orderId = await work.CreateAsync(new("Ordem fictícia para o eSocial", employer, admin.User.Id, SstEsocialProfiles.Today.AddDays(1)), ct);
            var order = await db.Orders.SingleAsync(row => row.Id == orderId, ct);
            order.Step = product.Stages.Length;
            order.Closed = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            var queue = new EsocialQueue(db, admin, audit, work, product, schema);
            Assert.True((await queue.ReadinessAsync(orderId, ct)).Ready);
            await Assert.ThrowsAsync<InvalidData>(() => queue.QueueAsync(orderId, "esocial.envio", xml.Replace("<tpAmb>2", "<tpAmb>1"), ct));
            await Assert.ThrowsAsync<InvalidData>(() => queue.QueueAsync(orderId, "esocial.envio", xml.Replace(fullDocument, "12345678901"), ct));
            await Assert.ThrowsAsync<InvalidData>(() => queue.QueueAsync(orderId, "esocial.consulta", "1.1.0001", ct));
            await queue.QueueAsync(orderId, "esocial.envio", xml, ct);
            await queue.QueueAsync(orderId, "esocial.envio", xml, ct);
            var job = await db.Jobs.SingleAsync(item => item.Kind == "esocial.envio" && EF.Property<string>(item, "OrderFromPayload") == orderId.ToString(), ct);
            var dispatch = JsonSerializer.Deserialize<EsocialDispatch>(job.Payload, JsonSerializerOptions.Web)!;
            Assert.Equal(new EsocialProfileBinding(id, 1, checkedRow.Id), dispatch.Binding);
            Assert.Equal(admin.User.Id, dispatch.RequestedBy);
            await profiles.SaveAsync(id, input with { Operation = Guid.NewGuid(), Version = 1, Representative = "Novo responsável fictício" }, ct);
            Assert.False((await queue.ReadinessAsync(orderId, ct)).Ready);
            await Assert.ThrowsAsync<EsocialProfileChanged>(() => execution.SendAsync(db, job, ct));
            await profiles.SetActiveAsync(id, 2, false, ct);
            Assert.Equal("Arquivada", (await profiles.DetailAsync(id, 1, ct)).Row.Status);
            await profiles.SetActiveAsync(id, 3, true, ct);
            Assert.Equal("Aguardando conferência", (await profiles.DetailAsync(id, 1, ct)).Row.Status);
            var sibling = admin.Units.First(row => row.CompanyId == admin.CompanyId && row.BranchId != admin.BranchId && row.Administrator);
            var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
            var otherProfiles = new SstEsocialProfiles(db, other, new(db, other), product);
            await Assert.ThrowsAsync<MissingRecord>(() => otherProfiles.DetailAsync(id, 1, ct));
            await transaction.RollbackAsync(ct);
        }
        finally
        {
            File.Delete(path);
            File.Delete(schema);
        }
    }

    private sealed class ArchiveTestStore : IObjectStore
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public Task PutAsync(string key, byte[] content, string mediaType, CancellationToken ct)
        {
            Files.Add(key, content.ToArray());
            return Task.CompletedTask;
        }
        public Task<byte[]?> GetAsync(string key, CancellationToken ct) => Task.FromResult(Files.GetValueOrDefault(key));
        public Task DeleteAsync(string key, CancellationToken ct)
        {
            Files.Remove(key);
            return Task.CompletedTask;
        }
    }

    private static async Task<Access> TestWithClinicalGrant(TonniDb db, Access access)
    {
        // The test grants the capability only inside its rolled-back transaction.
        var membership = await db.Memberships.SingleAsync(item => item.AccountId == access.User.Id && item.BranchId == access.BranchId);
        membership.Permissions = [..membership.Permissions, Permission.Clinical];
        await db.SaveChangesAsync();
        return await SignIn(db, "admin", membership.CompanyId, membership.BranchId);
    }

    private static async Task<Dictionary<string, string?>> PreparePestApplicationAsync(TonniDb db, Access access, AccessService audit,
        Product product, WorkService work, Guid client)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var catalog = new CatalogService(db, access, audit, product);
        var item = await catalog.CreateAsync(new(suffix, "Produto fictício " + suffix, null, null, null), CancellationToken.None);
        var monitoring = new PestMonitoring(db, access, audit, product, work);
        var area = await monitoring.SaveAssetAsync(null, new(client, null, null, PestMonitoring.Area, "Área de teste", suffix, null), CancellationToken.None);
        var point = await monitoring.SaveAssetAsync(null, new(client, null, area, PestMonitoring.Point, "Ponto de teste", suffix, null), CancellationToken.None);
        using var storage = new S3ObjectStore("http://127.0.0.1:1", "teste", "teste", "teste");
        var inventory = new PestInventory(db, access, audit, product, work, storage, new FileVerification(null, 0, false));
        var lot = await inventory.SaveAsync(null, new(item, suffix, "Depósito de teste", "L", null, PestMonitoring.Today.AddDays(30),
            5, Operation: Guid.NewGuid()), CancellationToken.None);
        return new()
        {
            ["lote"] = (await inventory.GetAsync(lot, CancellationToken.None)).Code,
            [PestInventory.PointCode] = (await monitoring.AssetAsync(point, CancellationToken.None)).Item.Code,
            [PestInventory.ApplicationDay] = PestMonitoring.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["quantidade"] = "1,25"
        };
    }

    private static Dictionary<string,string?> Values(string slug, Stage stage)
    {
        var fields = stage.Fields.Where(field => field.Required).ToDictionary(field => field.Key, field => (string?)(field.Kind switch
        {
            "date" => (DateTime.Today.AddDays(field.Key == "fim" ? 2 : 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "integer" => field.Key == "disponivel" ? "50" : "1",
            "money" => field.Key == "preco" ? "100.00" : "20.00",
            "decimal" => "12.0",
            "check" or "flag" => "true",
            "event" => "S-2220",
            "select" => field.Options![0],
            _ => "Registro fictício"
        }));
        if (stage.Key == "produtos") fields["produto"] = "TESTE-" + Guid.NewGuid().ToString("N");
        if (stage.Key == "acervo") fields["equipamento"] = "TESTE-" + Guid.NewGuid().ToString("N");
        if (slug == "locacao" && stage.Key == "vistorias")
        {
            fields["condicao"] = "Condição do registro agrupado fictício";
            fields["liberado"] = "true";
        }
        return fields;
    }

    private static TonniDb Open(string slug)
    {
        var connection=TestConnection(Connection(slug,"App"));
        return new((DbContextOptions<TonniDb>)TonniDb.UseTonniMySql(new DbContextOptionsBuilder<TonniDb>(),connection).Options,
            Products.Find(slug)!);
    }
    private static string Connection(string slug, string role)
    {
        var file = Environment.GetEnvironmentVariable("TONNI_TEST_CONNECTIONS");
        if (string.IsNullOrWhiteSpace(file))
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Tonni.sln"))) directory = directory.Parent;
            file = directory is null ? "" : Path.Combine(directory.FullName, ".tonni-local", "mysql-connections.json");
        }
        if (!File.Exists(file)) throw new InvalidOperationException("Provisione MySQL com node infra/start-local.mjs --infra-only.");
        using var parsed = JsonDocument.Parse(File.ReadAllText(file));
        return parsed.RootElement.GetProperty(slug).GetProperty(role).GetString()!;
    }
}
