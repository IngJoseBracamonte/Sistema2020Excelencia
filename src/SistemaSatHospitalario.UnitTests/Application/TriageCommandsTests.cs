using System;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class TriageCommandsTests
    {
        [Fact]
        public void RegistrarTriageYValoracionCommand_InheritsBaseCommandDefaults()
        {
            // Arrange & Act
            var command = new RegistrarTriageYValoracionCommand
            {
                CuentaServicioId = Guid.NewGuid(),
                MotivoConsulta = "Dolor Abdominal",
                TensionArterial = "120/80",
                Temperatura = 36.5m
            };

            // Assert
            Assert.True(command.RegistrarConstantesVitales);
            Assert.True(command.RegistrarValoracionFisica);
            Assert.True(command.RegistrarAntecedentes);
            Assert.True(command.RegistrarEstadoActual);
            Assert.Equal("Dolor Abdominal", command.MotivoConsulta);
            Assert.Equal("120/80", command.TensionArterial);
            Assert.Equal(36.5m, command.Temperatura);
            Assert.NotEqual(Guid.Empty, command.CuentaServicioId);
        }

        [Fact]
        public void ModificarTriageYValoracionCommand_InheritsBaseCommandDefaults()
        {
            // Arrange & Act
            var triageId = Guid.NewGuid();
            var valoracionId = Guid.NewGuid();
            var command = new ModificarTriageYValoracionCommand
            {
                TriageId = triageId,
                ValoracionId = valoracionId,
                MotivoConsulta = "Control Post-Operación"
            };

            // Assert
            Assert.Equal(triageId, command.TriageId);
            Assert.Equal(valoracionId, command.ValoracionId);
            Assert.Equal("Control Post-Operación", command.MotivoConsulta);
            Assert.True(command.RegistrarConstantesVitales);
        }
    }
}
