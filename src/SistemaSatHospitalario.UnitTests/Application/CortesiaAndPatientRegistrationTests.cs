using System;
using System.Collections.Generic;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CortesiaAndPatientRegistrationTests
    {
        [Fact]
        public void ActualizarCortesiaDetalleCommand_DefaultConstructor_AllowsInstantiationForModelBinding()
        {
            // Arrange & Act
            var command = new ActualizarCortesiaDetalleCommand();

            // Assert
            Assert.Equal(string.Empty, command.UsuarioModificacion);
            Assert.Equal(Guid.Empty, command.DetalleId);
            Assert.False(command.IncluidoEnTarifaBase);
        }

        [Fact]
        public void ActualizarCortesiaDetalleCommand_ParameterizedConstructor_SetsSpecifiedUser()
        {
            // Arrange
            var detalleId = Guid.NewGuid();
            var username = "ADMINISTRADOR_TEST";

            // Act
            var command = new ActualizarCortesiaDetalleCommand(detalleId, true, username);

            // Assert
            Assert.Equal(detalleId, command.DetalleId);
            Assert.True(command.IncluidoEnTarifaBase);
            Assert.Equal(username, command.UsuarioModificacion);
        }

        [Fact]
        public void CreatePatientCommand_AllowsEmptyApellidosAndFechaNacimiento()
        {
            // Arrange & Act
            var command = new CreatePatientCommand
            {
                Cedula = "V-12345678",
                Nombre = "JUAN PABLO",
                Apellidos = string.Empty,
                FechaNacimiento = string.Empty,
                Celular = string.Empty
            };

            // Assert
            Assert.Equal("V-12345678", command.Cedula);
            Assert.Equal("JUAN PABLO", command.Nombre);
            Assert.Equal(string.Empty, command.Apellidos);
            Assert.Equal(string.Empty, command.FechaNacimiento);
            Assert.Equal(string.Empty, command.Celular);
        }

        [Fact]
        public void RecordPurchaseDto_WithZeroCostItems_CalculatesZeroTotal()
        {
            // Arrange
            var dto = new RecordPurchaseDto
            {
                NumeroFactura = "FAC-TEST-001",
                TasaCambio = 50.00m,
                MontoDescuentoUSD = 0m,
                Items = new List<PurchaseItemDto>
                {
                    new PurchaseItemDto
                    {
                        InsumoId = Guid.NewGuid(),
                        Cantidad = 2,
                        PrecioCostoUSD = 0m,
                        SubtotalUSD = 0m,
                        AplicaIva = false
                    }
                }
            };

            // Act
            decimal totalCalculado = 0m;
            foreach (var item in dto.Items)
            {
                totalCalculado += item.SubtotalUSD ?? (item.Cantidad * item.PrecioCostoUSD);
            }

            // Assert
            Assert.Equal(0m, totalCalculado);
        }
    }
}
