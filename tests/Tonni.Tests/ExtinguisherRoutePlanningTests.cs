using System.Collections.Concurrent;
using System.Data;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Modules;
using Xunit;

namespace Tonni.Tests;

public sealed partial class MySqlTests
{
    [Fact]
    public async Task ExtinguisherPlannerSelectsOpenOrdersAndTransfersAReviewedVehicle()
    {
        await using var db = Open("extintores");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var ct = CancellationToken.None;
        var product = Products.Find("extintores")!;
        var admin = await SignIn(db, "admin");
        var audit = new AccessService(db, admin);
        var work = new WorkService(db, admin, audit, product);
        var protection = new EphemeralDataProtectionProvider();
        var routing = new ExtinguisherRouting(db, product, admin, audit, new(db, admin, audit, product, protection), work);
        using var handler = new ExtinguisherRouteTestHandler();
        using var http = new HttpClient(handler);
        var planner = new ExtinguisherRoutePlanning(db, routing, work, admin, audit, new(http, "chave-ficticia"), protection);
        var today = ClimateAgenda.LocalDay(DateTimeOffset.UtcNow);
        var stamp = Guid.NewGuid().ToString("N")[..8];
        var clients = new CompanyService(db, admin, audit);
        var area = await clients.AddClientAsync(new("Cliente A " + stamp, null, "Rua A, 10", "", ""), ct);
        var block = await clients.AddClientAsync(new("Cliente B " + stamp, null, "Rua B, 20", "", ""), ct);
        var yard = await clients.AddClientAsync(new("Cliente C " + stamp, null, "Rua C, 30", "", ""), ct);
        var first = await work.CreateAsync(new("Coleta A", area, admin.User.Id, today), ct);
        var second = await work.CreateAsync(new("Coleta B", block, admin.User.Id, today), ct);
        var third = await work.CreateAsync(new("Coleta C", yard, admin.User.Id, today), ct);
        var later = await work.CreateAsync(new("Ordem futura", yard, admin.User.Id, today.AddDays(1)), ct);
        var orders = new[] { first, second, third };
        var scoped = await planner.CandidatesAsync(today, ct);
        Assert.All(orders, id => Assert.Contains(scoped.Items, item => item.OrderId == id && item.Stage == "Coleta" && item.Due == today));
        Assert.DoesNotContain(scoped.Items, item => item.OrderId == later);
        Assert.Contains((await planner.CandidatesAsync(null, ct)).Items, item => item.OrderId == later);
        var simulation = new ExtinguisherPlanInput(today, "Base fictícia #1", 2, ExtinguisherRoutePlanning.Simulation,
            ExtinguisherRoutePlanning.Heuristic, orders);
        await Assert.ThrowsAsync<InvalidData>(() => planner.PreviewAsync(simulation with { Orders = [first, later] }, ct));
        var plan = await planner.PreviewAsync(simulation, ct);
        Assert.True(plan.Simulated);
        Assert.Equal(2, plan.Vehicles.Count);
        Assert.Equal(orders.Order(), plan.Vehicles.SelectMany(row => row.Stops).Select(row => row.OrderId).Order());
        Assert.Empty(handler.Geocoded);
        var vehicle = plan.Vehicles[0];
        var draft = await planner.UseAsync(vehicle.UseToken, ct);
        Assert.Equal(draft, await planner.UseAsync(vehicle.UseToken, ct));
        Assert.Equal(today, draft.Day);
        Assert.Null(draft.Distance);
        var saved = await routing.SaveAsync(null, draft with { Technician = admin.User.Id }, ct);
        var detail = await routing.DetailAsync(saved, ct);
        Assert.Equal(vehicle.Stops.Select(row => row.OrderId), detail.Stops.Select(row => row.OrderId!.Value));
        await Assert.ThrowsAsync<ConcurrentEdit>(() => planner.UseAsync(vehicle.UseToken, ct));
        await routing.CancelAsync(saved, detail.Route.Version, "Reprogramação fictícia", ct);

        var google = simulation with { Vehicles = 1, Provider = ExtinguisherRoutePlanning.Google, Optimizer = ExtinguisherRoutePlanning.Provider };
        var external = await planner.PreviewAsync(google, ct);
        Assert.False(external.Simulated);
        var optimized = Assert.Single(external.Vehicles);
        Assert.Equal(new[] { third, first, second }, optimized.Stops.Select(row => row.OrderId));
        Assert.Equal(24.345m, optimized.Kilometres);
        Assert.Equal(16, optimized.Minutes);
        Assert.Equal(new[] { "Base fictícia #1", "Rua A, 10", "Rua B, 20", "Rua C, 30" }, handler.Geocoded.Order(StringComparer.Ordinal));
        var optimizedDraft = await planner.UseAsync(optimized.UseToken, ct);
        Assert.Equal("24.345", optimizedDraft.Distance);
        var physical = await routing.SaveAsync(null, optimizedDraft with { Technician = admin.User.Id }, ct);
        Assert.Equal(24.345m, (await routing.DetailAsync(physical, ct)).Route.Distance);
        await routing.CancelAsync(physical, 1, "Reprogramação fictícia", ct);

        handler.Duplicate = true;
        await Assert.ThrowsAsync<ExternalUnavailable>(() => planner.PreviewAsync(google, ct));
        var localOrder = await planner.PreviewAsync(google with { Optimizer = ExtinguisherRoutePlanning.Heuristic }, ct);
        Assert.Equal(orders, Assert.Single(localOrder.Vehicles).Stops.Select(row => row.OrderId));
        Assert.True(await db.Audit.AnyAsync(row => row.ActorId == admin.User.Id && row.Action == "oficina.rota_planejar", ct));
        var sibling = admin.Units.First(row => row.BranchId != admin.BranchId);
        var other = await SignIn(db, "admin", sibling.CompanyId, sibling.BranchId);
        var otherAudit = new AccessService(db, other);
        var otherWork = new WorkService(db, other, otherAudit, product);
        var otherPlanner = new ExtinguisherRoutePlanning(db, new(db, product, other, otherAudit,
            new(db, other, otherAudit, product, protection), otherWork), otherWork, other, otherAudit, new(http, null), protection);
        await Assert.ThrowsAsync<MissingRecord>(() => otherPlanner.UseAsync(optimized.UseToken, ct));
        await Assert.ThrowsAsync<InvalidData>(() => otherPlanner.PreviewAsync(simulation with { Day = null }, ct));
        await tx.RollbackAsync(ct);
    }

