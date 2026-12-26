using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using RequestGuardKit.Core;

namespace RequestGuardKit.PostgreSql;

/// <summary>
/// Extension methods that register the PostgreSQL idempotency store.
/// </summary>
public static class PostgreSqlIdempotencyExtensions
{
    /// <summary>
    /// Replaces the default <see cref="IIdempotencyStore"/> registration with
    /// <see cref="PostgreSqlIdempotencyStore"/>.
    /// </summary>
    public static IServiceCollection AddIdempotencyPostgreSql(
        this IServiceCollection services,
        string connectionString,
        string schemaName = "public",
        string tableName = "idempotency_records")
    {
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(sp =>
            new PostgreSqlIdempotencyStore(
                connectionString,
                schemaName,
                tableName,
                sp.GetService<TimeProvider>())));

        return services;
    }
}
