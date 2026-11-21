using System;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Common;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario
{
    public class ExportCuentasPorPagarQuery : IRequest<byte[]>
    {
        public string? Estado { get; set; }
        public string? Busqueda { get; set; }
        public DateTime? FechaDesde { get; set; }
        public DateTime? FechaHasta { get; set; }
        public bool SoloAnuladas { get; set; }
    }

    public class ExportCuentasPorPagarQueryHandler : IRequestHandler<ExportCuentasPorPagarQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;

        public ExportCuentasPorPagarQueryHandler(IApplicationDbContext context, IExcelService excelService)
        {
            _context = context;
            _excelService = excelService;
        }

        public async Task<byte[]> Handle(ExportCuentasPorPagarQuery request, CancellationToken cancellationToken)
        {
            var queryHandler = new GetOrdenesCompraQueryHandler(_context);
            var ordenes = await queryHandler.Handle(new GetOrdenesCompraQuery
            {
                Estado = request.Estado,
                Busqueda = request.Busqueda,
                FechaDesde = request.FechaDesde,
                FechaHasta = request.FechaHasta,
                SoloAnuladas = request.SoloAnuladas
            }, cancellationToken);

            var dt = new DataTable();
            dt.Columns.Add("FECHA EMISION", typeof(DateTime));
            dt.Columns.Add("NRO FACTURA", typeof(string));
            dt.Columns.Add("PROVEEDOR", typeof(string));
            dt.Columns.Add("BASE IMPONIBLE USD", typeof(decimal));
            dt.Columns.Add("EXENTO USD", typeof(decimal));
            dt.Columns.Add("IVA USD", typeof(decimal));
            dt.Columns.Add("RETENCION IVA USD", typeof(decimal));
            dt.Columns.Add("TOTAL FACTURA USD", typeof(decimal));
            dt.Columns.Add("TOTAL A PAGAR USD", typeof(decimal));
            dt.Columns.Add("ABONADO USD", typeof(decimal));
            dt.Columns.Add("SALDO PENDIENTE USD", typeof(decimal));
            dt.Columns.Add("TASA CAMBIO", typeof(decimal));
            dt.Columns.Add("ESTADO", typeof(string));
            dt.Columns.Add("OBSERVACIONES", typeof(string));

            decimal sumBase = 0m;
            decimal sumExento = 0m;
            decimal sumIva = 0m;
            decimal sumRetencion = 0m;
            decimal sumTotalFactura = 0m;
            decimal sumTotalPagar = 0m;
            decimal sumAbonado = 0m;
            decimal sumSaldoPendiente = 0m;

            foreach (var o in ordenes)
            {
                sumBase += o.MontoBaseImponibleUSD;
                sumExento += o.MontoExentoUSD;
                sumIva += o.MontoIvaUSD;
                sumRetencion += o.MontoIvaRetenidoUSD;
                sumTotalFactura += o.MontoTotalFacturaUSD;
                sumTotalPagar += o.MontoTotalUSD;
                sumAbonado += o.TotalAbonadoUSD;
                sumSaldoPendiente += o.SaldoPendienteUSD;

                dt.Rows.Add(
                    VenezuelaTimeHelper.ToVenezuelaTime(o.FechaEmision),
                    o.NumeroFactura,
                    o.ProveedorNombre,
                    o.MontoBaseImponibleUSD,
                    o.MontoExentoUSD,
                    o.MontoIvaUSD,
                    o.MontoIvaRetenidoUSD,
                    o.MontoTotalFacturaUSD,
                    o.MontoTotalUSD,
                    o.TotalAbonadoUSD,
                    o.SaldoPendienteUSD,
                    o.TasaCambio,
                    o.Estado,
                    o.Observaciones ?? string.Empty);
            }

            if (ordenes.Count > 0)
            {
                dt.Rows.Add(
                    DBNull.Value,
                    $"{ordenes.Count} facturas",
                    "TOTAL CUENTAS POR PAGAR",
                    sumBase,
                    sumExento,
                    sumIva,
                    sumRetencion,
                    sumTotalFactura,
                    sumTotalPagar,
                    sumAbonado,
                    sumSaldoPendiente,
                    DBNull.Value,
                    string.Empty,
                    string.Empty);
            }

            return _excelService.GenerateExcel(dt, "Cuentas por Pagar");
        }
    }
}