    private sealed class ExtinguisherRouteTestHandler : HttpMessageHandler
    {
        public ConcurrentQueue<string> Geocoded { get; } = new();
        public bool Duplicate { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("chave-ficticia", Assert.Single(request.Headers.GetValues("X-Goog-Api-Key")));
            Assert.DoesNotContain("chave-ficticia", request.RequestUri!.AbsoluteUri);
            if (request.RequestUri.Host == "geocode.googleapis.com")
            {
                Assert.Contains("results.granularity", Assert.Single(request.Headers.GetValues("X-Goog-FieldMask")));
                var address = Uri.UnescapeDataString(request.RequestUri.AbsolutePath[(request.RequestUri.AbsolutePath.LastIndexOf('/') + 1)..]);
                Geocoded.Enqueue(address);
                var longitude = address switch { "Rua A, 10" => -43.91, "Rua B, 20" => -43.90, "Rua C, 30" => -43.89, _ => -43.92 };
                return new(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { results = new[] { new { granularity = "ROOFTOP", location = new { latitude = -19.92, longitude } } } })
                };
            }
            Assert.Equal("https://routes.googleapis.com/directions/v2:computeRoutes", request.RequestUri.AbsoluteUri);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var origin = body.GetProperty("origin").GetProperty("location").GetProperty("latLng");
            Assert.Equal(2, origin.EnumerateObject().Count());
            Assert.Equal(origin.GetRawText(), body.GetProperty("destination").GetProperty("location").GetProperty("latLng").GetRawText());
            Assert.Equal(3, body.GetProperty("intermediates").GetArrayLength());
            var optimize = body.GetProperty("optimizeWaypointOrder").GetBoolean();
            var indices = optimize ? (Duplicate ? new[] { 2, 2, 1 } : new[] { 2, 0, 1 }) : null;
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { routes = new[] { new { distanceMeters = 24345, duration = "920.2s", optimizedIntermediateWaypointIndex = indices } } })
            };
        }
    }
}
