using System;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class FechaVencimientoServiciosTests
    {
        [Fact]
        public void ActualizarMetadataDocumentos_ConFechaVencimientoManual_PreservaFechaSinDesfaseAunqueExistaDiasLiquidar()
        {
            // Arrange
            var cxc = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            var fechaCompromiso = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Unspecified);
            var fechaManual = new DateTime(2027, 1, 15, 0, 0, 0, DateTimeKind.Unspecified);

            // Act
            cxc.ActualizarMetadataDocumentos(
                quienAutorizo: "Admin",
                doctorProcedimiento: null,
                informacionAdicional: null,
                diasLiquidar: 1,
                cuotas: 1,
                fechaCompromiso: fechaCompromiso,
                fechaVencimiento: fechaManual);

            // Assert
            Assert.Equal(fechaManual.Date, cxc.FechaVencimiento?.Date);
            Assert.Equal(1, cxc.DiasLiquidar);
        }

        [Fact]
        public void ActualizarMetadataDocumentos_SinFechaVencimiento_CalculaDesdeDiasLiquidar()
        {
            // Arrange
            var cxc = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 100m, 0m);
            var fechaCompromiso = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Unspecified);

            // Act
            cxc.ActualizarMetadataDocumentos(
                quienAutorizo: null,
                doctorProcedimiento: null,
                informacionAdicional: null,
                diasLiquidar: 15,
                cuotas: 2,
                fechaCompromiso: fechaCompromiso,
                fechaVencimiento: null);

            // Assert
            Assert.Equal(new DateTime(2027, 1, 4), cxc.FechaVencimiento?.Date);
            Assert.Equal(15, cxc.DiasLiquidar);
            Assert.Equal(2, cxc.Cuotas);
        }

        [Fact]
        public void RegistrarCondicionesCompromiso_ConFechaVencimientoManual_NoSobrescribeConDiasLiquidar()
        {
            // Arrange
            var cxc = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 250m, 50m);
            var fechaCompromiso = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Unspecified);
            var fechaManual = new DateTime(2027, 2, 10, 0, 0, 0, DateTimeKind.Unspecified);

            // Act
            cxc.RegistrarCondicionesCompromiso(
                diasLiquidar: 7,
                cuotas: 2,
                fechaCompromiso: fechaCompromiso,
                fechaVencimiento: fechaManual);

            // Assert
            Assert.Equal(fechaManual.Date, cxc.FechaVencimiento?.Date);
            Assert.Equal(7, cxc.DiasLiquidar);
            Assert.True(cxc.CompromisoGenerado);
        }

        [Fact]
        public void RegistrarCondicionesCompromiso_SinFechaVencimiento_CalculaDesdeDiasEfectivos()
        {
            // Arrange
            var cxc = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 250m, 50m);
            var fechaCompromiso = new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Unspecified);

            // Act
            cxc.RegistrarCondicionesCompromiso(
                diasLiquidar: 1,
                cuotas: 1,
                fechaCompromiso: fechaCompromiso,
                fechaVencimiento: null);

            // Assert
            Assert.Equal(new DateTime(2026, 12, 21), cxc.FechaVencimiento?.Date);
            Assert.Equal(1, cxc.DiasLiquidar);
        }

        [Fact]
        public void RegistrarCondicionesCompromiso_ConFechaUtc_ConvierteAHorarioVenezuela()
        {
            // Arrange
            var cxc = new CuentaPorCobrar(Guid.NewGuid(), Guid.NewGuid(), 80m, 0m);
            // 2027-01-10T02:00:00Z corresponde a 2027-01-09T22:00:00 en Venezuela (UTC-4)
            var fechaUtc = new DateTime(2027, 1, 10, 2, 0, 0, DateTimeKind.Utc);

            // Act
            cxc.RegistrarCondicionesCompromiso(
                diasLiquidar: 10,
                cuotas: 1,
                fechaCompromiso: new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Unspecified),
                fechaVencimiento: fechaUtc);

            // Assert
            Assert.Equal(new DateTime(2027, 1, 9), cxc.FechaVencimiento?.Date);
        }
    }
}
