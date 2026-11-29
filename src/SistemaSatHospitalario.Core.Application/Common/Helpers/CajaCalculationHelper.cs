using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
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
                    var metodoVuelto = catalogoMetodos.FirstOrDefault(m => m.Valor == vueltoMetodoValor || m.Nombre == vueltoMetodoValor);
                    var vueltosMetodo = pagosActivos
                        .Where(p =>
                            (p.MetodoPagoNav != null && (p.MetodoPagoNav.Nombre == vueltoMetodoValor || p.MetodoPagoNav.Valor == vueltoMetodoValor)) ||
                            (metodoVuelto != null && p.MetodoPagoId.HasValue && p.MetodoPagoId.Value == metodoVuelto.Id))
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

        /// <summary>
        /// Recalcula y sincroniza las declaraciones de arqueo (<see cref="CajaDeclaracionMetodo"/>) de una caja ya cerrada
        /// cuando un administrador anula o restaura un pago posterior al cierre.
        /// </summary>
        public static async Task SincronizarDeclaracionesCajaCerradaAsync(
            IApplicationDbContext context,
            Guid cajaDiariaId,
            Guid? pagoExcluidoId,
            DetallePago? pagoRestaurado,
            CancellationToken cancellationToken)
        {
            if (cajaDiariaId == Guid.Empty
                || context.CajasDeclaracionesMetodos == null
                || context.CatalogoMetodosPago == null
                || context.DetallesPago == null)
            {
                return;
            }

            var declaraciones = await context.CajasDeclaracionesMetodos
                .Where(d => d.CajaDiariaId == cajaDiariaId)
                .ToListAsync(cancellationToken);

            if (declaraciones.Count == 0)
            {
                return;
            }

            var catalogoMetodos = await context.CatalogoMetodosPago
                .AsNoTracking()
                .Where(m => m.Activo)
                .ToListAsync(cancellationToken);

            var pagosCajaDb = await context.DetallesPago
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Include(d => d.MetodoPagoNav)
                .Include(d => d.ReciboFactura)
                .Where(d => d.ReciboFactura != null
                    && d.ReciboFactura.CajaDiariaId == cajaDiariaId
                    && !d.Anulado
                    && (!pagoExcluidoId.HasValue || d.Id != pagoExcluidoId.Value))
                .ToListAsync(cancellationToken);

            if (pagoRestaurado != null && pagosCajaDb.All(p => p.Id != pagoRestaurado.Id))
            {
                pagosCajaDb.Add(pagoRestaurado);
            }

            decimal tasaCambioCaja = 1m;
            if (context.RecibosFactura != null)
            {
                var tasaRecibo = await context.RecibosFactura
                    .AsNoTracking()
                    .Where(r => r.CajaDiariaId == cajaDiariaId && r.TasaCambioDia > 0)
                    .Select(r => (decimal?)r.TasaCambioDia)
                    .FirstOrDefaultAsync(cancellationToken);

                if (tasaRecibo.HasValue && tasaRecibo.Value > 0)
                {
                    tasaCambioCaja = tasaRecibo.Value;
                }
            }

            var calculados = CalcularMetodosEsperados(catalogoMetodos, pagosCajaDb);

            foreach (var calc in calculados)
            {
                var declaracion = declaraciones.FirstOrDefault(d => d.MetodoPagoId == calc.Metodo.Id);
                if (declaracion == null)
                {
                    continue;
                }

                decimal declaradoNetoOriginal = declaracion.MontoIngresado - declaracion.MontoVueltos;
                decimal declaradoNetoBase = (calc.Metodo.GrupoMoneda == 1 || calc.Metodo.EsUSD)
                    ? declaradoNetoOriginal
                    : (tasaCambioCaja > 0 ? declaradoNetoOriginal / tasaCambioCaja : 0m);

                decimal diferenciaOriginal = declaradoNetoOriginal - calc.EsperadoNetoOriginal;
                decimal diferenciaBase = declaradoNetoBase - calc.EsperadoNetoBase;

                declaracion.ActualizarEsperadoPostCierre(
                    calc.EsperadoIngresoOriginal,
                    calc.EsperadoVueltosOriginal,
                    diferenciaOriginal,
                    diferenciaBase);
            }
        }
    }
}
