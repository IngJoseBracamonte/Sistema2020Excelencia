using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class TriageYValoracionDto : TriageYValoracionClinicalData
    {
        public Guid TriageId { get; set; }
        public Guid ValoracionId { get; set; }
        public Guid CuentaServicioId { get; set; }
        public DateTime FechaRegistro { get; set; }
        public string UsuarioRegistro { get; set; } = string.Empty;

        public static TriageYValoracionDto FromEntities(TriageEnfermeria triage, ValoracionFisica valoracion)
        {
            return new TriageYValoracionDto
            {
                TriageId = triage.Id,
                ValoracionId = valoracion.Id,
                CuentaServicioId = triage.CuentaServicioId,
                MotivoConsulta = triage.MotivoConsulta,
                TensionArterial = triage.TensionArterial,
                FrecuenciaCardiaca = triage.FrecuenciaCardiaca,
                FrecuenciaRespiratoria = triage.FrecuenciaRespiratoria,
                Temperatura = triage.Temperatura,
                SaturacionO2 = triage.SaturacionO2,
                GlicemiaCapilar = triage.GlicemiaCapilar,
                EstadoConciencia = valoracion.EstadoConciencia,
                GlasgowOcular = valoracion.GlasgowOcular,
                GlasgowVerbal = valoracion.GlasgowVerbal,
                GlasgowMotor = valoracion.GlasgowMotor,
                GlasgowTotal = valoracion.GlasgowOcular + valoracion.GlasgowVerbal + valoracion.GlasgowMotor,
                ViaAerea = valoracion.ViaAerea,
                Ventilacion = valoracion.Ventilacion,
                Pulso = valoracion.Pulso,
                PielMucosas = valoracion.PielMucosas,
                LlenadoCapilar = valoracion.LlenadoCapilar,
                Pupilas = valoracion.Pupilas,
                Alergias = valoracion.Alergias,
                AccesosVenosos = valoracion.AccesosVenosos,
                Pertenencias = valoracion.Pertenencias,
                AntecedentesMedicos = valoracion.AntecedentesMedicos,
                FechaRegistro = triage.FechaRegistro,
                UsuarioRegistro = triage.UsuarioRegistroId?.ToString() ?? "",
                DescripcionRapida = triage.DescripcionRapida,
                DescripcionDetallada = triage.DescripcionDetallada
            };
        }
    }
}
