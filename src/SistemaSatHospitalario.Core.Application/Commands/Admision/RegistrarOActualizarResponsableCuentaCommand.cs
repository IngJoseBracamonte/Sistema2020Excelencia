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
    public class RegistrarOActualizarResponsableCuentaCommand : IRequest<ResponsableIngresoDto>
    {
        public Guid CuentaId { get; set; }
        public ResponsableIngresoDto Responsable { get; set; } = null!;
    }

    public class RegistrarOActualizarResponsableCuentaCommandHandler : IRequestHandler<RegistrarOActualizarResponsableCuentaCommand, ResponsableIngresoDto>
    {
        private readonly IApplicationDbContext _context;

        public RegistrarOActualizarResponsableCuentaCommandHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<ResponsableIngresoDto> Handle(RegistrarOActualizarResponsableCuentaCommand request, CancellationToken cancellationToken)
        {
            if (request.CuentaId == Guid.Empty)
                throw new ArgumentException("El ID de la cuenta no puede estar vacío.", nameof(request.CuentaId));

            if (request.Responsable == null)
                throw new ArgumentNullException(nameof(request.Responsable), "Los datos del responsable son requeridos.");

            var cuenta = await _context.CuentasServicios
                .Include(c => c.ResponsableIngreso)
                .FirstOrDefaultAsync(c => c.Id == request.CuentaId, cancellationToken);

            if (cuenta == null)
                throw new InvalidOperationException($"La cuenta con ID {request.CuentaId} no existe.");

            var dto = request.Responsable;
            var cedula = !string.IsNullOrWhiteSpace(dto.CedulaPasaporte) ? dto.CedulaPasaporte : "S/C";
            var parentesco = !string.IsNullOrWhiteSpace(dto.Parentesco) ? dto.Parentesco : "Familiar";

            if (cuenta.ResponsableIngreso == null)
            {
                cuenta.RegistrarResponsableIngreso(
                    dto.NombresApellidos,
                    cedula,
                    parentesco,
                    dto.TelefonoPrincipal,
                    dto.TelefonoSecundario,
                    dto.DireccionHabitacion,
                    dto.EsGaranteFinanciero,
                    dto.EsContactoEmergencia
                );
            }
            else
            {
                cuenta.ResponsableIngreso.ActualizarDatos(
                    dto.NombresApellidos,
                    cedula,
                    parentesco,
                    dto.TelefonoPrincipal,
                    dto.TelefonoSecundario,
                    dto.DireccionHabitacion,
                    dto.EsGaranteFinanciero,
                    dto.EsContactoEmergencia
                );
            }

            await _context.SaveChangesAsync(cancellationToken);

            var resp = cuenta.ResponsableIngreso!;
            return new ResponsableIngresoDto
            {
                Id = resp.Id,
                CuentaServicioId = resp.CuentaServicioId,
                NombresApellidos = resp.NombresApellidos,
                CedulaPasaporte = resp.CedulaPasaporte,
                Parentesco = resp.Parentesco,
                TelefonoPrincipal = resp.TelefonoPrincipal,
                TelefonoSecundario = resp.TelefonoSecundario,
                DireccionHabitacion = resp.DireccionHabitacion,
                EsGaranteFinanciero = resp.EsGaranteFinanciero,
                EsContactoEmergencia = resp.EsContactoEmergencia
            };
        }
    }
}
