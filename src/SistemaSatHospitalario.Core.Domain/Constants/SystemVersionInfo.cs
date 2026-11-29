using System;
using System.Linq;
using System.Reflection;

namespace SistemaSatHospitalario.Core.Domain.Constants
{
    public static class SystemVersionInfo
    {
        public const string Version = "4.0.0";
        public const string DefaultLastPr = "#115";
        public const string DefaultLastPrTitle = "feat(anulaciones): apartado de anulación reversible de pagos duplicados en Caja/CxC y Proveedores/CxP";
        public const string ReleaseDate = "2026-11-29";

        public static string LastPr => NormalizePr(ResolveValue("SYSTEM_LAST_PR", "LastPr", DefaultLastPr));

        public static string LastPrTitle => ResolveValue("SYSTEM_LAST_PR_TITLE", "LastPrTitle", DefaultLastPrTitle);

        public static string FullVersion =>
            string.IsNullOrWhiteSpace(LastPr)
                ? Version
                : $"{Version} (PR {LastPr})";

        public static string LastChange =>
            string.IsNullOrWhiteSpace(LastPr)
                ? LastPrTitle
                : $"PR {LastPr}: {LastPrTitle}";

        private static string ResolveValue(string envVarName, string metadataKey, string fallback)
        {
            var envValue = Environment.GetEnvironmentVariable(envVarName)?.Trim();
            if (!string.IsNullOrWhiteSpace(envValue))
            {
                return envValue;
            }

            var assembly = Assembly.GetEntryAssembly() ?? typeof(SystemVersionInfo).Assembly;
            var metadataValue = assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => string.Equals(a.Key, metadataKey, StringComparison.OrdinalIgnoreCase))
                ?.Value?.Trim();

            return !string.IsNullOrWhiteSpace(metadataValue) ? metadataValue : fallback;
        }

        private static string NormalizePr(string pr)
        {
            if (string.IsNullOrWhiteSpace(pr))
            {
                return string.Empty;
            }

            var trimmed = pr.Trim();
            return trimmed.StartsWith('#') ? trimmed : $"#{trimmed}";
        }
    }
}
