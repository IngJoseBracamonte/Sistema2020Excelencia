using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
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
            var rawList = await ObtenerCuentasBaseAsync(request, cancellationToken);
            if (rawList.Count == 0)
            {
                return new List<PendingARDto>();
            }

            var deduplicatedList = DeduplicarCuentas(rawList);
            var cuentaIds = deduplicatedList.Select(r => r.CuentaId).Distinct().ToList();

            var conceptos = await ObtenerConceptosAsync(cuentaIds, cancellationToken);
            var recibos = await ObtenerRecibosAsync(cuentaIds, cancellationToken);
            var reciboIds = recibos.Select(r => r.Id).Distinct().ToList();
            var pagos = await ObtenerPagosAsync(reciboIds, cancellationToken);

            return MapearResultados(request, deduplicatedList, conceptos, recibos, pagos);
        }

        private async Task<List<RawARRecord>> ObtenerCuentasBaseAsync(GetPendingARQuery request, CancellationToken cancellationToken)
        {
            var baseQuery = from ar in _context.CuentasPorCobrar.AsNoTracking()
                            join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                            join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                            join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                            from conv in convJoin.DefaultIfEmpty()
                            join resp in _context.ResponsablesIngreso.AsNoTracking() on cta.Id equals resp.CuentaServicioId into respJoin
                            from resp in respJoin.DefaultIfEmpty()
                            select new RawARRecord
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
                                ConvenioId = cta.ConvenioId,
                                ResponsableNombre = resp != null ? resp.NombresApellidos : null,
                                ResponsableCedula = resp != null ? resp.CedulaPasaporte : null,
                                ResponsableParentesco = resp != null ? resp.Parentesco : null,
                                ResponsableTelefono = resp != null ? resp.TelefonoPrincipal : null,
                                ResponsableDireccion = resp != null ? resp.DireccionHabitacion : null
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

            return await baseQuery.OrderByDescending(ar => ar.FechaEmision).ToListAsync(cancellationToken);
        }

        private static List<ConsolidatedARRecord> DeduplicarCuentas(List<RawARRecord> rawList)
        {
            return rawList
                .GroupBy(r => r.CuentaId)
                .Select(g =>
                {
                    var primary = g.OrderByDescending(x => x.FechaEmision).First();
                    var totalPagadoConsolidado = g.Sum(x => x.MontoPagadoBase);
                    var anyCompromiso = g.Any(x => x.CompromisoGenerado);
                    var anyGarantia = g.Any(x => x.GarantiaGenerada);
                    var anyAudited = g.Any(x => x.IsAudited);

                    return new ConsolidatedARRecord
                    {
                        ArId = primary.ArId,
                        CuentaId = g.Key,
                        PacienteNombre = primary.PacienteNombre,
                        PacienteCedula = primary.PacienteCedula,
                        TipoIngreso = primary.TipoIngreso,
                        SeguroNombre = primary.SeguroNombre,
                        MontoTotal = primary.MontoTotal,
                        MontoPagadoBase = totalPagadoConsolidado,
                        FechaEmision = primary.FechaEmision,
                        Estado = primary.Estado,
                        IsAudited = anyAudited,
                        QuienAutorizo = primary.QuienAutorizo,
                        DoctorProcedimiento = primary.DoctorProcedimiento,
                        InformacionAdicional = primary.InformacionAdicional,
                        CompromisoGenerado = anyCompromiso,
                        GarantiaGenerada = anyGarantia,
                        FechaNacimiento = primary.FechaNacimiento,
                        TelefonoContact = primary.TelefonoContact,
                        ConvenioId = primary.ConvenioId,
                        ResponsableNombre = primary.ResponsableNombre,
                        ResponsableCedula = primary.ResponsableCedula,
                        ResponsableParentesco = primary.ResponsableParentesco,
                        ResponsableTelefono = primary.ResponsableTelefono,
                        ResponsableDireccion = primary.ResponsableDireccion
                    };
                })
                .ToList();
        }

        private async Task<List<ConceptoResumen>> ObtenerConceptosAsync(List<Guid> cuentaIds, CancellationToken cancellationToken)
        {
            return await _context.DetallesServicioCuenta
                .AsNoTracking()
                .Where(d => cuentaIds.Contains(d.CuentaServicioId))
                .Select(d => new ConceptoResumen
                {
                    CuentaServicioId = d.CuentaServicioId,
                    Descripcion = d.Descripcion,
                    MontoBase = d.IncluidoEnTarifaBase ? 0m : d.Precio * d.Cantidad,
                    MostrarEnCompromiso = d.MostrarEnCompromiso
                })
                .ToListAsync(cancellationToken);
        }

        private async Task<List<ReciboResumen>> ObtenerRecibosAsync(List<Guid> cuentaIds, CancellationToken cancellationToken)
        {
            return await _context.RecibosFactura
                .AsNoTracking()
                .Where(r => cuentaIds.Contains(r.CuentaServicioId) && (r.EstadoFiscalNav == null || r.EstadoFiscalNav.Nombre != EstadoConstants.Anulada))
                .Select(r => new ReciboResumen
                {
                    Id = r.Id,
                    CuentaServicioId = r.CuentaServicioId,
                    FechaEmision = r.FechaEmision
                })
                .OrderByDescending(r => r.FechaEmision)
                .ToListAsync(cancellationToken);
        }

        private async Task<List<PagoResumen>> ObtenerPagosAsync(List<Guid> reciboIds, CancellationToken cancellationToken)
        {
            return await _context.DetallesPago
                .AsNoTracking()
                .Where(dp => reciboIds.Contains(dp.ReciboFacturaId))
                .Select(dp => new PagoResumen
                {
                    ReciboFacturaId = dp.ReciboFacturaId,
                    MetodoNombre = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.Nombre : "Pago",
                    ReferenciaBancaria = dp.ReferenciaBancaria,
                    EquivalenteAbonadoBase = dp.EquivalenteAbonadoBase,
                    MontoAbonadoMoneda = dp.MontoAbonadoMoneda
                })
                .ToListAsync(cancellationToken);
        }

        private static List<PendingARDto> MapearResultados(
            GetPendingARQuery request,
            List<ConsolidatedARRecord> deduplicatedList,
            List<ConceptoResumen> conceptos,
            List<ReciboResumen> recibos,
            List<PagoResumen> pagos)
        {
            var result = new List<PendingARDto>();

            foreach (var ar in deduplicatedList)
            {
                var conceptosDeCuenta = conceptos
                    .Where(c => c.CuentaServicioId == ar.CuentaId)
                    .Select(c => new ConceptoFacturadoDto
                    {
                        Descripcion = c.Descripcion,
                        MontoBase = c.MontoBase,
                        MostrarEnCompromiso = c.MostrarEnCompromiso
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
                                         Referencia = dp.ReferenciaBancaria ?? string.Empty,
                                         MontoBase = dp.EquivalenteAbonadoBase,
                                         MontoCambiario = dp.MontoAbonadoMoneda
                                     }).ToList();

                decimal totalPagadoRecibos = pagosDeCuenta.Sum(p => p.MontoBase);
                decimal montoPagadoEfectivo = Math.Max(ar.MontoPagadoBase, totalPagadoRecibos);
                decimal diff = montoTotalEfectivo - montoPagadoEfectivo;
                decimal saldoPendiente = diff <= 0.005m ? 0m : Math.Max(0m, diff);

                string estadoEfectivo = DeterminarEstadoEfectivo(saldoPendiente, montoPagadoEfectivo);

                if (!CumpleFiltroEstado(request.Estado, estadoEfectivo))
                {
                    continue;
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
                    TelefonoContact = ar.TelefonoContact ?? string.Empty,
                    ResponsableNombre = ar.ResponsableNombre,
                    ResponsableCedula = ar.ResponsableCedula,
                    ResponsableParentesco = ar.ResponsableParentesco,
                    ResponsableTelefono = ar.ResponsableTelefono,
                    ResponsableDireccion = ar.ResponsableDireccion,
                    Conceptos = conceptosDeCuenta,
                    Pagos = pagosDeCuenta
                });
            }

            return result;
        }

        private static string DeterminarEstadoEfectivo(decimal saldoPendiente, decimal montoPagadoEfectivo)
        {
            if (saldoPendiente <= 0.005m)
            {
                return EstadoConstants.Cobrada;
            }

            if (montoPagadoEfectivo > 0)
            {
                return EstadoConstants.Parcial;
            }

            return EstadoConstants.Pendiente;
        }

        private static bool CumpleFiltroEstado(string? filtroEstado, string estadoEfectivo)
        {
            if (string.IsNullOrEmpty(filtroEstado) || string.Equals(filtroEstado, "Todas", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return string.Equals(estadoEfectivo, filtroEstado, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal class RawARRecord
    {
        public Guid ArId { get; init; }
        public Guid CuentaId { get; init; }
        public string PacienteNombre { get; init; } = string.Empty;
        public string PacienteCedula { get; init; } = string.Empty;
        public string TipoIngreso { get; init; } = string.Empty;
        public string SeguroNombre { get; init; } = string.Empty;
        public decimal MontoTotal { get; init; }
        public decimal MontoPagadoBase { get; init; }
        public DateTime FechaEmision { get; init; }
        public string Estado { get; init; } = string.Empty;
        public bool IsAudited { get; init; }
        public string? QuienAutorizo { get; init; }
        public string? DoctorProcedimiento { get; init; }
        public string? InformacionAdicional { get; init; }
        public bool CompromisoGenerado { get; init; }
        public bool GarantiaGenerada { get; init; }
        public DateTime? FechaNacimiento { get; init; }
        public string? TelefonoContact { get; init; }
        public int? ConvenioId { get; init; }
        public string? ResponsableNombre { get; init; }
        public string? ResponsableCedula { get; init; }
        public string? ResponsableParentesco { get; init; }
        public string? ResponsableTelefono { get; init; }
        public string? ResponsableDireccion { get; init; }
    }

    internal sealed class ConsolidatedARRecord : RawARRecord
    {
    }

    internal sealed class ConceptoResumen
    {
        public Guid CuentaServicioId { get; init; }
        public string Descripcion { get; init; } = string.Empty;
        public decimal MontoBase { get; init; }
        public bool MostrarEnCompromiso { get; init; }
    }

    internal sealed class ReciboResumen
    {
        public Guid Id { get; init; }
        public Guid CuentaServicioId { get; init; }
        public DateTime FechaEmision { get; init; }
    }

    internal sealed class PagoResumen
    {
        public Guid ReciboFacturaId { get; init; }
        public string MetodoNombre { get; init; } = string.Empty;
        public string? ReferenciaBancaria { get; init; }
        public decimal EquivalenteAbonadoBase { get; init; }
        public decimal MontoAbonadoMoneda { get; init; }
    }
}
