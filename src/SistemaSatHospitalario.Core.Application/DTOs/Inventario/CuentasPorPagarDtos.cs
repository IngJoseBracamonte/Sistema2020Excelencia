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
        public bool Anulado { get; set; }
        public DateTime? FechaAnulacion { get; set; }
        public Guid? UsuarioAnulacionId { get; set; }
        public string? UsuarioAnulacionNombre { get; set; }
        public string? MotivoAnulacion { get; set; }
        public string EstadoOrden { get; set; } = string.Empty;
        public decimal SaldoPendienteOrdenUSD { get; set; }
        public bool EsPosibleDuplicado { get; set; }
    }

    public class RegistrarPagoProveedorRequest
    {
        public Guid OrdenCompraId { get; set; }
        public decimal MontoAbonadoUSD { get; set; }
        public decimal TasaCambio { get; set; }
        public string MetodoPago { get; set; } = "Transferencia";
        public string Referencia { get; set; } = string.Empty;
        public string? Observaciones { get; set; }
        public string? IdempotencyKey { get; set; }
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
}
