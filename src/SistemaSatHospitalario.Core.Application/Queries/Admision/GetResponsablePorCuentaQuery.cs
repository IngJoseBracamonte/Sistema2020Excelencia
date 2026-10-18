using System;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetResponsablePorCuentaQuery : IRequest<ResponsableIngresoDto?>
    {
        public Guid CuentaId { get; set; }
    }

    public class GetResponsablePorCuentaQueryHandler : IRequestHandler<GetResponsablePorCuentaQuery, ResponsableIngresoDto?>
    {
        private readonly IApplicationDbContext _context;

        public GetResponsablePorCuentaQueryHandler(IApplicationDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<ResponsableIngresoDto?> Handle(GetResponsablePorCuentaQuery request, CancellationToken cancellationToken)
        {
            var responsable = await _context.ResponsablesIngreso
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.CuentaServicioId == request.CuentaId, cancellationToken);

            if (responsable == null) return null;

            return new ResponsableIngresoDto
            {
                Id = responsable.Id,
                CuentaServicioId = responsable.CuentaServicioId,
                NombresApellidos = responsable.NombresApellidos,
                CedulaPasaporte = responsable.CedulaPasaporte,
                Parentesco = responsable.Parentesco,
                TelefonoPrincipal = responsable.TelefonoPrincipal,
                TelefonoSecundario = responsable.TelefonoSecundario,
                DireccionHabitacion = responsable.DireccionHabitacion,
                EsGaranteFinanciero = responsable.EsGaranteFinanciero,
                EsContactoEmergencia = responsable.EsContactoEmergencia
            };
        }
    }
}
