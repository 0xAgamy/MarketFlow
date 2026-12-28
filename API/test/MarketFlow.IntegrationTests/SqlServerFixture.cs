using System.IO.Pipes;
using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace MarketFlow.IntegrationTests;

[CollectionDefinition("SqlServer")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;

/// <summary>
/// One shared SQL Server container for the whole integration collection.
/// Each test uses its own database (created by migrations, dropped on disposal).
/// If Docker is unavailable the fixture reports <see cref="IsAvailable"/> = false
/// instead of throwing, so tests can skip cleanly on Docker-less machines.
/// </summary>
public sealed class SqlServerFixture : IAsyncLifetime
{
    // Per-run password meeting SQL Server complexity rules (upper/lower/digit/symbol, >= 8 chars).
    private static readonly string SaPassword = $"It{Guid.NewGuid():N}!";

    private readonly MsSqlContainer _container =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest@sha256:cf8f0ab2ebe61feec2eed2629061a07d247f791c2a8ddda74a4ac9f06a291718")
            .WithPassword(SaPassword)
            .Build();

    public bool IsAvailable { get; private set; }

    public async ValueTask InitializeAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        IsAvailable = await IsDockerAvailableAsync(cts.Token);
        if (!IsAvailable)
            return;

        await _container.StartAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<bool> IsDockerAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            var dockerHost = Environment.GetEnvironmentVariable("DOCKER_HOST");
            if (!string.IsNullOrWhiteSpace(dockerHost))
            {
                if (Uri.TryCreate(dockerHost, UriKind.Absolute, out var uri) && uri.Scheme == "unix")
                    return File.Exists(uri.LocalPath);

                if (Uri.TryCreate(dockerHost, UriKind.Absolute, out var tcpUri)
                    && tcpUri.Scheme is "tcp" or "http" or "https")
                {
                    var scheme = tcpUri.Scheme == "tcp" ? "http" : tcpUri.Scheme;
                    using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
                    using var response = await http.GetAsync($"{scheme}://{tcpUri.Authority}/_ping", cancellationToken);
                    return response.IsSuccessStatusCode;
                }

                return false;
            }

            if (OperatingSystem.IsWindows())
            {
                using var pipe = new NamedPipeClientStream(".", "docker_engine", PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(cancellationToken);
                return pipe.IsConnected;
            }

            return File.Exists("/var/run/docker.sock");
        }
        catch (Exception)
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _container.DisposeAsync();
    }

    public string GetDatabaseConnectionString(string databaseName)
    {
        return new SqlConnectionStringBuilder(_container.GetConnectionString())
        {
            InitialCatalog = databaseName
        }.ConnectionString;
    }
}
