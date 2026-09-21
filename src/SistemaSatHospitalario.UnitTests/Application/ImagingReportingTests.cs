using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Hubs;
using SistemaSatHospitalario.Infrastructure.Integration;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ImagingReportingTests
    {
        [Fact]
        public async Task OrdenExternaService_EnviarOrdenRXAsync_Should_Not_Throw_NullReferenceException()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockHubContext = new Mock<IHubContext<DashboardHub>>();
            var mockClients = new Mock<IHubClients>();
            var mockClientProxy = new Mock<IClientProxy>();
            var mockLogger = new Mock<ILogger<OrdenExternaService>>();

            mockHubContext.Setup(h => h.Clients).Returns(mockClients.Object);
            mockClients.Setup(c => c.All).Returns(mockClientProxy.Object);

            var ordenesList = new List<OrdenImagen>();
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            mockContext.Setup(c => c.OrdenesImagenes).Returns(ordenesDbSet.Object);

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-98765432", "MARIA RODRIGUEZ", "04241234567");
            var pacientesList = new List<PacienteAdmision> { paciente };
            var pacientesDbSet = pacientesList.BuildMockDbSet();
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var service = new OrdenExternaService(
                mockLogger.Object,
                mockHubContext.Object,
                mockContext.Object);

            // Act & Assert (No debe lanzar NullReferenceException al acceder orden.Paciente)
            var exception = await Record.ExceptionAsync(() => 
                service.EnviarOrdenRXAsync(Guid.NewGuid(), pacienteId, "RX COLUMNA", "MARIA RODRIGUEZ", CancellationToken.None));

            Assert.Null(exception);
            mockClientProxy.Verify(p => p.SendCoreAsync(
                "ReceiveTicketUpdate",
                It.Is<object[]>(args => args.Length > 0),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task OrdenExternaService_EnviarOrdenTomoAsync_Should_Not_Throw_NullReferenceException()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockHubContext = new Mock<IHubContext<DashboardHub>>();
            var mockClients = new Mock<IHubClients>();
            var mockClientProxy = new Mock<IClientProxy>();
            var mockLogger = new Mock<ILogger<OrdenExternaService>>();

            mockHubContext.Setup(h => h.Clients).Returns(mockClients.Object);
            mockClients.Setup(c => c.All).Returns(mockClientProxy.Object);

            var ordenesList = new List<OrdenImagen>();
            var ordenesDbSet = ordenesList.BuildMockDbSet();
            mockContext.Setup(c => c.OrdenesImagenes).Returns(ordenesDbSet.Object);

            var pacienteId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-98765432", "MARIA RODRIGUEZ", "04241234567");
            var pacientesList = new List<PacienteAdmision> { paciente };
            var pacientesDbSet = pacientesList.BuildMockDbSet();
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacientesDbSet.Object);

            var service = new OrdenExternaService(
                mockLogger.Object,
                mockHubContext.Object,
                mockContext.Object);

            // Act & Assert (No debe lanzar NullReferenceException al acceder orden.Paciente)
            var exception = await Record.ExceptionAsync(() => 
                service.EnviarOrdenTomoAsync(Guid.NewGuid(), pacienteId, "TOMOGRAFIA CRANEO", "MARIA RODRIGUEZ", CancellationToken.None));

            Assert.Null(exception);
            mockClientProxy.Verify(p => p.SendCoreAsync(
                "ReceiveTicketUpdate",
                It.Is<object[]>(args => args.Length > 0),
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
