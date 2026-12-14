using System;
using System.IO;

namespace SistemaSatHospitalario.Infrastructure.Services
{
    /// <summary>
    /// Provee el logotipo institucional por defecto de Centro Diagnóstico Clínico La Excelencia, C.A.
    /// embebido en el ensamblado para garantizar su disponibilidad en documentos PDF y configuración inicial.
    /// </summary>
    public static class DefaultClinicaLogo
    {
        private const string ResourceName = "SistemaSatHospitalario.Infrastructure.Resources.logo-la-excelencia.jpg";

        private static readonly Lazy<byte[]> LazyBytes = new(LoadEmbeddedLogoBytes);
        private static readonly Lazy<string> LazyDataUri = new(() =>
        {
            var bytes = LazyBytes.Value;
            return bytes.Length > 0
                ? $"data:image/jpeg;base64,{Convert.ToBase64String(bytes)}"
                : string.Empty;
        });

        public static byte[] Bytes => LazyBytes.Value;

        public static string DataUri => LazyDataUri.Value;

        private static byte[] LoadEmbeddedLogoBytes()
        {
            using var stream = typeof(DefaultClinicaLogo).Assembly.GetManifestResourceStream(ResourceName);
            if (stream == null)
            {
                return Array.Empty<byte>();
            }

            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }
    }
}
