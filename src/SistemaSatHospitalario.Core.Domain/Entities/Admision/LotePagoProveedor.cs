using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision;

/// <summary>
/// Representa un lote de pago único (ej. una transferencia bancaria) aplicado a múltiples
/// órdenes de compra / facturas acumuladas de un mismo proveedor en Cuentas por Pagar (3FN).
/// </summary>
public class LotePagoProveedor
{
    public Guid Id { get; private set; }
    public Guid ProveedorId { get; private set; }
    public virtual Proveedor Proveedor { get; private set; } = null!;
    public DateTime FechaPago { get; private set; }
    public decimal MontoTotalUSD { get; private set; }
    public decimal TasaCambio { get; private set; }

    // Propiedad calculada en memoria (3FN Pura - No persistida)
    public decimal MontoTotalBs => Math.Round(MontoTotalUSD * TasaCambio, 2);

    public string MetodoPago { get; private set; } = string.Empty;
    public string Referencia { get; private set; } = string.Empty;

    /// <summary>
    /// FK lógica a Usuarios (Identity, PK Guid) del usuario que registró el lote de pago.
    /// </summary>
    public Guid? UsuarioIdentityId { get; private set; }
    public string? Observaciones { get; private set; }

    private readonly List<PagoProveedor> _pagos = new();
    public virtual IReadOnlyCollection<PagoProveedor> Pagos => _pagos.AsReadOnly();

    protected LotePagoProveedor() { }

    public LotePagoProveedor(
        Guid proveedorId,
        decimal montoTotalUSD,
        decimal tasaCambio,
        string metodoPago,
        string referencia,
        Guid? usuarioIdentityId = null,
        string? observaciones = null)
    {
        if (proveedorId == Guid.Empty)
            throw new ArgumentException("El ID del proveedor es obligatorio.", nameof(proveedorId));

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(montoTotalUSD);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tasaCambio);
        ArgumentException.ThrowIfNullOrWhiteSpace(metodoPago);

        Id = Guid.NewGuid();
        ProveedorId = proveedorId;
        FechaPago = DateTime.UtcNow;
        MontoTotalUSD = Math.Round(montoTotalUSD, 2);
        TasaCambio = tasaCambio;
        MetodoPago = metodoPago.Trim();
        Referencia = referencia?.Trim() ?? string.Empty;
        UsuarioIdentityId = usuarioIdentityId;
        Observaciones = observaciones?.Trim();
    }
}
