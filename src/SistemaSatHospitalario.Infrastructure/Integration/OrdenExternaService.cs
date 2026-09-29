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

        public Task EnviarOrdenRXAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme = false, Guid? medicoInterpreteId = null)
        {
            return RegistrarYNotificarOrdenImagenAsync(cuentaId, pacienteId, estudio, paciente, "RX", cancellationToken, requiereInforme, medicoInterpreteId);
        }

        public Task EnviarOrdenTomoAsync(Guid cuentaId, Guid pacienteId, string estudio, string paciente, CancellationToken cancellationToken, bool requiereInforme = false, Guid? medicoInterpreteId = null)
        {
            return RegistrarYNotificarOrdenImagenAsync(cuentaId, pacienteId, estudio, paciente, "TOMO", cancellationToken, requiereInforme, medicoInterpreteId);
        }

        private async Task RegistrarYNotificarOrdenImagenAsync(
            Guid cuentaId,
            Guid pacienteId,
            string estudio,
            string paciente,
            string tipoServicio,
            CancellationToken cancellationToken,
            bool requiereInforme = false,
            Guid? medicoInterpreteId = null)
        {
            _logger.LogInformation("TRIGGER {Tipo}: Registrando orden de {Estudio} para el paciente {Paciente} (RequiereInforme: {RequiereInforme}).",
                tipoServicio, estudio, paciente, requiereInforme);

            var existingOrden = await _context.OrdenesImagenes
                .FirstOrDefaultAsync(o => o.CuentaId == cuentaId && o.Estudio == estudio, cancellationToken);

            OrdenImagen orden;
            if (existingOrden != null)
            {
                orden = existingOrden;
                if (requiereInforme) orden.RequiereInforme = true;
                if (medicoInterpreteId.HasValue) orden.MedicoInterpreteId = medicoInterpreteId;
            }
            else
            {
                orden = new OrdenImagen(cuentaId, pacienteId, paciente, estudio, tipoServicio)
                {
                    RequiereInforme = requiereInforme,
                    MedicoInterpreteId = medicoInterpreteId
                };
                _context.OrdenesImagenes.Add(orden);
            }
            await _context.SaveChangesAsync(cancellationToken);

            var patientCedula = (await _context.PacientesAdmision.AsNoTracking()
                .Where(p => p.Id == pacienteId)
                .Select(p => p.CedulaPasaporte)
                .FirstOrDefaultAsync(cancellationToken)) ?? "N/A";

            // Broadcast real vía SignalR con ID real de DB
            await _hubContext.Clients.All.SendAsync("ReceiveTicketUpdate", new {
                orderId = orden.Id,
                status = orden.Estado,
                patientName = paciente,
                patientCedula = patientCedula,
                servicioNombre = orden.Estudio,
                tipoServicio = orden.TipoServicio,
                informe = orden.Informe,
                requiereInforme = orden.RequiereInforme
            }, cancellationToken);
        }

        public Task EnviarOrdenLegacyAsync(decimal monto, int idPersona, CancellationToken cancellationToken)
        {
            _logger.LogInformation("INTEGRACION LEGACY: Registrando orden de {Monto} para ID Persona {IdPersona}.", monto, idPersona);
            return Task.CompletedTask;
        }
    }
}
