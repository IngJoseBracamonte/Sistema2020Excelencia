using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetPendingARQueryHandler : IRequestHandler<GetPendingARQuery, List<PendingARDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetPendingARQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<List<PendingARDto>> Handle(GetPendingARQuery request, CancellationToken cancellationToken)
        {
            var baseQuery = from ar in _context.CuentasPorCobrar.AsNoTracking()
                            join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                            join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                            join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                            from conv in convJoin.DefaultIfEmpty()
                            select new
                            {
                                ArId = ar.Id,
                                CuentaId = ar.CuentaServicioId,
                                PacienteNombre = pac.NombreCorto,
                                PacienteCedula = pac.CedulaPasaporte,
                                TipoIngreso = cta.TipoIngresoNav != null ? cta.TipoIngresoNav.Nombre : TipoIngresoConstants.ToLegacyString(cta.TipoIngresoId),
                                SeguroNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                                MontoTotal = ar.MontoTotalBase,
                                MontoPagadoBase = ar.MontoPagadoBase,
                                FechaEmision = ar.FechaCreacion,
                                Estado = ar.Estado,
                                IsAudited = ar.IsAudited || cta.ConvenioId == null,
                                QuienAutorizo = ar.QuienAutorizo,
                                DoctorProcedimiento = ar.DoctorProcedimiento,
                                InformacionAdicional = ar.InformacionAdicional,
                                CompromisoGenerado = ar.CompromisoGenerado,
                                GarantiaGenerada = ar.GarantiaGenerada,
                                FechaNacimiento = pac.FechaNacimiento,
                                TelefonoContact = pac.TelefonoContact,
                                ConvenioId = cta.ConvenioId
                            };

            if (!string.IsNullOrEmpty(request.SearchTerm))
            {
                baseQuery = baseQuery.Where(ar => ar.PacienteNombre.Contains(request.SearchTerm) || ar.PacienteCedula.Contains(request.SearchTerm));
            }

            if (request.StartDate.HasValue || request.EndDate.HasValue)
            {
                var start = request.StartDate?.Date ?? DateTime.MinValue;
                var end = request.EndDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.MaxValue;
                baseQuery = baseQuery.Where(ar => ar.FechaEmision >= start && ar.FechaEmision <= end);
            }

            if (request.SoloCompromiso.HasValue && request.SoloCompromiso.Value)
            {
                baseQuery = baseQuery.Where(ar => ar.CompromisoGenerado && ar.SeguroNombre == EstadoConstants.Particular);
            }

            var rawList = await baseQuery.OrderByDescending(ar => ar.FechaEmision).ToListAsync(cancellationToken);

            if (!rawList.Any())
            {
                return new List<PendingARDto>();
            }

            // Deduplicación por CuentaServicioId para evitar filas duplicadas por creación repetida previa
            var deduplicatedList = rawList
                .GroupBy(r => r.CuentaId)
                .Select(g =>
                {
                    var primary = g.OrderByDescending(x => x.FechaEmision).First();
                    var totalPagadoConsolidado = g.Sum(x => x.MontoPagadoBase);
                    var anyCompromiso = g.Any(x => x.CompromisoGenerado);
                    var anyGarantia = g.Any(x => x.GarantiaGenerada);
                    var anyAudited = g.Any(x => x.IsAudited);

                    return new
                    {
                        primary.ArId,
                        CuentaId = g.Key,
                        primary.PacienteNombre,
                        primary.PacienteCedula,
                        primary.TipoIngreso,
                        primary.SeguroNombre,
                        primary.MontoTotal,
                        MontoPagadoBase = totalPagadoConsolidado,
                        primary.FechaEmision,
                        primary.Estado,
                        IsAudited = anyAudited,
                        primary.QuienAutorizo,
                        primary.DoctorProcedimiento,
                        primary.InformacionAdicional,
                        CompromisoGenerado = anyCompromiso,
                        GarantiaGenerada = anyGarantia,
                        primary.FechaNacimiento,
                        primary.TelefonoContact,
                        primary.ConvenioId
                    };
                })
                .ToList();

            var cuentaIds = deduplicatedList.Select(r => r.CuentaId).Distinct().ToList();

            var conceptos = await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => cuentaIds.Contains(d.CuentaServicioId))
                .Select(d => new
                {
                    d.CuentaServicioId,
                    d.Descripcion,
                    MontoBase = d.IncluidoEnTarifaBase ? 0m : d.Precio * d.Cantidad
                })
                .ToListAsync(cancellationToken);

            var recibos = await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => cuentaIds.Contains(r.CuentaServicioId) && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .Select(r => new { r.Id, r.CuentaServicioId, r.FechaEmision })
                .OrderByDescending(r => r.FechaEmision)
                .ToListAsync(cancellationToken);

            var reciboIds = recibos.Select(r => r.Id).Distinct().ToList();

            var pagos = await _context.DetallesPago
                .AsNoTracking()
                .Where(dp => reciboIds.Contains(dp.ReciboFacturaId))
                .Select(dp => new
                {
                    dp.ReciboFacturaId,
                    MetodoNombre = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.Nombre : "Pago",
                    dp.ReferenciaBancaria,
                    dp.EquivalenteAbonadoBase,
                    dp.MontoAbonadoMoneda
                })
                .ToListAsync(cancellationToken);

            var result = new List<PendingARDto>();

            foreach (var ar in deduplicatedList)
            {
                var conceptosDeCuenta = conceptos
                    .Where(c => c.CuentaServicioId == ar.CuentaId)
                    .Select(c => new ConceptoFacturadoDto
                    {
                        Descripcion = c.Descripcion,
                        MontoBase = c.MontoBase
                    })
                    .ToList();

                decimal totalCuentaCalculado = conceptosDeCuenta.Sum(c => c.MontoBase);
                decimal montoTotalEfectivo = totalCuentaCalculado > 0 ? totalCuentaCalculado : ar.MontoTotal;

                var pagosDeCuenta = (from dp in pagos
                                     join r in recibos on dp.ReciboFacturaId equals r.Id
                                     where r.CuentaServicioId == ar.CuentaId
                                     select new PaymentHistoryDto
                                     {
                                         Fecha = r.FechaEmision,
                                         Metodo = dp.MetodoNombre,
                                         Referencia = dp.ReferenciaBancaria,
                                         MontoBase = dp.EquivalenteAbonadoBase,
                                         MontoCambiario = dp.MontoAbonadoMoneda
                                     }).ToList();

                decimal totalPagadoRecibos = pagosDeCuenta.Sum(p => p.MontoBase);
                decimal montoPagadoEfectivo = Math.Max(ar.MontoPagadoBase, totalPagadoRecibos);
                decimal saldoPendiente = Math.Max(0m, montoTotalEfectivo - montoPagadoEfectivo);

                string estadoEfectivo = saldoPendiente <= 0.005m 
                    ? EstadoConstants.Cobrada 
                    : (montoPagadoEfectivo > 0 ? EstadoConstants.Parcial : EstadoConstants.Pendiente);

                // Aplicar filtro de estado reactivo si fue especificado
                if (!string.IsNullOrEmpty(request.Estado) && !string.Equals(request.Estado, "Todas", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(estadoEfectivo, request.Estado, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                var ultimoReciboId = recibos.FirstOrDefault(r => r.CuentaServicioId == ar.CuentaId)?.Id;

                result.Add(new PendingARDto
                {
                    Id = ar.ArId,
                    CuentaId = ar.CuentaId,
                    ReciboId = ultimoReciboId,
                    PacienteNombre = ar.PacienteNombre,
                    PacienteCedula = ar.PacienteCedula,
                    TipoIngreso = ar.TipoIngreso,
                    SeguroNombre = ar.SeguroNombre,
                    MontoTotal = montoTotalEfectivo,
                    SaldoPendiente = saldoPendiente,
                    FechaEmision = ar.FechaEmision,
                    Estado = estadoEfectivo,
                    IsAudited = ar.IsAudited,
                    QuienAutorizo = ar.QuienAutorizo,
                    DoctorProcedimiento = ar.DoctorProcedimiento,
                    InformacionAdicional = ar.InformacionAdicional,
                    CompromisoGenerado = ar.CompromisoGenerado,
                    GarantiaGenerada = ar.GarantiaGenerada,
                    FechaNacimiento = ar.FechaNacimiento,
                    TelefonoContact = ar.TelefonoContact,
                    Conceptos = conceptosDeCuenta,
                    Pagos = pagosDeCuenta
                });
            }

            return result;
        }
    }
}
