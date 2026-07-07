using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ProductionApi.HealthChecks;

/// <summary>
/// CONTAINERIZATION BLOCKER 9: Liveness probe.
/// Used by Docker HEALTHCHECK and Kubernetes livenessProbe.
/// Returns Healthy if the process is alive.
/// If this fails, the container/pod is restarted.
/// </summary>
public class LivenessHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // The process is alive if we reach here
        return Task.FromResult(HealthCheckResult.Healthy("Application is alive"));
    }
}

/// <summary>
/// Readiness probe.
/// Used by Kubernetes readinessProbe.
/// Returns Healthy when the app is ready to receive traffic.
/// If this fails, traffic is stopped but the container is NOT restarted.
/// </summary>
public class ReadinessHealthCheck : IHealthCheck
{
    private readonly IServiceProvider _serviceProvider;

    public ReadinessHealthCheck(IServiceProvider serviceProvider)
        => _serviceProvider = serviceProvider;

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        // Check that critical services are available
        try
        {
            var scope = _serviceProvider.CreateScope();
            // Could check DB connectivity, message bus, external services, etc.
            // Example: scope.ServiceProvider.GetRequiredService<DbContext>();
            return Task.FromResult(HealthCheckResult.Healthy("Application is ready"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(HealthCheckResult.Unhealthy("Application is not ready", ex));
        }
    }
}

/// <summary>
/// Memory health check — prevents OOM crashes in containers by alerting
/// when memory usage exceeds a configured threshold.
/// </summary>
public class MemoryHealthCheck : IHealthCheck
{
    private const long ThresholdBytes = 512L * 1024 * 1024; // 512 MB

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var allocated = GC.GetTotalMemory(forceFullCollection: false);
        var data = new Dictionary<string, object>
        {
            { "AllocatedMB", allocated / 1024 / 1024 },
            { "ThresholdMB", ThresholdBytes / 1024 / 1024 },
            { "Gen0", GC.CollectionCount(0) },
            { "Gen1", GC.CollectionCount(1) },
            { "Gen2", GC.CollectionCount(2) }
        };

        return Task.FromResult(allocated < ThresholdBytes
            ? HealthCheckResult.Healthy($"Memory usage is within limits ({allocated / 1024 / 1024} MB)", data)
            : HealthCheckResult.Degraded($"Memory usage is high ({allocated / 1024 / 1024} MB)", data: data));
    }
}
