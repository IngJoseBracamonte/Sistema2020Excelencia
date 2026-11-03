using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SistemaSatHospitalario.WebAPI.Infrastructure.Json
{
    /// <summary>
    /// Convertidor JSON global para deserializar fechas nulleables de forma resiliente.
    /// Si el cliente envía "", espacios en blanco, valores no válidos o fechas cero ("0000-00-00"),
    /// retorna null en lugar de lanzar una excepción que resulte en HTTP 400 Bad Request.
    /// </summary>
    public class NullableDateTimeJsonConverter : JsonConverter<DateTime?>
    {
        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return null;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                string? str = reader.GetString();
                if (string.IsNullOrWhiteSpace(str))
                {
                    return null;
                }

                // Filtrar cadenas con fechas cero de MySQL
                if (str.StartsWith("0000-00-00", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt) ||
                    DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                {
                    return dt;
                }

                if (DateTime.TryParse(str, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime dtLocal))
                {
                    return dtLocal;
                }

                return null;
            }

            return null;
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value.HasValue)
            {
                if (value.Value.Kind == DateTimeKind.Utc)
                {
                    writer.WriteStringValue(value.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                }
                else
                {
                    writer.WriteStringValue(value.Value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
                }
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }

    /// <summary>
    /// Convertidor JSON global para deserializar fechas obligatorias (DateTime) de forma resiliente.
    /// Si el cliente envía "" o fecha inválida, asigna DateTime.MinValue para no romper el binding HTTP.
    /// </summary>
    public class DateTimeJsonConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return DateTime.MinValue;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                string? str = reader.GetString();
                if (string.IsNullOrWhiteSpace(str) || str.StartsWith("0000-00-00", StringComparison.OrdinalIgnoreCase))
                {
                    return DateTime.MinValue;
                }

                if (DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime dt) ||
                    DateTime.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                {
                    return dt;
                }

                if (DateTime.TryParse(str, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime dtLocal))
                {
                    return dtLocal;
                }

                return DateTime.MinValue;
            }

            return DateTime.MinValue;
        }

        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            if (value.Kind == DateTimeKind.Utc)
            {
                writer.WriteStringValue(value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
            }
            else
            {
                writer.WriteStringValue(value.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture));
            }
        }
    }

    /// <summary>
    /// Convertidor JSON global para deserializar Guids no nulleables de forma resiliente.
    /// Si el cliente envía "" o una cadena inválida en un campo Guid, retorna Guid.Empty en lugar de lanzar JsonException.
    /// </summary>
    public class GuidJsonConverter : JsonConverter<Guid>
    {
        public override Guid Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                return Guid.Empty;
            }

            if (reader.TokenType == JsonTokenType.String)
            {
                string? str = reader.GetString();
                if (string.IsNullOrWhiteSpace(str))
                {
                    return Guid.Empty;
                }

                if (Guid.TryParse(str, out Guid result))
                {
                    return result;
                }
            }

            return Guid.Empty;
        }

        public override void Write(Utf8JsonWriter writer, Guid value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }
}
