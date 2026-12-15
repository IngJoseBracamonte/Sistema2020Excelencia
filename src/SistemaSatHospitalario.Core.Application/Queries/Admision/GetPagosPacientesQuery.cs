using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class PagoPacienteAuditoriaDto
    {
        public Guid Id { get; set; }
        public Guid ReciboFacturaId { get; set; }
        public Guid CuentaServicioId { get; set; }
        public Guid PacienteId { get; set; }
        public string PacienteNombre { get; set; } = string.Empty;
        public string PacienteCedula { get; set; } = string.Empty;
        public string NumeroRecibo { get; set; } = string.Empty;
        public string? NumeroComprobante { get; set; }
        public string MetodoPagoNombre { get; set; } = string.Empty;
        public int GrupoMoneda { get; set; } = 1;
        public string ReferenciaBancaria { get; set; } = string.Empty;
        public decimal MontoAbonadoMoneda { get; set; }
        public decimal EquivalenteAbonadoBase { get; set; }
        public decimal TasaCambioAplicada { get; set; }
        public DateTime FechaPago { get; set; }
        public bool EsFacturaEmitida { get; set; }
        public bool CajaCerrada { get; set; }
        public bool Anulado { get; set; }
        public DateTime? FechaAnulacion { get; set; }
        public Guid? UsuarioAnulacionId { get; set; }
        public string? UsuarioAnulacionNombre { get; set; }
        public string? MotivoAnulacion { get; set; }
        public Guid? LiquidacionLoteId { get; set; }
        public string? CodigoLote { get; set; }
        public bool EsPosibleDuplicado { get; set; }
    }

    public class GetPagosPacientesQuery : IRequest<List<PagoPacienteAuditoriaDto>>
    {
        public string? Busqueda { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool SoloAnulados { get; set; }
        public bool SoloPosiblesDuplicados { get; set; }
        public int Limite { get; set; } = 250;
    }

    public class GetPagosPacientesQueryHandler : IRequestHandler<GetPagosPacientesQuery, List<PagoPacienteAuditoriaDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService? _userResolver;

        public GetPagosPacientesQueryHandler(
            IApplicationDbContext context,
            IUserResolverService? userResolver = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _userResolver = userResolver;
        }

        public async Task<List<PagoPacienteAuditoriaDto>> Handle(GetPagosPacientesQuery request, CancellationToken cancellationToken)
        {
            var baseQuery = _context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(d => d.Anulado == request.SoloAnulados);

            if (request.FechaDesde.HasValue)
            {
                var desdeUtc = request.FechaDesde.Value.Date;
                baseQuery = baseQuery.Where(d => d.FechaPago >= desdeUtc);
            }

            if (request.FechaHasta.HasValue)
            {
                var hastaFin = request.FechaHasta.Value.Date.AddDays(1).AddTicks(-1);
                baseQuery = baseQuery.Where(d => d.FechaPago <= hastaFin);
            }

            var limiteEfectivo = request.Limite <= 0 ? 250 : Math.Min(request.Limite, 1000);

            var rawRows = await baseQuery
                .OrderByDescending(d => d.FechaPago)
                .Take(request.SoloPosiblesDuplicados || !string.IsNullOrWhiteSpace(request.Busqueda) ? 1000 : limiteEfectivo)
                .Select(d => new
                {
                    d.Id,
                    d.ReciboFacturaId,
                    CuentaServicioId = d.ReciboFactura != null ? d.ReciboFactura.CuentaServicioId : Guid.Empty,
                    PacienteId = d.ReciboFactura != null ? d.ReciboFactura.PacienteId : Guid.Empty,
                    NumeroRecibo = d.ReciboFactura != null ? d.ReciboFactura.NumeroRecibo : string.Empty,
                    NumeroComprobante = d.ReciboFactura != null ? d.ReciboFactura.NumeroComprobante : null,
                    NroControlFiscal = d.ReciboFactura != null ? d.ReciboFactura.NroControlFiscal : null,
                    EstadoFiscalId = d.ReciboFactura != null ? d.ReciboFactura.EstadoFiscalId : EstadoFiscalConstants.BorradorId,
                    CajaCerrada = d.ReciboFactura != null && d.ReciboFactura.CajaDiaria != null && d.ReciboFactura.CajaDiaria.EstadoId != EstadoCajaConstants.AbiertaId,
                    d.MetodoPagoId,
                    MetodoPagoNombre = d.MetodoPagoNav != null ? d.MetodoPagoNav.Nombre : "Método Registrado",
                    GrupoMoneda = d.MetodoPagoNav != null ? d.MetodoPagoNav.GrupoMoneda : 1,
                    d.ReferenciaBancaria,
                    d.MontoAbonadoMoneda,
                    d.EquivalenteAbonadoBase,
                    d.TasaCambioAplicada,
                    d.FechaPago,
                    d.Anulado,
                    d.FechaAnulacion,
                    d.UsuarioAnulacionId,
                    d.MotivoAnulacion,
                    d.LiquidacionLoteId,
                    CodigoLote = d.LiquidacionLote != null ? d.LiquidacionLote.CodigoLote : null
                })
                .ToListAsync(cancellationToken);

            var pacienteIds = rawRows
                .Select(r => r.PacienteId)
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            var pacientesDict = new Dictionary<Guid, (string Nombre, string Cedula)>();
            if (pacienteIds.Count > 0 && _context.PacientesAdmision != null)
            {
                var pacientes = await _context.PacientesAdmision
                    .AsNoTracking()
                    .Where(p => pacienteIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.NombreCorto, p.CedulaPasaporte })
                    .ToListAsync(cancellationToken);

                foreach (var p in pacientes)
                {
                    pacientesDict[p.Id] = (p.NombreCorto ?? string.Empty, p.CedulaPasaporte ?? string.Empty);
                }
            }

            var anuladorIds = rawRows
                .Where(r => r.UsuarioAnulacionId.HasValue && r.UsuarioAnulacionId.Value != Guid.Empty)
                .Select(r => r.UsuarioAnulacionId!.Value)
                .Distinct()
                .ToList();

            var usuariosAnulacionMap = new Dictionary<Guid, string>();
            if (anuladorIds.Count > 0 && _userResolver != null)
            {
                try
                {
                    usuariosAnulacionMap = await _userResolver.GetDisplayNameMapAsync(anuladorIds, cancellationToken);
                }
                catch
                {
                    // Resiliente ante resolución de identidad opcional
                }
            }

            // Detectar posibles duplicados en el mismo día (misma cuenta + mismo monto base + mismo método o misma referencia no vacía)
            var duplicateIds = new HashSet<Guid>();
            if (!request.SoloAnulados)
            {
                var bySignature = rawRows
                    .Where(r => r.CuentaServicioId != Guid.Empty && r.MontoAbonadoMoneda > 0)
                    .GroupBy(r => new
                    {
                        r.CuentaServicioId,
                        DiaVet = VenezuelaTimeHelper.ToVenezuelaTime(r.FechaPago).Date,
                        MontoRedondeado = Math.Round(r.EquivalenteAbonadoBase, 2),
                        MetodoKey = r.MetodoPagoId ?? Guid.Empty
                    })
                    .Where(g => g.Count() > 1);

                foreach (var grp in bySignature)
                {
                    foreach (var item in grp)
                    {
                        duplicateIds.Add(item.Id);
                    }
                }

                var byReference = rawRows
                    .Where(r => !string.IsNullOrWhiteSpace(r.ReferenciaBancaria)
                        && !string.Equals(r.ReferenciaBancaria.Trim(), "S/R", StringComparison.OrdinalIgnoreCase)
                        && r.MontoAbonadoMoneda > 0)
                    .GroupBy(r => new
                    {
                        RefNorm = r.ReferenciaBancaria.Trim().ToUpperInvariant(),
                        MontoRedondeado = Math.Round(r.EquivalenteAbonadoBase, 2),
                        DiaVet = VenezuelaTimeHelper.ToVenezuelaTime(r.FechaPago).Date
                    })
                    .Where(g => g.Count() > 1
                        && (g.Any(x => !x.LiquidacionLoteId.HasValue)
                            || g.Select(x => x.LiquidacionLoteId).Distinct().Count() > 1));

                foreach (var grp in byReference)
                {
                    foreach (var item in grp)
                    {
                        duplicateIds.Add(item.Id);
                    }
                }
            }

            var mapped = rawRows.Select(r =>
            {
                pacientesDict.TryGetValue(r.PacienteId, out var pacInfo);
                string? usuarioAnulacionNombre = null;
                if (r.UsuarioAnulacionId.HasValue)
                {
                    usuarioAnulacionNombre = usuariosAnulacionMap.TryGetValue(r.UsuarioAnulacionId.Value, out var uname)
                        ? uname
                        : r.UsuarioAnulacionId.Value.ToString();
                }

                return new PagoPacienteAuditoriaDto
                {
                    Id = r.Id,
                    ReciboFacturaId = r.ReciboFacturaId,
                    CuentaServicioId = r.CuentaServicioId,
                    PacienteId = r.PacienteId,
                    PacienteNombre = pacInfo.Nombre ?? string.Empty,
                    PacienteCedula = pacInfo.Cedula ?? string.Empty,
                    NumeroRecibo = r.NumeroRecibo,
                    NumeroComprobante = r.NumeroComprobante,
                    MetodoPagoNombre = r.MetodoPagoNombre,
                    GrupoMoneda = r.GrupoMoneda,
                    ReferenciaBancaria = r.ReferenciaBancaria,
                    MontoAbonadoMoneda = r.MontoAbonadoMoneda,
                    EquivalenteAbonadoBase = r.EquivalenteAbonadoBase,
                    TasaCambioAplicada = r.TasaCambioAplicada,
                    FechaPago = r.FechaPago,
                    EsFacturaEmitida = r.EstadoFiscalId == EstadoFiscalConstants.EmitidaId && !string.IsNullOrWhiteSpace(r.NroControlFiscal),
                    CajaCerrada = r.CajaCerrada,
                    Anulado = r.Anulado,
                    FechaAnulacion = r.FechaAnulacion,
                    UsuarioAnulacionId = r.UsuarioAnulacionId,
                    UsuarioAnulacionNombre = usuarioAnulacionNombre,
                    MotivoAnulacion = r.MotivoAnulacion,
                    LiquidacionLoteId = r.LiquidacionLoteId,
                    CodigoLote = r.CodigoLote,
                    EsPosibleDuplicado = duplicateIds.Contains(r.Id)
                };
            });

            if (!string.IsNullOrWhiteSpace(request.Busqueda))
            {
                var term = request.Busqueda.Trim().ToLowerInvariant();
                mapped = mapped.Where(m =>
                    m.PacienteNombre.ToLowerInvariant().Contains(term) ||
                    m.PacienteCedula.ToLowerInvariant().Contains(term) ||
                    m.NumeroRecibo.ToLowerInvariant().Contains(term) ||
                    (m.NumeroComprobante != null && m.NumeroComprobante.ToLowerInvariant().Contains(term)) ||
                    (m.ReferenciaBancaria != null && m.ReferenciaBancaria.ToLowerInvariant().Contains(term)) ||
                    m.MetodoPagoNombre.ToLowerInvariant().Contains(term) ||
                    (m.CodigoLote != null && m.CodigoLote.ToLowerInvariant().Contains(term)) ||
                    (m.MotivoAnulacion != null && m.MotivoAnulacion.ToLowerInvariant().Contains(term)));
            }

            if (request.SoloPosiblesDuplicados)
            {
                mapped = mapped.Where(m => m.EsPosibleDuplicado);
            }

            return mapped
                .Take(limiteEfectivo)
                .ToList();
        }
    }
}
