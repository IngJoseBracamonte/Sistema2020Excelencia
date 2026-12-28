using System;

namespace SistemaSatHospitalario.Core.Domain.Entities.Admision
{
    public readonly record struct CajaDeclaracionMontos(
        decimal MontoIngresado,
        decimal MontoVueltos,
        decimal MontoEsperadoIngreso,
        decimal MontoEsperadoVueltos,
        decimal DiferenciaOriginal,
        decimal DiferenciaBase,
        int GrupoMoneda = 1,
        string MonedaCodigo = "USD",
        string CategoriaBolsillo = "BANCO_DIVISA",
        decimal MontoDeclaradoBaseUsd = 0m,
        decimal MontoEsperadoBaseUsd = 0m,
        string? NumeroLoteReferencia = null,
        string? Observacion = null);

    public class CajaDeclaracionMetodo
    {
        public Guid Id { get; private set; }
        public Guid CajaDiariaId { get; private set; }
        public Guid MetodoPagoId { get; private set; }
        public decimal MontoIngresado { get; private set; }
        public decimal MontoVueltos { get; private set; }
        public decimal MontoEsperadoIngreso { get; private set; }
        public decimal MontoEsperadoVueltos { get; private set; }
        public decimal DiferenciaOriginal { get; private set; }
        public decimal DiferenciaBase { get; private set; }
        public int GrupoMoneda { get; private set; }
        public string MonedaCodigo { get; private set; } = "USD";
        public string CategoriaBolsillo { get; private set; } = "BANCO_DIVISA";
        public decimal MontoDeclaradoBaseUsd { get; private set; }
        public decimal MontoEsperadoBaseUsd { get; private set; }
        public string? NumeroLoteReferencia { get; private set; }
        public string? Observacion { get; private set; }
        public virtual CajaDiaria CajaDiaria { get; private set; } = null!;
        public virtual CatalogoMetodoPago MetodoPago { get; private set; } = null!;
        private CajaDeclaracionMetodo() { }

        public CajaDeclaracionMetodo(Guid cajaDiariaId, Guid metodoPagoId, CajaDeclaracionMontos montos)
        {
            if (cajaDiariaId == Guid.Empty) throw new ArgumentException("La caja es requerida.", nameof(cajaDiariaId));
            if (metodoPagoId == Guid.Empty) throw new ArgumentException("El método de pago es requerido.", nameof(metodoPagoId));
            if (string.IsNullOrWhiteSpace(montos.MonedaCodigo)) throw new ArgumentException("La moneda es requerida.", nameof(montos));
            Id = Guid.NewGuid();
            CajaDiariaId = cajaDiariaId;
            MetodoPagoId = metodoPagoId;
            MontoIngresado = montos.MontoIngresado;
            MontoVueltos = montos.MontoVueltos;
            MontoEsperadoIngreso = montos.MontoEsperadoIngreso;
            MontoEsperadoVueltos = montos.MontoEsperadoVueltos;
            DiferenciaOriginal = montos.DiferenciaOriginal;
            DiferenciaBase = montos.DiferenciaBase;
            GrupoMoneda = montos.GrupoMoneda;
            MonedaCodigo = montos.MonedaCodigo.Trim().ToUpperInvariant();
            CategoriaBolsillo = string.IsNullOrWhiteSpace(montos.CategoriaBolsillo) ? "BANCO_DIVISA" : montos.CategoriaBolsillo.Trim().ToUpperInvariant();
            MontoDeclaradoBaseUsd = montos.MontoDeclaradoBaseUsd;
            MontoEsperadoBaseUsd = montos.MontoEsperadoBaseUsd;
            NumeroLoteReferencia = string.IsNullOrWhiteSpace(montos.NumeroLoteReferencia) ? null : montos.NumeroLoteReferencia.Trim();
            Observacion = string.IsNullOrWhiteSpace(montos.Observacion) ? null : montos.Observacion.Trim();
        }

        public void ActualizarEsperadoPostCierre(decimal nuevoEsperadoIngreso, decimal nuevoEsperadoVueltos,
            decimal nuevaDiferenciaOriginal, decimal nuevaDiferenciaBase)
        {
            MontoEsperadoIngreso = nuevoEsperadoIngreso;
            MontoEsperadoVueltos = nuevoEsperadoVueltos;
            DiferenciaOriginal = nuevaDiferenciaOriginal;
            DiferenciaBase = nuevaDiferenciaBase;
        }
    }
}