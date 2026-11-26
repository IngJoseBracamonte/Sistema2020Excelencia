using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Commands.Inventario;

public class RegistrarPagoAgrupadoProveedorCommand : IRequest<LotePagoProveedorDto>
{
    public Guid ProveedorId { get; set; }
    public List<Guid> OrdenCompraIds { get; set; } = new();
    public decimal MontoTotalUSD { get; set; }
    public decimal TasaCambio { get; set; }
    public string MetodoPago { get; set; } = string.Empty;
    public string Referencia { get; set; } = string.Empty;
    public string? Observaciones { get; set; }
}

public class RegistrarPagoAgrupadoProveedorCommandHandler
    : IRequestHandler<RegistrarPagoAgrupadoProveedorCommand, LotePagoProveedorDto>
{
    private const decimal ToleranciaCentavosUSD = 0.005m;

    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    public RegistrarPagoAgrupadoProveedorCommandHandler(
        IApplicationDbContext context,
        ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<LotePagoProveedorDto> Handle(
        RegistrarPagoAgrupadoProveedorCommand request,
        CancellationToken cancellationToken)
    {
        if (request.ProveedorId == Guid.Empty)
            throw new ArgumentException("Debe seleccionar un proveedor válido.", nameof(request.ProveedorId));

        if (request.MontoTotalUSD <= 0m)
            throw new InvalidOperationException("El monto total del pago debe ser mayor a cero.");

        if (request.TasaCambio <= 0m)
            throw new InvalidOperationException("La tasa de cambio debe ser mayor a cero.");

        if (string.IsNullOrWhiteSpace(request.MetodoPago))
            throw new InvalidOperationException("Debe seleccionar un método de pago válido.");

        var idsSolicitados = request.OrdenCompraIds?
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList() ?? new List<Guid>();

        var queryOrdenes = _context.OrdenesCompraInventario
            .Include(o => o.Proveedor)
            .Include(o => o.Pagos)
            .AsSplitQuery();

        List<OrdenCompraInventario> ordenes;
        if (idsSolicitados.Count > 0)
        {
            ordenes = await queryOrdenes
                .Where(o => idsSolicitados.Contains(o.Id))
                .ToListAsync(cancellationToken);

            if (ordenes.Count != idsSolicitados.Count)
                throw new InvalidOperationException("Una o más facturas seleccionadas no fueron encontradas.");

            if (ordenes.Any(o => o.ProveedorId != request.ProveedorId))
                throw new InvalidOperationException("Todas las facturas de un pago agrupado deben pertenecer al mismo proveedor.");

            if (ordenes.Any(o => o.Anulada || o.Estado == "Anulada"))
                throw new InvalidOperationException("No se puede incluir una factura anulada en un pago agrupado.");

            if (ordenes.Any(o => o.Estado == "Pagado" || o.SaldoPendienteUSD <= ToleranciaCentavosUSD))
                throw new InvalidOperationException("Una o más facturas seleccionadas ya se encuentran saldadas.");
        }
        else
        {
            ordenes = await queryOrdenes
                .Where(o => o.ProveedorId == request.ProveedorId && !o.Anulada && o.Estado == "PorPagar")
                .ToListAsync(cancellationToken);

            ordenes = ordenes
                .Where(o => o.SaldoPendienteUSD > ToleranciaCentavosUSD)
                .ToList();

            if (ordenes.Count == 0)
                throw new InvalidOperationException("El proveedor seleccionado no posee facturas pendientes por pagar.");
        }

        // Ordenamiento FIFO estrictamente determinístico: factura más antigua primero
        var ordenesFifo = ordenes
            .OrderBy(o => o.FechaEmision)
            .ThenBy(o => o.NumeroFactura)
            .ToList();

        var totalPendiente = Math.Round(ordenesFifo.Sum(o => o.SaldoPendienteUSD), 2);
        if (request.MontoTotalUSD > totalPendiente + ToleranciaCentavosUSD)
        {
            throw new InvalidOperationException(
                $"El monto total ingresado ($ {request.MontoTotalUSD:F2}) excede el saldo pendiente acumulado ($ {totalPendiente:F2}).");
        }

        var montoTotalAplicar = request.MontoTotalUSD >= totalPendiente - ToleranciaCentavosUSD
            ? totalPendiente
            : Math.Round(request.MontoTotalUSD, 2, MidpointRounding.AwayFromZero);

        if (montoTotalAplicar <= 0m)
            throw new InvalidOperationException("El monto a aplicar debe ser mayor a cero.");

        var userId = (_currentUserService.UserId.HasValue && _currentUserService.UserId.Value != Guid.Empty)
            ? _currentUserService.UserId
            : null;
        var userIdStr = userId?.ToString() ?? "Sistema";

        var lote = new LotePagoProveedor(
            request.ProveedorId,
            montoTotalAplicar,
            request.TasaCambio,
            request.MetodoPago,
            request.Referencia ?? string.Empty,
            userId,
            request.Observaciones);

        if (_context.LotesPagoProveedor != null)
        {
            await _context.LotesPagoProveedor.AddAsync(lote, cancellationToken);
        }

        var restante = montoTotalAplicar;
        var aplicadas = new List<PagoAgrupadoAplicadoDto>();
        var obsBase = string.IsNullOrWhiteSpace(request.Observaciones) ? null : request.Observaciones.Trim();
        var refLote = string.IsNullOrWhiteSpace(request.Referencia) ? "S/R" : request.Referencia.Trim();

        foreach (var orden in ordenesFifo)
        {
            if (restante <= ToleranciaCentavosUSD)
                break;

            var pendienteFactura = orden.SaldoPendienteUSD;
            var abonoFactura = Math.Round(Math.Min(pendienteFactura, restante), 2, MidpointRounding.AwayFromZero);

            if (pendienteFactura - abonoFactura <= ToleranciaCentavosUSD && restante >= pendienteFactura - ToleranciaCentavosUSD)
            {
                abonoFactura = pendienteFactura;
            }

            if (abonoFactura <= 0m)
                continue;

            var obsPago = obsBase != null
                ? $"{obsBase} [Pago agrupado Ref: {refLote}]"
                : $"Pago agrupado a proveedor [Ref: {refLote}]";

            var pago = orden.RegistrarAbono(
                abonoFactura,
                request.TasaCambio,
                request.MetodoPago,
                request.Referencia ?? string.Empty,
                userIdStr,
                obsPago,
                lote.Id);

            if (_context.PagosProveedores != null)
            {
                await _context.PagosProveedores.AddAsync(pago, cancellationToken);
            }

            restante = Math.Max(0m, Math.Round(restante - abonoFactura, 2));

            aplicadas.Add(new PagoAgrupadoAplicadoDto
            {
                OrdenCompraId = orden.Id,
                NumeroFactura = orden.NumeroFactura,
                MontoAplicadoUSD = pago.MontoAbonadoUSD,
                MontoAplicadoBs = pago.MontoAbonadoBs,
                SaldoRestanteUSD = orden.SaldoPendienteUSD,
                EstadoResultante = orden.Estado
            });
        }

        await _context.SaveChangesAsync(cancellationToken);

        var proveedorNombre = ordenesFifo[0].Proveedor?.RazonSocial;
        if (string.IsNullOrWhiteSpace(proveedorNombre) && _context.Proveedores != null)
        {
            var proveedor = await _context.Proveedores
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == request.ProveedorId, cancellationToken);
            proveedorNombre = proveedor?.RazonSocial;
        }

        return new LotePagoProveedorDto
        {
            Id = lote.Id,
            ProveedorId = lote.ProveedorId,
            ProveedorNombre = proveedorNombre ?? "Proveedor Desconocido",
            FechaPago = lote.FechaPago,
            MontoTotalUSD = lote.MontoTotalUSD,
            TasaCambio = lote.TasaCambio,
            MontoTotalBs = lote.MontoTotalBs,
            MetodoPago = lote.MetodoPago,
            Referencia = lote.Referencia,
            UsuarioId = userIdStr,
            Observaciones = lote.Observaciones,
            FacturasAplicadas = aplicadas
        };
    }
}
