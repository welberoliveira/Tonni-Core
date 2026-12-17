using System.Data;
using Microsoft.EntityFrameworkCore;
using Tonni.Application;
using Tonni.Infrastructure;

namespace Tonni.Web;

// Usa o mesmo armazenamento do portal. O bloqueio da filial serializa a publicação entre réplicas.
internal sealed class DeliveryNoticesWorker(IServiceScopeFactory factory,ILogger<DeliveryNoticesWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(30));
        while(await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope=factory.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<TonniDb>();
                await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted,stoppingToken);
                var count=await DeliveryTracking.PublishAsync(db,DateTimeOffset.UtcNow,stoppingToken);
                await tx.CommitAsync(stoppingToken);
                if(count>0)log.LogInformation("Publicados {Count} avisos internos de entregas.",count);
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){return;}
            catch(Exception error)
            {
                log.LogWarning("Falha ao publicar avisos internos de entrega ({Type}). A fila será retomada.",error.GetType().Name);
            }
        }
    }
}
