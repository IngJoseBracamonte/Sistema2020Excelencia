using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Domain.Policies
{
    /// <summary>
    /// Reglas canónicas para distinguir consultas médicas de servicios generales e ítems de inventario.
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
            // La BOM y el inventario prevalecen sobre cualquier clasificación heredada.
            if (tieneRecetaBom || requiereInventario ||
                tipoServicioId == TipoServicioConstants.Insumo ||
                category == ServiceCategoryConstants.Insumo)
            {
                return false;
            }

            if (category == ServiceCategoryConstants.Consultation)
            {
                return true;
            }

            var tipo = (tipoServicio ?? string.Empty).Trim().ToUpperInvariant();
            return tipo is "CONSULTA" or "CITAS" or "EVALUACION";
        }

        public static bool RequiereDeduccionInventario(bool flagRequiereInventario, int cantidadItemsReceta)
            => flagRequiereInventario || cantidadItemsReceta > 0;

        public static bool EsComboBom(int cantidadItemsReceta)
            => cantidadItemsReceta > 0;
    }
}