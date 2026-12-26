using System;
using System.IO;
using System.Linq;
using System.Xml;
using MySqlConnector;

namespace SistemaSatHospitalario.Infrastructure.Common.Helpers
{
    /// <summary>
    /// Helpers for converting and normalizing MySQL connection strings used by
    /// local configuration files and managed cloud providers.
    /// </summary>
    public static class ConnectionStringHelper
    {
        public static (string? Server, string? Port) GetServerSettingsFromAppConfig()
        {
            try
            {
                string? configPath = null;
                var currentDir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);

                while (currentDir != null)
                {
                    var file = currentDir.GetFiles("App.config", SearchOption.TopDirectoryOnly)
                        .Concat(currentDir.GetFiles("app.config", SearchOption.TopDirectoryOnly))
                        .Concat(currentDir.GetFiles("Laboratorio.exe.config", SearchOption.TopDirectoryOnly))
                        .FirstOrDefault();

                    if (file != null)
                    {
                        configPath = file.FullName;
                        break;
                    }

                    var labDir = currentDir.GetDirectories("Laboratorio", SearchOption.TopDirectoryOnly).FirstOrDefault();
                    var labFile = labDir?.GetFiles("App.config", SearchOption.TopDirectoryOnly).FirstOrDefault();
                    if (labFile != null)
                    {
                        configPath = labFile.FullName;
                        break;
                    }

                    currentDir = currentDir.Parent;
                }

                if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
                {
                    return (null, null);
                }

                var doc = new XmlDocument();
                doc.Load(configPath);
                var addNodes = doc.SelectNodes("//connectionStrings/add");
                string? server = null;
                string? port = null;

                if (addNodes != null)
                {
                    foreach (XmlNode node in addNodes)
                    {
                        var nameAttr = node.Attributes?["name"]?.Value;
                        var connStrAttr = node.Attributes?["connectionString"]?.Value;

                        if (string.Equals(nameAttr, "Server", StringComparison.OrdinalIgnoreCase))
                        {
                            server = connStrAttr;
                        }
                        else if (string.Equals(nameAttr, "PuertoServer", StringComparison.OrdinalIgnoreCase))
                        {
                            port = connStrAttr;
                        }
                    }
                }

                return (server, port);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CONFIG-ERROR] GetServerSettingsFromAppConfig failed: {ex.Message}");
                return (null, null);
            }
        }

        private static void ApplyResilienceDefaults(MySqlConnectionStringBuilder builder)
        {
            builder.ConvertZeroDateTime = true;
            builder.AllowUserVariables = true;
            builder.Keepalive = 30;
            builder.ConnectionIdleTimeout = 60;
            builder.ConnectionReset = true;
        }

        /// <summary>
        /// Parses either a conventional key/value MySQL connection string or a
        /// mysql:// URI. TiDB Cloud URI values are converted to MySqlConnector's
        /// key/value format and enforce full TLS certificate/hostname validation.
        /// </summary>
        private static MySqlConnectionStringBuilder CreateMySqlBuilder(string connectionString)
        {
            if (TryParseMySqlUri(connectionString, out var uriBuilder))
            {
                return uriBuilder;
            }

            return new MySqlConnectionStringBuilder(connectionString);
        }

        private static bool TryParseMySqlUri(
            string connectionString,
            out MySqlConnectionStringBuilder builder)
        {
            builder = new MySqlConnectionStringBuilder();

            if (!Uri.TryCreate(connectionString, UriKind.Absolute, out var uri) ||
                (!uri.Scheme.Equals("mysql", StringComparison.OrdinalIgnoreCase) &&
                 !uri.Scheme.Equals("mariadb", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(uri.Host))
            {
                throw new FormatException("La URI MySQL debe incluir el host.");
            }

            var userInfo = uri.UserInfo;
            var separator = userInfo.IndexOf(':');
            if (separator <= 0)
            {
                throw new FormatException("La URI MySQL debe incluir usuario y contraseña en el formato mysql://usuario:contraseña@host:puerto/base.");
            }

            var database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
            if (string.IsNullOrWhiteSpace(database))
            {
                throw new FormatException("La URI MySQL debe incluir el nombre de la base de datos.");
            }

            if (database.Contains(';'))
            {
                throw new FormatException("La ruta de la URI MySQL contiene ';'. Usa únicamente el nombre de la base de datos en la ruta y coloca las opciones en la query string.");
            }

            builder.Server = uri.Host;
            builder.Port = uri.IsDefaultPort || uri.Port <= 0 ? 3306u : checked((uint)uri.Port);
            builder.UserID = Uri.UnescapeDataString(userInfo[..separator]);
            builder.Password = Uri.UnescapeDataString(userInfo[(separator + 1)..]);
            builder.Database = database;

            if (uri.Host.EndsWith("tidbcloud.com", StringComparison.OrdinalIgnoreCase))
            {
                builder.SslMode = MySqlSslMode.VerifyFull;
            }

            var query = uri.Query.TrimStart('?');
            if (!string.IsNullOrWhiteSpace(query))
            {
                foreach (var parameter in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = parameter.Split('=', 2);
                    var key = Uri.UnescapeDataString(parts[0]);
                    var value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty;

                    if (key.Equals("ssl-mode", StringComparison.OrdinalIgnoreCase) ||
                        key.Equals("sslmode", StringComparison.OrdinalIgnoreCase))
                    {
                        builder.SslMode = value.ToUpperInvariant().Replace("_", string.Empty) switch
                        {
                            "VERIFYIDENTITY" or "VERIFYFULL" => MySqlSslMode.VerifyFull,
                            "VERIFYCA" => MySqlSslMode.VerifyCA,
                            "REQUIRED" => MySqlSslMode.Required,
                            "PREFERRED" => MySqlSslMode.Preferred,
                            "DISABLED" or "NONE" => MySqlSslMode.None,
                            _ => throw new FormatException($"Modo SSL MySQL no reconocido: '{value}'.")
                        };
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Strictly converts a MySQL URI or key/value string into a validated
        /// MySqlConnector connection string. The exception deliberately omits
        /// the supplied value so credentials can never leak into application logs.
        /// </summary>
        public static string ConvertToMySqlConnectorConnectionString(
            string connectionString,
            bool forceLowercase = false)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new FormatException("La cadena de conexión MySQL está vacía.");
            }

            try
            {
                var builder = CreateMySqlBuilder(connectionString);
                ApplyResilienceDefaults(builder);

                if (forceLowercase && !string.IsNullOrWhiteSpace(builder.Database))
                {
                    builder.Database = builder.Database.ToLowerInvariant();
                }

                var host = builder.Server?.ToLowerInvariant() ?? string.Empty;

                if (host.Contains("aivencloud.com", StringComparison.Ordinal) &&
                    builder.SslMode == MySqlSslMode.None)
                {
                    builder.SslMode = MySqlSslMode.Required;
                    builder.AllowPublicKeyRetrieval = true;
                }

                if (host.EndsWith("tidbcloud.com", StringComparison.Ordinal) &&
                    builder.SslMode is MySqlSslMode.None or MySqlSslMode.Preferred)
                {
                    builder.SslMode = MySqlSslMode.VerifyFull;
                }

                return builder.ConnectionString;
            }
            catch
            {
                throw new FormatException(
                    "La cadena de conexión MySQL no tiene un formato válido. " +
                    "Usa mysql://<usuario>:<contraseña_codificada>@<host>:<puerto>/<base_de_datos> " +
                    "o Server=<host>;Port=<puerto>;Database=<base>;User ID=<usuario>;Password=<contraseña>;. " +
                    "No agregues ';pwd' al final de una URI. Los valores secretos se omitieron del mensaje.");
            }
        }

        public static string ResolveConnectionStringWithAppConfig(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return connectionString;
            }

            try
            {
                var isMySqlUri = Uri.TryCreate(connectionString, UriKind.Absolute, out var uri) &&
                    (uri.Scheme.Equals("mysql", StringComparison.OrdinalIgnoreCase) ||
                     uri.Scheme.Equals("mariadb", StringComparison.OrdinalIgnoreCase));

                if (!isMySqlUri && !connectionString.Contains('='))
                {
                    return connectionString;
                }

                var builder = CreateMySqlBuilder(connectionString);
                ApplyResilienceDefaults(builder);

                // App.config contains legacy LAN settings. Never let those values
                // overwrite a cloud host/port supplied explicitly through a URI.
                if (!isMySqlUri)
                {
                    var (server, port) = GetServerSettingsFromAppConfig();
                    if (!string.IsNullOrEmpty(server) && builder.Server != server)
                    {
                        builder.Server = server;
                    }

                    if (!string.IsNullOrEmpty(port) &&
                        uint.TryParse(port, out var portVal) &&
                        builder.Port != portVal)
                    {
                        builder.Port = portVal;
                    }
                }

                return builder.ConnectionString;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[CONFIG-ERROR] ResolveConnectionStringWithAppConfig failed: {ex.Message}");
                return connectionString;
            }
        }

        public static string NormalizeMySqlConnectionString(
            string connectionString,
            bool forceLowercase = false)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return connectionString;
            }

            try
            {
                var isMySqlUri = Uri.TryCreate(connectionString, UriKind.Absolute, out var uri) &&
                    (uri.Scheme.Equals("mysql", StringComparison.OrdinalIgnoreCase) ||
                     uri.Scheme.Equals("mariadb", StringComparison.OrdinalIgnoreCase));

                if (!isMySqlUri && !connectionString.Contains('='))
                {
                    return connectionString;
                }

                var builder = CreateMySqlBuilder(connectionString);
                ApplyResilienceDefaults(builder);

                var originalDatabase = builder.Database;
                if (!string.IsNullOrEmpty(originalDatabase) && forceLowercase)
                {
                    builder.Database = originalDatabase.ToLowerInvariant();
                }

                return builder.ConnectionString;
            }
            catch
            {
                return connectionString;
            }
        }

        /// <summary>
        /// Applies secure defaults for managed cloud MySQL providers.
        /// TiDB Cloud Starter/Essential uses publicly trusted certificates, so
        /// VerifyFull validates both the certificate chain and hostname.
        /// </summary>
        public static string EnhanceForCloud(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return connectionString;
            }

            try
            {
                var isMySqlUri = Uri.TryCreate(connectionString, UriKind.Absolute, out var uri) &&
                    (uri.Scheme.Equals("mysql", StringComparison.OrdinalIgnoreCase) ||
                     uri.Scheme.Equals("mariadb", StringComparison.OrdinalIgnoreCase));

                if (!isMySqlUri && !connectionString.Contains('='))
                {
                    return connectionString;
                }

                var builder = CreateMySqlBuilder(connectionString);
                ApplyResilienceDefaults(builder);

                var host = builder.Server?.ToLowerInvariant() ?? string.Empty;

                if (host.Contains("aivencloud.com", StringComparison.Ordinal))
                {
                    if (builder.SslMode == MySqlSslMode.None)
                    {
                        builder.SslMode = MySqlSslMode.Required;
                    }

                    builder.AllowPublicKeyRetrieval = true;
                }

                if (host.EndsWith("tidbcloud.com", StringComparison.Ordinal) &&
                    builder.SslMode is MySqlSslMode.None or MySqlSslMode.Preferred)
                {
                    builder.SslMode = MySqlSslMode.VerifyFull;
                }

                return builder.ConnectionString;
            }
            catch
            {
                return connectionString;
            }
        }
    }
}