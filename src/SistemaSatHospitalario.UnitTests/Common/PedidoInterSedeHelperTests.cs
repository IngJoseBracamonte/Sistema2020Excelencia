using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Application.Common.Helpers;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Common
{
    public class PedidoInterSedeHelperTests
    {
        [Fact]
        public void CalcularSiguienteCorrelativo_WhenNullOrEmpty_ReturnsFirstSequence()
        {
            // Arrange
            string? latestCorrelativo = null;
            string year = "2026";

            // Act
            var result = PedidoInterSedeHelper.CalcularSiguienteCorrelativo(latestCorrelativo, year);

            // Assert
            Assert.Equal("PED-2026-0001", result);
        }

        [Theory]
        [InlineData("PED-2026-0001", "2026", "PED-2026-0002")]
        [InlineData("PED-2026-0009", "2026", "PED-2026-0010")]
        [InlineData("PED-2026-0099", "2026", "PED-2026-0100")]
        [InlineData("PED-2026-0999", "2026", "PED-2026-1000")]
        public void CalcularSiguienteCorrelativo_WhenValidLatest_IncrementsCorrectly(string latest, string year, string expected)
        {
            // Act
            var result = PedidoInterSedeHelper.CalcularSiguienteCorrelativo(latest, year);

            // Assert
            Assert.Equal(expected, result);
        }

        [Fact]
        public void MapToDto_MapsPedidoAndDetallesCorrectly()
        {
            // Arrange
            var solicitanteId = Guid.NewGuid();
            var proveedoraId = Guid.NewGuid();
            var usuarioId = Guid.NewGuid();
            var insumoId = Guid.NewGuid();

            var pedido = new PedidoInterSede("PED-2026-0005", solicitanteId, proveedoraId, usuarioId, "admin", "Observación Test");
            var detalle = new PedidoInterSedeDetalle(insumoId, 10);
            pedido.AgregarDetalle(detalle);

            // Act
            var dto = PedidoInterSedeHelper.MapToDto(pedido);

            // Assert
            Assert.Equal(pedido.Id, dto.Id);
            Assert.Equal("PED-2026-0005", dto.Correlativo);
            Assert.Equal(solicitanteId, dto.SedeSolicitanteId);
            Assert.Equal(proveedoraId, dto.SedeProveedoraId);
            Assert.Equal("Observación Test", dto.Observaciones);
            Assert.Single(dto.Detalles);
            Assert.Equal(insumoId, dto.Detalles[0].InsumoId);
            Assert.Equal(10, dto.Detalles[0].CantidadSolicitada);
        }
    }
}
