using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public class ServicioClinico
    {
        public Guid Id { get; private set; }
        public string Codigo { get; set; }
        public string Descripcion { get; set; }
        public decimal PrecioBase { get; set; }
        public decimal HonorarioBase { get; set; }
        public string TipoServicio { get; set; } // Legacy compatibility
        public int TipoServicioId { get; set; }
        public string? LegacyMappingId { get; set; }
        public ServiceCategoryConstants Category { get; set; } 
        public string? HonorariumCategory { get; set; } // Clasificación explícita para honorarios
        public bool Activo { get; set; }
        public string? UnidadMedida { get; set; }
        public bool PermiteFraccionamiento { get; set; }
        public bool RequiereInventario { get; set; } = true;
        public Guid? EspecialidadId { get; set; }
        public virtual Especialidad? Especialidad { get; set; }

        // Vínculo relacional a Servicio de Informe Médico
        public Guid? ServicioInformeId { get; set; }
        public virtual ServicioClinico? ServicioInforme { get; set; }
        public bool EsServicioInforme { get; set; } = false;

        /// <summary>
        /// Determina si el ítem aparecerá listado en el reporte de Compromiso de Pago (inactivo por defecto).
        /// </summary>
        public bool MostrarEnCompromiso { get; set; } = false;

        // Auditoría Soft Delete
        public string? DesactivadoPorUsuarioId { get; set; }
        public DateTime? FechaDesactivacion { get; set; }

        public virtual ICollection<ServicioSugerencia> Sugerencias { get; private set; } = new List<ServicioSugerencia>();
        public virtual ICollection<HonorarioMedicoServicio> HonorariosMedicos { get; private set; } = new List<HonorarioMedicoServicio>();

        private ServicioClinico() { }

        public ServicioClinico(string codigo, string descripcion, decimal precioBase, string tipoServicio, string? legacyMappingId = null)
        {
            Id = Guid.NewGuid();
            Codigo = codigo;
            Descripcion = descripcion;
            PrecioBase = precioBase;
            TipoServicio = tipoServicio;
            TipoServicioId = MapearTipoServicioAId(tipoServicio);
            Category = MapearTipoServicioACategoria(tipoServicio);
            Activo = true;
        }

        public void SetEspecialidad(Guid especialidadId)
        {
            EspecialidadId = especialidadId;
        }

        public void Desactivar(string usuarioId)
        {
            Activo = false;
            DesactivadoPorUsuarioId = usuarioId;
            FechaDesactivacion = DateTime.UtcNow;
        }

        public void Desactivar() => Desactivar("Sistema");

        public void Activar()
        {
            Activo = true;
            DesactivadoPorUsuarioId = null;
            FechaDesactivacion = null;
        }

        public void ActualizarPrecio(decimal nuevoPrecio) => PrecioBase = nuevoPrecio;

        public void ValidarInvariantes()
        {
            if (PrecioBase < 0)
            {
                throw new InvalidOperationException($"El precio base (${PrecioBase:F2}) no puede ser negativo.");
            }
            if (HonorarioBase < 0)
            {
                throw new InvalidOperationException($"El honorario base (${HonorarioBase:F2}) no puede ser negativo.");
            }
        }

        public static int MapearTipoServicioAId(string tipoServicio)
        {
            if (string.IsNullOrWhiteSpace(tipoServicio)) return TipoServicioConstants.Insumo;
            var t = tipoServicio.ToUpperInvariant();
            if (t == "INFORME" || t == "INFORME MEDICO" || t == "INFORME MÉDICO") return TipoServicioConstants.Informe;
            if (t == "LABORATORIO" || t == "LAB" || t == "EXAMEN" || t == "PERFIL" || t == "ANALISIS") return TipoServicioConstants.Laboratorio;
            if (t == "RX" || t == "RAYOSX" || t == "RAYOS X" || t == "RADIOGRAFIA" || t == "RADIOGRAFÍA") return TipoServicioConstants.RX;
            if (t == "TOMO" || t == "TOMOGRAFIA" || t == "TOMOGRAFÍA") return TipoServicioConstants.Tomo;
            if (t == "MEDICO" || t == "MEDICA" || t == "MÉDICO" || t == "MÉDICA" || t == "CONSULTA" || t == "PROCEDIMIENTO" || t == "PROCEDIMIENTOS" || t == "CIRUGIA" || t == "QUIRURGICO") return TipoServicioConstants.Medico;
            return TipoServicioConstants.Insumo;
        }

        public static ServiceCategoryConstants MapearTipoServicioACategoria(string tipoServicio)
        {
            if (string.IsNullOrWhiteSpace(tipoServicio)) return ServiceCategoryConstants.Other;
            var t = tipoServicio.Trim().ToUpperInvariant();
            if (t == "CONSULTA" || t == "CITAS" || t == "MEDICO" || t == "MEDICA" || t == "MÉDICO" || t == "MÉDICA" || t == "EVALUACION")
                return ServiceCategoryConstants.Consultation;
            if (t == "LABORATORIO" || t == "LAB" || t == "EXAMEN" || t == "PERFIL" || t == "ANALISIS")
                return ServiceCategoryConstants.Laboratory;
            if (t == "RX" || t == "RAYOSX" || t == "RAYOS X" || t == "RADIOGRAFIA" || t == "RADIOGRAFÍA")
                return ServiceCategoryConstants.Radiology;
            if (t == "TOMOGRAFIA" || t == "TOMO" || t == "TOMOGRAFÍA")
                return ServiceCategoryConstants.Tomography;
            if (t == "MEDICAMENTO" || t == "MEDICINA" || t == "INSUMO" || t == "FARMACIA")
                return ServiceCategoryConstants.Insumo;
            if (t == "EMERGENCIA" || t == "HOSPITALARIO" || t == "HOSPITALIZACION" || t == "HOSPITALIZACIÓN" || t == "UCI" || t == "ESTANCIA")
                return ServiceCategoryConstants.Emergency;
            return ServiceCategoryConstants.Other;
        }
    }
}
