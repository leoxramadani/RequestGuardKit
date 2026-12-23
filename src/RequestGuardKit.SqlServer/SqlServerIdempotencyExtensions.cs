using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RequestGuardKit.Core;

namespace RequestGuardKit.SqlServer;

/// <summary>
/// Extension methods that register the SQL Server idempotency store.
/// </summary>
public static class SqlServerIdempotencyExtensions
{
    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="SqlServerIdempotencyStore"/>.
    /// </summary>
    public static IServiceCollection AddIdempotencySqlServer(
        this IServiceCollection services,
        string connectionString,
        string schemaName = "dbo",
        string tableName = "IdempotencyRecords")
    {
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(sp =>
            new SqlServerIdempotencyStore(
                connectionString,
                schemaName,
                tableName,
                sp.GetService<TimeProvider>())));

        return services;
    }

    /// <summary>
    /// Registers <see cref="SqlServerIdempotencyCleanupService"/> as a hosted background service
    /// to periodically delete expired idempotency records.
    /// </summary>
    public static IServiceCollection AddIdempotencySqlServerCleanup(
        this IServiceCollection services,
        string connectionString,
        Action<SqlServerIdempotencyCleanupOptions>? configure = null,
        string schemaName = "dbo",
        string tableName = "IdempotencyRecords")
    {
        var optionsBuilder = services.AddOptions<SqlServerIdempotencyCleanupOptions>();
        if (configure is not null)
            optionsBuilder.Configure(configure);

        services.AddHostedService(sp => new SqlServerIdempotencyCleanupService(
            connectionString,
            sp.GetRequiredService<IOptions<SqlServerIdempotencyCleanupOptions>>(),
            sp.GetRequiredService<ILogger<SqlServerIdempotencyCleanupService>>(),
            schemaName,
            tableName,
            sp.GetService<TimeProvider>()));

        return services;
    }
}
