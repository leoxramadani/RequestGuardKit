using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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
}
