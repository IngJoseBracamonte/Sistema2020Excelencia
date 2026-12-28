using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Admision
{
    public class ActaCierreCajaPdfDto
    {
        public Guid CajaId { get; set; }
        public string NumeroActa { get; set; } = string.Empty;
        public string Usuario { get; set; } = string.Empty;
        public string Sede { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public DateTime FechaOperativa { get; set; }
        public DateTime FechaApertura { get; set; }
        public DateTime? FechaCierre { get; set; }
        public decimal FondoInicialUsd { get; set; }
        public decimal FondoInicialBs { get; set; }
        public decimal TasaReferenciaCierre { get; set; }
        public decimal TotalEsperadoBaseUsd { get; set; }
        public decimal TotalDeclaradoBaseUsd { get; set; }
        public decimal DiferenciaBaseUsd { get; set; }
        public decimal EfectivoFisicoDeclaradoUsd { get; set; }
        public decimal EfectivoFisicoDeclaradoBs { get; set; }
        public string Observaciones { get; set; } = string.Empty;
        public List<ActaCajaMetodoPdfDto> Metodos { get; set; } = new();
        public List<ActaCajaMovimientoPdfDto> Movimientos { get; set; } = new();
    }

    public class ActaCajaMetodoPdfDto
    {
        public string Metodo { get; set; } = string.Empty;
        public string MonedaCodigo { get; set; } = "USD";
        public string CategoriaBolsillo { get; set; } = string.Empty;
        public decimal EsperadoOriginal { get; set; }
        public decimal DeclaradoOriginal { get; set; }
        public decimal DiferenciaOriginal { get; set; }
        public decimal EsperadoBaseUsd { get; set; }
        public decimal DeclaradoBaseUsd { get; set; }
        public decimal DiferenciaBaseUsd { get; set; }
        public string NumeroLoteReferencia { get; set; } = string.Empty;
        public string Observacion { get; set; } = string.Empty;
    }

    public class ActaCajaMovimientoPdfDto
    {
        public DateTime Fecha { get; set; }
        public string Recibo { get; set; } = string.Empty;
        public string Paciente { get; set; } = string.Empty;
        public string Metodo { get; set; } = string.Empty;
        public string MonedaCodigo { get; set; } = "USD";
        public decimal MontoOriginal { get; set; }
        public decimal EquivalenteUsd { get; set; }
        public string Referencia { get; set; } = string.Empty;
        public bool EsVuelto { get; set; }
        public bool Anulado { get; set; }
    }
}