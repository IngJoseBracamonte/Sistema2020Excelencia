using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Inventario
{
    public class OrdenCompraInventarioDto
    {
        public Guid Id { get; set; }
        public string NumeroFactura { get; set; } = string.Empty;
        public Guid? ProveedorId { get; set; }
        public string ProveedorNombre { get; set; } = string.Empty;
        public DateTime FechaEmision { get; set; }
        public decimal MontoTotalUSD { get; set; }
        public decimal MontoBaseImponibleUSD { get; set; }
        public decimal MontoExentoUSD { get; set; }
        public decimal MontoIvaUSD { get; set; }
        public decimal MontoDescuentoUSD { get; set; }
        public decimal PorcentajeRetencionIva { get; set; }
        public decimal MontoIvaRetenidoUSD { get; set; }
        public decimal MontoTotalFacturaUSD { get; set; }
        public decimal TotalAbonadoUSD { get; set; }
        public decimal SaldoPendienteUSD { get; set; }
        public decimal TasaCambio { get; set; } = 1m;
        public decimal MontoTotalFacturaBs { get; set; }
        public decimal MontoTotalBs { get; set; }
        public decimal SaldoPendienteBs { get; set; }
        public string Estado { get; set; } = "PorPagar";
        public string? Observaciones { get; set; }
        public bool Anulada { get; set; }
        public DateTime? FechaAnulacion { get; set; }
        public Guid? UsuarioAnulacionId { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string? EstadoPrevioAnulacion { get; set; }
        public bool TienePagosAgrupados { get; set; }
        public List<PagoProveedorDto> Pagos { get; set; } = new();
    }

    public class PagoProveedorDto
    {
        public Guid Id { get; set; }
        public Guid OrdenCompraId { get; set; }
        public string NumeroFactura { get; set; } = string.Empty;
        public string ProveedorNombre { get; set; } = string.Empty;
        public DateTime FechaPago { get; set; }
        public decimal MontoAbonadoUSD { get; set; }
        public decimal TasaCambio { get; set; }
        public decimal MontoAbonadoBs { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public string UsuarioId { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public Guid? LotePagoProveedorId { get; set; }
        public decimal? LotePagoMontoTotalUSD { get; set; }
        public int? LotePagoCantidadFacturas { get; set; }
    }

    public class RegistrarPagoProveedorRequest
    {
        public Guid OrdenCompraId { get; set; }
        public decimal MontoAbonadoUSD { get; set; }
        public decimal TasaCambio { get; set; }
        public string MetodoPago { get; set; } = "Transferencia";
        public string Referencia { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
    }

    public class AnularOrdenCompraRequest
    {
        public string? Motivo { get; set; }
    }

    public class ModificarProveedorOrdenCompraRequest
    {
        public Guid NuevoProveedorId { get; set; }
        public string? Motivo { get; set; }
    }

    public class ProveedorCxpAgrupadoDto
    {
        public Guid ProveedorId { get; set; }
        public string ProveedorNombre { get; set; } = string.Empty;
        public string ProveedorRif { get; set; } = string.Empty;
        public int CantidadFacturasPendientes { get; set; }
        public decimal MontoTotalFacturadoUSD { get; set; }
        public decimal TotalAbonadoUSD { get; set; }
        public decimal SaldoPendienteTotalUSD { get; set; }
        public decimal SaldoPendienteTotalBs { get; set; }
        public DateTime? FechaFacturaMasAntigua { get; set; }
        public List<OrdenCompraInventarioDto> FacturasPendientes { get; set; } = new();
    }

    public class RegistrarPagoAgrupadoProveedorRequest
    {
        public Guid ProveedorId { get; set; }
        public List<Guid> OrdenCompraIds { get; set; } = new();
        public decimal MontoTotalUSD { get; set; }
        public decimal TasaCambio { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
    }

    public class PagoAgrupadoAplicadoDto
    {
        public Guid OrdenCompraId { get; set; }
        public string NumeroFactura { get; set; } = string.Empty;
        public decimal MontoAplicadoUSD { get; set; }
        public decimal MontoAplicadoBs { get; set; }
        public decimal SaldoRestanteUSD { get; set; }
        public string EstadoResultante { get; set; } = string.Empty;
    }

    public class LotePagoProveedorDto
    {
        public Guid Id { get; set; }
        public Guid ProveedorId { get; set; }
        public string ProveedorNombre { get; set; } = string.Empty;
        public DateTime FechaPago { get; set; }
        public decimal MontoTotalUSD { get; set; }
        public decimal TasaCambio { get; set; }
        public decimal MontoTotalBs { get; set; }
        public string MetodoPago { get; set; } = string.Empty;
        public string Referencia { get; set; } = string.Empty;
        public string UsuarioId { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public List<PagoAgrupadoAplicadoDto> FacturasAplicadas { get; set; } = new();
    }
}
