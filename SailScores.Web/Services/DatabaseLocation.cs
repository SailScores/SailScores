using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SailScores.Web.Services;

// Describes where a SQL Server connection string points, for the Development-only
// environment badge. Never exposes credentials.
public record DatabaseLocation(string Server, string Database, bool IsLocal)
{
    private static readonly string[] LocalHosts =
    {
        "localhost", "127.0.0.1", "::1", ".", "(local)", "host.docker.internal"
    };

    // Prefix for the page <title>, so local tabs stand apart from sailscores.com tabs.
    public string TitlePrefix => IsLocal ? "[LOCAL] " : "[DEV→REMOTE] ";

    public static DatabaseLocation FromConfiguration(IConfiguration configuration) =>
        FromConnectionString(configuration.GetConnectionString("DefaultConnection"));

    // Empty outside Development, so production titles are unchanged.
    public static string TitlePrefixFor(IWebHostEnvironment environment, IConfiguration configuration) =>
        environment.IsDevelopment() ? FromConfiguration(configuration).TitlePrefix : String.Empty;

    public static DatabaseLocation FromConnectionString(string connectionString)
    {
        if (String.IsNullOrWhiteSpace(connectionString))
        {
            return new DatabaseLocation("(none)", "(none)", false);
        }

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            return new DatabaseLocation("(unreadable)", "(unreadable)", false);
        }

        var server = builder.DataSource ?? String.Empty;
        var database = String.IsNullOrWhiteSpace(builder.InitialCatalog)
            ? "(default)"
            : builder.InitialCatalog;
        return new DatabaseLocation(server, database, IsLocalServer(server));
    }

    public static bool IsLocalServer(string dataSource)
    {
        var host = dataSource?.Trim() ?? String.Empty;

        // Strip a protocol prefix such as "tcp:" or "np:", but keep "(localdb)".
        var colon = host.IndexOf(':');
        if (colon > 0 && !host.StartsWith('('))
        {
            host = host[(colon + 1)..];
        }
        // Strip a port ("localhost,1433") and a named instance ("localhost\SQLEXPRESS").
        var cut = host.IndexOfAny(new[] { ',', '\\' });
        if (cut >= 0)
        {
            host = host[..cut];
        }
        host = host.Trim();

        if (host.Length == 0)
        {
            return false;
        }
        if (host.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        return LocalHosts.Contains(host, StringComparer.OrdinalIgnoreCase)
            || String.Equals(host, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}
