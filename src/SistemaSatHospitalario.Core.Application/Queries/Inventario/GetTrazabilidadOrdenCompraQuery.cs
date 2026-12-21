using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Inventario;
using SistemaSatHospitalario.Core.Domain.Enums;

namespace SistemaSatHospitalario.Core.Application.Queries.Inventario
{
    public class GetTrazabilidadOrdenCompraQuery : IRequest<TrazabilidadOrdenCompraDto?>
    {
        public Guid OrdenCompraId { get; set; }
    }

    public class GetTrazabilidadOrdenCompraQueryHandler
        : IRequestHandler<GetTrazabilidadOrdenCompraQuery, TrazabilidadOrdenCompraDto?>
    {
        private readonly IApplicationDbContext _context;
        private readonly IUserResolverService? _userResolver;

        public GetTrazabilidadOrdenCompraQueryHandler(
            IApplicationDbContext context,
            IUserResolverService? userResolver = null)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _userResolver = userResolver;
        }

        public async Task<TrazabilidadOrdenCompraDto?> Handle(
            GetTrazabilidadOrdenCompraQuery request,
            CancellationToken cancellationToken)
        {
            if (request.OrdenCompraId == Guid.Empty)
            {
                return null;
            }

            var orden = await _context.OrdenesCompraInventario
                .AsNoTracking()
                .Where(o => o.Id == request.OrdenCompraId)
                .Select(o => new
                {
                    o.Id,
                    o.NumeroFactura,
                    o.ProveedorId,
                    ProveedorNombre = o.Proveedor != null ? o.Proveedor.RazonSocial : "Proveedor General",
                    o.FechaEmision,
                    o.MontoTotalFacturaUSD,
                    o.MontoTotalUSD,
                    o.Estado,
                    o.Anulada,
                    TotalAbonado = o.Pagos.Where(p => !p.Anulado).Sum(p => (decimal?)p.MontoAbonadoUSD) ?? 0m
                })
                .FirstOrDefaultAsync(cancellationToken);

            if (orden == null)
            {
                return null;
            }

            var movimientos = await _context.MovimientosInsumo
                .AsNoTracking()
                .Where(m => m.OrdenCompraId == orden.Id && m.TipoMovimiento == TipoMovimientoInsumo.Ingreso)
                .OrderBy(m => m.Fecha)
                .Select(m => new
                {
                    m.Id,
                    m.InsumoId,
                    Codigo = m.Insumo != null ? m.Insumo.Codigo : string.Empty,
                    Producto = m.Insumo != null ? m.Insumo.Nombre : "Insumo",
                    Cantidad = m.CantidadOriginal > 0m ? m.CantidadOriginal : m.CantidadBase,
                    Unidad = m.UnidadMedidaNav != null ? m.UnidadMedidaNav.Nombre : "UND",
                    m.SedeId,
                    SedeNombre = m.Sede != null ? m.Sede.Nombre : "Almacén Principal",
                    m.Fecha,
                    m.Motivo,
                    m.UsuarioIdentityId,
                    m.UsuarioId
                })
                .ToListAsync(cancellationToken);

            var userIds = movimientos
                .Where(m => m.UsuarioIdentityId.HasValue && m.UsuarioIdentityId.Value != Guid.Empty)
                .Select(m => m.UsuarioIdentityId!.Value)
                .Distinct()
                .ToList();

            var usuariosMap = new Dictionary<Guid, string>();
            if (userIds.Count > 0 && _userResolver != null)
            {
                try
                {
                    usuariosMap = await _userResolver.GetDisplayNameMapAsync(userIds, cancellationToken);
                }
                catch
                {
                    // Resiliente ante resolución opcional de identidad
                }
            }

            var estadoEntrada = orden.Anulada ? "Anulada" : "Recibida";
            int indiceEntrada = 1;
            var entradas = movimientos
                .GroupBy(m => new
                {
                    m.SedeId,
                    m.SedeNombre,
                    FechaMinuto = new DateTime(m.Fecha.Year, m.Fecha.Month, m.Fecha.Day, m.Fecha.Hour, m.Fecha.Minute, 0, DateTimeKind.Utc),
                    UsuarioKey = m.UsuarioIdentityId?.ToString() ?? m.UsuarioId ?? string.Empty
                })
                .OrderBy(g => g.Key.FechaMinuto)
                .Select(g =>
                {
                    var primer = g.First();
                    string usuarioResp = "Sistema";
                    if (primer.UsuarioIdentityId.HasValue && usuariosMap.TryGetValue(primer.UsuarioIdentityId.Value, out var nombre))
                    {
                        usuarioResp = nombre;
                    }
                    else if (!string.IsNullOrWhiteSpace(primer.UsuarioId))
                    {
                        usuarioResp = primer.UsuarioId!;
                    }

                    var productos = g.Select(x => new EntradaInventarioDetalleDto
                    {
                        MovimientoId = x.Id,
                        InsumoId = x.InsumoId,
                        Codigo = x.Codigo,
                        Producto = x.Producto,
                        CantidadRecibida = x.Cantidad,
                        Unidad = x.Unidad,
                        Almacen = x.SedeNombre,
                        Fecha = x.Fecha,
                        Motivo = x.Motivo
                    }).ToList();

                    return new EntradaInventarioGrupoDto
                    {
                        IdentificadorEntrada = $"ENT-{orden.NumeroFactura}-{indiceEntrada++:D2}",
                        FechaRecepcion = g.Min(x => x.Fecha),
                        SedeId = g.Key.SedeId,
                        SedeNombre = g.Key.SedeNombre,
                        EstadoEntrada = estadoEntrada,
                        CantidadLineas = productos.Count,
                        UsuarioResponsable = usuarioResp,
                        Productos = productos
                    };
                })
                .ToList();

            // Agrupación por producto y unidad de medida (nunca mezcla unidades distintas)
            var resumenProductos = movimientos
                .GroupBy(m => new { m.InsumoId, m.Codigo, m.Producto, m.Unidad })
                .Select(g => new ResumenProductoRecibidoDto
                {
                    InsumoId = g.Key.InsumoId,
                    Codigo = g.Key.Codigo,
                    Producto = g.Key.Producto,
                    Unidad = g.Key.Unidad,
                    CantidadTotalRecibida = g.Sum(x => x.Cantidad),
                    CantidadEntregas = g.Select(x => new DateTime(x.Fecha.Year, x.Fecha.Month, x.Fecha.Day, x.Fecha.Hour, x.Fecha.Minute, 0)).Distinct().Count()
                })
                .OrderBy(r => r.Producto)
                .ToList();

            var saldoPendiente = Math.Max(0m, orden.MontoTotalUSD - orden.TotalAbonado);
            string mensajeEstado = string.Empty;
            if (movimientos.Count == 0)
            {
                mensajeEstado = orden.Anulada
                    ? "Esta factura de compra se encuentra anulada y no posee entradas activas."
                    : "No hay entradas de inventario registradas para esta cuenta por pagar (registro histórico sin trazabilidad o servicio sin mercancía).";
            }

            return new TrazabilidadOrdenCompraDto
            {
                OrdenCompraId = orden.Id,
                NumeroFactura = orden.NumeroFactura,
                ProveedorId = orden.ProveedorId,
                ProveedorNombre = orden.ProveedorNombre,
                FechaFactura = orden.FechaEmision,
                MontoTotalFacturaUSD = orden.MontoTotalFacturaUSD > 0 ? orden.MontoTotalFacturaUSD : orden.MontoTotalUSD,
                MontoTotalPagarUSD = orden.MontoTotalUSD,
                SaldoPendienteUSD = saldoPendiente,
                EstadoCuenta = orden.Anulada ? "Anulada" : orden.Estado,
                Anulada = orden.Anulada,
                TieneEntradas = movimientos.Count > 0,
                TotalEntradas = entradas.Count,
                TotalLineasRecibidas = movimientos.Count,
                MensajeEstado = mensajeEstado,
                Entradas = entradas,
                ResumenProductos = resumenProductos
            };
        }
    }
}
