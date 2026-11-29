using System;
using System.Collections.Generic;
using System.Linq;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.Core.Application.Common.Helpers
{
    public class MetodoCalculadoResumen
    {
        public CatalogoMetodoPago Metodo { get; set; } = null!;
        public string VueltoMetodoValor { get; set; } = string.Empty;
        public decimal EsperadoIngresoOriginal { get; set; }
        public decimal EsperadoIngresoBase { get; set; }
        public decimal EsperadoVueltosOriginal { get; set; }
        public decimal EsperadoVueltosBase { get; set; }
        public decimal EsperadoNetoOriginal => EsperadoIngresoOriginal - EsperadoVueltosOriginal;
        public decimal EsperadoNetoBase => EsperadoIngresoBase - EsperadoVueltosBase;
    }

    public static class CajaCalculationHelper
    {
        public static string ObtenerMetodoVueltoAsociado(string metodoValor)
        {
            return metodoValor switch
            {
                "Dolar Efectivo" => "Vuelto Efectivo USD",
                "Efectivo BS" => "Vuelto Efectivo BS",
                "Pago Movil" => "Vuelto Pago Movil",
                _ => string.Empty
            };
        }

        public static List<MetodoCalculadoResumen> CalcularMetodosEsperados(
            IEnumerable<CatalogoMetodoPago> catalogoMetodos,
            IEnumerable<DetallePago> allPayments)
        {
            var metodosPrincipales = catalogoMetodos
                .Where(m => !m.EsVuelto)
                .OrderBy(m => m.Orden)
                .ToList();

            var list = new List<MetodoCalculadoResumen>();

            var pagosActivos = allPayments.Where(p => !p.Anulado).ToList();

            foreach (var metodo in metodosPrincipales)
            {
                string vueltoMetodoValor = ObtenerMetodoVueltoAsociado(metodo.Valor);

                var pagosMetodo = pagosActivos
                    .Where(p => ((p.MetodoPagoNav != null && (p.MetodoPagoNav.Nombre == metodo.Valor || p.MetodoPagoNav.Valor == metodo.Valor)) || (p.MetodoPagoId.HasValue && p.MetodoPagoId.Value == metodo.Id)) && p.MontoAbonadoMoneda > 0)
                    .ToList();

                decimal esperadoIngresoOriginal = pagosMetodo.Sum(p => p.MontoAbonadoMoneda);
                decimal esperadoIngresoBase = pagosMetodo.Sum(p => p.EquivalenteAbonadoBase);

                decimal esperadoVueltosOriginal = 0;
                decimal esperadoVueltosBase = 0;
                if (!string.IsNullOrEmpty(vueltoMetodoValor))
                {
                    var vueltosMetodo = pagosActivos
                        .Where(p => p.MetodoPagoNav != null && (p.MetodoPagoNav.Nombre == vueltoMetodoValor || p.MetodoPagoNav.Valor == vueltoMetodoValor))
                        .ToList();

                    esperadoVueltosOriginal = Math.Abs(vueltosMetodo.Sum(p => p.MontoAbonadoMoneda));
                    esperadoVueltosBase = Math.Abs(vueltosMetodo.Sum(p => p.EquivalenteAbonadoBase));
                }

                list.Add(new MetodoCalculadoResumen
                {
                    Metodo = metodo,
                    VueltoMetodoValor = vueltoMetodoValor,
                    EsperadoIngresoOriginal = esperadoIngresoOriginal,
                    EsperadoIngresoBase = esperadoIngresoBase,
                    EsperadoVueltosOriginal = esperadoVueltosOriginal,
                    EsperadoVueltosBase = esperadoVueltosBase
                });
            }

            return list;
        }
    }
}
