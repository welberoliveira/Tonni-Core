using System.Data;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task SolarCrmPreservesTheUnitAndConfirmedPremisesThroughProposalAndAcceptance()
    {
        var product = Products.Find("energia-solar")!;
        await using var db = Open(product.Slug);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var company = new CompanyService(db, admin, audit);
        var verifier = new FileVerification(null, 3310, false);
        var sales = new SolarSales(db, admin, audit, product, work, company, verifier);
        var legacy = new CatalogService(db, admin, audit, product);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var client = await company.AddClientAsync(new("Cliente solar " + stamp, null, "Endereço de teste", "", ""), ct);
        var differentClient = await company.AddClientAsync(new("Outro cliente " + stamp, null, "Segundo endereço", "", ""), ct);
        var unit = await legacy.CreateAsync(new("UC" + stamp, "Unidade anterior", "Distribuidora de exemplo", null, null), ct);
        Assert.Null((await sales.ReadUnitAsync(unit, ct)).ClientId);
        var unitInput = new SolarUnitInput(Guid.NewGuid(), client, null, "Local fotovoltaico", "Distribuidora fictícia",
            "Rua de teste, 10", "Belo Horizonte", "MG", "Comércio", 1);
        var attached = new SolarFileInput("conta-ficticia.pdf", Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF"));
        Assert.Equal(unit, await sales.SaveUnitAsync(unit, unitInput, attached, ct));
        var extended = await sales.ReadUnitAsync(unit, ct);
        Assert.Equal(client, extended.ClientId);
        Assert.Equal(attached.Name, extended.BillName);
        Assert.Equal(attached.Content, (await sales.DownloadBillAsync(unit, null, ct)).Content);
        await Assert.ThrowsAsync<InvalidData>(() => legacy.EditAsync(unit, new("Alteração pelo legado", null, null, null, 2), ct));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => sales.SaveUnitAsync(unit, unitInput, null, ct));
        Assert.Equal(unit, Assert.Single((await sales.ListUnitsAsync(stamp, client, false, 1, ct)).Rows).Id);

        var anotherUnit = await sales.SaveUnitAsync(null, unitInput with { Operation = Guid.NewGuid(), Code = "UT" + stamp,
            Client = differentClient, Version = 0 }, null, ct);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).Date);
        var premiseInput = new SolarPremiseInput(Guid.NewGuid(), unit, "Consumo conferido " + stamp, 840, 0.97345m,
            today.AddDays(-40), today.AddDays(-10), today.AddDays(-10), 90);
        Assert.Equal(756, (await sales.PreviewPremiseAsync(premiseInput, ct)).TargetUsage);
        await Assert.ThrowsAsync<InvalidData>(() => sales.PreviewPremiseAsync(premiseInput with { TargetPercent = 101 }, ct));
        await Assert.ThrowsAsync<InvalidData>(() => sales.SavePremiseAsync(null, premiseInput,
            new("nao-e-pdf.pdf", [1, 2, 3]), ct));
        var premise = await sales.SavePremiseAsync(null, premiseInput, attached, ct);
        Assert.Equal(premise, await sales.SavePremiseAsync(null, premiseInput, attached, ct));
        Assert.Equal(attached.Name, (await sales.ReadPremiseAsync(premise, ct)).BillName);
        var otherPremise = await sales.SavePremiseAsync(null, premiseInput with { Operation = Guid.NewGuid(), Unit = anotherUnit }, null, ct);
        await sales.SetPremiseStateAsync(otherPremise, 1, "conferir", ct);

        var input = new SolarOpportunityInput(Guid.NewGuid(), unit, "Diversificar energia " + stamp, "Indicação", "Contato local de teste",
            "Instalar geração própria.", admin.User.Id, today.AddDays(2), 32400);
        using var clientHttp = new HttpClient();
        var marketing = new SolarEngineering(db, admin, audit, product, work, new ExternalEstimates(clientHttp, admin, product, null),
            new EphemeralDataProtectionProvider(), verifier);
        var campaignInput = new SolarCommercialInput(Guid.NewGuid(), null, "Campanha fictícia " + stamp, SolarEngineering.Campaign,
            "E-mail", "Conteúdo da campanha local.", today.AddDays(12));
        var campaign = await marketing.SaveCommercialAsync(null, campaignInput, ct);
        Assert.Equal(campaign, await marketing.SaveCommercialAsync(null, campaignInput, ct));
        var enquiry = input with { Operation = Guid.NewGuid(), Title = "Contato de campanha fictícia", CampaignRevision = campaign };
        await Assert.ThrowsAsync<InvalidData>(() => sales.SaveOpportunityAsync(null, enquiry, ct));
        await marketing.SaveCommercialAsync(campaign, campaignInput with { Version = 1, Channel = "Portal" }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => marketing.ChangeCommercialAsync(campaign, 1, "publicar", ct));
        await marketing.ChangeCommercialAsync(campaign, 2, "publicar", ct);
        var enquiryId = await sales.SaveOpportunityAsync(null, enquiry, ct);
        Assert.Equal(enquiryId, await sales.SaveOpportunityAsync(null, enquiry, ct));
        Assert.Equal(SolarEngineering.Campaign, (await sales.ReadOpportunityAsync(enquiryId, ct)).Origin);
        var newCampaign = await marketing.SaveCommercialAsync(null, campaignInput with { Operation = Guid.NewGuid(), BasedOn = campaign,
            Name = "Campanha revisada " + stamp }, ct);
        await marketing.ChangeCommercialAsync(newCampaign, 1, "arquivar", ct);
        Assert.Equal(newCampaign, Assert.Single((await marketing.ListCommercialAsync(stamp, SolarEngineering.Campaign, "Arquivado", 1, ct)).Rows).Id);
        await marketing.ChangeCommercialAsync(newCampaign, 2, "restaurar", ct);
        await marketing.ChangeCommercialAsync(newCampaign, 3, "publicar", ct);
        var updatedCampaign = await marketing.ReadCommercialAsync(newCampaign, ct);
        Assert.Equal(2, updatedCampaign.History.Count);
        Assert.Equal(updatedCampaign.Revision.Code, (await marketing.ReadCommercialAsync(campaign, ct)).Revision.Code);
        Assert.DoesNotContain(await sales.CampaignsAsync(null, ct), row => row.Id == campaign);
        Assert.Contains(await sales.CampaignsAsync(null, ct), row => row.Id == newCampaign);
        await Assert.ThrowsAsync<InvalidData>(() => sales.SaveOpportunityAsync(null, enquiry with { Operation = Guid.NewGuid() }, ct));
        await sales.SaveOpportunityAsync(enquiryId, enquiry with { Origin = SolarEngineering.Campaign, CampaignRevision = null, Version = 1 }, ct);
        var originalCampaign = Assert.Single((await sales.ListOpportunitiesAsync(new(Campaign: campaign), ct)).Rows);
        Assert.Equal(enquiryId, originalCampaign.Id);
        Assert.Equal(campaignInput.Name, originalCampaign.CampaignName);
        Assert.Equal(1, originalCampaign.CampaignNumber);
        var opportunity = await sales.SaveOpportunityAsync(null, input, ct);
        Assert.Equal(opportunity, await sales.SaveOpportunityAsync(null, input, ct));
        var radarDay = new DateOnly(2001, 4, 8);
        var persistedOpportunity = await db.SolarOpportunities.SingleAsync(row => row.Id == opportunity, ct);
        persistedOpportunity.Created = new DateTimeOffset(2001, 4, 8, 3, 0, 0, TimeSpan.Zero);
        await db.SaveChangesAsync(ct);
        await sales.SaveOpportunityAsync(opportunity, input with { Title = $"Projeto e economia {stamp}", Version = 1 }, ct);
        await Assert.ThrowsAsync<ConcurrentEdit>(() => sales.SaveOpportunityAsync(opportunity, input with { Version = 1 }, ct));
        var filter = new SolarOpportunityFilter(stamp, SolarSales.Qualified, "Indicação", admin.User.Id, unit, 1, today, today.AddDays(3));
        Assert.Equal(opportunity, Assert.Single((await sales.ListOpportunitiesAsync(filter, ct)).Rows).Id);
        Assert.Equal(32400, (await sales.TotalsAsync(filter, ct)).Single(row => row.State == SolarSales.Qualified).Estimate);
        await Assert.ThrowsAsync<InvalidData>(() => sales.OpenWorkAsync(opportunity, 2, otherPremise, today, ct));
        await Assert.ThrowsAsync<InvalidData>(() => sales.OpenWorkAsync(opportunity, 2, premise, today, ct));
        var operation = await sales.OpenWorkAsync(opportunity, 2, null, today.AddDays(3), ct);
        Assert.Equal(operation, await sales.OpenWorkAsync(opportunity, 2, null, today.AddDays(3), ct));
        Assert.Equal(client, (await work.GetAsync(operation, false, ct)).Order.ClientUnitId);
        await Assert.ThrowsAsync<InvalidData>(() => work.EditAsync(operation, new("Outro cliente", differentClient, admin.User.Id, today, 1), ct));

        await Advance("oportunidades", new() { ["unidade"] = "Não substitui o cadastro", ["distribuidora"] = "Não substitui a origem" });
        Assert.Contains(extended.Code, (await work.GetAsync(operation, false, ct)).History.Single().Values);
        await Assert.ThrowsAsync<InvalidData>(() => Advance("consumo", []));
        await sales.SetPremiseStateAsync(premise, 1, "conferir", ct);
        await sales.AttachPremiseAsync(opportunity, 3, premise, ct);
        await sales.SavePremiseAsync(premise, premiseInput with { Version = 2, MonthlyUsage = 860 }, null, ct);
        var preserved = (await work.GetAsync(operation, false, ct)).SolarSource!.Snapshot.Premise!;
        Assert.Equal(840, preserved.Values.MonthlyUsage);
        Assert.Equal(0.97345m, preserved.Values.Tariff);
        Assert.Equal(2, preserved.Version);
        await Advance("consumo", []);
        await Advance("dimensionamento", new() { ["potencia"] = "8.8", ["geracao"] = "11040", ["fonte"] = "Exemplo manual" });
        var beforeDashboard = await sales.CommercialDashboardAsync(null, "meus", ct);
        await Advance("propostas", new() { ["valor"] = "32400", ["revisao"] = "1", ["validade"] = today.AddDays(5).ToString("yyyy-MM-dd") });
        var view = await sales.ReadOpportunityAsync(opportunity, ct);
        Assert.Equal(SolarSales.Proposal, view.State);
        await sales.MoveAsync(opportunity, view.Version, "negociar", null, ct);
        var radarFilter = new SolarRadarFilter(SolarSales.Negotiating, "Indicação", admin.User.Id, radarDay, radarDay);
        var radar = await sales.ReadRadarAsync(radarFilter, 1, false, ct);
        var radarExport = await sales.ReadRadarAsync(radarFilter, 1, true, ct);
        Assert.Equal(1, radar.Count);
        Assert.Equal(1, radar.Proposals);
        Assert.Equal(32400, radar.NegotiationAmount);
        Assert.Equal(radar.Rows, radarExport.Rows);
        var radarEntry = Assert.Single(radar.Rows);
        Assert.Equal(opportunity, radarEntry.Id);
        Assert.Equal(radarDay, radarEntry.Day);
        Assert.Equal("Estimativa do funil", radarEntry.AmountSource);
        Assert.Equal("Indicação", Assert.Single(radar.ByOrigin).Name);
        Assert.Equal(SolarSales.Negotiating, Assert.Single(radar.ByState).Name);
        var dashboard = await sales.CommercialDashboardAsync(null, "meus", ct);
        Assert.Equal(beforeDashboard.Period.Proposals + 1, dashboard.Period.Proposals);
        Assert.Equal(beforeDashboard.Pipeline.Negotiations + 1, dashboard.Pipeline.Negotiations);
        Assert.Equal(beforeDashboard.Pipeline.ExpiringSoon + 1, dashboard.Pipeline.ExpiringSoon);
        Assert.Equal(beforeDashboard.Pipeline.NegotiationAmount + 32400m, dashboard.Pipeline.NegotiationAmount);
        var historical = await sales.CommercialDashboardAsync("2001-04", "meus", ct);
        Assert.Equal(1, historical.Period.NewClients);
        Assert.Equal(1, Assert.Single(historical.ByOrigin).Count);
        await Assert.ThrowsAsync<InvalidData>(() => sales.CommercialDashboardAsync("2001-4", "meus", ct));
        Assert.Empty((await sales.ReadRadarAsync(radarFilter with { From = radarDay.AddDays(-1), Through = radarDay.AddDays(-1) }, 1, false, ct)).Rows);
        Assert.Empty((await sales.ReadRadarAsync(radarFilter with { Origin = SolarSales.NoOrigin }, 1, false, ct)).Rows);
        await Assert.ThrowsAsync<InvalidData>(() => sales.ReadRadarAsync(radarFilter with { From = radarDay.AddDays(1) }, 1, false, ct));
        await Assert.ThrowsAsync<InvalidData>(() => sales.ReadRadarAsync(radarFilter with { State = "Etapa inexistente" }, 1, false, ct));
        view = await sales.ReadOpportunityAsync(opportunity, ct);
        await sales.MoveAsync(opportunity, view.Version, "perder", "Cliente pediu mais tempo.", ct);
        await Assert.ThrowsAsync<InvalidData>(() => Advance("aceite", new() { ["aceito"] = "true", ["data"] = today.ToString("yyyy-MM-dd") }));
        view = await sales.ReadOpportunityAsync(opportunity, ct);
        await sales.MoveAsync(opportunity, view.Version, "reabrir", null, ct);
        Assert.Equal(SolarSales.Negotiating, (await sales.ReadOpportunityAsync(opportunity, ct)).State);
        await Advance("aceite", new() { ["aceito"] = "true", ["data"] = today.ToString("yyyy-MM-dd") });
        Assert.Equal(SolarSales.Won, (await sales.ReadOpportunityAsync(opportunity, ct)).State);
        Assert.Contains(await sales.HistoryAsync(opportunity, ct), entry => entry.State == SolarSales.Won && entry.Note.Contains("Aceite"));
        var accepted = await sales.CommercialDashboardAsync(null, "meus", ct);
        Assert.Equal(dashboard.Period.Accepted + 1, accepted.Period.Accepted);
        Assert.Equal(dashboard.Period.ApprovedRevenue + 32400m, accepted.Period.ApprovedRevenue);
        Assert.Contains(accepted.Activity, row => row.Opportunity == opportunity && row.State == SolarSales.Won);

        var foreignBranch = admin.Units.First(row => row.Active && row.BranchId != admin.BranchId);
        var outsider = await SignIn(db, "admin", foreignBranch.CompanyId, foreignBranch.BranchId);
        var outsiderSales = SalesFor(outsider);
        var outsideMarketing = new SolarEngineering(db, outsider, new AccessService(db, outsider), product, work,
            new ExternalEstimates(clientHttp, outsider, product, null), new EphemeralDataProtectionProvider(), verifier);
        await Assert.ThrowsAsync<MissingRecord>(() => outsideMarketing.ReadCommercialAsync(campaign, ct));
        Assert.DoesNotContain(await outsiderSales.CampaignsAsync(campaign, ct), row => row.Id == campaign);
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderSales.ReadOpportunityAsync(opportunity, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => outsiderSales.DownloadBillAsync(unit, null, ct));
        Assert.Empty((await outsiderSales.ReadRadarAsync(radarFilter with { State = null, Responsible = null }, 1, true, ct)).Rows);
        Assert.DoesNotContain((await outsiderSales.CommercialDashboardAsync(null, "equipe", ct)).Activity, row => row.Opportunity == opportunity);

        admin = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var another = new Account { Issuer = "teste.solar", Subject = Guid.NewGuid().ToString("D"), Name = "Responsável fictício", Email = stamp + "@example.test" };
        db.Accounts.Add(another);
        db.Memberships.Add(new Membership { CompanyId = admin.CompanyId, BranchId = admin.BranchId, AccountId = another.Id,
            Role = Roles.Technician, Permissions = [Permission.Operations] });
        await db.SaveChangesAsync(ct);
        var privateOpportunity = await SalesFor(admin).SaveOpportunityAsync(null,
            input with { Operation = Guid.NewGuid(), Responsible = another.Id, Title = "Oportunidade de outro responsável" }, ct);
        var privateRow = await db.SolarOpportunities.SingleAsync(row => row.Id == privateOpportunity, ct);
        privateRow.Created = new DateTimeOffset(2001, 4, 9, 2, 59, 59, TimeSpan.Zero);
        await db.SaveChangesAsync(ct);
        var teamDashboard = await SalesFor(admin).CommercialDashboardAsync("2001-04", "equipe", ct);
        Assert.Equal(1, teamDashboard.Period.NewClients);
        Assert.Equal(2, teamDashboard.ByState.Sum(row => row.Count));
        var membership = await db.Memberships.SingleAsync(row => row.CompanyId == admin.CompanyId && row.BranchId == admin.BranchId && row.AccountId == admin.User.Id, ct);
        membership.Role = Roles.Technician;
        membership.Permissions = [Permission.Operations];
        await db.SaveChangesAsync(ct);
        var restricted = await SignIn(db, "admin", admin.CompanyId, admin.BranchId);
        var restrictedSales = SalesFor(restricted);
        Assert.Null((await restrictedSales.ReadOpportunityAsync(opportunity, ct)).Estimate);
        Assert.Null((await restrictedSales.ReadUnitAsync(unit, ct)).BillName);
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedSales.ReadPremiseAsync(premise, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedSales.DownloadBillAsync(unit, null, ct));
        await Assert.ThrowsAsync<MissingRecord>(() => restrictedSales.ReadOpportunityAsync(privateOpportunity, ct));
        await Assert.ThrowsAsync<AccessDenied>(() => restrictedSales.ReadRadarAsync(radarFilter, 1, false, ct));
        membership.Permissions = [Permission.Operations, Permission.Reports];
        await db.SaveChangesAsync(ct);
        var reporter = SalesFor(await SignIn(db, "admin", admin.CompanyId, admin.BranchId));
        var restrictedRadar = await reporter.ReadRadarAsync(radarFilter with { State = null, Responsible = null }, 1, true, ct);
        Assert.False(restrictedRadar.Finance);
        Assert.Null(restrictedRadar.NegotiationAmount);
        Assert.Null(restrictedRadar.PricedNegotiations);
        Assert.Equal(opportunity, Assert.Single(restrictedRadar.Rows).Id);
        Assert.Null(restrictedRadar.Rows[0].NegotiationAmount);
        Assert.True(restrictedRadar.Rows[0].HasProposal);
        var privateDashboard = await reporter.CommercialDashboardAsync("2001-04", null, ct);
        Assert.Equal("meus", privateDashboard.Scope);
        Assert.False(privateDashboard.CanViewTeam);
        Assert.Equal(1, privateDashboard.ByState.Sum(row => row.Count));
        Assert.Null(privateDashboard.Period.ApprovedRevenue);
        Assert.Null(privateDashboard.Pipeline.NegotiationAmount);
        Assert.All(privateDashboard.Days, row => Assert.Null(row.Revenue));
        await Assert.ThrowsAsync<AccessDenied>(() => reporter.CommercialDashboardAsync(null, "equipe", ct));
        await Assert.ThrowsAsync<AccessDenied>(() => reporter.ReadRadarAsync(radarFilter with { Responsible = another.Id }, 1, false, ct));

        async Task Advance(string stage, Dictionary<string, string?> values)
        {
            var current = await work.GetAsync(operation, false, ct);
            Assert.Equal(stage, current.Next?.Key);
            var result = await work.AdvanceAsync(operation, new(Guid.NewGuid(), current.Order.Version, stage, values), false, ct);
            Assert.False(result.Held);
        }

        SolarSales SalesFor(Access user)
        {
            var service = new AccessService(db, user);
            return new(db, user, service, product, new WorkService(db, user, service, product, verifier), new CompanyService(db, user, service), verifier);
        }
    }
}
