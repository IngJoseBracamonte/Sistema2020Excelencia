using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MediatR;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using SistemaSatHospitalario.Core.Domain.DTOs;

namespace SistemaSatHospitalario.WebAPI.Controllers.Admin
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    [Route("api/v1/[controller]")]
    public class InventoryController : ControllerBase
    {
        private const string CatalogCategoriasInsumoCacheKey = "CATALOG_CATEGORIAS_INSUMO";
        private readonly IApplicationDbContext _context;
        private readonly IInventoryService _inventoryService;
        private readonly IMediator _mediator;
        private readonly ILogger<InventoryController> _logger;
        private readonly ICurrentUserService _currentUserService;
        private readonly ICatalogLookupService _catalogLookup;
        private readonly IExcelService? _excelService;

        public InventoryController(
            IApplicationDbContext context, 
            IInventoryService inventoryService, 
            IMediator mediator,
            ILogger<InventoryController> logger,
            ICurrentUserService currentUserService,
            ICatalogLookupService catalogLookup,
            IExcelService? excelService = null)
        {
            _context = context;
            _inventoryService = inventoryService;
            _mediator = mediator;
            _logger = logger;
            _currentUserService = currentUserService;
            _catalogLookup = catalogLookup;
            _excelService = excelService;
        }

        /// <summary>
        /// 3FN: resuelve la categoría normalizada. Prioridad: 1) CategoriaInsumoId (FK),
        /// 2) coincidencia única por nombre (case/space-insensitive) sobre el texto legacy.
        /// Devuelve null si no hay match único (el insumo conserva solo el alias de texto).
        /// </summary>
        private async Task<CategoriaInsumo?> ResolverCategoriaInsumoAsync(Guid? categoriaInsumoId, string? categoriaTexto, CancellationToken ct)
        {
            if (categoriaInsumoId.HasValue)
            {
                return await _context.CategoriasInsumo
                    .FirstOrDefaultAsync(c => c.Id == categoriaInsumoId.Value && c.Activo, ct);
            }

            if (string.IsNullOrWhiteSpace(categoriaTexto))
            {
                return null;
            }

            var normalizado = categoriaTexto.Trim().ToUpper();
            var coincidencias = await _context.CategoriasInsumo
                .Where(c => c.Activo && c.Nombre.ToUpper() == normalizado)
                .Take(2)
                .ToListAsync(ct);

            return coincidencias.Count == 1 ? coincidencias[0] : null;
        }

        private async Task<Dictionary<Guid, (Guid ServicioId, string Codigo)>> ObtenerServiciosMaestrosPorInsumoAsync(
            List<Guid> insumoIds,
            CancellationToken ct)
        {
            if (_context.ServiciosInsumoRecetas == null || insumoIds.Count == 0)
            {
                return new Dictionary<Guid, (Guid ServicioId, string Codigo)>();
            }

            var recetas = await _context.ServiciosInsumoRecetas
                .AsNoTracking()
                .Where(r => insumoIds.Contains(r.InsumoId))
                .Select(r => new
                {
                    r.InsumoId,
                    r.ServicioClinicoId,
                    Codigo = r.ServicioClinico.Codigo
                })
                .ToListAsync(ct);

            return recetas
                .GroupBy(r => r.InsumoId)
                .ToDictionary(g => g.Key, g => (g.First().ServicioClinicoId, g.First().Codigo ?? string.Empty));
        }

        [HttpGet("stock/by-code/{codigo}")]
        public async Task<IActionResult> GetStockByCodigo(string codigo, CancellationToken ct)
        {
            var insumo = await _context.Insumos
                .Include(i => i.StocksPorSede)
                .Include(i => i.UnidadMedidaNav)
                .FirstOrDefaultAsync(i => i.Codigo == codigo && !i.IsDeleted, ct);

            if (insumo == null) return NotFound(new { Message = $"No se encontró insumo con código {codigo}." });

            var targetSedeId = SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;
            var stockPrincipal = insumo.StocksPorSede
                .Where(s => s.SedeId == targetSedeId)
                .Select(s => (decimal?)s.StockActual)
                .FirstOrDefault() ?? insumo.StockActual;

            return Ok(new
            {
                insumo.Id,
                insumo.Codigo,
                insumo.Nombre,
                StockActual = stockPrincipal,
                UnidadMedidaBase = insumo.UnidadMedidaNav?.Nombre?.ToString() ?? "UND"
            });
        }

        [HttpGet("insumos")]
        public async Task<IActionResult> GetInsumos(
            [FromQuery] bool? excludeHidden,
            [FromQuery] string? search,
            [FromQuery] Guid? sedeId,
            [FromQuery] Guid? categoriaInsumoId = null,
            CancellationToken ct = default)
        {
            var targetSedeId = sedeId ?? SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;

            var query = _context.Insumos
                .AsNoTracking()
                .AsSplitQuery()
                .AsQueryable();

            if (excludeHidden == true)
            {
                query = query.Where(i => !i.IsDeleted && !i.OcultoEnTraslados);
            }

            if (categoriaInsumoId.HasValue)
            {
                query = query.Where(i => i.CategoriaInsumoId == categoriaInsumoId.Value);
            }

            if (!string.IsNullOrEmpty(search))
            {
                var searchLower = search.ToLower();
                var insumoIdsPorServicio = _context.ServiciosInsumoRecetas != null
                    ? await _context.ServiciosInsumoRecetas
                        .AsNoTracking()
                        .Where(r => r.ServicioClinico.Codigo.ToLower().Contains(searchLower))
                        .Select(r => r.InsumoId)
                        .Distinct()
                        .ToListAsync(ct)
                    : new List<Guid>();

                query = query.Where(i => 
                    i.Nombre.ToLower().Contains(searchLower) || 
                    i.Codigo.ToLower().Contains(searchLower) ||
                    insumoIdsPorServicio.Contains(i.Id) ||
                    i.PrincipiosActivos.Any(pa => pa.PrincipioActivo.Nombre.ToLower().Contains(searchLower))
                );
            }

            var insumosBase = await query
                .OrderBy(i => i.Nombre)
                .Select(i => new
                {
                    i.Id,
                    i.Codigo,
                    i.Nombre,
                    StockActual = i.StocksPorSede.Where(s => s.SedeId == targetSedeId).Select(s => (decimal?)s.StockActual).FirstOrDefault() ?? 0,
                    StockMinimo = targetSedeId == SeedConstants.SedeId_Principal
                        ? (i.StockMinimo > 0m ? i.StockMinimo : (i.StocksPorSede.Where(s => s.SedeId == targetSedeId).Select(s => s.StockMinimo).FirstOrDefault() ?? 0m))
                        : (i.StocksPorSede.Where(s => s.SedeId == targetSedeId).Select(s => s.StockMinimo).FirstOrDefault() ?? 0m),
                    UnidadMedidaBase = i.UnidadMedidaNav != null ? i.UnidadMedidaNav.Nombre : "UND",
                    i.CostoUnitarioBaseUSD,
                    i.PermiteFraccionamiento,
                    Categoria = i.CategoriaInsumo != null ? i.CategoriaInsumo.Nombre : string.Empty,
                    i.CategoriaInsumoId,
                    i.IsDeleted,
                    i.FechaInactivacion,
                    i.OcultoEnTraslados,
                    PrincipiosActivos = i.PrincipiosActivos.Select(pa => new
                    {
                        pa.PrincipioActivoId,
                        Nombre = pa.PrincipioActivo.Nombre,
                        pa.Concentracion
                    })
                })
                .ToListAsync(ct);

            var serviciosMap = await ObtenerServiciosMaestrosPorInsumoAsync(insumosBase.Select(i => i.Id).ToList(), ct);

            var insumos = insumosBase.Select(i =>
            {
                var hasServicio = serviciosMap.TryGetValue(i.Id, out var srv);
                return new
                {
                    i.Id,
                    i.Codigo,
                    i.Nombre,
                    i.StockActual,
                    i.StockMinimo,
                    i.UnidadMedidaBase,
                    i.CostoUnitarioBaseUSD,
                    i.PermiteFraccionamiento,
                    i.Categoria,
                    i.CategoriaInsumoId,
                    i.IsDeleted,
                    i.FechaInactivacion,
                    i.OcultoEnTraslados,
                    i.PrincipiosActivos,
                    ServicioClinicoId = hasServicio ? (Guid?)srv.ServicioId : null,
                    ServicioClinicoCodigo = hasServicio ? srv.Codigo : null
                };
            });

            return Ok(insumos);
        }

        [HttpGet("insumos/{id}")]
        public async Task<IActionResult> GetInsumoById(Guid id, CancellationToken ct)
        {
            var insumo = await _context.Insumos
                .AsSplitQuery()
                .Include(i => i.PrincipiosActivos)
                    .ThenInclude(pa => pa.PrincipioActivo)
                .Include(i => i.StocksPorSede)
                .Include(i => i.CategoriaInsumo)
                .Include(i => i.UnidadMedidaNav)
                .FirstOrDefaultAsync(i => i.Id == id, ct);

            if (insumo == null) return NotFound();

            var stockPrincipal = insumo.StocksPorSede
                .Where(s => s.SedeId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal)
                .Select(s => (decimal?)s.StockActual)
                .FirstOrDefault() ?? insumo.StocksPorSede.Select(s => (decimal?)s.StockActual).Sum() ?? 0;

            var stockMinimoPrincipal = insumo.StockMinimo > 0m
                ? insumo.StockMinimo
                : (insumo.StocksPorSede
                    .Where(s => s.SedeId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal)
                    .Select(s => s.StockMinimo)
                    .FirstOrDefault() ?? 0m);

            return Ok(new
            {
                insumo.Id,
                insumo.Codigo,
                insumo.Nombre,
                StockActual = stockPrincipal,
                StockMinimo = stockMinimoPrincipal,
                UnidadMedidaBase = insumo.UnidadMedidaNav.Nombre.ToString(),
                insumo.CostoUnitarioBaseUSD,
                insumo.PermiteFraccionamiento,
                Categoria = insumo.CategoriaInsumo?.Nombre ?? string.Empty,
                insumo.CategoriaInsumoId,
                insumo.IsDeleted,
                insumo.FechaInactivacion,
                insumo.OcultoEnTraslados,
                PrincipiosActivos = insumo.PrincipiosActivos.Select(pa => new
                {
                    pa.PrincipioActivoId,
                    Nombre = pa.PrincipioActivo.Nombre,
                    pa.Concentracion
                })
            });
        }

        [HttpGet("stock-por-sede")]
        public async Task<IActionResult> GetStockPorSede([FromQuery] Guid sedeId, CancellationToken ct)
        {
            await ReconciliarDespachosPendientesDeEntradaAsync(sedeId, ct);

            var esSedePrincipal = sedeId == SeedConstants.SedeId_Principal;
            var stocksBase = await _context.StocksSedes
                .Where(s => s.SedeId == sedeId && !s.Insumo.IsDeleted)
                .Select(s => new
                {
                    s.InsumoId,
                    InsumoCodigo = s.Insumo.Codigo,
                    InsumoNombre = s.Insumo.Nombre,
                    UnidadMedidaBase = s.Insumo.UnidadMedidaNav.Nombre.ToString(),
                    s.StockActual,
                    StockMinimo = esSedePrincipal ? (s.StockMinimo ?? s.Insumo.StockMinimo) : (s.StockMinimo ?? 0m),
                    s.StockMaximo,
                    s.Insumo.CategoriaInsumoId,
                    Categoria = s.Insumo.CategoriaInsumo != null ? s.Insumo.CategoriaInsumo.Nombre : string.Empty
                })
                .OrderBy(s => s.InsumoNombre)
                .ToListAsync(ct);

            var serviciosMap = await ObtenerServiciosMaestrosPorInsumoAsync(stocksBase.Select(s => s.InsumoId).ToList(), ct);
            var stocks = stocksBase.Select(s =>
            {
                var hasSrv = serviciosMap.TryGetValue(s.InsumoId, out var srv);
                return new
                {
                    s.InsumoId,
                    s.InsumoCodigo,
                    s.InsumoNombre,
                    s.UnidadMedidaBase,
                    s.StockActual,
                    s.StockMinimo,
                    s.StockMaximo,
                    s.CategoriaInsumoId,
                    s.Categoria,
                    ServicioClinicoId = hasSrv ? (Guid?)srv.ServicioId : null,
                    ServicioClinicoCodigo = hasSrv ? srv.Codigo : null
                };
            });

            return Ok(stocks);
        }

        [HttpGet("stock-sede/{sedeId}")]
        public async Task<IActionResult> GetStockSedeById(Guid sedeId, CancellationToken ct)
        {
            await ReconciliarDespachosPendientesDeEntradaAsync(sedeId, ct);

            var esSedePrincipal = sedeId == SeedConstants.SedeId_Principal;
            var stocksBase = await _context.StocksSedes
                .Where(s => s.SedeId == sedeId && !s.Insumo.IsDeleted)
                .Select(s => new
                {
                    InsumoId = s.InsumoId,
                    Codigo = s.Insumo.Codigo,
                    Nombre = s.Insumo.Nombre,
                    UnidadMedidaBase = s.Insumo.UnidadMedidaNav.Nombre.ToString(),
                    StockActual = s.StockActual,
                    StockMinimo = esSedePrincipal ? (s.StockMinimo ?? s.Insumo.StockMinimo) : (s.StockMinimo ?? 0m),
                    StockMaximo = s.StockMaximo,
                    s.Insumo.CategoriaInsumoId,
                    Categoria = s.Insumo.CategoriaInsumo != null ? s.Insumo.CategoriaInsumo.Nombre : string.Empty
                })
                .OrderBy(s => s.Nombre)
                .ToListAsync(ct);

            var serviciosMap = await ObtenerServiciosMaestrosPorInsumoAsync(stocksBase.Select(s => s.InsumoId).ToList(), ct);
            var stocks = stocksBase.Select(s =>
            {
                var hasSrv = serviciosMap.TryGetValue(s.InsumoId, out var srv);
                return new
                {
                    s.InsumoId,
                    s.Codigo,
                    s.Nombre,
                    s.UnidadMedidaBase,
                    s.StockActual,
                    s.StockMinimo,
                    s.StockMaximo,
                    s.CategoriaInsumoId,
                    s.Categoria,
                    ServicioClinicoId = hasSrv ? (Guid?)srv.ServicioId : null,
                    ServicioClinicoCodigo = hasSrv ? srv.Codigo : null
                };
            });

            return Ok(stocks);
        }

        private async Task ReconciliarDespachosPendientesDeEntradaAsync(Guid sedeId, CancellationToken ct)
        {
            var pedidosDespachados = await _context.PedidosInterSede
                .Include(p => p.Detalles)
                    .ThenInclude(d => d.Insumo.UnidadMedidaNav)
                .Where(p => p.SedeSolicitanteId == sedeId && p.Estado == EstadoPedidoInterSedeConstants.Recibido)
                .ToListAsync(ct);

            bool hayCambios = false;
            foreach (var ped in pedidosDespachados)
            {
                if (!string.IsNullOrEmpty(ped.Observaciones) && ped.Observaciones.Contains("[GASTO_INTERNO_LABORATORIO]", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                bool tieneEntrada = await _context.MovimientosInsumo
                    .AnyAsync(m => m.SedeId == sedeId && m.TipoMovimiento == TipoMovimientoInsumo.TransferenciaEntrada && m.Motivo != null && m.Motivo.Contains(ped.Correlativo), ct);

                if (!tieneEntrada)
                {
                    foreach (var det in ped.Detalles)
                    {
                        var cant = det.CantidadDespachada > 0 ? det.CantidadDespachada : det.CantidadSolicitada;
                        if (cant > 0)
                        {
                            var stockSede = await _context.StocksSedes
                                .FirstOrDefaultAsync(s => s.InsumoId == det.InsumoId && s.SedeId == sedeId, ct);

                            if (stockSede == null)
                            {
                                stockSede = new StockSede(det.InsumoId, sedeId, 0);
                                _context.StocksSedes.Add(stockSede);
                            }

                            stockSede.RegistrarMovimientoStock(cant, det.Insumo.PermiteFraccionamiento);

                            var cantEnum = (UnidadMedidaEnum)(det.Insumo.UnidadMedidaNav != null ? det.Insumo.UnidadMedidaNav.Id : det.Insumo.UnidadMedidaId);
                            var movEntrada = new MovimientoInsumo(
                                det.InsumoId,
                                sedeId,
                                TipoMovimientoInsumo.TransferenciaEntrada,
                                new MovimientoCantidades(cant, cantEnum),
                                $"Recepción por despacho de pedido inter-sede {ped.Correlativo}",
                                _currentUserService.UserId
                            );
                            _context.MovimientosInsumo.Add(movEntrada);
                            hayCambios = true;
                        }
                    }
                }
            }

            // Reconciliar devoluciones de cirugía pendientes hacia Sede Principal
            if (sedeId == SeedConstants.SedeId_Principal)
            {
                var devolucionesCirugia = await _context.InsumosCirugiasPacientes
                    .Include(i => i.Insumo.UnidadMedidaNav)
                    .Where(i => i.CantidadDevuelta > 0)
                    .ToListAsync(ct);

                foreach (var dev in devolucionesCirugia)
                {
                    bool tieneMov = await _context.MovimientosInsumo
                        .AnyAsync(m => m.InsumoId == dev.InsumoId && m.SedeId == SeedConstants.SedeId_Principal && m.TipoMovimiento == TipoMovimientoInsumo.Ingreso && m.Motivo != null && m.Motivo.Contains(dev.CuentaServicioId.ToString()), ct);

                    if (!tieneMov)
                    {
                        var stockPrincipal = await _context.StocksSedes
                            .FirstOrDefaultAsync(s => s.InsumoId == dev.InsumoId && s.SedeId == SeedConstants.SedeId_Principal, ct);

                        if (stockPrincipal == null)
                        {
                            stockPrincipal = new StockSede(dev.InsumoId, SeedConstants.SedeId_Principal, 0);
                            _context.StocksSedes.Add(stockPrincipal);
                        }

                        stockPrincipal.RegistrarMovimientoStock(dev.CantidadDevuelta, dev.Insumo?.PermiteFraccionamiento ?? true);

                        var devEnum = (UnidadMedidaEnum)(dev.Insumo.UnidadMedidaNav != null ? dev.Insumo.UnidadMedidaNav.Id : dev.Insumo.UnidadMedidaId);
                        var movDev = new MovimientoInsumo(
                            dev.InsumoId,
                            SeedConstants.SedeId_Principal,
                            TipoMovimientoInsumo.Ingreso,
                            new MovimientoCantidades(dev.CantidadDevuelta, devEnum),
                            $"Devolución de sobrante de cirugía reconciliada (Cuenta: {dev.CuentaServicioId})",
                            _currentUserService.UserId  
                        );
                        _context.MovimientosInsumo.Add(movDev);
                        hayCambios = true;
                    }
                }
            }

            if (hayCambios)
            {
                await _context.SaveChangesAsync(ct);
            }
        }

        [HttpGet("stock-consolidado")]
        public async Task<IActionResult> GetStockConsolidado(CancellationToken ct)
        {
            var insumosBase = await _context.Insumos
                .Where(i => !i.IsDeleted)
                .Select(i => new
                {
                    InsumoId = i.Id,
                    Codigo = i.Codigo,
                    Nombre = i.Nombre,
                    UnidadMedidaBase = i.UnidadMedidaNav.Nombre.ToString(),
                    StockActual = i.StocksPorSede.Any() ? i.StocksPorSede.Sum(s => s.StockActual) : i.StockActual,
                    StockMinimo = i.StockMinimo > 0m
                        ? i.StockMinimo
                        : (i.StocksPorSede.Where(s => s.SedeId == SeedConstants.SedeId_Principal).Select(s => s.StockMinimo).FirstOrDefault() ?? 0m),
                    SedeNombre = "Consolidado Global",
                    i.CategoriaInsumoId,
                    Categoria = i.CategoriaInsumo != null ? i.CategoriaInsumo.Nombre : string.Empty
                })
                .OrderBy(i => i.Nombre)
                .ToListAsync(ct);

            var serviciosMap = await ObtenerServiciosMaestrosPorInsumoAsync(insumosBase.Select(i => i.InsumoId).ToList(), ct);
            var insumos = insumosBase.Select(i =>
            {
                var hasSrv = serviciosMap.TryGetValue(i.InsumoId, out var srv);
                return new
                {
                    i.InsumoId,
                    i.Codigo,
                    i.Nombre,
                    i.UnidadMedidaBase,
                    i.StockActual,
                    i.StockMinimo,
                    i.SedeNombre,
                    i.CategoriaInsumoId,
                    i.Categoria,
                    ServicioClinicoId = hasSrv ? (Guid?)srv.ServicioId : null,
                    ServicioClinicoCodigo = hasSrv ? srv.Codigo : null
                };
            });

            return Ok(insumos);
        }

        [HttpGet("kardex")]
        public async Task<IActionResult> GetKardex(
            [FromQuery] Guid? sedeId,
            [FromQuery] Guid? insumoId,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            CancellationToken ct)
        {
            var query = new GetKardexQuery
            {
                SedeId = sedeId,
                InsumoId = insumoId,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta
            };
            var result = await _mediator.Send(query, ct);
            return Ok(result);
        }

        [HttpGet("kardex/exportar-excel")]
        public async Task<IActionResult> ExportarKardexExcel(
            [FromQuery] Guid? sedeId,
            [FromQuery] Guid? insumoId,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            CancellationToken ct)
        {
            var result = await _mediator.Send(new GetKardexQuery
            {
                SedeId = sedeId,
                InsumoId = insumoId,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta
            }, ct);

            var bytes = (_excelService ?? throw new InvalidOperationException("El servicio de Excel no está configurado."))
                .GenerateKardexReport(result);
            var fecha = DateTime.Now.ToString("yyyyMMdd_HHmm");
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Kardex_{fecha}.xlsx");
        }

        [HttpPost("insumos")]
        public async Task<IActionResult> CreateInsumo([FromBody] CreateInsumoDto dto, CancellationToken ct)
        {
            var existingInsumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Codigo.ToLower() == dto.Codigo.Trim().ToLower(), ct);
            if (existingInsumo != null)
            {
                if (existingInsumo.IsDeleted)
                {
                    return Conflict(new
                    {
                        Message = $"El código '{dto.Codigo}' pertenece al insumo desactivado '{existingInsumo.Nombre}'.",
                        InsumoId = existingInsumo.Id,
                        Codigo = existingInsumo.Codigo,
                        Nombre = existingInsumo.Nombre,
                        EstaDesactivado = true
                    });
                }
                else
                {
                    return BadRequest(new 
                    { 
                        Message = $"Ya existe un insumo activo con el código '{dto.Codigo}' ({existingInsumo.Nombre}).",
                        InsumoId = existingInsumo.Id,
                        Codigo = existingInsumo.Codigo,
                        Nombre = existingInsumo.Nombre,
                        EstaDesactivado = false
                    });
                }
            }

            if (dto.StockMinimo < 0m)
            {
                return BadRequest(new { Message = "El stock mínimo no puede ser negativo." });
            }

            dto.PermiteFraccionamiento = dto.UnidadMedidaBase != UnidadMedidaEnum.UNIDAD && dto.PermiteFraccionamiento;
            var insumo = new Insumo(dto.Codigo, dto.Nombre, dto.StockInicial, dto.UnidadMedidaBase, dto.CostoUnitarioBaseUSD, dto.PermiteFraccionamiento, stockMinimo: dto.StockMinimo);

            // 3FN: asignar categoría normalizada por FK (tiene prioridad sobre el texto legacy)
            var categoriaInsumo = await ResolverCategoriaInsumoAsync(dto.CategoriaInsumoId, dto.Categoria, ct);
            if (categoriaInsumo != null)
            {
                insumo.AsignarCategoria(categoriaInsumo);
            }

            _context.Insumos.Add(insumo);

            if (dto.StockInicial > 0)
            {
                var principalSede = await _context.Sedes.FirstOrDefaultAsync(s => s.EsPrincipal && s.Activo, ct);
                var targetSedeId = principalSede?.Id ?? SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;

                var mov = new MovimientoInsumo(
                    insumo.Id,
                    targetSedeId,
                    TipoMovimientoInsumo.Ingreso,
                    new MovimientoCantidades(dto.StockInicial, dto.UnidadMedidaBase),
                     "Stock inicial de creación de insumo",
                    _currentUserService.UserId
                );
                _context.MovimientosInsumo.Add(mov);
            }

            // --- VINCULACIÓN O AUTO-CREACIÓN EN MAESTRO DE SERVICIOS CON CÓDIGO NORMALIZADO ---
            var codigoNormalizado = dto.Codigo.Trim().ToUpperInvariant();
            var servicioExistente = await _context.ServiciosClinicos
                .FirstOrDefaultAsync(s => s.Codigo.ToUpper() == codigoNormalizado, ct);

            ServicioClinico servicioClinico;
            if (servicioExistente != null)
            {
                bool yaTieneReceta = await _context.ServiciosInsumoRecetas
                    .AnyAsync(r => r.ServicioClinicoId == servicioExistente.Id, ct);

                if (!yaTieneReceta)
                {
                    servicioClinico = servicioExistente;
                    servicioClinico.RequiereInventario = true;
                }
                else
                {
                    string prefix = (dto.Categoria ?? "").ToUpperInvariant().Contains(TipoServicioConstants.CategoriaMedicamento.ToUpperInvariant()) ? "MED-AUT-" : "INS-AUT-";
                    string randomCode;
                    do
                    {
                        randomCode = $"{prefix}{RandomNumberGenerator.GetInt32(1000, 10000)}";
                    } while (await _context.ServiciosClinicos.AnyAsync(s => s.Codigo == randomCode, ct));

                    servicioClinico = new ServicioClinico(
                        randomCode,
                        dto.Nombre,
                        0m,
                        TipoServicioConstants.TipoInsumoMedicamento)
                    {
                        Activo = false,
                        UnidadMedida = dto.UnidadMedidaBase.ToString(),
                        PermiteFraccionamiento = dto.PermiteFraccionamiento,
                        RequiereInventario = true
                    };
                    _context.ServiciosClinicos.Add(servicioClinico);
                }
            }
            else
            {
                servicioClinico = new ServicioClinico(
                    codigoNormalizado,
                    dto.Nombre,
                    0m,
                    TipoServicioConstants.TipoInsumoMedicamento)
                {
                    Activo = false,
                    UnidadMedida = dto.UnidadMedidaBase.ToString(),
                    PermiteFraccionamiento = dto.PermiteFraccionamiento,
                    RequiereInventario = true
                };
                _context.ServiciosClinicos.Add(servicioClinico);
            }

            // Vinculación de Receta (BOM) con la cantidad de 1 unidad del insumo
            var receta = new ServicioInsumoReceta(
                servicioClinico.Id,
                insumo.Id,
                1m,
                dto.UnidadMedidaBase
            );
            _context.ServiciosInsumoRecetas.Add(receta);

            // Crear Notificación dirigida a Administradores
            var notification = new SistemaSatHospitalario.Core.Domain.Entities.Common.Notification(
                "Nuevo Insumo por Configurar",
                $"Se ha registrado el insumo '{dto.Nombre}'. Se requiere asignar precio de venta y código final en Maestro de Servicios.",
                "Warning",
                null,
                "Administrador",
                $"/catalog?edit={servicioClinico.Id}"
            );
            _context.Notifications.Add(notification);

            await _context.SaveChangesAsync(ct);

            // La navegación UnidadMedidaNav no está cargada en la entidad recién creada;
            // se resuelve el nombre desde el catálogo por FK (3FN).
            var unidadMedidaNombre = await _context.UnidadesMedida
                .Where(u => u.Id == insumo.UnidadMedidaId)
                .Select(u => u.Nombre)
                .FirstOrDefaultAsync(ct) ?? UnidadMedidaConstants.ToCodigo(insumo.UnidadMedidaId);

            return Ok(new
            {
                insumo.Id,
                insumo.Codigo,
                insumo.Nombre,
                StockActual = insumo.StockActual,
                insumo.StockMinimo,
                UnidadMedidaBase = unidadMedidaNombre,
                insumo.CostoUnitarioBaseUSD,
                insumo.PermiteFraccionamiento,
                Categoria = insumo.CategoriaInsumo?.Nombre ?? string.Empty,
                insumo.CategoriaInsumoId,
                insumo.IsDeleted,
                insumo.OcultoEnTraslados,
                ServicioClinicoId = servicioClinico.Id,
                ServicioClinicoCodigo = servicioClinico.Codigo
            });
        }

        [HttpPut("insumos/{id}")]
        public async Task<IActionResult> UpdateInsumo(Guid id, [FromBody] UpdateInsumoDto dto, CancellationToken ct)
        {
            if (dto.StockMinimo.HasValue && dto.StockMinimo.Value < 0m)
            {
                return BadRequest(new { Message = "El stock mínimo no puede ser negativo." });
            }

            var insumo = await _context.Insumos
                .Include(i => i.UnidadMedidaNav)
                .Include(i => i.StocksPorSede)
                .Include(i => i.CategoriaInsumo)
                .FirstOrDefaultAsync(i => i.Id == id, ct);
            if (insumo == null) return NotFound();

            dto.PermiteFraccionamiento = dto.UnidadMedidaBase != UnidadMedidaEnum.UNIDAD && dto.PermiteFraccionamiento;

            insumo.ActualizarDetalles(
                dto.Nombre,
                dto.UnidadMedidaBase,
                dto.CostoUnitarioBaseUSD,
                dto.PermiteFraccionamiento
            );

            if (dto.StockMinimo.HasValue)
            {
                insumo.ActualizarStockMinimo(dto.StockMinimo.Value);

                var stockPrincipal = insumo.StocksPorSede
                    .FirstOrDefault(s => s.SedeId == SeedConstants.SedeId_Principal);

                if (stockPrincipal != null)
                {
                    stockPrincipal.UpdateLimites(insumo.StockMinimo, stockPrincipal.StockMaximo);
                }
                else if (_context.StocksSedes != null)
                {
                    var nuevoStockPrincipal = new StockSede(insumo.Id, SeedConstants.SedeId_Principal, 0m, insumo.StockMinimo);
                    _context.StocksSedes.Add(nuevoStockPrincipal);
                }
            }

            // 3FN: asignar categoría normalizada por FK (tiene prioridad sobre el texto legacy)
            var categoriaInsumo = await ResolverCategoriaInsumoAsync(dto.CategoriaInsumoId, dto.Categoria, ct);
            if (categoriaInsumo != null)
            {
                insumo.AsignarCategoria(categoriaInsumo);
            }

            await _context.SaveChangesAsync(ct);
            return Ok(new
            {
                insumo.Id,
                insumo.Codigo,
                insumo.Nombre,
                StockActual = insumo.StockActual,
                insumo.StockMinimo,
                UnidadMedidaBase = insumo.UnidadMedidaNav?.Nombre ?? UnidadMedidaConstants.ToCodigo(insumo.UnidadMedidaId),
                insumo.CostoUnitarioBaseUSD,
                insumo.PermiteFraccionamiento,
                Categoria = insumo.CategoriaInsumo?.Nombre,
                insumo.CategoriaInsumoId,
                insumo.IsDeleted,
                insumo.OcultoEnTraslados
            });
        }

        [HttpPut("stock-sede/limites")]
        public async Task<IActionResult> UpdateStockSedeLimites([FromBody] UpdateStockSedeLimitesDto dto, CancellationToken ct)
        {
            if (dto.InsumoId == Guid.Empty || dto.SedeId == Guid.Empty)
            {
                return BadRequest(new { Message = "InsumoId y SedeId son obligatorios." });
            }

            if ((dto.StockMinimo.HasValue && dto.StockMinimo.Value < 0m) || (dto.StockMaximo.HasValue && dto.StockMaximo.Value < 0m))
            {
                return BadRequest(new { Message = "Los límites de stock no pueden ser negativos." });
            }

            var insumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == dto.InsumoId, ct);
            if (insumo == null) return NotFound(new { Message = "Insumo no encontrado." });

            var stockSede = await _context.StocksSedes
                .FirstOrDefaultAsync(s => s.InsumoId == dto.InsumoId && s.SedeId == dto.SedeId, ct);

            if (stockSede == null)
            {
                stockSede = new StockSede(dto.InsumoId, dto.SedeId, 0m, dto.StockMinimo, dto.StockMaximo);
                _context.StocksSedes.Add(stockSede);
            }
            else
            {
                stockSede.UpdateLimites(dto.StockMinimo, dto.StockMaximo);
            }

            if (dto.SedeId == SeedConstants.SedeId_Principal && dto.StockMinimo.HasValue)
            {
                insumo.ActualizarStockMinimo(dto.StockMinimo.Value);
            }

            await _context.SaveChangesAsync(ct);

            return Ok(new
            {
                stockSede.InsumoId,
                stockSede.SedeId,
                stockSede.StockActual,
                stockSede.StockMinimo,
                stockSede.StockMaximo
            });
        }

        // --- Categorías de Insumos CRUD ---

        [HttpGet("categorias")]
        public async Task<IActionResult> GetCategorias(CancellationToken ct)
        {
            var categorias = await _context.CategoriasInsumo
                .Where(c => c.Activo)
                .OrderBy(c => c.Nombre)
                .ToListAsync(ct);

            if (categorias.Count == 0 && !await _context.CategoriasInsumo.AnyAsync(ct))
            {
                _context.CategoriasInsumo.AddRange(
                    new CategoriaInsumo("Medicamento", "MED", SeedConstants.CategoriaId_Medicamento, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                    new CategoriaInsumo("Descartable", "DESC", SeedConstants.CategoriaId_Descartable, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                    new CategoriaInsumo("Material Médico", "MAT-MED", SeedConstants.CategoriaId_MaterialMedico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                    new CategoriaInsumo("Reactivo", "REACT", SeedConstants.CategoriaId_Reactivo, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                    new CategoriaInsumo("Material Quirúrgico", "MAT-QX", SeedConstants.CategoriaId_MaterialQuirurgico, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)),
                    new CategoriaInsumo("Otro", "OTRO", SeedConstants.CategoriaId_Otro, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc))
                );
                await _context.SaveChangesAsync(ct);
                _catalogLookup.Invalidate(CatalogCategoriasInsumoCacheKey);

                categorias = await _context.CategoriasInsumo
                    .Where(c => c.Activo)
                    .OrderBy(c => c.Nombre)
                    .ToListAsync(ct);
            }

            return Ok(categorias);
        }

        [HttpPost("categorias")]
        public async Task<IActionResult> CreateCategoria([FromBody] CreateCategoriaInsumoDto dto, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(dto.Nombre))
            {
                return BadRequest(new { Message = "El nombre de la categoría es obligatorio." });
            }

            var nombreNormalizado = dto.Nombre.Trim();
            var existing = await _context.CategoriasInsumo
                .FirstOrDefaultAsync(c => c.Nombre.ToLower() == nombreNormalizado.ToLower(), ct);

            if (existing != null)
            {
                if (!existing.Activo)
                {
                    existing.SetEstado(true);
                    await _context.SaveChangesAsync(ct);
                    _catalogLookup.Invalidate(CatalogCategoriasInsumoCacheKey);
                }
                return Ok(existing);
            }

            var categoria = new CategoriaInsumo(nombreNormalizado, dto.Codigo);
            _context.CategoriasInsumo.Add(categoria);
            await _context.SaveChangesAsync(ct);
            _catalogLookup.Invalidate(CatalogCategoriasInsumoCacheKey);
            return Ok(categoria);
        }

        [HttpPut("categorias/{id}")]
        public async Task<IActionResult> UpdateCategoria(Guid id, [FromBody] UpdateCategoriaInsumoDto dto, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(dto.Nombre))
            {
                return BadRequest(new { Message = "El nombre de la categoría es obligatorio." });
            }

            var categoria = await _context.CategoriasInsumo.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (categoria == null)
            {
                return NotFound(new { Message = "Categoría no encontrada." });
            }

            var nombreNormalizado = dto.Nombre.Trim();
            var duplicate = await _context.CategoriasInsumo
                .FirstOrDefaultAsync(c => c.Id != id && c.Nombre.ToLower() == nombreNormalizado.ToLower(), ct);

            if (duplicate != null)
            {
                return BadRequest(new { Message = $"Ya existe otra categoría con el nombre '{nombreNormalizado}'." });
            }

            categoria.ActualizarNombre(nombreNormalizado, dto.Codigo);

            if (dto.Activo.HasValue)
            {
                categoria.SetEstado(dto.Activo.Value);
            }

            // 3FN: propagar el nuevo nombre canónico a los insumos vinculados por FK
            // (el alias de texto Categoria se sincroniza dentro de AsignarCategoria)
            var insumosConCategoria = await _context.Insumos
                .Where(i => i.CategoriaInsumoId == categoria.Id)
                .ToListAsync(ct); 

            foreach (var insumo in insumosConCategoria)
            {
                insumo.AsignarCategoria(categoria);
            }

            await _context.SaveChangesAsync(ct);
            _catalogLookup.Invalidate(CatalogCategoriasInsumoCacheKey);
            return Ok(categoria);
        }

        [HttpDelete("categorias/{id}")]
        public async Task<IActionResult> DeleteCategoria(Guid id, CancellationToken ct)
        {
            var categoria = await _context.CategoriasInsumo.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (categoria == null)
            {
                return NotFound(new { Message = "Categoría no encontrada." });
            }

            categoria.SetEstado(false);
            await _context.SaveChangesAsync(ct);
            _catalogLookup.Invalidate(CatalogCategoriasInsumoCacheKey);
            return NoContent();
        }

        // --- Principios Activos CRUD & Vinculación ---

        [HttpGet("principios-activos")]
        public async Task<IActionResult> GetPrincipiosActivos(CancellationToken ct)
        {
            var pas = await _context.PrincipiosActivos
                .Where(p => p.Activo)
                .OrderBy(p => p.Nombre)
                .ToListAsync(ct);
            return Ok(pas);
        }

        [HttpPost("principios-activos")]
        public async Task<IActionResult> CreatePrincipioActivo([FromBody] CreatePrincipioActivoDto dto, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(dto.Nombre))
            {
                return BadRequest(new { Message = "El nombre del principio activo es obligatorio." });
            }

            var existing = await _context.PrincipiosActivos
                .FirstOrDefaultAsync(p => p.Nombre.ToLower() == dto.Nombre.Trim().ToLower(), ct);

            if (existing != null)
            {
                return Ok(existing);
            }

            var pa = new PrincipioActivo(dto.Nombre);
            _context.PrincipiosActivos.Add(pa);
            await _context.SaveChangesAsync(ct);
            return Ok(pa);
        }

        [HttpPost("insumos/{id}/principios-activos")]
        public async Task<IActionResult> VincularPrincipioActivo(Guid id, [FromBody] VincularPrincipioActivoDto dto, CancellationToken ct)
        {
            var insumo = await _context.Insumos
                .Include(i => i.PrincipiosActivos)
                .FirstOrDefaultAsync(i => i.Id == id, ct);

            if (insumo == null) return NotFound(new { Message = "Insumo no encontrado." });

            var pa = await _context.PrincipiosActivos.FirstOrDefaultAsync(p => p.Id == dto.PrincipioActivoId, ct);
            if (pa == null) return BadRequest(new { Message = "Principio activo no encontrado." });

            insumo.AgregarPrincipioActivo(pa, dto.Concentracion);
            await _context.SaveChangesAsync(ct);
            return Ok(new { Success = true });
        }

        [HttpDelete("insumos/{id}/principios-activos/{paId}")]
        public async Task<IActionResult> DesvincularPrincipioActivo(Guid id, Guid paId, CancellationToken ct)
        {
            var insumo = await _context.Insumos
                .Include(i => i.PrincipiosActivos)
                .FirstOrDefaultAsync(i => i.Id == id, ct);

            if (insumo == null) return NotFound();

            insumo.RemoverPrincipioActivo(paId);
            await _context.SaveChangesAsync(ct);
            return NoContent();
        }

        // --- Operaciones Transaccionales puro ---

        [HttpPost("descarte")]
        public async Task<IActionResult> RegistrarDescarte([FromBody] RegistrarDescarteRequestDto dto, CancellationToken ct)
        {
            var command = new RegistrarDescarteCommand
            {
                InsumoId = dto.InsumoId,
                SedeId = dto.SedeId,
                Cantidad = dto.Cantidad,
                Motivo = dto.Motivo,
                Usuario = User.Identity?.Name ?? "System"
            };

            await _mediator.Send(command, ct);
            return Ok(new { Success = true });
        }

        [HttpPost("envio-subarea")]
        public async Task<IActionResult> EnviarASubArea([FromBody] EnviarASubAreaCommand command, CancellationToken ct)
        {
            command.Usuario = User.Identity?.Name ?? command.Usuario ?? "System";
            var result = await _mediator.Send(command, ct);
            return Ok(result);
        }

        [HttpGet("movimientos")]
        public async Task<IActionResult> GetMovements(
            [FromQuery] string? tipoMovimiento,
            [FromQuery] DateTime? fechaDesde,
            [FromQuery] DateTime? fechaHasta,
            [FromQuery] string? search,
            CancellationToken ct)
        {
            var query = new GetHistorialMovimientosQuery
            {
                TipoMovimiento = tipoMovimiento,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                SearchTerm = search
            };
            var result = await _mediator.Send(query, ct);
            return Ok(result);
        }

        [HttpGet("motivos-descarte")]
        public IActionResult GetMotivosDescarte()
        {
            var motivos = new[]
            {
                new { Id = "10000000-0000-0000-0000-000000000101", Codigo = "VENC", Nombre = "Vencimiento / Caducidad" },
                new { Id = "10000000-0000-0000-0000-000000000102", Codigo = "DANO", Nombre = "Avería / Rotura / Daño Físico" },
                new { Id = "10000000-0000-0000-0000-000000000103", Codigo = "DETE", Nombre = "Deterioro / Contaminación" },
                new { Id = "10000000-0000-0000-0000-000000000104", Codigo = "AUDI", Nombre = "Ajuste de Auditoría" }
            };
            return Ok(motivos);
        }

        [HttpGet("tipos-movimiento")]
        public IActionResult GetTiposMovimiento()
        {
            var tipos = new[]
            {
                new { Id = TipoMovimientoInsumo.Ingreso.ToString(), Codigo = "ING", Nombre = "Ingreso / Compra Insumo" },
                new { Id = TipoMovimientoInsumo.Consumo.ToString(), Codigo = "ENV", Nombre = "Envío / Consumo Directo Sub-Área" },
                new { Id = TipoMovimientoInsumo.Descarte.ToString(), Codigo = "DES", Nombre = "Descarte / Baja de Inventario" },
                new { Id = TipoMovimientoInsumo.AjusteCierre.ToString(), Codigo = "AJU", Nombre = "Ajuste Kárdex Cierre / Auditoría" },
                new { Id = TipoMovimientoInsumo.TransferenciaSalida.ToString(), Codigo = "TRA", Nombre = "Transferencia entre Sedes" }
            };
            return Ok(tipos);
        }

        [HttpPost("cierre")]
        public async Task<IActionResult> PerformClosing([FromBody] PerformClosingDto dto, CancellationToken ct)
        {
            await _inventoryService.PerformClosingAsync(
                dto.SedeId,
                _currentUserService.UserId,
                dto.Observaciones,
                dto.Detalles,
                ct
            );
            return Ok(new { Success = true });
        }

        [HttpDelete("insumos/{id}")]
        public async Task<IActionResult> DeleteInsumo(Guid id, CancellationToken ct)
        {
            var insumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == id, ct);
            if (insumo == null) return NotFound();

            insumo.SoftDelete();
            await _context.SaveChangesAsync(ct);
            return NoContent();
        }

        [HttpPost("insumos/{id}/restaurar")]
        public async Task<IActionResult> RestoreInsumo(Guid id, CancellationToken ct)
        {
            var insumo = await _context.Insumos
                .Include(i => i.UnidadMedidaNav)
                .FirstOrDefaultAsync(i => i.Id == id, ct);
            if (insumo == null) return NotFound();

            insumo.Restaurar();
            await _context.SaveChangesAsync(ct);
            return Ok(new
            {
                insumo.Id,
                insumo.Codigo,
                insumo.Nombre,
                StockActual = insumo.StockActual,
                UnidadMedidaBase = insumo.UnidadMedidaNav.Nombre.ToString(),
                insumo.CostoUnitarioBaseUSD,
                insumo.PermiteFraccionamiento,
                Categoria = insumo.CategoriaInsumo?.Nombre,
                insumo.CategoriaInsumoId,
                insumo.IsDeleted,
                insumo.OcultoEnTraslados
            });
        }

        [HttpPost("compras")]
        public async Task<IActionResult> RecordPurchase([FromBody] RecordPurchaseDto dto, CancellationToken ct)
        {
            if (dto.Items == null || !dto.Items.Any())
            {
                return BadRequest(new { Message = "No hay ítems en la compra." });
            }

            // Anti-duplicidad: Validar que no exista ya una factura activa (no anulada) registrada para el mismo proveedor
            var numFacturaClean = dto.NumeroFactura?.Trim();
            if (!string.IsNullOrWhiteSpace(numFacturaClean))
            {
                var queryExistente = _context.OrdenesCompraInventario
                    .Where(o => !o.Anulada && o.Estado != "Anulada" && o.NumeroFactura.ToLower() == numFacturaClean.ToLower());

                if (dto.ProveedorId.HasValue && dto.ProveedorId.Value != Guid.Empty)
                {
                    queryExistente = queryExistente.Where(o => o.ProveedorId == dto.ProveedorId.Value);
                }
                else
                {
                    queryExistente = queryExistente.Where(o => o.ProveedorId == null);
                }

                if (await queryExistente.AnyAsync(ct))
                {
                    var provDesc = !string.IsNullOrWhiteSpace(dto.ProveedorNombre) ? $" para el proveedor '{dto.ProveedorNombre}'" : "";
                    return BadRequest(new { Message = $"Ya existe una factura activa registrada con el número '{numFacturaClean}'{provDesc}." });
                }
            }

            var principalSedeId = SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;
            var tasa = (dto.TasaCambio.HasValue && dto.TasaCambio.Value > 0) ? dto.TasaCambio.Value : 1m;

            decimal totalBaseImponibleUSD = 0m;
            decimal totalExentoUSD = 0m;
            var movimientosCreados = new List<MovimientoInsumo>();

            foreach (var item in dto.Items)
            {
                var insumo = await _context.Insumos
                    .Include(i => i.UnidadMedidaNav)
                    .FirstOrDefaultAsync(i => i.Id == item.InsumoId, ct);
                if (insumo == null)
                {
                    return BadRequest(new { Message = $"No se encontró el insumo con ID {item.InsumoId}." });
                }

                if (item.Cantidad <= 0)
                {
                    return BadRequest(new { Message = $"La cantidad a ingresar para el insumo '{insumo.Nombre}' debe ser mayor a 0." });
                }

                // Subtotal exacto del ítem (respetando subtotal enviado por cliente o calculando con AwayFromZero)
                var subtotalItem = item.SubtotalUSD.HasValue && item.SubtotalUSD.Value > 0
                    ? item.SubtotalUSD.Value
                    : Math.Round(item.Cantidad * item.PrecioCostoUSD, 2, MidpointRounding.AwayFromZero);

                decimal pctIva = 0m;
                if (item.AplicaIva)
                {
                    pctIva = item.PorcentajeIva >= 0 ? item.PorcentajeIva : 16.00m;
                }

                if (pctIva > 0)
                {
                    totalBaseImponibleUSD += subtotalItem;
                }
                else
                {
                    totalExentoUSD += subtotalItem;
                }

                // 3FN: solo actualizar datos de precio; la categoría se gestiona vía CategoriaInsumoId
                insumo.ActualizarDetalles(insumo.Nombre, item.PrecioCostoUSD);

                var stockSede = await _context.StocksSedes
                    .FirstOrDefaultAsync(s => s.InsumoId == item.InsumoId && s.SedeId == principalSedeId, ct);
                if (stockSede == null)
                {
                    stockSede = new StockSede(item.InsumoId, principalSedeId, 0);
                    _context.StocksSedes.Add(stockSede);
                }

                stockSede.RegistrarMovimientoStock(item.Cantidad, insumo.PermiteFraccionamiento);

                var descPres = !string.IsNullOrWhiteSpace(item.PresentacionCompra) ? $" [Pres: {item.PresentacionCompra.Trim()}]" : "";
                var descIva = pctIva > 0 ? $" [IVA {pctIva:0.##}%]" : " [Exento]";
                var costoUnitBs = Math.Round(item.PrecioCostoUSD * tasa, 2, MidpointRounding.AwayFromZero);
                var descTasa = tasa > 1m ? $" (Bs. {costoUnitBs:N2} @ Tasa: {tasa:N4} Bs/$)" : "";
                var itemMedidaEnum = (UnidadMedidaEnum)(insumo.UnidadMedidaNav != null ? insumo.UnidadMedidaNav.Id : insumo.UnidadMedidaId);
                var currentUserId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
                    ? _currentUserService.UserId
                    : null;
                var mov = new MovimientoInsumo(
                    item.InsumoId,
                    principalSedeId,
                    TipoMovimientoInsumo.Ingreso,
                    new MovimientoCantidades(item.Cantidad, itemMedidaEnum),
                    $"Compra de insumos registrada a costo unitario ${item.PrecioCostoUSD} USD{descTasa}.{descPres}{descIva} Prov: {dto.ProveedorNombre ?? "General"}",
                    currentUserId
                );
                _context.MovimientosInsumo.Add(mov);
                movimientosCreados.Add(mov);
            }

            // Cálculo y Desglose Tributario (SENIAT)
            var descuento = dto.MontoDescuentoUSD.HasValue && dto.MontoDescuentoUSD.Value > 0 ? dto.MontoDescuentoUSD.Value : 0m;
            if (descuento < 0)
            {
                return BadRequest(new { Message = "El monto de descuento no puede ser negativo." });
            }

            var subtotalBruto = totalBaseImponibleUSD + totalExentoUSD;
            if (descuento > subtotalBruto)
            {
                return BadRequest(new { Message = "El monto de descuento no puede ser superior al subtotal de la compra." });
            }

            decimal totalMontoIvaUSD;
            if (dto.BaseImponibleUSD.HasValue && dto.TotalIvaUSD.HasValue && dto.TotalFacturaUSD.HasValue)
            {
                // Validación defensiva de centavos por tasa con totales proyectados en el cliente (considerando descuento)
                if (Math.Abs(dto.BaseImponibleUSD.Value - totalBaseImponibleUSD) <= 0.05m ||
                    Math.Abs(dto.BaseImponibleUSD.Value - (totalBaseImponibleUSD - descuento)) <= 0.05m)
                {
                    totalBaseImponibleUSD = dto.BaseImponibleUSD.Value;
                }
                if (dto.BaseExentaUSD.HasValue && (
                    Math.Abs(dto.BaseExentaUSD.Value - totalExentoUSD) <= 0.05m ||
                    Math.Abs(dto.BaseExentaUSD.Value - (totalExentoUSD - descuento)) <= 0.05m))
                {
                    totalExentoUSD = dto.BaseExentaUSD.Value;
                }
                totalMontoIvaUSD = dto.TotalIvaUSD.Value;
            }
            else
            {
                if (descuento > 0)
                {
                    if (totalBaseImponibleUSD == 0m)
                    {
                        totalExentoUSD = Math.Max(0m, totalExentoUSD - descuento);
                    }
                    else if (totalExentoUSD == 0m)
                    {
                        totalBaseImponibleUSD = Math.Max(0m, totalBaseImponibleUSD - descuento);
                    }
                    else
                    {
                        var ratioExento = subtotalBruto > 0 ? (totalExentoUSD / subtotalBruto) : 0m;
                        totalExentoUSD = Math.Round(totalExentoUSD - (descuento * ratioExento), 2, MidpointRounding.AwayFromZero);
                        totalBaseImponibleUSD = Math.Round(totalBaseImponibleUSD - (descuento * (1m - ratioExento)), 2, MidpointRounding.AwayFromZero);
                    }
                }

                // Agrupación de IVA por alícuota con redondeo AwayFromZero
                var itemsGravados = dto.Items.Where(i => i.AplicaIva).ToList();
                var porcentajes = itemsGravados.Select(i => i.PorcentajeIva >= 0 ? i.PorcentajeIva : 16.00m).Distinct().ToList();
                decimal ivaAcumulado = 0m;
                foreach (var pct in porcentajes)
                {
                    var baseAlicuota = itemsGravados
                        .Where(i => (i.PorcentajeIva >= 0 ? i.PorcentajeIva : 16.00m) == pct)
                        .Sum(i => i.SubtotalUSD ?? Math.Round(i.Cantidad * i.PrecioCostoUSD, 2, MidpointRounding.AwayFromZero));
                    ivaAcumulado += Math.Round(baseAlicuota * (pct / 100m), 2, MidpointRounding.AwayFromZero);
                }
                totalMontoIvaUSD = ivaAcumulado;
            }

            var numFact = !string.IsNullOrWhiteSpace(numFacturaClean) ? numFacturaClean : $"FAC-{VenezuelaTimeHelper.Now():yyyyMMddHHmmss}";
            var retencion = dto.PorcentajeRetencionIva ?? 75.00m; // Default estándar SENIAT 75%
            var desglose = new DesgloseTributario(totalBaseImponibleUSD, totalExentoUSD, totalMontoIvaUSD, retencion, descuento);

            var totalFacturaUSD = Math.Round(totalBaseImponibleUSD + totalExentoUSD + totalMontoIvaUSD, 2, MidpointRounding.AwayFromZero);
            if (totalFacturaUSD <= 0)
            {
                return BadRequest(new { Message = "El monto total de la factura o compra debe ser mayor a cero. Verifique los precios de los insumos." });
            }

            var totalFacturaBs = Math.Round(totalFacturaUSD * tasa, 2, MidpointRounding.AwayFromZero);
            var montoRetenidoUSD = Math.Round(totalMontoIvaUSD * (retencion / 100m), 2, MidpointRounding.AwayFromZero);
            var netoPagarUSD = Math.Round(totalFacturaUSD - montoRetenidoUSD, 2, MidpointRounding.AwayFromZero);
            var netoPagarBs = Math.Round(netoPagarUSD * tasa, 2, MidpointRounding.AwayFromZero);

            var descDesc = descuento > 0 ? $" Descuento volumen: ${descuento:N2} USD." : "";
            var obs = $"Ingreso de compra registrado por {_currentUserService.UserId}.{descDesc} Retención IVA: {retencion}%. Tasa vinculada: {tasa:N4} Bs/$. Total Factura: Bs. {totalFacturaBs:N2} (${totalFacturaUSD:N2} USD). Neto por pagar: Bs. {netoPagarBs:N2} (${netoPagarUSD:N2} USD).";

            Guid? proveedorIdValido = null;
            if (dto.ProveedorId.HasValue && dto.ProveedorId.Value != Guid.Empty)
            {
                try
                {
                    if (_context.Proveedores != null && await _context.Proveedores.AnyAsync(p => p.Id == dto.ProveedorId.Value, ct))
                    {
                        proveedorIdValido = dto.ProveedorId.Value;
                    }
                }
                catch (Exception exProv)
                {
                    _logger.LogWarning(exProv, "Aviso al verificar existencia del proveedor {ProveedorId}.", dto.ProveedorId.Value);
                    proveedorIdValido = null;
                }
            }

            var ordenCompra = new OrdenCompraInventario(
                numFact,
                VenezuelaTimeHelper.Now(),
                desglose,
                proveedorIdValido,
                obs,
                tasaCambio: tasa
            );
            _context.OrdenesCompraInventario.Add(ordenCompra);

            if (dto.PagadoDeContado && ordenCompra.MontoTotalUSD > 0m)
            {
                var metodoPago = !string.IsNullOrWhiteSpace(dto.MetodoPago)
                    ? dto.MetodoPago.Trim()
                    : "Contado";
                var referenciaPago = !string.IsNullOrWhiteSpace(dto.ReferenciaPago)
                    ? dto.ReferenciaPago.Trim()
                    : $"CONTADO-{numFact}";
                var obsPago = !string.IsNullOrWhiteSpace(dto.ObservacionesPago)
                    ? dto.ObservacionesPago.Trim()
                    : "Pago de contado registrado al ingresar la compra";
                var usuarioPagoId = _currentUserService.UserId?.ToString()
                    ?? _currentUserService.UserName
                    ?? "admin";

                var pagoContado = ordenCompra.RegistrarAbono(
                    ordenCompra.MontoTotalUSD,
                    tasa,
                    metodoPago,
                    referenciaPago,
                    usuarioPagoId,
                    obsPago);

                if (_context.PagosProveedores != null)
                {
                    bool yaRastreado = false;
                    try
                    {
                        yaRastreado = _context.Entry(pagoContado).State != EntityState.Detached;
                    }
                    catch
                    {
                        yaRastreado = false;
                    }

                    if (!yaRastreado)
                    {
                        _context.PagosProveedores.Add(pagoContado);
                    }
                }
            }

            foreach (var mov in movimientosCreados)
            {
                mov.VincularOrdenCompra(ordenCompra.Id);
            }

            // Persistencia Atómica Única con resiliencia ante bases de datos sin migración de columnas nuevas
            try
            {
                await EnsureMontoDescuentoColumnAsync(ct);
                await _context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("Unknown column", StringComparison.OrdinalIgnoreCase) == true || ex.InnerException?.Message.Contains("MontoDescuentoUSD", StringComparison.OrdinalIgnoreCase) == true)
            {
                _logger.LogWarning(ex, "Columnas de OrdenesCompraInventario/MovimientosInsumo ausentes en BD MySQL. Aplicando remediación DDL automática...");
                _montoDescuentoColumnEnsured = false;
                await EnsureMontoDescuentoColumnAsync(ct);
                await _context.SaveChangesAsync(ct);
            }

            return Ok(new
            {
                Success = true,
                OrdenCompraId = ordenCompra.Id,
                EstadoOrden = ordenCompra.Estado,
                PagadoDeContado = dto.PagadoDeContado
            });
        }

        private static bool _montoDescuentoColumnEnsured = false;
        private async Task EnsureMontoDescuentoColumnAsync(CancellationToken ct)
        {
            if (_montoDescuentoColumnEnsured) return;
            try
            {
                if (_context.Database.IsMySql())
                {
                    var connection = _context.Database.GetDbConnection();
                    var wasClosed = connection.State != global::System.Data.ConnectionState.Open;
                    if (wasClosed)
                    {
                        await connection.OpenAsync(ct);
                    }

                    var ddlColumns = new (string Table, string Column, string Ddl)[]
                    {
                        ("OrdenesCompraInventario", "MontoDescuentoUSD", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MontoDescuentoUSD` decimal(18,2) NOT NULL DEFAULT 0.00;"),
                        ("OrdenesCompraInventario", "Anulada", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `Anulada` tinyint(1) NOT NULL DEFAULT 0;"),
                        ("OrdenesCompraInventario", "FechaAnulacion", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `FechaAnulacion` datetime(6) NULL;"),
                        ("OrdenesCompraInventario", "UsuarioAnulacionId", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `UsuarioAnulacionId` char(36) COLLATE ascii_general_ci NULL;"),
                        ("OrdenesCompraInventario", "MotivoAnulacion", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `MotivoAnulacion` varchar(500) NULL;"),
                        ("OrdenesCompraInventario", "EstadoPrevioAnulacion", "ALTER TABLE `OrdenesCompraInventario` ADD COLUMN `EstadoPrevioAnulacion` varchar(50) NULL;"),
                        ("MovimientosInsumo", "OrdenCompraId", "ALTER TABLE `MovimientosInsumo` ADD COLUMN `OrdenCompraId` char(36) COLLATE ascii_general_ci NULL;")
                    };

                    foreach (var (table, col, ddl) in ddlColumns)
                    {
                        using var checkCmd = connection.CreateCommand();
                        checkCmd.CommandText = @"
                            SELECT COUNT(*) FROM information_schema.COLUMNS 
                            WHERE TABLE_SCHEMA = DATABASE() 
                            AND TABLE_NAME = @tName 
                            AND COLUMN_NAME = @cName;";
                        var pT = checkCmd.CreateParameter();
                        pT.ParameterName = "@tName";
                        pT.Value = table;
                        checkCmd.Parameters.Add(pT);
                        var pC = checkCmd.CreateParameter();
                        pC.ParameterName = "@cName";
                        pC.Value = col;
                        checkCmd.Parameters.Add(pC);

                        var countObj = await checkCmd.ExecuteScalarAsync(ct);
                        var count = Convert.ToInt32(countObj);
                        if (count == 0)
                        {
                            using var alterCmd = connection.CreateCommand();
                            alterCmd.CommandText = ddl;
                            await alterCmd.ExecuteNonQueryAsync(ct);
                            _logger.LogInformation("Columna {Col} agregada exitosamente a {Table}.", col, table);
                        }
                    }

                    _montoDescuentoColumnEnsured = true;
                }
                else
                {
                    _montoDescuentoColumnEnsured = true;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Aviso durante la verificación resiliente de columnas en OrdenesCompraInventario.");
            }
        }

        [HttpGet("proveedores")]
        public async Task<IActionResult> GetProveedores([FromQuery] string? q, CancellationToken ct)
        {
            try
            {
                var queryable = _context.Proveedores.AsNoTracking().Where(p => p.Activo);
                if (!string.IsNullOrWhiteSpace(q))
                {
                    var term = q.Trim().ToLower();
                    queryable = queryable.Where(p => p.RazonSocial.ToLower().Contains(term) || p.RIF.ToLower().Contains(term));
                }

                var proveedores = await queryable.OrderBy(p => p.RazonSocial).Take(50).ToListAsync(ct);
                return Ok(proveedores);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo consultar proveedores de la base de datos MySQL.");
                return Ok(new List<SistemaSatHospitalario.Core.Domain.Entities.Admision.Proveedor>());
            }
        }

        [HttpPost("proveedores")]
        public async Task<IActionResult> CreateProveedor([FromBody] CreateProveedorDto dto, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(dto.RIF))
                return BadRequest(new { Message = "El RIF es requerido." });
            if (string.IsNullOrWhiteSpace(dto.RazonSocial))
                return BadRequest(new { Message = "La razón social es requerida." });

            var rifClean = dto.RIF.Trim().ToUpperInvariant();
            try
            {
                if (await _context.Proveedores.AnyAsync(p => p.RIF == rifClean, ct))
                {
                    return BadRequest(new { Message = $"Ya existe un proveedor registrado con el RIF {rifClean}." });
                }

                var retencion = (dto.PorcentajeRetencionIva.HasValue && dto.PorcentajeRetencionIva.Value >= 0 && dto.PorcentajeRetencionIva.Value <= 100)
                    ? dto.PorcentajeRetencionIva.Value
                    : 75.00m;

                var proveedor = new SistemaSatHospitalario.Core.Domain.Entities.Admision.Proveedor(dto.RIF, dto.RazonSocial, dto.Direccion, dto.Telefono, retencion);
                _context.Proveedores.Add(proveedor);
                await _context.SaveChangesAsync(ct);

                return Ok(proveedor);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al crear proveedor en la base de datos.");
                return BadRequest(new { Message = "Error al guardar el proveedor. Asegúrese de ejecutar el script SQL manual para crear la tabla 'Proveedores' en MySQL." });
            }
        }

        // --- RECETAS / BOM ENDPOINTS ---

        [HttpGet("recetas")]
        public async Task<IActionResult> GetRecetas(CancellationToken ct)
        {
            try
            {
                var recetas = await (from r in _context.ServiciosInsumoRecetas.AsNoTracking()
                                     join i in _context.Insumos.AsNoTracking() on r.InsumoId equals i.Id into ri
                                     from i in ri.DefaultIfEmpty()
                                     select new
                                     {
                                         Id = r.Id,
                                         ServicioClinicoId = r.ServicioClinicoId,
                                         InsumoId = r.InsumoId,
                                         InsumoNombre = i != null ? i.Nombre : "Insumo Desconocido",
                                         Cantidad = r.Cantidad,
                                         UnidadMedidaConsumo = r.UnidadMedidaNav.Nombre
                                     }).ToListAsync(ct);

                return Ok(recetas);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al obtener recetas de insumos.");
                return Ok(new List<object>());
            }
        }

        [HttpPost("recetas")]
        public async Task<IActionResult> CreateReceta([FromBody] CreateRecetaDto dto, CancellationToken ct)
        {
            if (dto == null || dto.ServicioClinicoId == Guid.Empty || dto.InsumoId == Guid.Empty || dto.Cantidad <= 0)
            {
                return BadRequest(new { Message = "Parámetros inválidos para registrar la receta." });
            }

            var servicio = await _context.ServiciosClinicos.FirstOrDefaultAsync(s => s.Id == dto.ServicioClinicoId, ct);
            var insumo = await _context.Insumos
                .Include(i => i.UnidadMedidaNav)
                .FirstOrDefaultAsync(i => i.Id == dto.InsumoId, ct);
            if (servicio == null || insumo == null)
            {
                return NotFound(new { Message = "El servicio clínico o el insumo no existen." });
            }

            var unidad = UnidadMedidaConstants.ParseToEnum(dto.UnidadMedidaConsumo ?? insumo.UnidadMedidaNav?.Nombre);

            var existingReceta = await _context.ServiciosInsumoRecetas
                .FirstOrDefaultAsync(r => r.ServicioClinicoId == servicio.Id && r.InsumoId == insumo.Id, ct);

            ServicioInsumoReceta receta;
            if (existingReceta != null)
            {
                existingReceta.ActualizarReceta(dto.Cantidad, unidad);
                receta = existingReceta;
            }
            else
            {
                receta = new ServicioInsumoReceta(
                    servicio.Id,
                    insumo.Id,
                    dto.Cantidad,
                    unidad
                );
                _context.ServiciosInsumoRecetas.Add(receta);
            }

            await _context.SaveChangesAsync(ct);

            // La navegación UnidadMedidaNav de la receta no está cargada tras SaveChanges;
            // se resuelve el nombre desde el catálogo por FK (3FN).
            var unidadMedidaRecetaNombre = await _context.UnidadesMedida
                .Where(u => u.Id == receta.UnidadMedidaConsumoId)
                .Select(u => u.Nombre)
                .FirstOrDefaultAsync(ct) ?? UnidadMedidaConstants.ToCodigo(receta.UnidadMedidaConsumoId);

            return Ok(new
                {
                    Id = receta.Id,
                    ServicioClinicoId = receta.ServicioClinicoId,
                    InsumoId = receta.InsumoId,
                    InsumoNombre = insumo.Nombre,
                    Cantidad = receta.Cantidad,
                    UnidadMedidaConsumo = unidadMedidaRecetaNombre
                });
        }

        [HttpDelete("recetas/{id}")]
        public async Task<IActionResult> DeleteReceta(Guid id, CancellationToken ct)
        {
            var receta = await _context.ServiciosInsumoRecetas.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (receta == null) return NotFound(new { Message = "Receta no encontrada." });

            _context.ServiciosInsumoRecetas.Remove(receta);
            await _context.SaveChangesAsync(ct);
            return Ok(new { Message = "Receta eliminada con éxito." });
        }
        [HttpPost("movimientos")]
        public async Task<IActionResult> RecordMovement([FromBody] RecordMovementDto dto, CancellationToken ct)
        {
            if (dto == null || dto.InsumoId == Guid.Empty || dto.SedeId == Guid.Empty)
                return BadRequest(new { Message = "Insumo, sede y datos del movimiento son requeridos." });

            if (dto.CantidadOriginal <= 0)
                return BadRequest(new { Message = "La cantidad debe ser mayor a 0." });

            // Uso directo de la extensión del dominio existente
            var tipoMov = TipoMovimientoInsumoExtensions.Parse(dto.TipoMovimiento);

            if (!tipoMov.HasValue)
                return BadRequest(new { Message = $"El tipo de movimiento '{dto.TipoMovimiento}' no es válido." });

            var movementParams = new RecordMovementParams(
                dto.InsumoId,
                dto.SedeId,
                tipoMov.Value.ToString(),
                dto.CantidadOriginal,
                dto.UnidadMedidaOriginal,
                _currentUserService.UserId,
                dto.Motivo ?? string.Empty
            );

            await _inventoryService.RecordMovementAsync(movementParams, ct);

            return Ok(new { Success = true, Message = "Movimiento registrado exitosamente." });
        }

        [HttpGet("reporte/exportar")]
        public async Task<IActionResult> ExportarReporteInventario(
            [FromQuery] Guid? sedeId = null,
            [FromQuery] Guid? categoriaInsumoId = null,
            [FromQuery] bool soloConExistencia = false,
            [FromQuery] bool soloDiferentesDeCero = false,
            [FromQuery] string? search = null,
            [FromQuery] string formato = "excel",
            CancellationToken ct = default)
        {
            var bytes = await _mediator.Send(new ExportInventoryReportQuery
            {
                SedeId = sedeId,
                CategoriaInsumoId = categoriaInsumoId,
                SoloConExistencia = soloConExistencia,
                SoloDiferentesDeCero = soloDiferentesDeCero,
                Search = search,
                Formato = formato
            }, ct);

            var fecha = DateTime.Now.ToString("yyyyMMdd_HHmm");
            if (string.Equals(formato, "pdf", StringComparison.OrdinalIgnoreCase))
            {
                return File(bytes, "application/pdf", $"Reporte_Inventario_{fecha}.pdf");
            }

            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Reporte_Inventario_{fecha}.xlsx");
        }
    }

    public class CreateRecetaDto
    {
        public Guid ServicioClinicoId { get; set; }
        public Guid InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public string? UnidadMedidaConsumo { get; set; }
    }

    public class CreateProveedorDto
    {
        public string RIF { get; set; } = string.Empty;
        public string RazonSocial { get; set; } = string.Empty;
        public string? Direccion { get; set; }
        public string? Telefono { get; set; }
        public decimal? PorcentajeRetencionIva { get; set; } = 75.00m;
    }

    public class CreateInsumoDto
    {
        public string Codigo { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public decimal StockInicial { get; set; }
        public decimal StockMinimo { get; set; } = 0m;
        public UnidadMedidaEnum UnidadMedidaBase { get; set; }
        public decimal CostoUnitarioBaseUSD { get; set; }
        public bool PermiteFraccionamiento { get; set; } = true;
        public string Categoria { get; set; } = TipoServicioConstants.CategoriaMedicamento;
        /// <summary>3FN: FK al catálogo CategoriasInsumo. Si se envía, tiene prioridad sobre el texto Categoria.</summary>
        public Guid? CategoriaInsumoId { get; set; }
    }

    public class UpdateInsumoDto
    {
        public string Nombre { get; set; } = string.Empty;
        public UnidadMedidaEnum UnidadMedidaBase { get; set; }
        public decimal CostoUnitarioBaseUSD { get; set; }
        public decimal? StockMinimo { get; set; }
        public bool PermiteFraccionamiento { get; set; } = true;
        public string Categoria { get; set; } = TipoServicioConstants.CategoriaMedicamento;
        /// <summary>3FN: FK al catálogo CategoriasInsumo. Si se envía, tiene prioridad sobre el texto Categoria.</summary>
        public Guid? CategoriaInsumoId { get; set; }
    }

    public class UpdateStockSedeLimitesDto
    {
        public Guid InsumoId { get; set; }
        public Guid SedeId { get; set; }
        public decimal? StockMinimo { get; set; }
        public decimal? StockMaximo { get; set; }
    }

    public class CreateCategoriaInsumoDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Codigo { get; set; }
    }

    public class UpdateCategoriaInsumoDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string? Codigo { get; set; }
        public bool? Activo { get; set; }
    }

    public class CreatePrincipioActivoDto
    {
        public string Nombre { get; set; } = string.Empty;
    }

    public class VincularPrincipioActivoDto
    {
        public Guid PrincipioActivoId { get; set; }
        public string Concentracion { get; set; } = string.Empty;
    }

    public class RegistrarDescarteRequestDto
    {
        public Guid InsumoId { get; set; }
        public Guid? SedeId { get; set; }
        public decimal Cantidad { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class RecordPurchaseDto
    {
        public Guid? SedeId { get; set; }
        public Guid? ProveedorId { get; set; }
        public string? ProveedorNombre { get; set; }
        public string? NumeroFactura { get; set; }
        public decimal? TasaCambio { get; set; }
        public decimal? PorcentajeRetencionIva { get; set; } = 75.00m;
        public decimal? BaseImponibleUSD { get; set; }
        public decimal? BaseExentaUSD { get; set; }
        public decimal? TotalIvaUSD { get; set; }
        public decimal? TotalFacturaUSD { get; set; }
        public decimal? MontoDescuentoUSD { get; set; }
        public decimal? PorcentajeDescuento { get; set; }
        public bool PagadoDeContado { get; set; } = false;
        public string? MetodoPago { get; set; }
        public string? ReferenciaPago { get; set; }
        public string? ObservacionesPago { get; set; }
        public List<PurchaseItemDto> Items { get; set; } = new();
    }

    public class PurchaseItemDto
    {
        public Guid InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public decimal PrecioCostoUSD { get; set; }
        public decimal? SubtotalUSD { get; set; }
        public decimal? SubtotalBs { get; set; }
        public bool AplicaIva { get; set; } = true;
        public decimal PorcentajeIva { get; set; } = 16.00m;
        public string? PresentacionCompra { get; set; }
    }

    public class RecordMovementDto
    {
        public Guid InsumoId { get; set; }
        public Guid SedeId { get; set; }
        public string TipoMovimiento { get; set; } = string.Empty;
        public decimal CantidadOriginal { get; set; }
        public UnidadMedidaEnum UnidadMedidaOriginal { get; set; }
        public string? Usuario { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class PerformClosingDto
    {
        public Guid SedeId { get; set; }
        public string? Usuario { get; set; }
        public string Observaciones { get; set; } = string.Empty;
        public List<CierreDetalleInputDto> Detalles { get; set; } = new();
    }
}
