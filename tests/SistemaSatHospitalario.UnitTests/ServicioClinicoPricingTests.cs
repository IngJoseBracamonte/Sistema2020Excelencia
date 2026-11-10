using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ServicioClinicoPricingTests
    {
        [Fact]
        public void ServicioClinico_ValidarInvariantes_DebePermitirPrecioBaseMenorQueHonorarioBase_PorqueSeSumanAlFacturar()
        {
            // Arrange (AAA): Ecografía o Informe con Precio Base Clínica $20 y Honorario Médico $30
            var servicio = new ServicioClinico("SRV-4068", "ECOGRAFIA ABDOMINAL", 20.00m, "INFORME")
            {
                TipoServicioId = TipoServicioConstants.Informe,
                EsServicioInforme = true,
                HonorarioBase = 30.00m
            };

            // Act: Validar invariantes
            var exception = Record.Exception(() => servicio.ValidarInvariantes());

            // Assert: No debe lanzar excepción restrictiva de comparación, ya que Total = PrecioBase + Honorario
            Assert.Null(exception);
            Assert.Equal(20.00m, servicio.PrecioBase);
            Assert.Equal(30.00m, servicio.HonorarioBase);
        }

        [Theory]
        [InlineData(-1, 30)]
        [InlineData(20, -5)]
        public void ServicioClinico_ValidarInvariantes_DebeLanzarExcepcion_SiPrecioBaseOHonorarioEsNegativo(decimal precioBase, decimal honorarioBase)
        {
            // Arrange (AAA)
            var servicio = new ServicioClinico("SRV-TEST", "TEST PRECIOS NEGATIVOS", precioBase, "INFORME")
            {
                TipoServicioId = TipoServicioConstants.Informe,
                EsServicioInforme = true,
                HonorarioBase = honorarioBase
            };

            // Act & Assert
            Assert.Throws<InvalidOperationException>(() => servicio.ValidarInvariantes());
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_DebeCrearServicioExitosamente_CuandoPrecioBaseEsMenorQueHonorarioBase()
        {
            // Arrange (AAA)
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var serviciosList = new List<ServicioClinico>();
            var dbSetMock = serviciosList.BuildMockDbSet();

            mockContext.Setup(c => c.ServiciosClinicos).Returns(dbSetMock.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CreateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);

            var command = new CreateCatalogItemCommand
            {
                Codigo = "SRV-4068",
                Descripcion = "ECOGRAFIA ABDOMINAL",
                PrecioUsd = 20.00m,
                HonorarioBase = 30.00m,
                Tipo = "INFORME",
                TipoServicioId = TipoServicioConstants.Informe,
                EsServicioInforme = true,
                Activo = true
            };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, result);
            mockContext.Verify(c => c.ServiciosClinicos.AddAsync(It.Is<ServicioClinico>(s =>
                s.PrecioBase == 20.00m &&
                s.HonorarioBase == 30.00m &&
                s.Codigo == "SRV-4068"), It.IsAny<CancellationToken>()), Times.Once);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
