using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision;

public class PagoProveedor
{
    public Guid Id { get; private set; }
    public Guid OrdenCompraId { get; private set; }
    public virtual OrdenCompraInventario OrdenCompra { get; private set; } = null!;
    public DateTime FechaPago { get; private set; }
    public decimal MontoAbonadoUSD { get; private set; }
    public decimal TasaCambio { get; private set; }
    
    // Propiedad calculada en memoria (3FN Pura - No persistida)
    public decimal MontoAbonadoBs => Math.Round(MontoAbonadoUSD * TasaCambio, 2);

    public string MetodoPago { get; private set; } = string.Empty;
    public string Referencia { get; private set; } = string.Empty;

    /// <summary>
    /// FK lógica a Usuarios (Identity, PK Guid) del usuario que registró el pago.
    /// </summary>
    public Guid? UsuarioIdentityId { get; private set; }
    public string? Observaciones { get; private set; }

    // Auditoría de Anulación Reversible (3FN Pura)
    public bool Anulado { get; private set; }
    public DateTime? FechaAnulacion { get; private set; }
    public Guid? UsuarioAnulacionId { get; private set; }
    public string? MotivoAnulacion { get; private set; }

    protected PagoProveedor() { }

    public PagoProveedor(
        Guid ordenCompraId, 
        decimal montoAbonadoUSD, 
        decimal tasaCambio, 
        string metodoPago, 
        string referencia, 
        Guid? usuarioIdentityId = null, 
        string? observaciones = null)
    {
        if (ordenCompraId == Guid.Empty)
            throw new ArgumentException("El ID de la orden de compra es obligatorio.", nameof(ordenCompraId));

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(montoAbonadoUSD);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tasaCambio);
        ArgumentException.ThrowIfNullOrWhiteSpace(metodoPago);

        Id = Guid.NewGuid();
        OrdenCompraId = ordenCompraId;
        FechaPago = DateTime.UtcNow;
        MontoAbonadoUSD = Math.Round(montoAbonadoUSD, 2);
        TasaCambio = tasaCambio;
        MetodoPago = metodoPago.Trim();
        Referencia = referencia?.Trim() ?? string.Empty;
        UsuarioIdentityId = usuarioIdentityId;
        Observaciones = observaciones?.Trim();
    }

    /// <summary>
    /// Sobrecarga de conveniencia para recibir usuarioId en formato string (GUID).
    /// </summary>
    public PagoProveedor(
        Guid ordenCompraId, 
        decimal montoAbonadoUSD, 
        decimal tasaCambio, 
        string metodoPago, 
        string referencia, 
        string usuarioId, 
        string? observaciones = null)
        : this(
            ordenCompraId, 
            montoAbonadoUSD, 
            tasaCambio, 
            metodoPago, 
            referencia, 
            Guid.TryParse(usuarioId, out var parsed) ? parsed : null, 
            observaciones)
    {
    }

    public void Anular(Guid? usuarioId, string motivo)
    {
        if (Anulado)
            throw new InvalidOperationException("El abono al proveedor ya se encuentra anulado.");

        if (string.IsNullOrWhiteSpace(motivo))
            throw new ArgumentException("El motivo de anulación es obligatorio.", nameof(motivo));

        Anulado = true;
        FechaAnulacion = DateTime.UtcNow;
        UsuarioAnulacionId = (usuarioId.HasValue && usuarioId.Value != Guid.Empty) ? usuarioId : null;
        MotivoAnulacion = motivo.Trim();
    }

    public void Restaurar()
    {
        if (!Anulado)
            throw new InvalidOperationException("El abono al proveedor no se encuentra anulado.");

        Anulado = false;
        FechaAnulacion = null;
        UsuarioAnulacionId = null;
        MotivoAnulacion = null;
    }
}