using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Common.Services
{
    public class InventoryService : IInventoryService
    {
        private const string CirugiaAdHocPrefix = "[CIRUGIA_ADHOC:";
        private readonly IApplicationDbContext _context;
        private readonly ILogger<InventoryService> _logger;

        public InventoryService(IApplicationDbContext context, ILogger<InventoryService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task DeductInventoryForServiceDetailAsync(
            DeductServiceContext context,
            CancellationToken cancellationToken)
        {
            var detalleId = context.DetalleId;
            var serviceId = context.ServiceId;
            var serviceCodigo = context.ServiceCodigo;
            var serviceDescripcion = context.ServiceDescripcion;
            var cantidadServicio = context.CantidadServicio;
            var usuarioCargaId = context.UsuarioCargaId;
            var cuentaId = context.CuentaId;
            var sedeId = context.SedeId;

            if (cantidadServicio <= 0) return;

            // Fetch recipes before evaluating RequiereInventario. A BOM is itself an explicit
            // declaration that the service consumes inventory, including legacy catalog items
            // whose RequiereInventario flag was never synchronized.
            var recipes = await _context.ServiciosInsumoRecetas
                .Include(r => r.Insumo.UnidadMedidaNav)
                .Where(r => serviceId != Guid.Empty && r.ServicioClinicoId == serviceId)
                .ToListAsync(cancellationToken);

            // Keep the opt-out behavior for services without a BOM. If one or more BOM lines
            // exist, all their components must be deducted regardless of the legacy flag.
            var baseService = await _context.ServiciosClinicos
                .FirstOrDefaultAsync(s => s.Id == serviceId || (!string.IsNullOrEmpty(serviceCodigo) && s.Codigo == serviceCodigo), cancellationToken);
            if ((recipes == null || recipes.Count == 0) && baseService != null && !baseService.RequiereInventario)
            {
                return;
            }

            if (recipes != null && recipes.Count > 0 && baseService != null && !baseService.RequiereInventario)
            {
                _logger.LogWarning(
                    "El servicio {ServicioCodigo} tiene {ComponentesBom} componentes BOM pero RequiereInventario=false. Se priorizará la receta y se descontarán sus componentes.",
                    baseService.Codigo,
                    recipes.Count);
            }

            if (recipes == null || !recipes.Any())
            {
                Insumo? directInsumo = null;
                if (_context.Insumos != null)
                {
                    directInsumo = await _context.Insumos
                        .Include(i => i.UnidadMedidaNav)
                        .FirstOrDefaultAsync(i => (serviceId != Guid.Empty && i.Id == serviceId) ||
                                                  (!string.IsNullOrEmpty(serviceCodigo) && i.Codigo == serviceCodigo), cancellationToken);
                }

                if (directInsumo != null)
                {
                    var selfRecipe = new ServicioInsumoReceta(
                        directInsumo.Id,
                        directInsumo.Id,
                        1m,
                        (UnidadMedidaEnum)directInsumo.UnidadMedidaId
                    )
                    {
                        Insumo = directInsumo
                    };
                    recipes = new List<ServicioInsumoReceta> { selfRecipe };
                }
                else
                {
                    return;
                }
            }

            var targetSedeId = sedeId;
            if (targetSedeId == null || targetSedeId == Guid.Empty)
            {
                var cuenta = await _context.CuentasServicios
                    .Include(c => c.AreaClinica)
                    .Include(c => c.TipoIngresoNav)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId, cancellationToken);

                if (cuenta != null)
                {
                    if (cuenta.AreaClinica != null)
                    {
                        targetSedeId = cuenta.AreaClinica.SedeId;
                    }
                    else
                    {
                        targetSedeId = SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.ResolveSedeInventario(cuenta.TipoIngresoNav?.Nombre ?? "General", cuenta.SubAreaClinica);
                    }
                }

                if (targetSedeId == null || targetSedeId == Guid.Empty)
                {
                    targetSedeId = SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;
                }
            }

            int maxRetries = 3;
            int delayMs = 100;

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                try
                {
                    foreach (var recipe in recipes)
                    {
                        if (recipe.Insumo == null) continue;

                        decimal conversionFactor = GetConversionFactor((UnidadMedidaEnum)recipe.UnidadMedidaConsumoId, (UnidadMedidaEnum)recipe.Insumo.UnidadMedidaId);
                        decimal qtyBaseNeeded = recipe.Cantidad * conversionFactor * cantidadServicio;

                        Guid stockDeductionSedeId = targetSedeId ?? SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;

                        var stockSede = await _context.StocksSedes
                            .FirstOrDefaultAsync(s => s.InsumoId == recipe.InsumoId && s.SedeId == stockDeductionSedeId, cancellationToken);
                        if (stockSede == null)
                        {
                            _logger.LogInformation("Inicializando stock JIT en sede para el insumo {InsumoId} en Sede {SedeId}", recipe.InsumoId, stockDeductionSedeId);
                            stockSede = new StockSede(recipe.InsumoId, stockDeductionSedeId, 0);
                            _context.StocksSedes.Add(stockSede);
                        }

                        stockSede.RegistrarMovimientoStock(-qtyBaseNeeded, recipe.Insumo.PermiteFraccionamiento);

                        if (stockSede.StockActual < 0)
                        {
                            var unidadMedidaNombre = recipe.Insumo.UnidadMedidaNav?.Nombre ?? "UND";
                            _logger.LogWarning("ALERTA DE STOCK INSUFICIENTE EN SEDE: El insumo '{InsumoNombre}' ({InsumoCodigo}) ha quedado en stock negativo ({StockActual} {UnidadMedidaActual}) tras consumir {Consumido} {UnidadMedidaConsumida} para el servicio '{ServicioDescripcion}' (Detalle Cuenta: {DetalleId}) en Sede {SedeId}.",
                                recipe.Insumo.Nombre, recipe.Insumo.Codigo, stockSede.StockActual, unidadMedidaNombre, qtyBaseNeeded, unidadMedidaNombre, serviceDescripcion, detalleId, targetSedeId);
                        }

                        decimal costTotalUSD = recipe.Insumo.CostoUnitarioBaseUSD * qtyBaseNeeded;
                        var consumo = new ConsumoServicioRealizado(
                            detalleId,
                            recipe.InsumoId,
                            qtyBaseNeeded,
                            costTotalUSD,
                            stockDeductionSedeId
                        );
                        _context.ConsumosServiciosRealizados.Add(consumo);

                        var movimiento = new MovimientoInsumo(
                            recipe.InsumoId,
                            targetSedeId.Value,
                            TipoMovimientoInsumo.Consumo,
                            new MovimientoCantidades(-qtyBaseNeeded, recipe.Cantidad * cantidadServicio, (UnidadMedidaEnum)recipe.UnidadMedidaConsumoId),
                            $"Consumo automático por facturación de servicio {serviceDescripcion} (Cuenta ID: {cuentaId})"
                        );
                        _context.MovimientosInsumo.Add(movimiento);
                    }

                    await _context.SaveChangesAsync(cancellationToken);
                    break;
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (attempt == maxRetries)
                    {
                        _logger.LogError("Se agotaron los {MaxRetries} reintentos de concurrencia al deducir inventario para la cuenta {CuentaId}", maxRetries, cuentaId);
                        throw;
                    }
                    _logger.LogWarning("Conflicto de concurrencia detectado (intento {Attempt}/{MaxRetries}). Reintentando...", attempt, maxRetries);
                    await Task.Delay(delayMs * (int)Math.Pow(2, attempt - 1), cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Fallo no recuperable al deducir inventario para la cuenta {CuentaId}", cuentaId);
                    throw;
                }
            }
        }

        public async Task<int> RestoreInventoryForServiceDetailAsync(
            Guid detalleId,
            Guid cuentaId,
            Guid? usuarioId,
            CancellationToken cancellationToken)
        {
            if (detalleId == Guid.Empty)
                throw new ArgumentException("El detalle de cuenta es obligatorio.", nameof(detalleId));

            var consumos = await _context.ConsumosServiciosRealizados
                .Include(c => c.Insumo)
                .Where(c => c.DetalleServicioCuentaId == detalleId && c.FechaReversion == null)
                .ToListAsync(cancellationToken);

            if (consumos.Count == 0)
                return 0;

            Guid? sedeFallback = null;
            if (consumos.Any(c => !c.SedeId.HasValue || c.SedeId.Value == Guid.Empty))
            {
                // Legacy rows did not store the warehouse. Resolve from the account's current
                // clinical area/type and persist the result on the consumption for auditability.
                var cuenta = await _context.CuentasServicios
                    .Include(c => c.AreaClinica)
                    .Include(c => c.TipoIngresoNav)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId, cancellationToken);

                if (cuenta == null)
                    throw new InvalidOperationException(
                        $"No se puede devolver el inventario del detalle {detalleId}: no se encontró la cuenta {cuentaId} para resolver la sede de consumos históricos.");

                sedeFallback = cuenta.AreaClinica?.SedeId
                    ?? SeedConstants.ResolveSedeInventario(
                        cuenta.TipoIngresoNav?.Nombre ?? "General",
                        cuenta.SubAreaClinica);

                if (sedeFallback == Guid.Empty)
                    sedeFallback = SeedConstants.SedeId_Principal;

                _logger.LogWarning(
                    "Se devolverán {CantidadConsumos} consumos históricos del detalle {DetalleId} a la sede {SedeId}, resuelta desde la cuenta porque esos consumos no guardaban la sede original.",
                    consumos.Count(c => !c.SedeId.HasValue || c.SedeId == Guid.Empty),
                    detalleId,
                    sedeFallback);
            }

            var fechaReversion = DateTime.UtcNow;
            foreach (var consumo in consumos)
            {
                var insumo = consumo.Insumo
                    ?? await _context.Insumos.FirstOrDefaultAsync(i => i.Id == consumo.InsumoId, cancellationToken);

                if (insumo == null)
                    throw new InvalidOperationException(
                        $"No se puede devolver el inventario: no se encontró el insumo {consumo.InsumoId} del detalle {detalleId}.");

                var sedeId = consumo.SedeId ?? sedeFallback;
                if (!sedeId.HasValue || sedeId.Value == Guid.Empty)
                    throw new InvalidOperationException(
                        $"No se pudo determinar la sede donde se descontó el insumo {insumo.Nombre} ({insumo.Codigo}). No se modificó el inventario.");

                consumo.AsignarSedeReversion(sedeId.Value);

                var stockSede = await _context.StocksSedes
                    .FirstOrDefaultAsync(
                        s => s.InsumoId == consumo.InsumoId && s.SedeId == sedeId.Value,
                        cancellationToken);

                if (stockSede == null)
                {
                    stockSede = _context.StocksSedes.Local.FirstOrDefault(
                        s => s.InsumoId == consumo.InsumoId && s.SedeId == sedeId.Value);
                }

                if (stockSede == null)
                {
                    stockSede = new StockSede(consumo.InsumoId, sedeId.Value, 0m);
                    _context.StocksSedes.Add(stockSede);
                }

                stockSede.RegistrarEntrada(consumo.CantidadConsumidaBase, insumo.PermiteFraccionamiento);

                var movimientoDevolucion = new MovimientoInsumo(
                    consumo.InsumoId,
                    sedeId.Value,
                    TipoMovimientoInsumo.Devolucion,
                    new MovimientoCantidades(
                        consumo.CantidadConsumidaBase,
                        consumo.CantidadConsumidaBase,
                        (UnidadMedidaEnum)insumo.UnidadMedidaId),
                    $"Reversión de consumo por anulación del detalle {detalleId} (Cuenta: {cuentaId})",
                    usuarioId);

                _context.MovimientosInsumo.Add(movimientoDevolucion);
                consumo.MarcarComoRevertido(fechaReversion);
            }

            _logger.LogInformation(
                "Inventario restaurado para el detalle {DetalleId} de la cuenta {CuentaId}: {CantidadConsumos} componentes devueltos.",
                detalleId,
                cuentaId,
                consumos.Count);

            // Deliberately do not call SaveChanges: stock, movements, consumption markers and
            // detail/account changes must commit together in the caller's unit of work.
            return consumos.Count;
        }

        public async Task RecordMovementAsync(
            RecordMovementParams movementParams,
            CancellationToken cancellationToken)
        {
            var insumoId = movementParams.InsumoId;
            var sedeId = movementParams.SedeId;
            var tipoMovimiento = movementParams.TipoMovimiento;
            var cantidadOriginal = movementParams.CantidadOriginal;
            var unidadMedidaOriginal = movementParams.UnidadMedidaOriginal;
            var usuarioId = movementParams.UsuarioId;
            var motivo = movementParams.Motivo;

            var insumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == insumoId, cancellationToken);
            if (insumo == null)
            {
                throw new KeyNotFoundException($"No se encontró el insumo con ID {insumoId}");
            }

            decimal conversionFactor = GetConversionFactor(unidadMedidaOriginal, Domain.Constants.UnidadMedidaConstants.ToEnum(insumo.UnidadMedidaId));
            decimal qtyBase = cantidadOriginal * conversionFactor;

            if (tipoMovimiento.Equals("Descarte", StringComparison.OrdinalIgnoreCase))
            {
                qtyBase = -qtyBase;
            }

            var stockSede = await _context.StocksSedes
                .FirstOrDefaultAsync(s => s.InsumoId == insumoId && s.SedeId == sedeId, cancellationToken);
            if (stockSede == null)
            {
                stockSede = new StockSede(insumoId, sedeId, 0);
                _context.StocksSedes.Add(stockSede);
            }

            stockSede.RegistrarMovimientoStock(qtyBase, insumo.PermiteFraccionamiento);

            if (stockSede.StockActual < 0)
            {
                _logger.LogWarning("ALERTA DE STOCK INSUFICIENTE EN SEDE: El insumo '{InsumoNombre}' ({InsumoCodigo}) ha quedado en stock negativo ({StockActual} {UnidadMedida}) tras registrar un movimiento de tipo '{TipoMovimiento}' de {Consumido} {UnidadOriginal} en Sede {SedeId}.",
                    insumo.Nombre, insumo.Codigo, stockSede.StockActual, insumo.UnidadMedidaNav.Nombre, tipoMovimiento, cantidadOriginal, unidadMedidaOriginal, sedeId);
            }

            var movimiento = new MovimientoInsumo(
                insumoId,
                sedeId,
                tipoMovimiento,
                new MovimientoCantidades(qtyBase, cantidadOriginal, unidadMedidaOriginal),
                motivo,
                usuarioId
            );

            _context.MovimientosInsumo.Add(movimiento);

            await _context.SaveChangesAsync(cancellationToken);
        }

       
        public async Task PerformClosingAsync(
            Guid sedeId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            string observaciones,
            List<CierreDetalleInputDto> detalles,
            CancellationToken cancellationToken)
        {
            var closure = new CierreInventario(sedeId, usuarioId, observaciones);
            _context.CierresInventario.Add(closure);

            foreach (var item in detalles)
            {
                var insumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == item.InsumoId, cancellationToken);
                if (insumo == null) continue;

                var stockSede = await _context.StocksSedes
                    .FirstOrDefaultAsync(s => s.InsumoId == item.InsumoId && s.SedeId == sedeId, cancellationToken);
                if (stockSede == null)
                {
                    stockSede = new StockSede(item.InsumoId, sedeId, 0);
                    _context.StocksSedes.Add(stockSede);
                }

                decimal stockTeorico = stockSede.StockActual;
                decimal stockReal = item.StockReal;
                decimal variance = stockReal - stockTeorico;

                stockSede.EstablecerStockCierre(stockReal);

                var detail = new CierreInventarioDetalle(
                    closure.Id,
                    insumo.Id,
                    stockTeorico,
                    stockReal,
                    insumo.CostoUnitarioBaseUSD
                );
                _context.CierresInventarioDetalles.Add(detail);

                var adjustmentMov = new MovimientoInsumo(
                    insumo.Id,
                    sedeId,
                   TipoMovimientoInsumo.AjusteCierre,
                    new MovimientoCantidades(variance, (UnidadMedidaEnum)insumo.UnidadMedidaId),
                    observaciones,
                    usuarioId
                );
                _context.MovimientosInsumo.Add(adjustmentMov);
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        public async Task DispatchPedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            Dictionary<Guid, decimal>? cantidadesAprobadas = null,
            Dictionary<Guid, string>? observacionesPorDetalle = null,
            CancellationToken cancellationToken = default)
        {
            int retries = 0;
            const int maxRetries = 3;

            while (true)
            {
                try
                {
                    var pedido = await _context.PedidosInterSede
                        .Include(p => p.Detalles)
                            .ThenInclude(d => d.Insumo)
                        .FirstOrDefaultAsync(p => p.Id == pedidoId, cancellationToken);

                    if (pedido == null)
                    {
                        throw new KeyNotFoundException($"No se encontró el pedido inter-sede con ID {pedidoId}");
                    }

                    if (pedido.Estado != EstadoPedidoInterSedeConstants.Solicitado)
                    {
                        throw new InvalidOperationException("El pedido no está en un estado que permita despacho.");
                    }

                    bool esGastoInterno = !string.IsNullOrEmpty(pedido.Observaciones) && 
                        pedido.Observaciones.Contains("[GASTO_INTERNO_LABORATORIO]", StringComparison.OrdinalIgnoreCase);

                    bool esCirugiaAdHoc = (pedido.SedeSolicitanteId == SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Cirugia) ||
                        (!string.IsNullOrEmpty(pedido.Observaciones) && pedido.Observaciones.Contains(CirugiaAdHocPrefix));

                    // Validar stock disponible en la sede proveedora y descontar stock
                    foreach (var detalle in pedido.Detalles)
                    {
                        var stockSede = await _context.StocksSedes
                            .FirstOrDefaultAsync(s => s.InsumoId == detalle.InsumoId && s.SedeId == pedido.SedeProveedoraId, cancellationToken);

                        if (stockSede == null)
                        {
                            _logger.LogInformation("Inicializando stock JIT para despacho en Sede Proveedora {SedeId} para Insumo {InsumoId}", pedido.SedeProveedoraId, detalle.InsumoId);
                            stockSede = new StockSede(detalle.InsumoId, pedido.SedeProveedoraId, 0);
                            _context.StocksSedes.Add(stockSede);
                        }

                        decimal cantidadADespachar = detalle.CantidadSolicitada;
                        if (cantidadesAprobadas != null && cantidadesAprobadas.TryGetValue(detalle.Id, out var cap))
                        {
                            cantidadADespachar = cap;
                        }

                        if (cantidadADespachar < 0) cantidadADespachar = 0;

                        // Regla de observación obligatoria cuando cantidad enviada < cantidad solicitada
                        if (cantidadADespachar < detalle.CantidadSolicitada)
                        {
                            string? obs = null;
                            observacionesPorDetalle?.TryGetValue(detalle.Id, out obs);

                            if (string.IsNullOrWhiteSpace(obs))
                            {
                                throw new InvalidOperationException($"Debe justificar mediante una observación el ajuste de cantidad enviada para el ítem '{detalle.Insumo.Nombre}' (Solicitada: {detalle.CantidadSolicitada}, Aenviar: {cantidadADespachar}).");
                            }

                            detalle.SetObservacionDespacho(obs);
                        }
                        else if (observacionesPorDetalle != null && observacionesPorDetalle.TryGetValue(detalle.Id, out var obsOpcional))
                        {
                            detalle.SetObservacionDespacho(obsOpcional);
                        }

                        var stockActual = stockSede.StockActual;
                        if (stockActual < cantidadADespachar)
                        {
                            throw new InvalidOperationException($"Stock insuficiente de '{detalle.Insumo.Nombre}' en la sede proveedora. Aprobado: {cantidadADespachar}, Disponible: {stockActual}");
                        }

                        if (cantidadADespachar > 0)
                        {
                            // 1. Descuenta stock de Sede Proveedora (Almacén Principal)
                            stockSede.RegistrarMovimientoStock(-cantidadADespachar, detalle.Insumo.PermiteFraccionamiento);
                            _logger.LogInformation("Stock transferido desde Sede Proveedora {SedeId}. Insumo: {InsumoId}, Cantidad: {Cantidad}", pedido.SedeProveedoraId, detalle.InsumoId, cantidadADespachar);
                            detalle.SetDespachado(cantidadADespachar);
                            detalle.SetRecibido(cantidadADespachar);

                            // Registrar movimiento de salida en Sede Proveedora
                            string motivoSalidaTxt;
                            if (esGastoInterno)
                            {
                                motivoSalidaTxt = $"Nota de Entrega por Consumo Interno de Laboratorio/Mantenimiento ({pedido.Correlativo})";
                            }
                            else if (esCirugiaAdHoc)
                            {
                                motivoSalidaTxt = $"Despacho de urgencia hacia Quirófano ({pedido.Correlativo}): {detalle.Insumo.Nombre}";
                            }
                            else
                            {
                                motivoSalidaTxt = $"Despacho de pedido inter-sede {pedido.Correlativo} hacia sede solicitante (Cant. Aprobada: {cantidadADespachar})";
                            }

                            var movimientoSalida = new MovimientoInsumo(
                                detalle.InsumoId,
                                pedido.SedeProveedoraId,
                                TipoMovimientoInsumo.TransferenciaSalida,
                                new MovimientoCantidades(-cantidadADespachar, cantidadADespachar, (UnidadMedidaEnum)detalle.Insumo.UnidadMedidaId),
                                motivoSalidaTxt,
                                usuarioId
                            );
                            _context.MovimientosInsumo.Add(movimientoSalida);

                            // 2. Si no es Gasto Interno (Consumo Inmediato de Lab/Mantenimiento), sumar inmediatamente el stock a la Sede Solicitante (incluyendo Cirugía / Quirófano)
                            if (!esGastoInterno)
                            {
                                var stockSolicitante = await _context.StocksSedes
                                    .FirstOrDefaultAsync(s => s.InsumoId == detalle.InsumoId && s.SedeId == pedido.SedeSolicitanteId, cancellationToken);

                                if (stockSolicitante == null)
                                {
                                    stockSolicitante = new StockSede(detalle.InsumoId, pedido.SedeSolicitanteId, 0);
                                    _context.StocksSedes.Add(stockSolicitante);
                                }

                                stockSolicitante.RegistrarMovimientoStock(cantidadADespachar, detalle.Insumo.PermiteFraccionamiento);
                                _logger.LogInformation("Stock recibido automáticamente en Sede Solicitante {SedeId}. Insumo: {InsumoId}, Cantidad: {Cantidad}", pedido.SedeSolicitanteId, detalle.InsumoId, cantidadADespachar);

                                var movimientoEntrada = new MovimientoInsumo(
                                    detalle.InsumoId,
                                    pedido.SedeSolicitanteId,
                                    TipoMovimientoInsumo.TransferenciaEntrada,
                                    new MovimientoCantidades(cantidadADespachar, (UnidadMedidaEnum)detalle.Insumo.UnidadMedidaId),
                                    $"Recepción por despacho de pedido inter-sede {pedido.Correlativo}",
                                    usuarioId
                                );
                                _context.MovimientosInsumo.Add(movimientoEntrada);
                            }

                            // 3. Si viene asociado a una Solicitud Ad-Hoc de Cirugía, marcar la solicitud como despachada y registrar en log
                            if (esCirugiaAdHoc && !string.IsNullOrEmpty(pedido.Observaciones) && pedido.Observaciones.Contains(CirugiaAdHocPrefix))
                            {
                                var startIdx = pedido.Observaciones.IndexOf(CirugiaAdHocPrefix) + 15;
                                var endIdx = pedido.Observaciones.IndexOf(':', startIdx);
                                var ordenEndIdx = pedido.Observaciones.IndexOf(']', endIdx);
                                if (endIdx > startIdx && ordenEndIdx > endIdx)
                                {
                                    var solIdStr = pedido.Observaciones.Substring(startIdx, endIdx - startIdx);
                                    var ordIdStr = pedido.Observaciones.Substring(endIdx + 1, ordenEndIdx - endIdx - 1);
                                    if (Guid.TryParse(solIdStr, out var solId) && Guid.TryParse(ordIdStr, out var ordId))
                                    {
                                        var sol = await _context.SolicitudesInsumosCirugia
                                            .Include(s => s.OrdenCirugia)
                                            .FirstOrDefaultAsync(s => s.Id == solId, cancellationToken);

                                        if (sol != null && sol.EstadoSolicitud == SistemaSatHospitalario.Core.Domain.Entities.Admision.EstadoSolicitudInsumoConstants.Pendiente)
                                        {
                                            var log = new SistemaSatHospitalario.Core.Domain.Entities.Admision.CirugiaLog(ordId, usuarioId, SistemaSatHospitalario.Core.Domain.Entities.Admision.CirugiaEventoConstants.DespachoInsumos,
                                                $"Despachado pedido {pedido.Correlativo} desde Almacén Central: {cantidadADespachar} {detalle.Insumo.UnidadMedidaNav.Nombre} de '{detalle.Insumo.Nombre}'.");
                                            _context.CirugiaLogs.Add(log);
                                        }
                                    }
                                }
                            }
                        }
                    }

                    pedido.CambiarEstado(EstadoPedidoInterSedeConstants.Recibido);

                    await _context.SaveChangesAsync(cancellationToken);
                    break;
                }
                catch (DbUpdateConcurrencyException ex)
                {
                    retries++;
                    if (retries >= maxRetries)
                    {
                        _logger.LogError(ex, "Excedido el número máximo de reintentos por concurrencia al despachar pedido {PedidoId}", pedidoId);
                        throw;
                    }
                    _logger.LogWarning("Conflicto de concurrencia al despachar pedido {PedidoId}. Reintento {Retry}/{MaxRetries}", pedidoId, retries, maxRetries);
                    await Task.Delay(100 * retries, cancellationToken);
                }
            }
        }

        public async Task RejectPedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            string motivo,
            CancellationToken cancellationToken = default)
        {
            var pedido = await _context.PedidosInterSede
                .FirstOrDefaultAsync(p => p.Id == pedidoId, cancellationToken);

            if (pedido == null)
            {
                throw new KeyNotFoundException($"No se encontró el pedido inter-sede con ID {pedidoId}");
            }

            if (pedido.Estado != EstadoPedidoInterSedeConstants.Solicitado)
            {
                throw new InvalidOperationException("Solo se pueden rechazar pedidos que se encuentren en estado Solicitado.");
            }

            pedido.CambiarEstado(EstadoPedidoInterSedeConstants.Rechazado);
            pedido.SetObservaciones($"{pedido.Observaciones} | [RECHAZADO por {usuarioId}: {motivo}]".Trim());

            // Si es pedido quirúrgico ad-hoc, sincronizar rechazo en SolicitudInsumoCirugia
            if (!string.IsNullOrEmpty(pedido.Observaciones) && pedido.Observaciones.Contains(CirugiaAdHocPrefix))
            {
                try
                {
                    var startIdx = pedido.Observaciones.IndexOf(CirugiaAdHocPrefix) + 15;
                    var endIdx = pedido.Observaciones.IndexOf(':', startIdx);
                    if (endIdx > startIdx)
                    {
                        var solIdStr = pedido.Observaciones.Substring(startIdx, endIdx - startIdx);
                        if (Guid.TryParse(solIdStr, out var solId))
                        {
                            var sol = await _context.SolicitudesInsumosCirugia.FirstOrDefaultAsync(s => s.Id == solId, cancellationToken);
                            if (sol != null && sol.EstadoSolicitud == SistemaSatHospitalario.Core.Domain.Entities.Admision.EstadoSolicitudInsumoConstants.Pendiente)
                            {
                                var log = new SistemaSatHospitalario.Core.Domain.Entities.Admision.CirugiaLog(sol.OrdenCirugiaId, usuarioId, "RechazoInsumoExtra",
                                    $"Solicitud ad-hoc rechazada por Almacén Central: {motivo}");
                                _context.CirugiaLogs.Add(log);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error al sincronizar rechazo de solicitud de cirugía");
                }
            }

            _logger.LogInformation("Pedido inter-sede {Correlativo} rechazada por {UsuarioId}. Motivo: {Motivo}", pedido.Correlativo, usuarioId, motivo);

            await _context.SaveChangesAsync(cancellationToken);
        }

        public async Task ReceivePedidoAsync(
            Guid pedidoId,
            Guid? usuarioId,        // V14.3 - Usar Guid (ID) en lugar de string (nombre) por 3FN normalization
            Dictionary<Guid, decimal> discrepancias,
            CancellationToken cancellationToken = default)
        {
            var pedido = await _context.PedidosInterSede
                .Include(p => p.Detalles)
                    .ThenInclude(d => d.Insumo)
                .FirstOrDefaultAsync(p => p.Id == pedidoId, cancellationToken);

            if (pedido == null)
            {
                throw new KeyNotFoundException($"No se encontró el pedido inter-sede con ID {pedidoId}");
            }

            if (pedido.Estado != EstadoPedidoInterSedeConstants.Despachado)
            {
                throw new InvalidOperationException("El pedido no está en un estado que permita recepción.");
            }

            foreach (var detalle in pedido.Detalles)
            {
                decimal cantidadRecibida = detalle.CantidadDespachada;
                if (discrepancias != null && discrepancias.TryGetValue(detalle.InsumoId, out decimal cantDiscrepancia))
                {
                    cantidadRecibida = cantDiscrepancia;
                }

                var stockSede = await _context.StocksSedes
                    .FirstOrDefaultAsync(s => s.InsumoId == detalle.InsumoId && s.SedeId == pedido.SedeSolicitanteId, cancellationToken);

                if (stockSede == null)
                {
                    stockSede = new StockSede(detalle.InsumoId, pedido.SedeSolicitanteId, 0);
                    _context.StocksSedes.Add(stockSede);
                }

                stockSede.RegistrarMovimientoStock(cantidadRecibida, detalle.Insumo.PermiteFraccionamiento);
                detalle.SetRecibido(cantidadRecibida);

                var movimiento = new MovimientoInsumo(
                    detalle.InsumoId,
                    pedido.SedeSolicitanteId,
                    TipoMovimientoInsumo.TransferenciaEntrada,
                    new MovimientoCantidades(cantidadRecibida, (UnidadMedidaEnum)detalle.Insumo.UnidadMedidaId),
                    $"Recepción de pedido inter-sede {pedido.Correlativo}",
                     usuarioId
                );
                _context.MovimientosInsumo.Add(movimiento);
            }

            pedido.CambiarEstado(EstadoPedidoInterSedeConstants.Recibido);
            await _context.SaveChangesAsync(cancellationToken);
        }

        public static decimal GetConversionFactor(UnidadMedidaEnum origen, UnidadMedidaEnum destino)
        {
            if (origen == destino) return 1.0m;

            if (origen == UnidadMedidaEnum.L && destino == UnidadMedidaEnum.ML) return 1000m;
            if (origen == UnidadMedidaEnum.ML && destino == UnidadMedidaEnum.L) return 0.001m;

            decimal origenEnGramos = origen switch
            {
                UnidadMedidaEnum.KG => 1000m,
                UnidadMedidaEnum.G => 1m,
                UnidadMedidaEnum.DG => 0.1m,
                UnidadMedidaEnum.MG => 0.001m,
                _ => 1m
            };

            decimal gramosADestino = destino switch
            {
                UnidadMedidaEnum.KG => 0.001m,
                UnidadMedidaEnum.G => 1m,
                UnidadMedidaEnum.DG => 10m,
                UnidadMedidaEnum.MG => 1000m,
                _ => 1m
            };

            bool esMasaOrigen = origen == UnidadMedidaEnum.KG || origen == UnidadMedidaEnum.G || origen == UnidadMedidaEnum.DG || origen == UnidadMedidaEnum.MG;
            bool esMasaDestino = destino == UnidadMedidaEnum.KG || destino == UnidadMedidaEnum.G || destino == UnidadMedidaEnum.DG || destino == UnidadMedidaEnum.MG;

            if (esMasaOrigen && esMasaDestino)
            {
                return origenEnGramos * gramosADestino;
            }

            return 1.0m;
        }

        public async Task RecordDiscardAsync(Guid insumoId, decimal cantidad, string motivo, Guid? usuarioId, Guid? sedeId = null, CancellationToken cancellationToken = default)
        {
             if (cantidad <= 0)
            {
                throw new ArgumentException("La cantidad a descartar debe ser mayor a cero.", nameof(cantidad));
            }
            if (string.IsNullOrWhiteSpace(motivo))
            {
                throw new ArgumentException("El motivo de descarte es obligatorio para auditoría.", nameof(motivo));
            }

            var insumo = await _context.Insumos.FirstOrDefaultAsync(i => i.Id == insumoId, cancellationToken);
            if (insumo == null)
            {
                throw new KeyNotFoundException($"No se encontró el insumo con ID {insumoId}");
            }

            var targetSedeId = (sedeId.HasValue && sedeId.Value != Guid.Empty) 
                ? sedeId.Value 
                : SistemaSatHospitalario.Core.Domain.Constants.SeedConstants.SedeId_Principal;

            var stockSede = await _context.StocksSedes
                .FirstOrDefaultAsync(s => s.InsumoId == insumoId && s.SedeId == targetSedeId, cancellationToken);

            if (stockSede == null || stockSede.StockActual < cantidad)
            {
                var disponible = stockSede?.StockActual ?? 0;
                throw new InvalidOperationException($"Stock insuficiente en el área/sede seleccionada para descarte. Solicitado: {cantidad}, Disponible: {disponible}");
            }

            stockSede.RegistrarMovimientoStock(-cantidad, insumo.PermiteFraccionamiento);

            var movimiento = new MovimientoInsumo(
                insumoId,
                targetSedeId,
                TipoMovimientoInsumo.Descarte,
                new MovimientoCantidades(-cantidad, cantidad, (UnidadMedidaEnum)insumo.UnidadMedidaId),
                motivo.Trim(),
                usuarioId
            );

            _context.MovimientosInsumo.Add(movimiento);
            await _context.SaveChangesAsync(cancellationToken);
        }
    }
}
