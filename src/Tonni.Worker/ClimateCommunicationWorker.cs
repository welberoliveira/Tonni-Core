using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Worker;

internal sealed class ClimateCommunicationWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<ClimateCommunicationWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await ScanAsync(stoppingToken); }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            { log.LogWarning("A verificação de comunicação será repetida ({Tipo}).", error.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        await using var scan = scopes.CreateAsyncScope();
        var db = scan.ServiceProvider.GetRequiredService<TonniDb>();
        var candidates = await db.ClimateAlarmRules.IgnoreQueryFilters().AsNoTracking()
            .Where(rule => rule.Active && rule.MonitorOwnerId.HasValue && (rule.Scenario == ClimateAlarmScenarios.ControllerLost
                || rule.Scenario == ClimateAlarmScenarios.BoardLost))
            .Select(rule => new { rule.Id, rule.SensorId, rule.CompanyId, rule.BranchId, Owner = rule.MonitorOwnerId!.Value })
            .ToArrayAsync(ct);
        var changes = 0;
        var unavailable = 0;
        foreach (var rule in candidates)
        {
            await using var scope = scopes.CreateAsyncScope();
            var monitor = scope.ServiceProvider.GetRequiredService<ClimateMonitoring>();
            try
            {
                if (await monitor.CheckCommunicationAsync(rule.CompanyId, rule.BranchId, rule.SensorId, rule.Id, rule.Owner, clock.GetUtcNow(), ct))
                    changes++;
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is AccessDenied or MissingRecord)
            { unavailable++; }
            catch (Exception error) when (!ct.IsCancellationRequested)
            { log.LogWarning("Uma regra de comunicação será reavaliada ({Tipo}).", error.GetType().Name); }
        }
        if (changes > 0) log.LogInformation("A verificação de comunicação registrou {Total} mudança(s) em alarmes.", changes);
        if (unavailable > 0) log.LogDebug("{Total} regra(s) de comunicação aguardam vínculo ativo para execução.", unavailable);
    }
}
