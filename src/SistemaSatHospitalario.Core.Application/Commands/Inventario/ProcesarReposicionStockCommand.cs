using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Inventario
{
    public class InsumoTransferenciaItemDto
    {
        public Guid InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public string? Observaciones { get; set; }
    }

    public class ProcesarReposicionStockCommand : IRequest<bool>
    {
        // N items para procesamiento por lote con observaciones individuales
        public List<InsumoTransferenciaItemDto> Items { get; set; } = new();

        // Fallback hacia atrás para 1 item individual
        public Guid InsumoId { get; set; }
        public decimal Cantidad { get; set; }
        public string? Observaciones { get; set; }

        public Guid SedeOrigenId { get; set; }
        public Guid SedeDestinoId { get; set; }
        public string Motivo { get; set; } = "Reposicion";
        public string UsuarioId { get; set; } = string.Empty;
    }

    public class ProcesarReposicionStockCommandHandler : IRequestHandler<ProcesarReposicionStockCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly ILogger<ProcesarReposicionStockCommandHandler> _logger;

        public ProcesarReposicionStockCommandHandler(
            IApplicationDbContext context,
            ILogger<ProcesarReposicionStockCommandHandler> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> Handle(ProcesarReposicionStockCommand request, CancellationToken cancellationToken)
        {
            ValidarSedes(request);

            var itemsToProcess = NormalizarItems(request);

            var insumoIds = itemsToProcess.Select(i => i.InsumoId).Distinct().ToList();

            var stocksOrigen = await _context.StocksSedes
                .Where(s => insumoIds.Contains(s.InsumoId) && s.SedeId == request.SedeOrigenId)
                .ToListAsync(cancellationToken);

            ValidarStockOrigen(itemsToProcess, stocksOrigen, request.SedeOrigenId);

            var stocksDestino = await _context.StocksSedes
                .Where(s => insumoIds.Contains(s.InsumoId) && s.SedeId == request.SedeDestinoId)
                .ToListAsync(cancellationToken);

            var grupoOperacionId = Guid.NewGuid();

            EjecutarTransferencias(itemsToProcess, stocksOrigen, stocksDestino, request, grupoOperacionId);

            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogInformation("Operación de reposición en lote {GrupoOperacionId} con {Count} ítems completada exitosamente desde {Origen} a {Destino}",
                grupoOperacionId, itemsToProcess.Count, request.SedeOrigenId, request.SedeDestinoId);

            return true;
        }

        private static void ValidarSedes(ProcesarReposicionStockCommand request)
        {
            if (request.SedeOrigenId == Guid.Empty)
                throw new ArgumentException("La sede origen es obligatoria.");
            if (request.SedeDestinoId == Guid.Empty)
                throw new ArgumentException("La sede destino es obligatoria.");
            if (request.SedeOrigenId == request.SedeDestinoId)
                throw new ArgumentException("La sede origen y destino no pueden ser iguales.");
        }

        private static List<InsumoTransferenciaItemDto> NormalizarItems(ProcesarReposicionStockCommand request)
        {
            var items = new List<InsumoTransferenciaItemDto>();

            if (request.Items is { Count: > 0 })
            {
                items.AddRange(request.Items);
            }
            else if (request.InsumoId != Guid.Empty && request.Cantidad > 0)
            {
                items.Add(new InsumoTransferenciaItemDto
                {
                    InsumoId = request.InsumoId,
                    Cantidad = request.Cantidad,
                    Observaciones = request.Observaciones
                });
            }

            if (items.Count == 0)
                throw new ArgumentException("Debe especificar al menos un insumo para la reposición.");

            foreach (var item in items)
            {
                if (item.InsumoId == Guid.Empty)
                    throw new ArgumentException("El insumo es obligatorio en cada ítem.");
                if (item.Cantidad <= 0)
                    throw new ArgumentException("La cantidad debe ser mayor a cero en cada ítem.");
            }

            return items;
        }

        private void ValidarStockOrigen(
            List<InsumoTransferenciaItemDto> items,
            List<StockSede> stocksOrigen,
            Guid sedeOrigenId)
        {
            var agrupadoPorInsumo = items
                .GroupBy(i => i.InsumoId)
                .Select(g => new { InsumoId = g.Key, CantidadTotal = g.Sum(x => x.Cantidad) });

            foreach (var reqItem in agrupadoPorInsumo)
            {
                var stockOrigen = stocksOrigen.FirstOrDefault(s => s.InsumoId == reqItem.InsumoId);

                if (stockOrigen == null)
                {
                    _logger.LogWarning("No existe registro de stock en la sede origen {SedeOrigenId} para el insumo {InsumoId}", sedeOrigenId, reqItem.InsumoId);
                    throw new InvalidOperationException($"No existe registro de stock en la sede de origen para el insumo {reqItem.InsumoId}.");
                }

                if (stockOrigen.StockActual < reqItem.CantidadTotal)
                {
                    _logger.LogWarning("Stock insuficiente en la sede origen ({StockActual}) para transferir {Cantidad} del insumo {InsumoId}", stockOrigen.StockActual, reqItem.CantidadTotal, reqItem.InsumoId);
                    throw new InvalidOperationException($"Stock insuficiente en sede origen para el insumo {reqItem.InsumoId} (Disponible: {stockOrigen.StockActual:N2}, Solicitado: {reqItem.CantidadTotal:N2}).");
                }
            }
        }

        private void EjecutarTransferencias(
            List<InsumoTransferenciaItemDto> items,
            List<StockSede> stocksOrigen,
            List<StockSede> stocksDestino,
            ProcesarReposicionStockCommand request,
            Guid grupoOperacionId)
        {
            foreach (var item in items)
            {
                var stockOrigen = stocksOrigen.First(s => s.InsumoId == item.InsumoId);
                var stockDestino = stocksDestino.FirstOrDefault(s => s.InsumoId == item.InsumoId);

                if (stockDestino == null)
                {
                    stockDestino = new StockSede(item.InsumoId, request.SedeDestinoId, 0);
                    _context.StocksSedes.Add(stockDestino);
                    stocksDestino.Add(stockDestino);
                }

                stockOrigen.RegistrarSalida(item.Cantidad);
                stockDestino.RegistrarEntrada(item.Cantidad);

                var transferParams = new TransferenciaStockParams(
                    request.SedeOrigenId,
                    request.SedeDestinoId,
                    item.Cantidad,
                    request.Motivo,
                    request.UsuarioId,
                    item.Observaciones,
                    grupoOperacionId);

                var registro = new TransferenciaReposicionStock(item.InsumoId, transferParams);

                _context.TransferenciasReposicionStock.Add(registro);
            }
        }
    }
}
