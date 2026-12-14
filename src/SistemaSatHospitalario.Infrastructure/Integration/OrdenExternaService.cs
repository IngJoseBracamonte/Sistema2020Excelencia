using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Hubs;

namespace SistemaSatHospitalario.Infrastructure.Integration
{
    public class OrdenExternaService : IOrdenExternaService
    {
        private readonly ILogger<OrdenExternaService> _logger;
        private readonly IHubContext<DashboardHub> _hubContext;
        private readonly IApplicationDbContext _context;

        public OrdenExternaService(ILogger<OrdenExternaService> logger, IHubContext<DashboardHub> hubContext, IApplicationDbContext context)
        {
            _logger = logger;
            _hubContext = hubContext;
            _context = context;
        }

        private sealed record RegistroOrdenImagenParams(
            Guid CuentaId,
            Guid PacienteId,
            string Estudio,
            string Paciente,
            string TipoServicio,
            bool RequiereInforme = false,
            Guid? MedicoInterpreteId = null,
            Guid? DetalleServicioId = null);

        public Task EnviarOrdenRXAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme = false, Guid? medicoInterpreteId = null)
            => EnviarOrdenRXAsync(cuentaId, pacienteId, estudio, paciente, cancellationToken, requiereInforme, medicoInterpreteId, null);

        public Task EnviarOrdenRXAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme, Guid? medicoInterpreteId, Guid? detalleServicioId)
        {
            var p = new RegistroOrdenImagenParams(cuentaId, pacienteId, estudio, paciente, "RX", requiereInforme, medicoInterpreteId, detalleServicioId);
            return RegistrarYNotificarOrdenImagenAsync(p, cancellationToken);
        }

        public Task EnviarOrdenTomoAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme = false, Guid? medicoInterpreteId = null)
            => EnviarOrdenTomoAsync(cuentaId, pacienteId, estudio, paciente, cancellationToken, requiereInforme, medicoInterpreteId, null);

        public Task EnviarOrdenTomoAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme, Guid? medicoInterpreteId, Guid? detalleServicioId)
        {
            var p = new RegistroOrdenImagenParams(cuentaId, pacienteId, estudio, paciente, "TOMO", requiereInforme, medicoInterpreteId, detalleServicioId);
            return RegistrarYNotificarOrdenImagenAsync(p, cancellationToken);
        }

        private async Task RegistrarYNotificarOrdenImagenAsync(
            RegistroOrdenImagenParams p,
            CancellationToken cancellationToken)
        {
            _logger.LogInformation(
                "TRIGGER {Tipo}: Registrando orden de {Estudio} (DetalleId: {DetalleId}) para {Paciente} (RequiereInforme: {RequiereInforme}).",
                p.TipoServicio, p.Estudio, p.DetalleServicioId, p.Paciente, p.RequiereInforme);

            OrdenImagen? existingOrden = null;
            if (p.DetalleServicioId.HasValue && p.DetalleServicioId.Value != Guid.Empty)
            {
                existingOrden = await _context.OrdenesImagenes
                    .FirstOrDefaultAsync(o => o.DetalleServicioId == p.DetalleServicioId.Value, cancellationToken);

                // Reclamar orden huérfana preexistente (sin DetalleServicioId) de la misma cuenta y estudio si aún no tenía vínculo
                existingOrden ??= await _context.OrdenesImagenes
                    .FirstOrDefaultAsync(
                        o => o.CuentaId == p.CuentaId
                          && o.Estudio == p.Estudio
                          && o.DetalleServicioId == null,
                        cancellationToken);
            }
            else
            {
                existingOrden = await _context.OrdenesImagenes
                    .FirstOrDefaultAsync(o => o.CuentaId == p.CuentaId && o.Estudio == p.Estudio, cancellationToken);
            }

            OrdenImagen orden;
            if (existingOrden != null)
            {
                orden = existingOrden;
                if (p.DetalleServicioId.HasValue && p.DetalleServicioId.Value != Guid.Empty && !orden.DetalleServicioId.HasValue)
                {
                    orden.DetalleServicioId = p.DetalleServicioId.Value;
                }

                orden.RequiereInforme = p.RequiereInforme || !string.IsNullOrWhiteSpace(orden.Informe);
                if (p.MedicoInterpreteId.HasValue)
                {
                    orden.MedicoInterpreteId = p.MedicoInterpreteId;
                }
            }
            else
            {
                orden = new OrdenImagen(p.CuentaId, p.PacienteId, p.Paciente, p.Estudio, p.TipoServicio)
                {
                    DetalleServicioId = (p.DetalleServicioId.HasValue && p.DetalleServicioId.Value != Guid.Empty) ? p.DetalleServicioId.Value : null,
                    RequiereInforme = p.RequiereInforme,
                    MedicoInterpreteId = p.MedicoInterpreteId
                };
                _context.OrdenesImagenes.Add(orden);
            }
            await _context.SaveChangesAsync(cancellationToken);

            var patientCedula = (await _context.PacientesAdmision.AsNoTracking()
                .Where(pat => pat.Id == p.PacienteId)
                .Select(pat => pat.CedulaPasaporte)
                .FirstOrDefaultAsync(cancellationToken)) ?? "N/A";

            // Broadcast real vía SignalR con ID real de DB y DetalleServicioId 1-a-1
            await _hubContext.Clients.All.SendAsync("ReceiveTicketUpdate", new
            {
                orderId = orden.Id,
                detalleServicioId = orden.DetalleServicioId,
                status = orden.Estado.ToString(),
                patientName = p.Paciente,
                patientCedula = patientCedula,
                servicioNombre = orden.Estudio,
                tipoServicio = orden.TipoServicio,
                fechaCreacion = orden.FechaCreacion,
                informe = orden.Informe,
                requiereInforme = orden.RequiereInforme,
                medicoInterpreteId = orden.MedicoInterpreteId
            }, cancellationToken);
        }

        public Task EnviarOrdenLegacyAsync(decimal monto, int idPersona, CancellationToken cancellationToken)
        {
            _logger.LogInformation("INTEGRACION LEGACY: Registrando orden de {Monto} para ID Persona {IdPersona}.", monto, idPersona);
            return Task.CompletedTask;
        }
    }
}
