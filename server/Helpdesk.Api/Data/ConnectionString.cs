using Npgsql;

namespace Helpdesk.Api.Data;

public static class ConnectionString
{
    /// <summary>
    /// Reads DATABASE_URL (or ConnectionStrings:Default). Hosts like Railway give a URL
    /// (postgres://user:pass@host:port/db), which is turned into Npgsql's key=value format.
    /// </summary>
    public static string From(IConfiguration config)
    {
        var value = config["DATABASE_URL"] ?? config.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Set DATABASE_URL or ConnectionStrings:Default.");
        return Normalize(value);
    }

    public static string Normalize(string value)
    {
        if (!value.StartsWith("postgres://") && !value.StartsWith("postgresql://")) return value;

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
            Database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')),
        };
        return builder.ConnectionString;
    }
}
