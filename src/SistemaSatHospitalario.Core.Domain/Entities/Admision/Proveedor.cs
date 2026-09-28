using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision;

public class Proveedor
{
    public Guid Id { get; private set; }
    public string RIF { get; private set; } = string.Empty;
    public string RazonSocial { get; private set; } = string.Empty;
    public string? Direccion { get; private set; }
    public string? Telefono { get; private set; }
    public decimal PorcentajeRetencionIva { get; private set; } = 75.00m;
    public bool Activo { get; private set; }
    public DateTime FechaRegistro { get; private set; }

    protected Proveedor() { }

    public Proveedor(string rif, string razonSocial, string? direccion = null, string? telefono = null, decimal porcentajeRetencionIva = 75.00m)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rif);
        ArgumentException.ThrowIfNullOrWhiteSpace(razonSocial);

        if (porcentajeRetencionIva < 0 || porcentajeRetencionIva > 100)
            throw new ArgumentOutOfRangeException(nameof(porcentajeRetencionIva), "El porcentaje de retención debe estar entre 0 y 100.");

        Id = Guid.NewGuid();
        RIF = rif.Trim().ToUpperInvariant();
        RazonSocial = razonSocial.Trim();
        Direccion = direccion?.Trim();
        Telefono = telefono?.Trim();
        PorcentajeRetencionIva = Math.Round(porcentajeRetencionIva, 2);
        Activo = true;
        FechaRegistro = DateTime.UtcNow;
    }

    public void Actualizar(string rif, string razonSocial, string? direccion, string? telefono, decimal porcentajeRetencionIva = 75.00m)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rif);
        ArgumentException.ThrowIfNullOrWhiteSpace(razonSocial);

        if (porcentajeRetencionIva < 0 || porcentajeRetencionIva > 100)
            throw new ArgumentOutOfRangeException(nameof(porcentajeRetencionIva), "El porcentaje de retención debe estar entre 0 y 100.");

        RIF = rif.Trim().ToUpperInvariant();
        RazonSocial = razonSocial.Trim();
        Direccion = direccion?.Trim();
        Telefono = telefono?.Trim();
        PorcentajeRetencionIva = Math.Round(porcentajeRetencionIva, 2);
    }

    public void ActualizarRetencionIva(decimal nuevoPorcentaje)
    {
        if (nuevoPorcentaje < 0 || nuevoPorcentaje > 100)
            throw new ArgumentOutOfRangeException(nameof(nuevoPorcentaje), "El porcentaje de retención debe estar entre 0 y 100.");

        PorcentajeRetencionIva = Math.Round(nuevoPorcentaje, 2);
    }

    public void Desactivar() => Activo = false;
    public void Activar() => Activo = true;
}