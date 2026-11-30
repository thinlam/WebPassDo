using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PassDo.Application.Common.Options;
using PassDo.Application.Orders.Jobs;

namespace PassDo.Infrastructure.Services;

/// <summary>Runs the order deadline job on a fixed interval.</summary>
public class OrderTimeoutWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly OrderPolicyOptions _policy;
    private readonly ILogger<OrderTimeoutWorker> _logger;

    public OrderTimeoutWorker(IServiceScopeFactory scopes, OrderPolicyOptions policy, ILogger<OrderTimeoutWorker> logger)
    {
        _scopes = scopes;
        _policy = policy;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_policy.JobsEnabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _policy.JobIntervalMinutes)));
        // The first tick comes after one interval, so database migration has finished by then.
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Order timeout job failed");
            }
        }
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> due;
        using (var scope = _scopes.CreateScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<OrderTimeoutProcessor>().FindDueAsync(ct);
        }

        foreach (var id in due)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                if (await scope.ServiceProvider.GetRequiredService<OrderTimeoutProcessor>().ProcessAsync(id, ct))
                {
                    _logger.LogInformation("Order timeout applied to {OrderId}", id);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Order timeout failed for {OrderId}", id);
            }
        }
    }
}
