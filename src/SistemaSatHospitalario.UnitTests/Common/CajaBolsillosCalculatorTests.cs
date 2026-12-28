using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Common
{
    public class CajaBolsillosCalculatorTests
    {
        private sealed class PagoTest : DetallePago
        {
            public PagoTest(Guid reciboId, CatalogoMetodoPago metodo, decimal monto, decimal equivalente)
                : base(reciboId, metodo.Id, "REF", monto, equivalente, 1m, Guid.NewGuid())
            {
                MetodoPagoNav = metodo;
            }
        }

        [Fact]
        public void CalculaVueltoPagoMovilComoSalidaDeBancoVes_AunqueElIngresoSeaEfectivoUsd()
        {
            var efectivoUsd = new CatalogoMetodoPago("Efectivo USD", "Dolar Efectivo", 1, false, 1);
            var vueltoPagoMovil = new CatalogoMetodoPago("Vuelto Pago Movil", "Vuelto Pago Movil", 2, true, 2);
            var reciboId = Guid.NewGuid();
            var pagos = new List<DetallePago>
            {
                new PagoTest(reciboId, efectivoUsd, 100m, 100m),
                new PagoTest(reciboId, vueltoPagoMovil, 40000m, 40m)
            };

            var resultado = CajaBolsillosCalculator.Calcular(
                new[] { efectivoUsd, vueltoPagoMovil },
                pagos);

            var ingreso = Assert.Single(resultado, x => x.Metodo.Id == efectivoUsd.Id);
            var salida = Assert.Single(resultado, x => x.Metodo.Id == vueltoPagoMovil.Id);

            Assert.Equal(CajaBolsillosCalculator.EfectivoFisico, ingreso.CategoriaBolsillo);
            Assert.Equal(100m, ingreso.EsperadoNetoBaseUsd);
            Assert.Equal(CajaBolsillosCalculator.BancoVes, salida.CategoriaBolsillo);
            Assert.Equal(-40m, salida.EsperadoNetoBaseUsd);
            Assert.Equal(60m, ingreso.EsperadoNetoBaseUsd + salida.EsperadoNetoBaseUsd);
        }

        [Fact]
        public void ClasificaMetodosElectronicosVesYUsdEnBolsillosDiferentes()
        {
            var pagoMovil = new CatalogoMetodoPago("Pago Móvil", "Pago Movil", 2);
            var zelle = new CatalogoMetodoPago("Zelle", "Zelle", 1);

            Assert.Equal(CajaBolsillosCalculator.BancoVes, CajaBolsillosCalculator.ClasificarBolsillo(pagoMovil));
            Assert.Equal(CajaBolsillosCalculator.BancoDivisa, CajaBolsillosCalculator.ClasificarBolsillo(zelle));
        }

        [Fact]
        public void AplicaFallbackAuditableParaVueltoHistoricoSinDetalle()
        {
            var efectivoUsd = new CatalogoMetodoPago("Efectivo USD", "Dolar Efectivo", 1);
            var vueltoEfectivo = new CatalogoMetodoPago("Vuelto Efectivo USD", "Vuelto Efectivo USD", 1, true);
            var recibo = new ReciboFactura(
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                new ReciboFacturaMontos(1m, 60m, 40m));

            var resultado = CajaBolsillosCalculator.Calcular(
                new[] { efectivoUsd, vueltoEfectivo },
                Array.Empty<DetallePago>(),
                new[] { recibo });

            var vuelto = Assert.Single(resultado, x => x.Metodo.Id == vueltoEfectivo.Id);
            Assert.True(vuelto.EsFallbackVueltoHistorico);
            Assert.Equal(40m, vuelto.EsperadoVueltosOriginal);
            Assert.Equal(-40m, vuelto.EsperadoNetoBaseUsd);
        }
    }
}