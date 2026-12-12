using EtlTracker.Core.Abstractions;
using EtlTracker.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace EtlTracker.IntegrationTests;

public sealed class PostgresTestFixture : IAsyncLifetime
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=etl_telemetry_smoke;Username=smoke_user;Password=smoke_password";

    private ServiceProvider _serviceProvider = null!;

    public string ConnectionString { get; private set; } = string.Empty;

    public Task InitializeAsync()
    {
        ConnectionString =
            Environment.GetEnvironmentVariable("ETL_TEST_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__TelemetryDb")
            ?? DefaultConnectionString;

        var services = new ServiceCollection();
        services.AddEtlTrackerInfrastructure(ConnectionString);
        _serviceProvider = services.BuildServiceProvider();

        return Task.CompletedTask;
    }

    public AsyncServiceScope CreateScope() => _serviceProvider.CreateAsyncScope();

    public async Task DeleteRunAsync(Guid runId)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var dataSource = scope.ServiceProvider.GetRequiredService<Npgsql.NpgsqlDataSource>();
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM etl_telemetry.etl_runs WHERE run_id = @runId;";
        cmd.Parameters.AddWithValue("runId", runId);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
    }
}