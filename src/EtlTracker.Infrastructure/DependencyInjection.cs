using Dapper;
using EtlTracker.Core.Abstractions;
using EtlTracker.Infrastructure.Buffering;
using EtlTracker.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace EtlTracker.Infrastructure;

/// <summary>
/// Dependency injection registration extensions for the <c>EtlTracker.Infrastructure</c> persistence and buffering layer.
/// </summary>
public static class DependencyInjection
{
    private static int _typeHandlersRegistered;

    /// <summary>
    /// Registers <see cref="NpgsqlDataSource"/>, repository implementations, and buffered error tracking for ETL telemetry.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    /// <param name="configureBuffer">Optional configuration callback for <see cref="BufferedErrorTrackerOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for chaining.</returns>
    public static IServiceCollection AddEtlTrackerInfrastructure(
        this IServiceCollection services,
        string connectionString,
        Action<BufferedErrorTrackerOptions>? configureBuffer = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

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

        services.AddBufferedErrorTracker(configureBuffer);

        return services;
    }

    /// <summary>
    /// Registers <see cref="BufferedErrorTracker"/> and <see cref="IBufferedErrorTracker"/> as a hosted background service.
    /// </summary>
    /// <param name="services">The service collection to configure.</param>
    /// <param name="configure">Optional configuration callback for <see cref="BufferedErrorTrackerOptions"/>.</param>
    /// <returns>The same <see cref="IServiceCollection"/> instance for chaining.</returns>
    public static IServiceCollection AddBufferedErrorTracker(
        this IServiceCollection services,
        Action<BufferedErrorTrackerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new BufferedErrorTrackerOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton<BufferedErrorTracker>();
        services.AddSingleton<IBufferedErrorTracker>(sp => sp.GetRequiredService<BufferedErrorTracker>());
        services.AddHostedService(sp => sp.GetRequiredService<BufferedErrorTracker>());

        return services;
    }
}