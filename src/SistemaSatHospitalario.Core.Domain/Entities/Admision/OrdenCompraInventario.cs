using System;
using System.Collections.Generic;
using System.Linq;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision;

public class OrdenCompraInventario
{
    public Guid Id { get; private set; }
    public string NumeroFactura { get; private set; } = string.Empty;
    public Guid? ProveedorId { get; private set; }
    public virtual Proveedor? Proveedor { get; private set; }
    public DateTime FechaEmision { get; private set; }
    public decimal MontoTotalUSD { get; private set; } // Monto neto a pagar al proveedor (Total Factura - IVA Retenido)
    public string Estado { get; private set; } = "PorPagar"; // PorPagar, Pagado
    public string? Observaciones { get; private set; }
    public decimal TasaCambio { get; private set; } = 1m;

    // Desglose Tributario e Impositivo (SENIAT - Contribuyentes Especiales)
    public decimal MontoBaseImponibleUSD { get; private set; }
    public decimal MontoExentoUSD { get; private set; }
    public decimal MontoIvaUSD { get; private set; }
    public decimal MontoDescuentoUSD { get; private set; }
    public decimal PorcentajeRetencionIva { get; private set; } // 0, 75 o 100
    public decimal MontoIvaRetenidoUSD { get; private set; }
    public decimal MontoTotalFacturaUSD { get; private set; }

    // Auditoría de Anulación Reversible (Soft Delete)
    public bool Anulada { get; private set; }
    public DateTime? FechaAnulacion { get; private set; }
    public Guid? UsuarioAnulacionId { get; private set; }
    public string? MotivoAnulacion { get; private set; }
    public string? EstadoPrevioAnulacion { get; private set; }

    private readonly List<PagoProveedor> _pagos = [];
    public virtual IReadOnlyCollection<PagoProveedor> Pagos => _pagos.AsReadOnly();

    // Propiedades calculadas en memoria (3FN Pura - No persistidas)
    public decimal TotalAbonadoUSD => _pagos.Sum(p => p.MontoAbonadoUSD);
    public decimal SaldoPendienteUSD => Math.Max(0m, MontoTotalUSD - TotalAbonadoUSD);
    public decimal MontoTotalFacturaBs => Math.Round(MontoTotalFacturaUSD * (TasaCambio > 0 ? TasaCambio : 1m), 2);
    public decimal MontoTotalBs => Math.Round(MontoTotalUSD * (TasaCambio > 0 ? TasaCambio : 1m), 2);
    public decimal SaldoPendienteBs => Math.Round(SaldoPendienteUSD * (TasaCambio > 0 ? TasaCambio : 1m), 2);

    protected OrdenCompraInventario() { }

    public OrdenCompraInventario(
        string numeroFactura, 
        DateTime fechaEmision, 
        decimal montoTotalUSD, 
        Guid? proveedorId = null, 
        string? observaciones = null,
        decimal tasaCambio = 1m)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(montoTotalUSD);

