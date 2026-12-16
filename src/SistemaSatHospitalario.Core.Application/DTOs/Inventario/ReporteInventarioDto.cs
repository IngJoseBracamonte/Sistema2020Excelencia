using System;
using System.Collections.Generic;

namespace SistemaSatHospitalario.Core.Application.DTOs.Inventario
{
    public class ReporteInventarioPdfDto
    {
        public DateTime FechaEmision { get; set; } = DateTime.UtcNow;
        public string SedeFiltro { get; set; } = "Consolidado Global";
        public string CategoriaFiltro { get; set; } = "Todas las Divisiones";
        public bool SoloConExistencia { get; set; }
        public bool SoloDiferentesDeCero { get; set; }
        public string? Busqueda { get; set; }
        public int TotalItems { get; set; }
        public int ItemsDisponibles { get; set; }
        public int ItemsStockBajo { get; set; }
        public int ItemsAgotados { get; set; }
        public decimal ValorTotalUSD { get; set; }
        public List<ReporteInventarioItemDto> Items { get; set; } = new();
    }

    public class ReporteInventarioItemDto
    {
        public Guid InsumoId { get; set; }
        public string Codigo { get; set; } = string.Empty;
        public string CodigoMaestroServicios { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;
        public string Categoria { get; set; } = string.Empty;
        public string SedeNombre { get; set; } = string.Empty;
        public string UnidadMedida { get; set; } = string.Empty;
        public decimal StockActual { get; set; }
        public decimal StockMinimo { get; set; }
        public decimal CostoUnitarioUSD { get; set; }
        public decimal ValorTotalUSD { get; set; }
        public string Estado { get; set; } = string.Empty;
    }
}
