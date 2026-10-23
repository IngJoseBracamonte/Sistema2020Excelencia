using System;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.State;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Domain
{
    public class CuentaPorCobrarStateTests
    {
        [Fact]
        public void EstadoInicial_DebeSerPendiente_ConSaldoPendienteIgualAlTotal()
        {
            // Arrange & Act
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 500.00m, 0.00m);

            // Assert
            Assert.Equal(EstadoConstants.Pendiente, ar.Estado);
            Assert.IsType<PendienteARState>(ar.CurrentState);
            Assert.Equal(500.00m, ar.SaldoPendienteBase);
            Assert.Equal(0.00m, ar.MontoPagadoBase);
        }

        [Fact]
        public void PendienteARState_DebeTransicionarAParcial_CuandoAbonoEsMenorAlTotal()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 500.00m, 0.00m);

            // Act
            ar.RegistrarAbono(200.00m);

            // Assert
            Assert.Equal(EstadoConstants.Parcial, ar.Estado);
            Assert.IsType<ParcialARState>(ar.CurrentState);
            Assert.Equal(200.00m, ar.MontoPagadoBase);
            Assert.Equal(300.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void PendienteARState_DebeTransicionarACobrada_CuandoAbonoEsExacto()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 522.00m, 0.00m);

            // Act
            ar.RegistrarAbono(522.00m);

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(522.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void PendienteARState_DebeTransicionarACobrada_ConToleranciaCentavosMenorOIgualA0005()
        {
            // Arrange: Caso Julio González con discrepancia flotante de Bs a USD (521.996 USD vs 522.00 USD)
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 522.00m, 0.00m);

            // Act
            ar.RegistrarAbono(521.996m);

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(522.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void PendienteARState_DebeSaldarCuenta_CuandoFaltaUnMilesimoUSD_0001()
        {
            // Arrange: Diferencia residual de exactamente 0.001 USD (total 100.00 vs abono 99.999)
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100.00m, 0.00m);

            // Act
            ar.RegistrarAbono(99.999m);

            // Assert: Regla 16 - Se debe saldar automáticamente a $0.00 de deuda
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(100.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void Constructor_DebeSaldarCuenta_CuandoPagadoEstaDentroDeToleranciaDe0005()
        {
            // Arrange & Act (Diferencia de 0.001 USD en rehidratación o creación)
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 250.00m, 249.999m);

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(250.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void SincronizarMontos_DebeSaldarCuenta_CuandoPagadoEstaDentroDeToleranciaDe0005()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 300.00m, 0.00m);

            // Act: Sincronización con diferencia de 0.002 USD
            ar.SincronizarMontos(300.00m, 299.998m);

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(300.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void PendienteARState_DebeLanzarExcepcion_CuandoAbonoExcedeSaldoPendiente()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 500.00m, 0.00m);

            // Act & Assert
            var ex = Assert.Throws<InvalidOperationException>(() => ar.RegistrarAbono(550.00m));
            Assert.Contains("supera el saldo pendiente", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ParcialARState_DebeTransicionarACobrada_CuandoNuevoAbonoSaldaremanente()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 500.00m, 0.00m);
            ar.RegistrarAbono(200.00m);
            Assert.IsType<ParcialARState>(ar.CurrentState);

            // Act
            ar.RegistrarAbono(300.00m);

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(500.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void ParcialARState_DebeLanzarExcepcion_CuandoAbonoExcedeSaldoRestante()
        {
            // Arrange: Saldo restante = 300.00 USD
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 500.00m, 0.00m);
            ar.RegistrarAbono(200.00m);

            // Act & Assert (intento de abonar 305 USD cuando solo debe 300)
            var ex = Assert.Throws<InvalidOperationException>(() => ar.RegistrarAbono(305.00m));
            Assert.Contains("supera el saldo pendiente", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void CobradaARState_DebeRechazarAbonosAdicionales_ParaEvitarDobleCobro()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 300.00m, 0.00m);
            ar.RegistrarAbono(300.00m);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);

            // Act & Assert (Cajero concurrente intentando cobrar nuevamente)
            var ex = Assert.Throws<InvalidOperationException>(() => ar.RegistrarAbono(50.00m));
            Assert.Contains("ya se encuentra totalmente saldada", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void MarcarComoCobrada_DebeTransicionarDirectoACobrada_LiquidandoTotal()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 450.00m, 50.00m);

            // Act
            ar.MarcarComoCobrada();

            // Assert
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.IsType<CobradaARState>(ar.CurrentState);
            Assert.Equal(450.00m, ar.MontoPagadoBase);
            Assert.Equal(0.00m, ar.SaldoPendienteBase);
        }

        [Fact]
        public void Anular_DebeTransicionarAAnulada_CuandoNoTienePagos()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 200.00m, 0.00m);
            var usuarioId = Guid.NewGuid();

            // Act
            ar.Anular("Error administrativo en admisión", usuarioId);

            // Assert
            Assert.Equal(EstadoConstants.Anulada, ar.Estado);
            Assert.IsType<AnuladaARState>(ar.CurrentState);
        }

        [Fact]
        public void Anular_DebeLanzarExcepcion_CuandoYaTieneAbonos()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 200.00m, 0.00m);
            ar.RegistrarAbono(50.00m);

            // Act & Assert
            var ex = Assert.Throws<InvalidOperationException>(() => ar.Anular("Cancelación directa", Guid.NewGuid()));
            Assert.Contains("No se puede anular una cuenta con abonos parciales", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Auditar_DebeExigirUsuarioAutenticadoValido()
        {
            // Arrange
            var ar = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100.00m, 0.00m);

            // Act & Assert
            Assert.Throws<ArgumentException>(() => ar.MarcarComoAuditada(Guid.Empty));
        }

        [Fact]
        public void StateFactory_DebeRehidratarEstadoCorrectamente_SegunEstadoYMontos()
        {
            // Arrange & Act
            var stateCobrada = CuentaPorCobrarStateFactory.GetState(EstadoConstants.Cobrada, 100, 100);
            var stateParcial = CuentaPorCobrarStateFactory.GetState(EstadoConstants.Parcial, 100, 50);
            var statePendiente = CuentaPorCobrarStateFactory.GetState(EstadoConstants.Pendiente, 100, 0);
            var stateAnulada = CuentaPorCobrarStateFactory.GetState(EstadoConstants.Anulada, 100, 0);

            // Assert
            Assert.IsType<CobradaARState>(stateCobrada);
            Assert.IsType<ParcialARState>(stateParcial);
            Assert.IsType<PendienteARState>(statePendiente);
            Assert.IsType<AnuladaARState>(stateAnulada);
        }
    }
}
