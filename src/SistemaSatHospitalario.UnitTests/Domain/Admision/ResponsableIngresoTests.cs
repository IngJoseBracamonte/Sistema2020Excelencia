using System;
using Xunit;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;

namespace SistemaSatHospitalario.UnitTests.Domain.Admision
{
    public class ResponsableIngresoTests
    {
        [Fact]
        public void Constructor_DeberiaCrearResponsableCorrectamente_CuandoDatosSonValidos()
        {
            // Arrange
            var cuentaId = Guid.NewGuid();
            var nombres = "María Auxiliadora Pérez";
            var cedula = "V-15890123";
            var parentesco = "Madre";
            var telefonoPrincipal = "0414-1234567";
            var telefonoSecundario = "0273-5521234";
            var direccion = "Av. Los Llanos, Barinas";

            // Act
            var responsable = new ResponsableIngreso(
                cuentaId,
                nombres,
                cedula,
                parentesco,
                telefonoPrincipal,
                telefonoSecundario,
                direccion,
                esGaranteFinanciero: true,
                esContactoEmergencia: true
            );

            // Assert
            Assert.NotEqual(Guid.Empty, responsable.Id);
            Assert.Equal(cuentaId, responsable.CuentaServicioId);
            Assert.Equal(nombres, responsable.NombresApellidos);
            Assert.Equal(cedula, responsable.CedulaPasaporte);
            Assert.Equal(parentesco, responsable.Parentesco);
            Assert.Equal(telefonoPrincipal, responsable.TelefonoPrincipal);
            Assert.Equal(telefonoSecundario, responsable.TelefonoSecundario);
            Assert.Equal(direccion, responsable.DireccionHabitacion);
            Assert.True(responsable.EsGaranteFinanciero);
            Assert.True(responsable.EsContactoEmergencia);
        }

        [Theory]
        [InlineData("", "V-123", "Padre", "0414-0000000")]
        [InlineData("   ", "V-123", "Padre", "0414-0000000")]
        [InlineData("Juan Pérez", "", "Padre", "0414-0000000")]
        [InlineData("Juan Pérez", "V-123", "", "0414-0000000")]
        [InlineData("Juan Pérez", "V-123", "Padre", "")]
        public void Constructor_DeberiaLanzarExcepcion_CuandoCamposObligatoriosSonInvalidos(
            string nombres, string cedula, string parentesco, string telefono)
        {
            // Arrange
            var cuentaId = Guid.NewGuid();

            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ResponsableIngreso(
                cuentaId,
                nombres,
                cedula,
                parentesco,
                telefono
            ));
        }

        [Fact]
        public void Constructor_DeberiaLanzarExcepcion_CuandoCuentaServicioIdEsVacio()
        {
            // Act & Assert
            Assert.Throws<ArgumentException>(() => new ResponsableIngreso(
                Guid.Empty,
                "Pedro Gómez",
                "V-999888",
                "Hermano",
                "0412-1112233"
            ));
        }

        [Fact]
        public void ActualizarDatos_DeberiaModificarPropiedadesCorrectamente()
        {
            // Arrange
            var cuentaId = Guid.NewGuid();
            var responsable = new ResponsableIngreso(
                cuentaId,
                "Nombre Anterior",
                "V-111",
                "Tío",
                "0424-1111111"
            );

            // Act
            responsable.ActualizarDatos(
                "Nombre Nuevo",
                "V-222",
                "Tutor Legal",
                "0416-2222222",
                "0273-0000000",
                "Nueva Dirección",
                esGaranteFinanciero: false,
                esContactoEmergencia: true
            );

            // Assert
            Assert.Equal("Nombre Nuevo", responsable.NombresApellidos);
            Assert.Equal("V-222", responsable.CedulaPasaporte);
            Assert.Equal("Tutor Legal", responsable.Parentesco);
            Assert.Equal("0416-2222222", responsable.TelefonoPrincipal);
            Assert.Equal("0273-0000000", responsable.TelefonoSecundario);
            Assert.Equal("Nueva Dirección", responsable.DireccionHabitacion);
            Assert.False(responsable.EsGaranteFinanciero);
            Assert.True(responsable.EsContactoEmergencia);
        }

        [Fact]
        public void CuentaServicios_DeberiaVincularResponsableCorrectamente()
        {
            // Arrange
            var cuenta = new CuentaServicios(Guid.NewGuid(), "Emergencia");
            
            // Act
            var resp = cuenta.RegistrarResponsableIngreso(
                "Carlos Mendoza",
                "V-14555666",
                "Padre",
                "0414-9988776",
                "0412-3322114",
                "Sector Centro, Barinas",
                esGaranteFinanciero: true,
                esContactoEmergencia: true
            );

            // Assert
            Assert.NotNull(cuenta.ResponsableIngreso);
            Assert.Equal(cuenta.Id, cuenta.ResponsableIngreso.CuentaServicioId);
            Assert.Equal("Carlos Mendoza", cuenta.ResponsableIngreso.NombresApellidos);
            Assert.Equal("0414-9988776", cuenta.ResponsableIngreso.TelefonoPrincipal);
        }
    }
}
