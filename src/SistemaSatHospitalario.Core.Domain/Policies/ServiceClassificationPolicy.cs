using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Domain.Policies
{
    /// <summary>
    /// Reglas canónicas para distinguir consultas reales de servicios generales y artículos de inventario.
    /// </summary>
    public static class ServiceClassificationPolicy
    {
        public static bool EsConsultaMedica(
            ServiceCategoryConstants category,
            string? tipoServicio,
            int tipoServicioId,
            bool tieneRecetaBom,
            bool requiereInventario)
        {
            // Una BOM o una deducción de inventario siempre prevalece sobre los datos heredados.
            if (tieneRecetaBom || requiereInventario ||
                tipoServicioId == TipoServicioConstants.Insumo ||
                category == ServiceCategoryConstants.Insumo)
            {
                return false;
            }

            // Los tipos técnicos y los informes nunca son consultas, aunque compartan una categoría heredada.
            if (tipoServicioId == TipoServicioConstants.Laboratorio ||
                tipoServicioId == TipoServicioConstants.RX ||
                tipoServicioId == TipoServicioConstants.Tomo ||
                tipoServicioId == TipoServicioConstants.Informe)
            {
                return false;
            }

            var tipo = (tipoServicio ?? string.Empty).Trim().ToUpperInvariant();

            // La categoría relacional identifica las consultas canónicas.
            if (category == ServiceCategoryConstants.Consultation)
            {
                return true;
            }

            if (tipo is "CONSULTA" or "CITAS" or "EVALUACION")
            {
                return true;
            }

            if (tipo is "SERVICIO" or "PROCEDIMIENTO" or "CIRUGIA" or "HOSPITALARIO" or
                "INSUMO" or "LABORATORIO" or "RX" or "TOMO")
            {
                return false;
            }

            return false;
        }

        public static bool RequiereDeduccionInventario(bool flagRequiereInventario, int cantidadItemsReceta)
            => flagRequiereInventario || cantidadItemsReceta > 0;

        public static bool EsComboBom(int cantidadItemsReceta)
            => cantidadItemsReceta > 0;
    }
}