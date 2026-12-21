using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class UpdateAreaClinicaTests
    {
        [Fact]
        public async Task UpdateAreaClinica_ActualizaCodigoNombreSedeYPreservaActivoYTarifa()
        {
            // Arrange
            var sede1 = new Sede("EMERG", "Área de Emergencia", false);
            var sede2 = new Sede("HOSP", "Área de Hospitalización", false);
            var tarifaId = Guid.NewGuid();
            var cama = new AreaClinica(sede1.Id, "HAB-02", "DE PRUEBA", esAreaAdmision: false, servicioTarifaBaseId: tarifaId);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sede1, sede2 }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { cama }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new UpdateAreaClinicaCommandHandler(mockContext.Object);

            // Act
            await handler.Handle(new UpdateAreaClinicaCommand
            {
                Id = cama.Id,
                SedeId = sede2.Id,
                Codigo = "hab-102",
                Nombre = "Habitación 102",
                EsAreaAdmision = true
            }, CancellationToken.None);

            // Assert
            Assert.Equal("HAB-102", cama.Codigo);
            Assert.Equal("Habitación 102", cama.Nombre);
            Assert.Equal(sede2.Id, cama.SedeId);
            Assert.True(cama.Activo);
            Assert.True(cama.EsAreaAdmision);
            Assert.Equal(tarifaId, cama.ServicioTarifaBaseId);
        }

        [Fact]
        public async Task UpdateAreaClinica_CodigoDuplicadoEnMismaSede_LanzaExcepcion()
        {
            // Arrange
            var sede = new Sede("HOSP", "Área de Hospitalización", false);
            var cama1 = new AreaClinica(sede.Id, "CAMA-01", "Cama 01");
            var cama2 = new AreaClinica(sede.Id, "CAMA-02", "Cama 02");

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sede }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { cama1, cama2 }.BuildMockDbSet().Object);

            var handler = new UpdateAreaClinicaCommandHandler(mockContext.Object);

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new UpdateAreaClinicaCommand
                {
                    Id = cama2.Id,
                    SedeId = sede.Id,
                    Codigo = "CAMA-01",
                    Nombre = "Cama Duplicada"
                }, CancellationToken.None));
        }

        [Fact]
        public async Task UpdateAreaClinica_SedeDestinoInactiva_LanzaExcepcion()
        {
            // Arrange
            var sedeActiva = new Sede("HOSP", "Área de Hospitalización", false);
            var sedeInactiva = new Sede("OLD", "Sede Inactiva", false);
            sedeInactiva.SetEstado(false);
            var cama = new AreaClinica(sedeActiva.Id, "CAMA-01", "Cama 01");

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(new List<Sede> { sedeActiva, sedeInactiva }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(new List<AreaClinica> { cama }.BuildMockDbSet().Object);

            var handler = new UpdateAreaClinicaCommandHandler(mockContext.Object);

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(new UpdateAreaClinicaCommand
                {
                    Id = cama.Id,
                    SedeId = sedeInactiva.Id,
                    Codigo = "CAMA-01",
                    Nombre = "Cama 01"
                }, CancellationToken.None));
        }
    }
}
