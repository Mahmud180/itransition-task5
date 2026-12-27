using Npgsql;

namespace Task5.Data;

public static class DatabaseConnection
{
    public static string Resolve(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(configured))
            return Normalize(configured);

        var databaseUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
        if (string.IsNullOrWhiteSpace(databaseUrl))
            throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection or DATABASE_URL.");

        return Normalize(databaseUrl);
    }

    // Accepts both key=value connection strings and postgres://user:pass@host/db?sslmode=require URLs.
    private static string Normalize(string value)
    {
        if (!value.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !value.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var uri = new Uri(value);
        var userInfo = uri.UserInfo.Split(':', 2);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.IsDefaultPort ? 5432 : uri.Port,
            Database = uri.AbsolutePath.Trim('/'),
            Username = Uri.UnescapeDataString(userInfo[0]),
            Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : "",
            SslMode = SslMode.Require,
        };

        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            var key = parts[0];
            var val = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            if (key.Equals("sslmode", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<SslMode>(val, true, out var sslMode))
                builder.SslMode = sslMode;
            else if (key.Equals("channel_binding", StringComparison.OrdinalIgnoreCase) && Enum.TryParse<ChannelBinding>(val, true, out var channelBinding))
                builder.ChannelBinding = channelBinding;
        }

        return builder.ConnectionString;
    }
}
