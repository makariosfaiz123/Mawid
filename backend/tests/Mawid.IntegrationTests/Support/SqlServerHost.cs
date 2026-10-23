using Microsoft.Data.SqlClient;
using Testcontainers.MsSql;

namespace Mawid.IntegrationTests.Support;

/// <summary>
/// One SQL Server for the whole test run. By default a Testcontainers SQL Server 2022 container is started;
/// set <c>MAWID_TEST_SQLSERVER</c> to a connection string (without a database) to use an existing server
/// instead, e.g. <c>Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true</c>.
/// Every consumer gets its own uniquely named database, so tests never share state.
/// </summary>
public static class SqlServerHost
{
    private static readonly Lazy<Task<string>> BaseConnection = new(StartAsync);
    private static readonly List<string> CreatedDatabases = [];
    private static MsSqlContainer? _container;

    static SqlServerHost()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => DropCreatedDatabases();
    }

    public static bool UsesContainer => _container is not null;

    /// <summary>A connection string for a new, not-yet-created database (EF migrations create it).</summary>
    public static async Task<string> NewDatabaseConnectionStringAsync(string prefix = "mawid")
    {
        var baseConnection = await BaseConnection.Value;
        var builder = new SqlConnectionStringBuilder(baseConnection)
        {
            InitialCatalog = $"{prefix}_{Guid.NewGuid():N}",
            Pooling = true,
            MaxPoolSize = 200,
        };
        lock (CreatedDatabases)
        {
            CreatedDatabases.Add(builder.InitialCatalog);
        }

        return builder.ConnectionString;
    }

    private static async Task<string> StartAsync()
    {
        var external = Environment.GetEnvironmentVariable("MAWID_TEST_SQLSERVER");
        if (!string.IsNullOrWhiteSpace(external))
        {
            return external;
        }

        _container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();
        await _container.StartAsync();
        return _container.GetConnectionString();
    }

    private static void DropCreatedDatabases()
    {
        if (_container is not null || !BaseConnection.IsValueCreated || !BaseConnection.Value.IsCompletedSuccessfully)
        {
            return; // the container (and its databases) is removed by Testcontainers
        }

        try
        {
            var master = new SqlConnectionStringBuilder(BaseConnection.Value.Result) { InitialCatalog = "master", Pooling = false };
            using var connection = new SqlConnection(master.ConnectionString);
            connection.Open();
            string[] names;
            lock (CreatedDatabases)
            {
                names = [.. CreatedDatabases];
            }

            foreach (var name in names)
            {
                using var command = connection.CreateCommand();
                command.CommandText =
                    $"IF DB_ID(N'{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END";
                command.ExecuteNonQuery();
            }
        }
        catch
        {
            // Best-effort cleanup of throwaway databases.
        }
    }
}
