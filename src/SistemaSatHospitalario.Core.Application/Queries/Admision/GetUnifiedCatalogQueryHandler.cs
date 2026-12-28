using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Policies;
using Microsoft.Extensions.Logging;

namespace SistemaSatHospitalario.Core.Application.Queries.Admision
{
    public class GetUnifiedCatalogQueryHandler : IRequestHandler<GetUnifiedCatalogQuery, List<CatalogItemDto>>
    {
        private const string TipoLaboratorioConst = "LABORATORIO";
        private const string TipoServicioConst = "SERVICIO";
        private readonly IApplicationDbContext _context;
        private readonly ILegacyLabRepository _legacyRepository;
        private readonly ILogger<GetUnifiedCatalogQueryHandler> _logger;

        public GetUnifiedCatalogQueryHandler(IApplicationDbContext context, ILegacyLabRepository legacyRepository, ILogger<GetUnifiedCatalogQueryHandler> logger)
        {
            _context = context;
            _legacyRepository = legacyRepository;
            _logger = logger;
        }

        public async Task<List<CatalogItemDto>> Handle(GetUnifiedCatalogQuery request, CancellationToken cancellationToken)
        {
            var result = new List<CatalogItemDto>();

            // Obtener la tasa de cambio más reciente
            var tasa = await _context.TasaCambio
                .OrderByDescending(t => t.Fecha)
                .Select(t => t.Monto)
                .FirstOrDefaultAsync(cancellationToken);

            if (tasa <= 0) tasa = 1; // Fallback de seguridad

            // 1. Obtener servicios nativos (RX, Consultas, etc.)
            // V11.16 Senior Fix: Filtramos por Categoría, no por Descripción (Evita colisiones con stubs de $0.00)
            var queryServicios = _context.ServiciosClinicos
                .AsSplitQuery()
                .Include(s => s.Sugerencias)
                .Include(s => s.HonorariosMedicos)
                    .ThenInclude(hm => hm.Medico)
                .AsQueryable();

            if (!request.IncluirInactivos)
            {
                queryServicios = queryServicios.Where(s => s.Activo);
            }

            var serviciosNativos = await queryServicios.ToListAsync(cancellationToken);

            // 2. Obtener precios por convenio si aplica
            var preciosConvenio = new Dictionary<Guid, decimal>();
            if (request.ConvenioId.HasValue)
            {
                preciosConvenio = await _context.PreciosServicioConvenio
                    .Where(p => p.SeguroConvenioId == request.ConvenioId.Value)
                    .ToDictionaryAsync(p => p.ServicioClinicoId, p => p.PrecioDiferencial, cancellationToken);
            }

            var recetasList = await (from r in _context.ServiciosInsumoRecetas.AsNoTracking()
                                     join i in _context.Insumos.AsNoTracking() on r.InsumoId equals i.Id into ri
                                     from i in ri.DefaultIfEmpty()
                                     select new ServicioInsumoRecetaDto
                                     {
                                         Id = r.Id,
                                         ServicioClinicoId = r.ServicioClinicoId,
                                         InsumoId = r.InsumoId,
                                         InsumoNombre = i != null ? i.Nombre : "Insumo Desconocido",
                                         InsumoCodigo = i != null ? i.Codigo : "",
                                         Cantidad = r.Cantidad,
                                         UnidadMedidaConsumo = r.UnidadMedidaNav.Nombre.ToString()
                                     })
                                     .ToListAsync(cancellationToken);

            var recetasDict = recetasList
                .GroupBy(r => r.ServicioClinicoId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Stock de componentes BOM: la disponibilidad del combo la determina su componente limitante.
            var bomInsumoIds = recetasList.Select(r => r.InsumoId).Distinct().ToArray();
            var bomStocksByInsumo = new Dictionary<Guid, decimal>();
            if (bomInsumoIds.Length > 0)
            {
                var bomInsumos = await _context.Insumos
                    .AsNoTracking()
                    .Include(i => i.StocksPorSede)
                    .Where(i => bomInsumoIds.Contains(i.Id) && !i.IsDeleted)
                    .ToListAsync(cancellationToken);

                foreach (var insumo in bomInsumos)
                {
                    var stockDisponible = request.SedeId.HasValue && request.SedeId.Value != Guid.Empty
                        ? (insumo.StocksPorSede?.Where(stock => stock.SedeId == request.SedeId.Value).Sum(stock => stock.StockActual) ?? 0m)
                        : (insumo.StocksPorSede?.Sum(stock => stock.StockActual) ?? 0m);
                    bomStocksByInsumo[insumo.Id] = stockDisponible;
                }
            }

            // 3. Mapear servicios nativos (Asumimos PrecioBase en USD)
            foreach (var s in serviciosNativos)
            {
                var editorType = ResolveEditorType(s.TipoServicio, false);
                var itemRecetas = recetasDict.ContainsKey(s.Id) ? recetasDict[s.Id] : new List<ServicioInsumoRecetaDto>();
                var esComboBom = ServiceClassificationPolicy.EsComboBom(itemRecetas.Count);
                var stockCombo = esComboBom
                    ? itemRecetas
                        .Select(linea => linea.Cantidad > 0 && bomStocksByInsumo.TryGetValue(linea.InsumoId, out var stockComponente)
                            ? Math.Floor(stockComponente / linea.Cantidad)
                            : 0m)
                        .DefaultIfEmpty(0m)
                        .Min()
                    : 0m;

                if (request.SoloConStock && esComboBom && stockCombo <= 0)
                {
                    continue;
                }

                var honorariosDtoList = s.HonorariosMedicos.Select(hm => new DoctorHonorarioDto
                {
                    MedicoId = hm.MedicoId,
                    MedicoNombre = hm.Medico?.Nombre ?? "Desconocido",
                    Honorario = hm.MontoHonorario
                }).ToList();

                var item = new CatalogItemDto
                {
                    Id = s.Id.ToString(),
                    Codigo = s.Codigo,
                    Descripcion = s.Descripcion,
                    Tipo = editorType,
                    // Preservar 0 como Servicio General; no reinterpretarlo como Insumo (5).
                    TipoServicioId = s.TipoServicioId,
                    EditorType = editorType,
                    CategoryId = (int)s.Category,
                    EsLegacy = false,
                    Activo = s.Activo,
                    RequiereInventario = ServiceClassificationPolicy.RequiereDeduccionInventario(s.RequiereInventario, itemRecetas.Count),
                    EsInventariable = ServiceClassificationPolicy.RequiereDeduccionInventario(s.RequiereInventario, itemRecetas.Count),
                    EsComboBom = esComboBom,
                    StockActual = stockCombo,
                    PrecioUsd = preciosConvenio.ContainsKey(s.Id) ? preciosConvenio[s.Id] : s.PrecioBase,
                    HonorarioBase = s.HonorarioBase,
                    HonorariumCategory = s.HonorariumCategory,
                    EspecialidadId = s.EspecialidadId,
                    ServicioInformeId = s.ServicioInformeId,
                    EsServicioInforme = s.EsServicioInforme || s.TipoServicioId == TipoServicioConstants.Informe,
                    SugerenciasIds = s.Sugerencias.Select(sg => sg.ServicioSugeridoId.ToString()).ToList(),
                    HonorariosMedicos = honorariosDtoList,
                    HonorariosEspecificos = honorariosDtoList,
                    RecetaInsumos = itemRecetas,
                    Receta = itemRecetas,
                    InsumosReceta = itemRecetas,
                    UnidadMedida = s.UnidadMedida,
                    PermiteFraccionamiento = s.PermiteFraccionamiento && !UnidadMedidaConstants.EsUnidadEntera(s.UnidadMedida),
                    MostrarEnCompromiso = s.MostrarEnCompromiso
                };
                item.CalculatePrices(tasa);
                result.Add(item);
            }

            // 3.5. Obtener Insumos y Medicamentos directos de inventario no duplicados en ServiciosClinicos
            // Solo los servicios activos pueden desplazar insumos activos que comparten código.
            var existingCodes = new HashSet<string>(
                serviciosNativos.Where(s => s.Activo).Select(s => s.Codigo),
                StringComparer.OrdinalIgnoreCase);
            var directInsumos = await _context.Insumos
                .AsNoTracking()
                .Include(i => i.CategoriaInsumo)
                .Include(i => i.UnidadMedidaNav)
                .Include(i => i.StocksPorSede)
                .Where(i => !i.IsDeleted)
                .ToListAsync(cancellationToken);

            foreach (var insumo in directInsumos)
            {
                if (existingCodes.Contains(insumo.Codigo))
                {
                    continue;
                }

                decimal stockInSede;
                if (request.SedeId.HasValue && request.SedeId.Value != Guid.Empty)
                {
                    stockInSede = insumo.StocksPorSede != null
                        ? insumo.StocksPorSede
                            .Where(s => s.SedeId == request.SedeId.Value)
                            .Sum(s => s.StockActual)
                        : 0m;
                }
                else
                {
                    stockInSede = insumo.StocksPorSede != null && insumo.StocksPorSede.Any()
                        ? insumo.StocksPorSede.Sum(s => s.StockActual)
                        : 0m;
                }

                if (request.SoloConStock && stockInSede <= 0)
                {
                    continue;
                }

                // 3FN: preferir el nombre canónico desde la FK
                var categoriaNombre = insumo.CategoriaInsumo?.Nombre ?? string.Empty;
                var editorType = ResolveEditorType(categoriaNombre, false);
                var unidadMedidaNombre = insumo.UnidadMedidaNav?.Nombre?.ToString() ?? "UND";
                var selfReceta = new List<ServicioInsumoRecetaDto>
                {
                    new ServicioInsumoRecetaDto
                    {
                        Id = Guid.NewGuid(),
                        ServicioClinicoId = insumo.Id,
                        InsumoId = insumo.Id,
                        InsumoNombre = insumo.Nombre,
                        InsumoCodigo = insumo.Codigo,
                        Cantidad = 1m,
                        UnidadMedidaConsumo = unidadMedidaNombre
                    }
                };

                var item = new CatalogItemDto
                {
                    Id = insumo.Id.ToString(),
                    Codigo = insumo.Codigo,
                    Descripcion = insumo.Nombre,
                    Tipo = editorType,
                    TipoServicioId = TipoServicioConstants.Insumo,
                    EditorType = editorType,
                    CategoryId = (int)ServiceCategoryConstants.Insumo,
                    EsLegacy = false,
                    Activo = true,
                    PrecioUsd = insumo.CostoUnitarioBaseUSD > 0 ? insumo.CostoUnitarioBaseUSD : 1.00m,
                    HonorarioBase = 0m,
                    UnidadMedida = unidadMedidaNombre,
                    PermiteFraccionamiento = insumo.PermiteFraccionamiento 
                        && insumo.UnidadMedidaId != UnidadMedidaConstants.UnidadId 
                        && (insumo.UnidadMedidaNav == null || insumo.UnidadMedidaNav.EsFraccionable),
                    StockActual = stockInSede,
                    EsInventariable = true,
                    RequiereInventario = true,
                    EsComboBom = false,
                    RecetaInsumos = selfReceta,
                    Receta = selfReceta,
                    InsumosReceta = selfReceta
                };

                item.CalculatePrices(tasa);
                result.Add(item);
                existingCodes.Add(insumo.Codigo);
            }

            // 4. Obtener perfiles de Laboratorio del sistema Legacy
            var perfilesLegacyRaw = await _legacyRepository.GetAvailableProfilesAsync(cancellationToken);
            var perfilesLegacy = perfilesLegacyRaw ?? new();
            
            // 5. Obtener excepciones de precios para perfiles legacy
            var excepcionesPerfiles = new Dictionary<int, (decimal hnl, decimal usd)>();
            if (request.ConvenioId.HasValue)
            {
                var queryExcepciones = await _context.ConvenioPerfilPrecios
                    .Where(x => x.SeguroConvenioId == request.ConvenioId.Value && x.Activo)
                    .ToListAsync(cancellationToken);

                excepcionesPerfiles = queryExcepciones
                    .GroupBy(x => x.PerfilId)
                    .ToDictionary(g => g.Key, g => (g.First().PrecioHNL, g.First().PrecioUSD));
            }

            _logger.LogInformation("[CATALOG-DIAGNOSTIC] Native: {NativeCount}, Legacy: {LegacyCount}, Tasa: {Tasa}, Convenio: {ConvenioId}", 
                serviciosNativos.Count, perfilesLegacy.Count, tasa, request.ConvenioId);

            foreach (var p in perfilesLegacy)
            {
                // Si se solicitó excluir inactivos, omitir perfiles inactivos en legacy (Estado == 0)
                if (!request.IncluirInactivos && p.Estado == 0)
                {
                    continue;
                }

                // Estrategia USD-First (V11.16 Fallback):
                decimal finalUsd = p.PrecioDolar;
                decimal baseHnl = p.Precio;
                
                if (finalUsd <= 0 && baseHnl > 0)
                {
                    finalUsd = Math.Round(baseHnl / tasa, 2);
                    _logger.LogInformation("[LEGACY-CATALOG] Fallback HNL->USD: Perfil {IdPerfil} ({Descripcion}) -> ${FinalUsd}", 
                        p.IdPerfil, p.Descripcion, finalUsd);
                }
                else if (finalUsd <= 0 && baseHnl <= 0)
                {
                    // Fallback de Emergencia: Si la DB no tiene precio, asignamos un nominal para permitir flujo
                    // pero alertamos para corrección de datos en Legacy.
                    finalUsd = 1.00m; 
                    _logger.LogWarning("[LEGACY-CATALOG] [CRITICAL] Perfil {IdPerfil} ({Descripcion}) sin precios en DB. Asignado nominal $1.00", 
                        p.IdPerfil, p.Descripcion);
                }

                decimal? overrideHnl = null;

                // Verificación de Excepciones del Convenio
                if (excepcionesPerfiles.TryGetValue(p.IdPerfil, out var exc))
                {
                    // Si el convenio tiene un valor explícito lo usamos (incluyendo 0 si es intencional del seguro)
                    if (exc.usd > 0) finalUsd = exc.usd;
                    if (exc.hnl > 0) overrideHnl = exc.hnl;
                }

                var item = new CatalogItemDto
                {
                    Id = p.IdPerfil.ToString(),
                    Codigo = EstadoConstants.PrefixLab + p.IdPerfil,
                    Descripcion = string.IsNullOrWhiteSpace(p.Descripcion) ? $"Perfil #{p.IdPerfil}" : p.Descripcion.Trim(),
                    Tipo = TipoLaboratorioConst,
                    TipoServicioId = TipoServicioConstants.Laboratorio,
                    EditorType = TipoLaboratorioConst,
                    CategoryId = (int)ServiceCategoryConstants.Laboratory,
                    EsLegacy = true,
                    Activo = p.Estado != 0,
                    PrecioUsd = finalUsd
                };

                // Si hay un precio específico en HNL para este convenio, lo forzamos después del cálculo base
                item.CalculatePrices(tasa);
                if (overrideHnl.HasValue)
                {
                    item.PrecioBs = overrideHnl.Value;
                    item.Precio = item.PrecioBs;
                }

                result.Add(item);
            }

            return result;
        }

        public static string ResolveEditorType(string? rawTipo, bool esLegacy)
        {
            if (esLegacy) return TipoLaboratorioConst;
            if (string.IsNullOrWhiteSpace(rawTipo)) return TipoServicioConst;

            var key = rawTipo.Trim().ToUpper();
            switch (key)
            {
                case TipoServicioConst:
                    return TipoServicioConst;

                case "INFORME":
                case "INFORME MEDICO":
                case "INFORME MÉDICO":
                    return "INFORME";

                case "CONSULTA":
                case "CITAS":
                case "MEDICO":
                case "EVALUACION":
                    return "CONSULTA";

                case "LABORATORIO":
                case "LAB":
                case "EXAMEN":
                case "EXAMENES":
                case "PERFIL":
                case "ANALISIS":
                    return TipoLaboratorioConst;

                case "RX":
                case "RAYOSX":
                case "RAYOS X":
                case "RADIOGRAFIA":
                case "RADIOGRAFÍAS":
                    return "RX";

                case "TOMOGRAFIA":
                case "TOMO":
                case "TOMOGRAFÍA":
                case "IMAGEN":
                case "ECO":
                case "ECOGRAFIA":
                case "ECOGRAFÍA":
                case "ULTRASONIDO":
                case "RESONANCIA":
                case "ESTUDIO":
                case "ESTUDIOS":
                    return "TOMOGRAFIA";

                case "MEDICAMENTO":
                case "MEDICINA":
                case "INSUMO":
                case "FARMACIA":
                case "MATERIAL":
                case "SOLUCION":
                case "AMPOLLA":
                case "TAB":
                case "CAPSULA":
                    return "MEDICAMENTO";

                case "CIRUGIA":
                case "QUIRURGICO":
                case "INTERVENCION":
                case "PABELLON":
                    return "CIRUGIA";

                case "PROCEDIMIENTO":
                case "PROCEDIMIENTOS":
                case "CURACION":
                case "CURACIONES":
                case "TERAPIA":
                case "REHABILITACION":
                    return "PROCEDIMIENTO";

                case "HOSPITALARIO":
                case "HOSPITALIZACION":
                case "HOSPITALIZACIÓN":
                case "EMERGENCIA":
                case "UCI":
                case "TRASLADO":
                case "AREA":
                case "CAMAS":
                case "HABITACION":
                case "ESTANCIA":
                    return "HOSPITALARIO";

                default:
                    return "SERVICIO";
            }
        }
    }
}
