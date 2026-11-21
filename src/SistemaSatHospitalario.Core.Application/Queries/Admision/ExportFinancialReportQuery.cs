using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class ExportFinancialReportQuery : IRequest<byte[]>
    {
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public bool IsAuditMode { get; set; }
        public string? TipoCartera { get; set; } // TODOS, PARTICULAR, SEGURO
        public bool? SoloCompromiso { get; set; }
        public bool? SoloGarantia { get; set; }
    }

    public class ExportFinancialReportQueryHandler : IRequestHandler<ExportFinancialReportQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IIdentityService _identityService;

        public ExportFinancialReportQueryHandler(IApplicationDbContext context, IExcelService excelService, IIdentityService identityService)
        {
            _context = context;
            _excelService = excelService;
            _identityService = identityService;
        }

        public async Task<byte[]> Handle(ExportFinancialReportQuery request, CancellationToken cancellationToken)
        {
            var start = request.StartDate?.Date ?? DateTime.MinValue;
            var end = request.EndDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.MaxValue;

            var userMap = (await _identityService.GetUsersAsync()).ToDictionary(u => u.Id.ToString(), u => u.FullName);

            var query = from ar in _context.CuentasPorCobrar.AsNoTracking()
                        join pac in _context.PacientesAdmision.AsNoTracking() on ar.PacienteId equals pac.Id
                        join cta in _context.CuentasServicios.AsNoTracking() on ar.CuentaServicioId equals cta.Id
                        join conv in _context.SegurosConvenios.AsNoTracking() on cta.ConvenioId equals (int?)conv.Id into convJoin
                        from conv in convJoin.DefaultIfEmpty()
                        where ar.FechaCreacion >= start
                           && ar.FechaCreacion <= end
                           && cta.EstadoId != EstadoCuentaConstants.AnuladaId
                        select new
                        {
                            ar.Id,
                            ar.FechaCreacion,
                            ar.MontoTotalBase,
                            ar.MontoPagadoBase,
                            ar.Estado,
                            IsAudited = ar.IsAudited || cta.ConvenioId == null,
                            ar.UsuarioAuditoriaId,
                            ar.FechaAuditoria,
                            ar.CompromisoGenerado,
                            ar.GarantiaGenerada,
                            cta.ConvenioId,
                            ConvenioNombre = conv != null ? conv.Nombre : EstadoConstants.Particular,
                            PacienteNombre = pac.NombreCorto,
                            PacienteCedula = pac.CedulaPasaporte,
                            CuentaId = ar.CuentaServicioId
                        };

            if (string.Equals(request.TipoCartera, "PARTICULAR", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId == null);
            }
            else if (string.Equals(request.TipoCartera, "SEGURO", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ConvenioId != null);
            }

            if (request.SoloCompromiso == true)
            {
                query = query.Where(x => x.CompromisoGenerado);
            }

            if (request.SoloGarantia == true)
            {
                query = query.Where(x => x.GarantiaGenerada);
            }

            var data = await query.OrderByDescending(x => x.FechaCreacion).ToListAsync(cancellationToken);

            var accountIds = data.Select(x => x.CuentaId).ToList();

            var payments = await _context.DetallesPago
                .AsNoTracking()
                .Where(dp => accountIds.Contains(dp.ReciboFactura.CuentaServicioId))
                .Select(dp => new
                {
                    CuentaId = dp.ReciboFactura.CuentaServicioId,
                    Metodo = dp.MetodoPagoNav != null ? dp.MetodoPagoNav.Nombre : "Pago",
                    Referencia = dp.ReferenciaBancaria,
                    MontoBase = dp.EquivalenteAbonadoBase,
                    dp.FechaPago
                })
                .ToListAsync(cancellationToken);

            var reportData = data.Select(x =>
            {
                string auditor = "N/A";
                if (x.UsuarioAuditoriaId.HasValue && userMap.TryGetValue(x.UsuarioAuditoriaId.Value.ToString(), out var name))
                {
                    auditor = name;
                }

                var saldo = x.MontoTotalBase - x.MontoPagadoBase;
                return new
                {
                    FechaEmision = x.FechaCreacion,
                    x.PacienteNombre,
                    x.PacienteCedula,
                    TipoCartera = x.ConvenioId.HasValue ? "Seguro" : "Particular",
                    x.ConvenioNombre,
                    MontoTotal = x.MontoTotalBase,
                    SaldoPendiente = saldo <= 0.005m ? 0m : Math.Max(0m, saldo),
                    x.Estado,
                    x.IsAudited,
                    UsuarioIngreso = "SISTEMA",
                    x.FechaCreacion,
                    UsuarioAuditoria = auditor,
                    x.FechaAuditoria,
                    Pagos = payments.Where(p => p.CuentaId == x.CuentaId)
                                    .OrderBy(p => p.FechaPago)
                                    .Select(p => new
                                    {
                                        p.Metodo,
                                        p.Referencia,
                                        p.MontoBase,
                                        p.FechaPago
                                    }).ToList()
                };
            }).ToList();

            return _excelService.GenerateFinancialReport(reportData, request.IsAuditMode);
        }
    }
}
