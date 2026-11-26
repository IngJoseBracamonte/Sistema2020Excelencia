using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admin
{
    public class GetServiciosSinAsignarQuery : IRequest<List<ServicioSinAsignarDto>>
    {
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public string? EstadoFiltro { get; set; } // PENDIENTE, ASIGNADO, TODOS
    }

    public class ServicioSinAsignarDto
    {
        public Guid DetalleId { get; set; }
        public string Descripcion { get; set; } = string.Empty;
        public string TipoServicio { get; set; } = string.Empty;
        public decimal Honorario { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public DateTime FechaCarga { get; set; }
        public Guid? MedicoAsignadoId { get; set; }
        public string? MedicoAsignadoNombre { get; set; }
        public bool EsAutoAsignado { get; set; }
    }

    public class GetServiciosSinAsignarQueryHandler : IRequestHandler<GetServiciosSinAsignarQuery, List<ServicioSinAsignarDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetServiciosSinAsignarQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<ServicioSinAsignarDto>> Handle(GetServiciosSinAsignarQuery request, CancellationToken cancellationToken)
        {
            var query = _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => d.CuentaServicio.EstadoId != EstadoCuentaConstants.AnuladaId
                         && !d.IncluidoEnTarifaBase
                         && d.TipoServicioId != TipoServicioConstants.Laboratorio
                         && d.TipoServicioId != TipoServicioConstants.Insumo
                         && ((d.TipoServicioId != TipoServicioConstants.Medico && d.Honorario > 0)
                             || (d.TipoServicioId == TipoServicioConstants.Medico
                                 && _context.CitasMedicas.Any(c => c.CuentaServicioId == d.CuentaServicioId
                                                               && c.EstadoId == EstadoCitaConstants.AtendidaId))));

            if (request.FechaDesde.HasValue)
            {
                var startDate = request.FechaDesde.Value.Date;
                query = query.Where(d => d.FechaCarga >= startDate);
            }

            if (request.FechaHasta.HasValue)
            {
                var endDate = request.FechaHasta.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(d => d.FechaCarga <= endDate);
            }

            if (string.Equals(request.EstadoFiltro, "PENDIENTE", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(d => d.MedicoResponsableId == null);
            }
            else if (string.Equals(request.EstadoFiltro, "ASIGNADO", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(d => d.MedicoResponsableId != null);
            }

            var data = await query
                .OrderByDescending(d => d.FechaCarga)
                .Select(d => new ServicioSinAsignarDto
                {
                    DetalleId = d.Id,
                    Descripcion = d.Descripcion,
                    TipoServicio = d.TipoServicioNav != null ? d.TipoServicioNav.Nombre : "Servicio",
                    Honorario = d.Honorario,
                    PacienteNombre = d.CuentaServicio.Paciente.NombreCorto,
                    FechaCarga = d.FechaCarga,
                    MedicoAsignadoId = d.MedicoResponsableId
                })
                .ToListAsync(cancellationToken);

            var medicoIds = data
                .Where(d => d.MedicoAsignadoId.HasValue)
                .Select(d => d.MedicoAsignadoId!.Value)
                .Distinct()
                .ToList();

            var medicos = medicoIds.Count > 0 && _context.Medicos != null
                ? await _context.Medicos
                    .AsNoTracking()
                    .Where(m => medicoIds.Contains(m.Id))
                    .ToDictionaryAsync(m => m.Id, m => new MedicoInfoResumen(m.Nombre, m.HonorarioBase), cancellationToken)
                : new Dictionary<Guid, MedicoInfoResumen>();

            var detalleIds = data.Select(d => d.DetalleId).ToList();
            var latestActionByDetalle = detalleIds.Count > 0 && _context.LogsAsignacionHonorario != null
                ? (await _context.LogsAsignacionHonorario
                    .AsNoTracking()
                    .Where(l => detalleIds.Contains(l.DetalleServicioId))
                    .OrderByDescending(l => l.FechaAccion)
                    .Select(l => new { l.DetalleServicioId, l.TipoAccion })
                    .ToListAsync(cancellationToken))
                    .GroupBy(l => l.DetalleServicioId)
                    .ToDictionary(g => g.Key, g => g.First().TipoAccion)
                : new Dictionary<Guid, string>();

            foreach (var item in data)
            {
                if (item.MedicoAsignadoId.HasValue && medicos.TryGetValue(item.MedicoAsignadoId.Value, out var med))
                {
                    item.MedicoAsignadoNombre = med.Nombre;
                    if (item.Honorario <= 0 && med.HonorarioBase > 0)
                    {
                        item.Honorario = med.HonorarioBase;
                    }
                }

                if (latestActionByDetalle.TryGetValue(item.DetalleId, out var tipoAccion))
                {
                    item.EsAutoAsignado = string.Equals(tipoAccion, HonorarioConstants.AccionAsignacionDefault, StringComparison.OrdinalIgnoreCase);
                }
            }

            return data;
        }

        private sealed record MedicoInfoResumen(string Nombre, decimal HonorarioBase);
    }
}
