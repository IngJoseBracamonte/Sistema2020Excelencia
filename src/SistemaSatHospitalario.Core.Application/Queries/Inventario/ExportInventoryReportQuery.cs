using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Constants;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario
{
    public class ExportInventoryReportQuery : IRequest<byte[]>
    {
        public Guid? SedeId { get; set; }
        public Guid? CategoriaInsumoId { get; set; }
        public bool SoloConExistencia { get; set; }
        public bool SoloDiferentesDeCero { get; set; }
        public string? Search { get; set; }
        public string Formato { get; set; } = "excel";
    }

    public class ExportInventoryReportQueryHandler : IRequestHandler<ExportInventoryReportQuery, byte[]>
    {
        private readonly IApplicationDbContext _context;
        private readonly IExcelService _excelService;
        private readonly IPdfService _pdfService;

        public ExportInventoryReportQueryHandler(
            IApplicationDbContext context,
            IExcelService excelService,
            IPdfService pdfService)
        {
            _context = context;
            _excelService = excelService;
            _pdfService = pdfService;
        }

        public async Task<byte[]> Handle(ExportInventoryReportQuery request, CancellationToken cancellationToken)
        {
            string sedeNombre = "Consolidado Global";
            if (request.SedeId.HasValue && _context.Sedes != null)
            {
                sedeNombre = await _context.Sedes
                    .AsNoTracking()
                    .Where(s => s.Id == request.SedeId.Value)
                    .Select(s => s.Nombre)
                    .FirstOrDefaultAsync(cancellationToken) ?? "Sede Filtrada";
            }

            string categoriaFiltroNombre = "Todas las Divisiones";
            if (request.CategoriaInsumoId.HasValue && _context.CategoriasInsumo != null)
            {
                categoriaFiltroNombre = await _context.CategoriasInsumo
                    .AsNoTracking()
                    .Where(c => c.Id == request.CategoriaInsumoId.Value)
                    .Select(c => c.Nombre)
                    .FirstOrDefaultAsync(cancellationToken) ?? "División Filtrada";
            }

            var query = _context.Insumos
                .AsNoTracking()
                .Where(i => !i.IsDeleted);

            if (request.CategoriaInsumoId.HasValue)
            {
                query = query.Where(i => i.CategoriaInsumoId == request.CategoriaInsumoId.Value);
            }

            var insumosBase = await query
                .OrderBy(i => i.Nombre)
                .Select(i => new
                {
                    i.Id,
                    i.Codigo,
                    i.Nombre,
                    Unidad = i.UnidadMedidaNav != null ? i.UnidadMedidaNav.Nombre : "UND",
                    i.CostoUnitarioBaseUSD,
                    i.StockMinimo,
                    Categoria = i.CategoriaInsumo != null ? i.CategoriaInsumo.Nombre : "Sin División",
                    Stocks = i.StocksPorSede.Select(s => new
                    {
                        s.SedeId,
                        s.StockActual,
                        s.StockMinimo
                    }).ToList()
                })
                .ToListAsync(cancellationToken);

            var insumoIds = insumosBase.Select(i => i.Id).ToList();
            var serviciosMap = insumoIds.Count > 0 && _context.ServiciosInsumoRecetas != null
                ? (await _context.ServiciosInsumoRecetas
                    .AsNoTracking()
                    .Where(r => insumoIds.Contains(r.InsumoId))
                    .Select(r => new
                    {
                        r.InsumoId,
                        Codigo = r.ServicioClinico.Codigo
                    })
                    .ToListAsync(cancellationToken))
                    .GroupBy(r => r.InsumoId)
                    .ToDictionary(g => g.Key, g => g.First().Codigo ?? string.Empty)
                : new Dictionary<Guid, string>();

            var searchNorm = request.Search?.Trim().ToLowerInvariant();
            var items = new List<ReporteInventarioItemDto>();

            foreach (var row in insumosBase)
            {
                decimal stockActual;
                decimal stockMinimo = 0m;

                if (request.SedeId.HasValue)
                {
                    var stockSede = row.Stocks.FirstOrDefault(s => s.SedeId == request.SedeId.Value);
                    stockActual = stockSede?.StockActual ?? 0m;
                    stockMinimo = request.SedeId.Value == SeedConstants.SedeId_Principal
                        ? (stockSede?.StockMinimo ?? row.StockMinimo)
                        : (stockSede?.StockMinimo ?? 0m);
                }
                else
                {
                    stockActual = row.Stocks.Sum(s => s.StockActual);
                    var stockPrincipal = row.Stocks.FirstOrDefault(s => s.SedeId == SeedConstants.SedeId_Principal);
                    stockMinimo = row.StockMinimo > 0m
                        ? row.StockMinimo
                        : (stockPrincipal?.StockMinimo ?? 0m);
                }

                if (request.SoloDiferentesDeCero && stockActual == 0m)
                {
                    continue;
                }

                if (request.SoloConExistencia && stockActual <= 0m)
                {
                    continue;
                }

                var codMaestro = serviciosMap.TryGetValue(row.Id, out var scCodigo) && !string.IsNullOrWhiteSpace(scCodigo)
                    ? scCodigo
                    : "N/A";

                if (!string.IsNullOrEmpty(searchNorm))
                {
                    bool coincide =
                        row.Codigo.ToLowerInvariant().Contains(searchNorm) ||
                        row.Nombre.ToLowerInvariant().Contains(searchNorm) ||
                        codMaestro.ToLowerInvariant().Contains(searchNorm) ||
                        row.Categoria.ToLowerInvariant().Contains(searchNorm);

                    if (!coincide)
                    {
                        continue;
                    }
                }

                string estado;
                if (stockActual <= 0m)
                {
                    estado = "AGOTADO";
                }
                else if (stockMinimo > 0m && stockActual <= stockMinimo)
                {
                    estado = "STOCK BAJO";
                }
                else
                {
                    estado = "DISPONIBLE";
                }

                var valorTotal = Math.Round(stockActual * row.CostoUnitarioBaseUSD, 2);

                items.Add(new ReporteInventarioItemDto
                {
                    InsumoId = row.Id,
                    Codigo = row.Codigo,
                    CodigoMaestroServicios = codMaestro,
                    Nombre = row.Nombre,
                    Categoria = row.Categoria,
                    SedeNombre = sedeNombre,
                    UnidadMedida = row.Unidad,
                    StockActual = stockActual,
                    StockMinimo = stockMinimo,
                    CostoUnitarioUSD = row.CostoUnitarioBaseUSD,
                    ValorTotalUSD = valorTotal,
                    Estado = estado
                });
            }

            if (string.Equals(request.Formato, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                string? logoBase64 = null;
                if (_context.ConfiguracionGeneral != null)
                {
                    logoBase64 = await _context.ConfiguracionGeneral
                        .AsNoTracking()
                        .Select(c => c.LogoBase64)
                        .FirstOrDefaultAsync(cancellationToken);
                }

                var pdfDto = new ReporteInventarioPdfDto
                {
                    FechaEmision = DateTime.UtcNow,
                    SedeFiltro = sedeNombre,
                    CategoriaFiltro = categoriaFiltroNombre,
                    SoloConExistencia = request.SoloConExistencia,
                    SoloDiferentesDeCero = request.SoloDiferentesDeCero,
                    Busqueda = request.Search,
                    TotalItems = items.Count,
                    ItemsDisponibles = items.Count(i => i.Estado == "DISPONIBLE"),
                    ItemsStockBajo = items.Count(i => i.Estado == "STOCK BAJO"),
                    ItemsAgotados = items.Count(i => i.Estado == "AGOTADO"),
                    ValorTotalUSD = items.Sum(i => i.ValorTotalUSD),
                    Items = items
                };

                return _pdfService.GenerarReporteInventarioPdf(pdfDto, logoBase64);
            }

            var dt = new DataTable();
            dt.Columns.Add("CODIGO", typeof(string));
            dt.Columns.Add("COD. MAESTRO SERVICIOS", typeof(string));
            dt.Columns.Add("INSUMO", typeof(string));
            dt.Columns.Add("DIVISION / CATEGORIA", typeof(string));
            dt.Columns.Add("SEDE", typeof(string));
            dt.Columns.Add("UNIDAD", typeof(string));
            dt.Columns.Add("STOCK ACTUAL", typeof(decimal));
            dt.Columns.Add("STOCK MINIMO", typeof(decimal));
            dt.Columns.Add("COSTO UNIT USD", typeof(decimal));
            dt.Columns.Add("VALOR TOTAL USD", typeof(decimal));
            dt.Columns.Add("ESTADO", typeof(string));

            decimal sumValorTotal = 0m;
            foreach (var item in items)
            {
                sumValorTotal += item.ValorTotalUSD;
                dt.Rows.Add(
                    item.Codigo,
                    item.CodigoMaestroServicios,
                    item.Nombre,
                    item.Categoria,
                    item.SedeNombre,
                    item.UnidadMedida,
                    item.StockActual,
                    item.StockMinimo,
                    item.CostoUnitarioUSD,
                    item.ValorTotalUSD,
                    item.Estado);
            }

            if (items.Count > 0)
            {
                dt.Rows.Add(
                    string.Empty,
                    string.Empty,
                    "TOTAL INVENTARIO",
                    $"{items.Count} insumos",
                    sedeNombre,
                    string.Empty,
                    DBNull.Value,
                    DBNull.Value,
                    DBNull.Value,
                    sumValorTotal,
                    string.Empty);
            }

            return _excelService.GenerateExcel(dt, "Reporte Inventario");
        }
    }
}