        Id = Guid.NewGuid();
        NumeroFactura = numeroFactura.Trim();
        ProveedorId = proveedorId;
        FechaEmision = fechaEmision;
        MontoTotalFacturaUSD = Math.Round(montoTotalUSD, 2);
        MontoBaseImponibleUSD = MontoTotalFacturaUSD;
        MontoExentoUSD = 0m;
        MontoIvaUSD = 0m;
        MontoDescuentoUSD = 0m;
        PorcentajeRetencionIva = 0m;
        MontoIvaRetenidoUSD = 0m;
        MontoTotalUSD = MontoTotalFacturaUSD;
        Estado = "PorPagar";
        Observaciones = observaciones?.Trim();
        TasaCambio = tasaCambio > 0 ? tasaCambio : 1m;
    }

    public OrdenCompraInventario(
        string numeroFactura, 
        DateTime fechaEmision, 
        DesgloseTributario desglose,
        Guid? proveedorId = null, 
        string? observaciones = null,
        decimal tasaCambio = 1m)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(numeroFactura);
        ArgumentNullException.ThrowIfNull(desglose);

        if (desglose.MontoBaseImponibleUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "La base imponible no puede ser negativa.");
        if (desglose.MontoExentoUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto exento no puede ser negativo.");
        if (desglose.MontoIvaUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto de IVA no puede ser negativo.");
        if (desglose.MontoDescuentoUSD < 0) throw new ArgumentOutOfRangeException(nameof(desglose), "El monto de descuento no puede ser negativo.");
        if (desglose.PorcentajeRetencionIva < 0 || desglose.PorcentajeRetencionIva > 100) 
            throw new ArgumentOutOfRangeException(nameof(desglose), "El porcentaje de retención debe estar entre 0 y 100.");

        var totalFactura = Math.Round(desglose.MontoBaseImponibleUSD + desglose.MontoExentoUSD + desglose.MontoIvaUSD, 2);
        if (totalFactura <= 0) 
            throw new ArgumentOutOfRangeException(nameof(desglose), "El monto total de la factura debe ser mayor a cero.");

        Id = Guid.NewGuid();
        NumeroFactura = numeroFactura.Trim();
        ProveedorId = proveedorId;
        FechaEmision = fechaEmision;
        MontoBaseImponibleUSD = Math.Round(desglose.MontoBaseImponibleUSD, 2);
        MontoExentoUSD = Math.Round(desglose.MontoExentoUSD, 2);
        MontoIvaUSD = Math.Round(desglose.MontoIvaUSD, 2);
        MontoDescuentoUSD = Math.Round(desglose.MontoDescuentoUSD, 2);
        PorcentajeRetencionIva = Math.Round(desglose.PorcentajeRetencionIva, 2);
        MontoIvaRetenidoUSD = Math.Round(MontoIvaUSD * (PorcentajeRetencionIva / 100m), 2);
        MontoTotalFacturaUSD = totalFactura;
        // El monto neto a pagar al proveedor es el total de la factura menos el IVA retenido
        MontoTotalUSD = Math.Round(MontoTotalFacturaUSD - MontoIvaRetenidoUSD, 2);
        Estado = "PorPagar";
        Observaciones = observaciones?.Trim();
        TasaCambio = tasaCambio > 0 ? tasaCambio : 1m;
    }

    public void AsignarProveedor(Proveedor proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);

        ProveedorId = proveedor.Id;
        Proveedor = proveedor;
    }

    public void ModificarProveedor(Proveedor nuevoProveedor, string? motivo = null, string? usuarioNombre = null)
    {
        ArgumentNullException.ThrowIfNull(nuevoProveedor);

        if (_pagos.Any(p => p.LotePagoProveedorId.HasValue))
            throw new InvalidOperationException("No se puede modificar el proveedor de una factura vinculada a un pago agrupado.");

        if (_pagos.Count > 0)
            throw new InvalidOperationException("No se puede modificar el proveedor de una factura que ya tiene pagos o abonos registrados.");

        var provAnterior = Proveedor?.RazonSocial ?? "Proveedor Anterior";
        ProveedorId = nuevoProveedor.Id;
        Proveedor = nuevoProveedor;

        var fechaStr = DateTime.UtcNow.ToString("dd/MM/yyyy HH:mm");
        var logEntry = $"[AUDITORÍA {fechaStr} UTC] Proveedor modificado de '{provAnterior}' a '{nuevoProveedor.RazonSocial}' por {usuarioNombre ?? "Sistema"}. Motivo: {(string.IsNullOrWhiteSpace(motivo) ? "Corrección administrativa" : motivo.Trim())}";
        Observaciones = string.IsNullOrWhiteSpace(Observaciones) 
            ? logEntry 
            : $"{Observaciones} | {logEntry}";
    }

    public PagoProveedor RegistrarAbono(
        decimal montoAbonadoUSD, 
        decimal tasaCambio, 
        string metodoPago, 
        string referencia, 
        string usuarioId, 
        string? observaciones = null,
        Guid? lotePagoProveedorId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(montoAbonadoUSD);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tasaCambio);
        ArgumentException.ThrowIfNullOrWhiteSpace(metodoPago);

        if (Anulada || Estado == "Anulada")
            throw new InvalidOperationException("No se puede registrar pagos sobre una orden de compra anulada.");

        if (Estado == "Pagado" || SaldoPendienteUSD <= 0m)
            throw new InvalidOperationException("La orden de compra ya se encuentra totalmente pagada.");

        if (montoAbonadoUSD > SaldoPendienteUSD + 0.005m)
            throw new InvalidOperationException($"El monto abonado (${montoAbonadoUSD:F2}) excede el saldo pendiente actual (${SaldoPendienteUSD:F2}).");

        var pago = new PagoProveedor(
            Id, 
            montoAbonadoUSD, 
            tasaCambio, 
            metodoPago, 
            referencia ?? string.Empty, 
            usuarioId, 
            observaciones);

        if (lotePagoProveedorId.HasValue)
        {
            pago.AsignarLotePago(lotePagoProveedorId.Value);
        }

        _pagos.Add(pago);

        // Actualización de estado del agregado si se liquida el saldo (con tolerancia de redondeo de centavos)
        if (SaldoPendienteUSD <= 0.005m)
        {
            Estado = "Pagado";
        }

        return pago;
    }

    public void Anular(Guid? usuarioId, string motivo)
    {
        if (Anulada)
            throw new InvalidOperationException("La orden de compra ya se encuentra anulada.");

        EstadoPrevioAnulacion = Estado;
        Anulada = true;
        Estado = "Anulada";
        FechaAnulacion = DateTime.UtcNow;
        UsuarioAnulacionId = usuarioId;
        MotivoAnulacion = string.IsNullOrWhiteSpace(motivo) ? "Anulación administrativa" : motivo.Trim();
    }

    public void Restaurar(Guid? usuarioId = null)
    {
        if (!Anulada && Estado != "Anulada")
            throw new InvalidOperationException("La orden de compra no se encuentra anulada.");

        Anulada = false;
        Estado = !string.IsNullOrWhiteSpace(EstadoPrevioAnulacion)
            ? EstadoPrevioAnulacion
            : (SaldoPendienteUSD <= 0.005m ? "Pagado" : "PorPagar");
        FechaAnulacion = null;
        UsuarioAnulacionId = null;
        MotivoAnulacion = null;
        EstadoPrevioAnulacion = null;
    }
}

public record DesgloseTributario(
    decimal MontoBaseImponibleUSD,
    decimal MontoExentoUSD,
    decimal MontoIvaUSD,
    decimal PorcentajeRetencionIva,
    decimal MontoDescuentoUSD = 0m
);