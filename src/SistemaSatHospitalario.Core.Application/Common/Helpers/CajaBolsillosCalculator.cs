using System;
using System.Collections.Generic;
using System.Linq;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public sealed class CajaMetodoEsperado
    {
        public CatalogoMetodoPago Metodo { get; init; } = null!;
        public string MonedaCodigo { get; init; } = "USD";
        public string CategoriaBolsillo { get; init; } = "BANCO_DIVISA";
        public bool EsVuelto { get; init; }
        public decimal EsperadoIngresoOriginal { get; init; }
        public decimal EsperadoIngresoBaseUsd { get; init; }
        public decimal EsperadoVueltosOriginal { get; init; }
        public decimal EsperadoVueltosBaseUsd { get; init; }
        public bool EsFallbackVueltoHistorico { get; init; }
        public decimal EsperadoNetoOriginal => EsVuelto ? -EsperadoVueltosOriginal : EsperadoIngresoOriginal - EsperadoVueltosOriginal;
        public decimal EsperadoNetoBaseUsd => EsVuelto ? -EsperadoVueltosBaseUsd : EsperadoIngresoBaseUsd - EsperadoVueltosBaseUsd;
    }

    /// <summary>
    /// Calcula cada método como movimiento de entrada o salida independiente.
    /// Un vuelto por Pago Móvil reduce el bolsillo bancario VES incluso cuando el ingreso original fue efectivo USD.
    /// </summary>
    public static class CajaBolsillosCalculator
    {
        public const string EfectivoFisico = "EFECTIVO_FISICO";
        public const string BancoDivisa = "BANCO_DIVISA";
        public const string BancoVes = "BANCO_VES";

        public static string ObtenerMonedaCodigo(CatalogoMetodoPago metodo)
        {
            var codigo = metodo.Moneda?.Codigo;
            if (!string.IsNullOrWhiteSpace(codigo))
                return codigo.Trim().ToUpperInvariant();

            if (metodo.EsUSD || metodo.GrupoMoneda == 1) return "USD";
            if (metodo.GrupoMoneda == 2) return "VES";
            return $"MONEDA_{metodo.GrupoMoneda}";
        }

        public static string ClasificarBolsillo(CatalogoMetodoPago metodo)
        {
            var descriptor = $"{metodo.Valor} {metodo.Nombre}";
            if (descriptor.Contains("efectivo", StringComparison.OrdinalIgnoreCase))
                return EfectivoFisico;

            return string.Equals(ObtenerMonedaCodigo(metodo), "VES", StringComparison.OrdinalIgnoreCase)
                ? BancoVes
                : BancoDivisa;
        }

        public static IReadOnlyList<CajaMetodoEsperado> Calcular(
            IEnumerable<CatalogoMetodoPago> catalogo,
            IEnumerable<DetallePago> pagos,
            IEnumerable<ReciboFactura>? recibos = null)
        {
            var metodos = catalogo.Where(m => m.Activo).OrderBy(m => m.Orden).ToList();
            var activos = pagos.Where(p => !p.Anulado).ToList();
            var porMetodo = activos
                .Where(p => p.MetodoPagoId.HasValue)
                .GroupBy(p => p.MetodoPagoId!.Value)
                .ToDictionary(g => g.Key, g => g.ToList());
            var metodosPorId = metodos.ToDictionary(m => m.Id);

            decimal vueltoHistoricoUsd = 0m;
            if (recibos != null)
            {
                foreach (var recibo in recibos.Where(r => r.MontoVueltoUSD > 0m))
                {
                    var tieneDetalleVuelto = recibo.DetallesPago.Any(detalle =>
                        detalle.MetodoPagoId.HasValue
                        && metodosPorId.TryGetValue(detalle.MetodoPagoId.Value, out var metodoDetalle)
                        && metodoDetalle.EsVuelto
                        && !detalle.Anulado);

                    if (!tieneDetalleVuelto)
                        vueltoHistoricoUsd += recibo.MontoVueltoUSD;
                }
            }

            var metodoVueltoEfectivoUsd = metodos.FirstOrDefault(m =>
                string.Equals(m.Valor, "Vuelto Efectivo USD", StringComparison.OrdinalIgnoreCase)
                || string.Equals(m.Nombre, "Vuelto Efectivo USD", StringComparison.OrdinalIgnoreCase));

            var resultado = new List<CajaMetodoEsperado>(metodos.Count);
            foreach (var metodo in metodos)
            {
                var movimientos = porMetodo.TryGetValue(metodo.Id, out var lista)
                    ? lista
                    : new List<DetallePago>();

                decimal montoOriginal = movimientos.Sum(p => p.MontoAbonadoMoneda);
                decimal equivalenteBase = movimientos.Sum(p => p.EquivalenteAbonadoBase);

                decimal ingresoOriginal = 0m;
                decimal ingresoBase = 0m;
                decimal vueltoOriginal = 0m;
                decimal vueltoBase = 0m;

                if (metodo.EsVuelto)
                {
                    vueltoOriginal = Math.Abs(montoOriginal);
                    vueltoBase = Math.Abs(equivalenteBase);
                }
                else
                {
                    ingresoOriginal = movimientos.Where(p => p.MontoAbonadoMoneda > 0m).Sum(p => p.MontoAbonadoMoneda);
                    ingresoBase = movimientos.Where(p => p.MontoAbonadoMoneda > 0m).Sum(p => p.EquivalenteAbonadoBase);
                }

                bool fallback = metodoVueltoEfectivoUsd != null
                    && metodoVueltoEfectivoUsd.Id == metodo.Id
                    && vueltoHistoricoUsd > 0m;

                if (fallback)
                {
                    vueltoOriginal += vueltoHistoricoUsd;
                    vueltoBase += vueltoHistoricoUsd;
                }

                resultado.Add(new CajaMetodoEsperado
                {
                    Metodo = metodo,
                    MonedaCodigo = ObtenerMonedaCodigo(metodo),
                    CategoriaBolsillo = ClasificarBolsillo(metodo),
                    EsVuelto = metodo.EsVuelto,
                    EsperadoIngresoOriginal = ingresoOriginal,
                    EsperadoIngresoBaseUsd = ingresoBase,
                    EsperadoVueltosOriginal = vueltoOriginal,
                    EsperadoVueltosBaseUsd = vueltoBase,
                    EsFallbackVueltoHistorico = fallback
                });
            }

            return resultado;
        }
    }
}