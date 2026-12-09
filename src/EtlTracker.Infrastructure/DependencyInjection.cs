using Dapper;
using EtlTracker.Core.Abstractions;
using EtlTracker.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EtlTracker.Infrastructure;

/// <summary>
/// Dependency injection registration extensions for the <c>EtlTracker.Infrastructure</c> persistence layer.
/// </summary>
public static class DependencyInjection
{
    private static int _typeHandlersRegistered;

    /// <summary>
    /// Registers <see cref="NpgsqlDataSource"/> and repository implementations for ETL telemetry tracking.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for chaining.</returns>
    public static IServiceCollection AddEtlTrackerInfrastructure(
        this IServiceCollection services,
        string connectionString)
    {
        if (Interlocked.Exchange(ref _typeHandlersRegistered, 1) == 0)
        {
            SqlMapper.AddTypeHandler(new DateTimeOffsetTypeHandler());
        }

        services.AddSingleton(_ =>
        {
            var builder = new NpgsqlDataSourceBuilder(connectionString);
            return builder.Build();
        });

        services.AddScoped<IEtlRunRepository, EtlRunRepository>();
        services.AddScoped<IEtlStageRepository, EtlRunStageRepository>();
        services.AddScoped<IEtlErrorRepository, EtlRunErrorRepository>();

        return services;
    }
}