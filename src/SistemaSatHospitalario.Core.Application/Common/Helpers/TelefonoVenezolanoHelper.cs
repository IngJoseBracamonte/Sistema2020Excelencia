using System;
using System.Text.RegularExpressions;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    /// <summary>
    /// Helper centralizado para normalizar y formatear números de teléfono en formato venezolano (0414-XXXXXXX, 0416-XXXXXXX, 0424-XXXXXXX, 0273-XXXXXXX).
    /// </summary>
    public static class TelefonoVenezolanoHelper
    {
        public const string PrefijoDefault = "0414";
        private static readonly TimeSpan DefaultRegexTimeout = TimeSpan.FromMilliseconds(500);

        public static string Formatear(string? codigo, string? numero)
        {
            var codRaw = codigo?.Trim() ?? string.Empty;
            var numRaw = numero?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(codRaw) && string.IsNullOrWhiteSpace(numRaw))
            {
                return "No especificado";
            }

            if (string.IsNullOrWhiteSpace(numRaw))
            {
                return Formatear(codRaw);
            }

            // Si el número ya viene con formato código-número (ej: 0414-3519889)
            if (Regex.IsMatch(numRaw, @"^0(414|424|412|416|426|422|273|274|251|212|281|241)-\d{7}$", RegexOptions.None, DefaultRegexTimeout))
            {
                return numRaw;
            }

            var cleanDigits = Regex.Replace(numRaw, @"\D", "", RegexOptions.None, DefaultRegexTimeout);

            // Si el número ya contiene los 11 dígitos con prefijo (ej: 04143519889)
            if (cleanDigits.Length == 11 && (cleanDigits.StartsWith("04") || cleanDigits.StartsWith("02")))
            {
                return $"{cleanDigits[..4]}-{cleanDigits[4..]}";
            }

            // Si tiene 10 dígitos y le falta el cero inicial (ej: 4143519889)
            if (cleanDigits.Length == 10 && (cleanDigits.StartsWith("4") || cleanDigits.StartsWith("2")))
            {
                return $"0{cleanDigits[..3]}-{cleanDigits[3..]}";
            }

            // Si son 7 dígitos locales
            if (cleanDigits.Length == 7)
            {
                var cod = !string.IsNullOrWhiteSpace(codRaw)
                    ? (codRaw.StartsWith("0") ? codRaw : $"0{codRaw}")
                    : PrefijoDefault;
                return $"{cod}-{cleanDigits}";
            }

            // Si hay un código especificado y el número no lo contiene
            if (!string.IsNullOrWhiteSpace(codRaw) && !numRaw.Contains(codRaw))
            {
                var cod = codRaw.StartsWith("0") ? codRaw : $"0{codRaw}";
                var num = !string.IsNullOrWhiteSpace(cleanDigits) ? cleanDigits : numRaw;
                return $"{cod}-{num}";
            }

            return numRaw;
        }

        public static string Formatear(string? telefonoCompleto)
        {
            if (string.IsNullOrWhiteSpace(telefonoCompleto))
            {
                return "No especificado";
            }

            var trimmed = telefonoCompleto.Trim();
            if (trimmed.Equals("No especificado", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            return Formatear(null, trimmed);
        }
    }
}

