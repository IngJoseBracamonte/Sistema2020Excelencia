using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Admision
{
    public class ModificarTriageYValoracionCommandHandler : IRequestHandler<ModificarTriageYValoracionCommand, TriageYValoracionDto>
    {
        private readonly IApplicationDbContext _context;

        public ModificarTriageYValoracionCommandHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<TriageYValoracionDto> Handle(ModificarTriageYValoracionCommand request, CancellationToken cancellationToken)
        {
            var triage = await _context.TriagesEnfermeria
                .FirstOrDefaultAsync(t => t.Id == request.TriageId, cancellationToken);

            if (triage == null)
            {
                throw new InvalidOperationException($"El registro de Triage con ID {request.TriageId} no existe.");
            }

            var valoracion = await _context.ValoracionesFisicas
                .FirstOrDefaultAsync(v => v.Id == request.ValoracionId, cancellationToken);

            if (valoracion == null)
            {
                throw new InvalidOperationException($"El registro de Valoración Física con ID {request.ValoracionId} no existe.");
            }

            // Actualizar datos del Triage
            var signos = new SignosVitales(
                request.TensionArterial,
                request.FrecuenciaCardiaca,
                request.FrecuenciaRespiratoria,
                request.Temperatura,
                request.SaturacionO2,
                request.GlicemiaCapilar);

            triage.ActualizarDatos(
                request.MotivoConsulta,
                signos,
                request.UsuarioRegistro,
                request.DescripcionRapida,
                request.DescripcionDetallada
            );

            // Actualizar datos de Valoración Física
            var glasgow = new EscalaGlasgow(
                request.EstadoConciencia,
                request.GlasgowOcular,
                request.GlasgowVerbal,
                request.GlasgowMotor);

            var evaluacion = new EvaluacionFisicaPrimaria(
                request.ViaAerea,
                request.Ventilacion,
                request.Pulso,
                request.PielMucosas,
                request.LlenadoCapilar,
                request.Pupilas);

            var infoClinica = new InformacionClinicaAdicional(
                request.Alergias,
                request.AccesosVenosos,
                request.Pertenencias,
                request.AntecedentesMedicos);

            valoracion.ActualizarDatos(glasgow, evaluacion, infoClinica);

            _context.TriagesEnfermeria.Update(triage);
            _context.ValoracionesFisicas.Update(valoracion);
            await _context.SaveChangesAsync(cancellationToken);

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
