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
    /// <param name="services">The DI service collection.</param>
    /// <param name="connectionString">A SQL Server ADO.NET connection string.</param>
    /// <example>
    /// <code>
    /// builder.Services
    ///     .AddIdempotency()
    ///     .AddIdempotencySqlServer(builder.Configuration.GetConnectionString("SqlServer")!);
    /// </code>
    /// </example>
    public static IServiceCollection AddIdempotencySqlServer(
        this IServiceCollection services,
        string connectionString)
    {
        services.Replace(ServiceDescriptor.Singleton<IIdempotencyStore>(
            _ => new SqlServerIdempotencyStore(connectionString)));

        return services;
    }
}
