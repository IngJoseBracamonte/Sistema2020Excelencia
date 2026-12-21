using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Inventario
{
    public class TrazabilidadOrdenCompraDto
    {
        public Guid OrdenCompraId { get; set; }
        public string NumeroFactura { get; set; } = string.Empty;
        public Guid? ProveedorId { get; set; }
        public string ProveedorNombre { get; set; } = string.Empty;
        public DateTime FechaFactura { get; set; }
        public decimal MontoTotalFacturaUSD { get; set; }
        public decimal MontoTotalPagarUSD { get; set; }
        public decimal SaldoPendienteUSD { get; set; }
        public string EstadoCuenta { get; set; } = string.Empty;
        public bool Anulada { get; set; }

        public bool TieneEntradas { get; set; }
        public int TotalEntradas { get; set; }
        public int TotalLineasRecibidas { get; set; }
        public string MensajeEstado { get; set; } = string.Empty;

        public List<EntradaInventarioGrupoDto> Entradas { get; set; } = new();
        public List<ResumenProductoRecibidoDto> ResumenProductos { get; set; } = new();
    }

    public class EntradaInventarioGrupoDto
    {
        public string IdentificadorEntrada { get; set; } = string.Empty;
        public DateTime FechaRecepcion { get; set; }
        public Guid SedeId { get; set; }
        public string SedeNombre { get; set; } = string.Empty;
        public string EstadoEntrada { get; set; } = "Recibida";
        public int CantidadLineas { get; set; }
        public string UsuarioResponsable { get; set; } = "Sistema";
        public List<EntradaInventarioDetalleDto> Productos { get; set; } = new();
    }

    public class EntradaInventarioDetalleDto
    {
        public Guid MovimientoId { get; set; }
        public Guid InsumoId { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Producto { get; set; } = string.Empty;
        public decimal CantidadRecibida { get; set; }
        public string Unidad { get; set; } = string.Empty;
        public string Almacen { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class ResumenProductoRecibidoDto
    {
        public Guid InsumoId { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string Producto { get; set; } = string.Empty;
        public string Unidad { get; set; } = string.Empty;
        public decimal CantidadTotalRecibida { get; set; }
        public int CantidadEntregas { get; set; }
    }
}
