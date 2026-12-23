using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetCuentasAdministrativasQuery : IRequest<List<CuentaAdministrativaDto>>
    {
        public string? SearchTerm { get; set; }
        public string? TipoIngreso { get; set; }
        public string? Estado { get; set; }
        public Guid? SedeId { get; set; }
    }

    public class GetCuentasAdministrativasQueryHandler : IRequestHandler<GetCuentasAdministrativasQuery, List<CuentaAdministrativaDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetCuentasAdministrativasQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<CuentaAdministrativaDto>> Handle(GetCuentasAdministrativasQuery request, CancellationToken cancellationToken)
        {
            var query = _context.CuentasServicios
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.TipoServicioNav)
                .Include(c => c.Detalles)
                    .ThenInclude(d => d.AreaClinica)
                .Include(c => c.Paciente)
                .Include(c => c.Convenio)
                .Include(c => c.AreaClinica)
                    .ThenInclude(a => a!.Sede)
                .Include(c => c.Medico)
                .Include(c => c.EstadoNav)
                .Include(c => c.TipoIngresoNav)
                .AsSplitQuery()
                .AsNoTracking();

            if (!string.IsNullOrEmpty(request.SearchTerm))
            {
                var term = request.SearchTerm.ToLower();
                query = query.Where(c => (c.Paciente != null && c.Paciente.NombreCorto.ToLower().Contains(term)) || 
                                         (c.Paciente != null && c.Paciente.CedulaPasaporte.ToLower().Contains(term)));
            }

            if (request.SedeId.HasValue && request.SedeId.Value != Guid.Empty)
            {
                var sedeFiltroId = request.SedeId.Value;
                int? tipoIngresoSede = _context.Sedes != null
                    ? await _context.Sedes
                        .AsNoTracking()
                        .Where(s => s.Id == sedeFiltroId)
                        .Select(s => s.TipoIngresoId)
                        .FirstOrDefaultAsync(cancellationToken)
                    : null;

                query = tipoIngresoSede.HasValue
                    ? query.Where(c => (c.AreaClinica != null && c.AreaClinica.SedeId == sedeFiltroId)
                                       || (c.AreaClinicaId == null && c.TipoIngresoId == tipoIngresoSede.Value))
                    : query.Where(c => c.AreaClinica != null && c.AreaClinica.SedeId == sedeFiltroId);
            }
            else if (!string.IsNullOrEmpty(request.TipoIngreso))
            {
                if (request.TipoIngreso.Equals("Clinicas", StringComparison.OrdinalIgnoreCase) ||
                    request.TipoIngreso.Equals("Todas", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(c =>
                        c.TipoIngresoId == TipoIngresoConstants.HospitalizacionId ||
                        c.TipoIngresoId == TipoIngresoConstants.EmergenciaId ||
                        c.TipoIngresoId == TipoIngresoConstants.UciId ||
                        (c.AreaClinica != null && c.AreaClinica.Sede != null && !c.AreaClinica.Sede.EsPrincipal));
                }
                else if (request.TipoIngreso == EstadoConstants.Hospitalizacion)
                {
                    query = query.Where(c => (c.TipoIngresoNav != null && (c.TipoIngresoNav.Nombre == EstadoConstants.Hospitalizacion || c.TipoIngresoNav.Nombre == SubAreas.UCI)) ||
                                             c.TipoIngresoId == TipoIngresoConstants.HospitalizacionId || c.TipoIngresoId == TipoIngresoConstants.UciId);
                }
                else
                {
                    var targetTipoId = TipoIngresoConstants.FromLegacyString(request.TipoIngreso);
                    query = query.Where(c => (c.TipoIngresoNav != null && c.TipoIngresoNav.Nombre == request.TipoIngreso) || c.TipoIngresoId == targetTipoId);
                }
            }

            if (!string.IsNullOrEmpty(request.Estado))
            {
                var targetEstadoId = EstadoCuentaConstants.FromLegacyString(request.Estado);
                query = query.Where(c => (c.EstadoNav != null && c.EstadoNav.Nombre.Contains(request.Estado)) || c.EstadoId == targetEstadoId);
            }

            var cuentas = await query
                .OrderByDescending(c => c.FechaCarga)
                .ToListAsync(cancellationToken);

            var result = new List<CuentaAdministrativaDto>();

            foreach (var c in cuentas)
            {
                var recibo = await _context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CuentaServicioId == c.Id && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                    .OrderByDescending(r => r.FechaEmision)
                    .FirstOrDefaultAsync(cancellationToken);

                // JOIN explícito en lugar de SelectMany correlacionado: evita que EF Core
                // genere JOIN LATERAL, no compatible con determinadas versiones/configuraciones de TiDB.
                var pagosPrevios = await (
                    from reciboPago in _context.RecibosFactura.AsNoTracking()
                    join detallePago in _context.DetallesPago.AsNoTracking()
                        on reciboPago.Id equals detallePago.ReciboFacturaId
                    where reciboPago.CuentaServicioId == c.Id
                          && (reciboPago.EstadoFiscalNav == null
                              || reciboPago.EstadoFiscalNav.Nombre != EstadoConstants.Anulada)
                    orderby (detallePago.FechaPago != default
                        ? detallePago.FechaPago
                        : reciboPago.FechaEmision) descending
                    select new PaymentHistoryDto
                    {
                        Fecha = detallePago.FechaPago != default
                            ? detallePago.FechaPago
                            : reciboPago.FechaEmision,
                        Metodo = detallePago.MetodoPagoNav != null
                            ? detallePago.MetodoPagoNav.Nombre
                            : "Pago",
                        Referencia = detallePago.ReferenciaBancaria ?? string.Empty,
                        MontoBase = detallePago.EquivalenteAbonadoBase,
                        MontoCambiario = detallePago.MontoAbonadoMoneda
                    })
                    .ToListAsync(cancellationToken);

                var totalPagadoRecibos = pagosPrevios.Sum(p => p.MontoBase);

                CuentaPorCobrar? arExistente = null;
                if (_context.CuentasPorCobrar != null)
                {
                    arExistente = await _context.CuentasPorCobrar
                        .AsNoTracking()
                        .FirstOrDefaultAsync(ar => ar.CuentaServicioId == c.Id && ar.Estado != EstadoConstants.Anulada, cancellationToken);
                }

                var totalPagado = Math.Max(totalPagadoRecibos, arExistente?.MontoPagadoBase ?? 0m);
                var totalCuenta = c.CalcularTotal();
                var diffSaldo = totalCuenta - totalPagado;
                var saldoPendiente = diffSaldo <= 0.005m ? 0m : Math.Max(0m, diffSaldo);

                var estadoNombre = c.EstadoNav?.Nombre ?? EstadoCuentaConstants.ToLegacyString(c.EstadoId);
                var tipoIngresoTexto = c.TipoIngresoNav?.Nombre ?? TipoIngresoConstants.ToLegacyString(c.TipoIngresoId);
                var fallbackAreaCuenta = !string.IsNullOrWhiteSpace(c.AreaClinica?.Nombre)
                    ? c.AreaClinica!.Nombre
                    : (!string.IsNullOrWhiteSpace(c.SubAreaClinica) ? c.SubAreaClinica! : tipoIngresoTexto);

                var dto = new CuentaAdministrativaDto
                {
                    CuentaId = c.Id,
                    PacienteId = c.PacienteId,
                    PacienteNombre = c.Paciente?.NombreCorto ?? "Paciente Desconocido",
                    PacienteCedula = c.Paciente?.CedulaPasaporte ?? string.Empty,
                    FechaCarga = c.FechaCarga,
                    FechaCierre = c.FechaCierre,
                    Estado = estadoNombre,
                    TipoIngreso = tipoIngresoTexto,
                    TipoIngresoId = c.TipoIngresoId,
                    ConvenioId = c.ConvenioId,
                    SeguroNombre = c.Convenio?.Nombre ?? "PARTICULAR",
                    Total = totalCuenta,
                    TotalPagado = totalPagado,
                    SaldoPendiente = saldoPendiente,
                    ReciboId = recibo?.Id,
                    NumeroRecibo = recibo?.NumeroRecibo,
                    AreaClinicaId = c.AreaClinicaId,
                    AreaClinicaNombre = c.AreaClinica?.Nombre,
                    SedeId = c.AreaClinica?.SedeId,
                    SedeNombre = c.AreaClinica?.Sede?.Nombre,
                    SubAreaClinica = c.SubAreaClinica,
                    MedicoId = c.MedicoId ?? c.Detalles.FirstOrDefault(d => d.MedicoResponsableId.HasValue)?.MedicoResponsableId,
                    MedicoNombre = c.Medico?.Nombre,
                    Pagos = pagosPrevios,
                    Detalles = c.Detalles.Select(d => new CuentaAdministrativaDetailDto
                    {
                        Id = d.Id,
                        ServicioId = d.ServicioId,
                        Descripcion = d.Descripcion,
                        Precio = d.Precio,
                        Honorario = d.Honorario,
                        Cantidad = d.Cantidad,
                        TipoServicio = d.TipoServicioNav?.Nombre ?? (d.TipoServicioId switch
                        {
                            TipoServicioConstants.Medico => "MEDICO",
                            TipoServicioConstants.Laboratorio => "LABORATORIO",
                            TipoServicioConstants.RX => "RX",
                            TipoServicioConstants.Tomo => "TOMO",
                            TipoServicioConstants.Informe => "INFORME",
                            _ => "Insumo"
                        }),
                        FechaCarga = d.FechaCarga,
                        LegacyMappingId = d.LegacyMappingId,
                        IncluidoEnTarifaBase = d.IncluidoEnTarifaBase,
                        MedicoResponsableId = d.MedicoResponsableId,
                        AreaClinicaId = d.AreaClinicaId ?? c.AreaClinicaId,
                        AreaOrigen = d.AreaClinica != null && !string.IsNullOrWhiteSpace(d.AreaClinica.Nombre)
                            ? d.AreaClinica.Nombre
                            : fallbackAreaCuenta
                    }).ToList()
                };

                result.Add(dto);
            }

            return result;
        }
    }
}
