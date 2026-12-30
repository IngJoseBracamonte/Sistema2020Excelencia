using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CatalogTypesFullValidationTests
    {
        [Theory]
        [InlineData("SERVICIO", "SERVICIO", ServiceCategoryConstants.Other, 5)]
        [InlineData("CONSULTA", "CONSULTA", ServiceCategoryConstants.Consultation, TipoServicioConstants.Medico)]
        [InlineData("LABORATORIO", "LABORATORIO", ServiceCategoryConstants.Laboratory, TipoServicioConstants.Laboratorio)]
        [InlineData("TOMOGRAFIA", "TOMOGRAFIA", ServiceCategoryConstants.Tomography, TipoServicioConstants.Tomo)]
        [InlineData("RX", "RX", ServiceCategoryConstants.Radiology, TipoServicioConstants.RX)]
        [InlineData("MEDICAMENTO", "MEDICAMENTO", ServiceCategoryConstants.Insumo, TipoServicioConstants.Insumo)]
        [InlineData("PROCEDIMIENTO", "PROCEDIMIENTO", ServiceCategoryConstants.Other, TipoServicioConstants.Medico)]
        [InlineData("CIRUGIA", "CIRUGIA", ServiceCategoryConstants.Other, TipoServicioConstants.Medico)]
        [InlineData("HOSPITALARIO", "HOSPITALARIO", ServiceCategoryConstants.Emergency, 5)]
        [InlineData("INFORME", "INFORME", ServiceCategoryConstants.Other, TipoServicioConstants.Informe)]
        public void ServicioClinico_Constructor_DeberiaMapearTipoYCategoriaCorrectamente(
            string tipoInput,
            string expectedEditorType,
            ServiceCategoryConstants expectedCategory,
            int expectedTipoServicioId)
        {
            // Arrange & Act
            var servicio = new ServicioClinico($"COD-{tipoInput}", $"Test {tipoInput}", 100m, tipoInput);

            // Assert
            Assert.Equal(expectedCategory, servicio.Category);
            Assert.Equal(expectedTipoServicioId, servicio.TipoServicioId);
            Assert.Equal(tipoInput, servicio.TipoServicio);
            Assert.Equal(expectedEditorType, GetUnifiedCatalogQueryHandler.ResolveEditorType(servicio.TipoServicio, false));
            Assert.True(servicio.Activo);
        }

        [Theory]
        [InlineData("SERVICIO", "SERVICIO")]
        [InlineData("CONSULTA", "CONSULTA")]
        [InlineData("CITAS", "CONSULTA")]
        [InlineData("MEDICO", "CONSULTA")]
        [InlineData("LABORATORIO", "LABORATORIO")]
        [InlineData("LAB", "LABORATORIO")]
        [InlineData("EXAMEN", "LABORATORIO")]
        [InlineData("TOMOGRAFIA", "TOMOGRAFIA")]
        [InlineData("TOMO", "TOMOGRAFIA")]
        [InlineData("RX", "RX")]
        [InlineData("RADIOGRAFIA", "RX")]
        [InlineData("MEDICAMENTO", "MEDICAMENTO")]
        [InlineData("INSUMO", "MEDICAMENTO")]
        [InlineData("PROCEDIMIENTO", "PROCEDIMIENTO")]
        [InlineData("CURACION", "PROCEDIMIENTO")]
        [InlineData("CIRUGIA", "CIRUGIA")]
        [InlineData("PABELLON", "CIRUGIA")]
        [InlineData("HOSPITALARIO", "HOSPITALARIO")]
        [InlineData("EMERGENCIA", "HOSPITALARIO")]
        [InlineData("UCI", "HOSPITALARIO")]
        [InlineData("INFORME", "INFORME")]
        public async Task GetUnifiedCatalogQueryHandler_DeberiaResolverEditorTypeCorrectamenteParaTodosLosTipos(
            string rawTipo,
            string expectedEditorType)
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockLegacyRepo = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<GetUnifiedCatalogQueryHandler>>();

            var servicio = new ServicioClinico($"COD-{rawTipo}", $"Item {rawTipo}", 75m, rawTipo);
            var serviciosList = new List<ServicioClinico> { servicio }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();

            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(mockContext.Object, mockLegacyRepo.Object, mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            var item = Assert.Single(result, r => r.Codigo == $"COD-{rawTipo}");
            Assert.Equal(expectedEditorType, item.EditorType);
        }

        [Fact]
        public async Task UpdateCatalogItemCommandHandler_DeberiaActualizarCategoriaYTipoServicioIdSincronizados()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var servicioOriginal = new ServicioClinico("SRV-01", "Servicio Base Inicial", 50m, "SERVICIO");
            var dbSetMock = new List<ServicioClinico> { servicioOriginal }.BuildMockDbSet();

            mockContext.Setup(c => c.ServiciosClinicos).Returns(dbSetMock.Object);
            mockContext.Setup(c => c.ServiciosClinicos.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(servicioOriginal);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);

            var handler = new UpdateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);

            // Act: Cambiar a TOMOGRAFIA
            var command = new UpdateCatalogItemCommand
            {
                Id = servicioOriginal.Id,
                Codigo = "TOMO-01",
                Descripcion = "Tomografía Axial de Cráneo",
                PrecioUsd = 120m,
                Tipo = "TOMOGRAFIA",
                Activo = true
            };

            var success = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(success);
            Assert.Equal("TOMOGRAFIA", servicioOriginal.TipoServicio);
            Assert.Equal(ServiceCategoryConstants.Tomography, servicioOriginal.Category);
            Assert.Equal(TipoServicioConstants.Tomo, servicioOriginal.TipoServicioId);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_DeberiaAutoGenerarCodigo_CuandoCodigoEsNuloOVacio()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);

            var handler = new CreateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new CreateCatalogItemCommand
            {
                Codigo = "", // Código vacío para activar auto-generación
                Descripcion = "COLECISTECTOMIA LAPAROSCOPICA TEST",
                PrecioUsd = 1500m,
                Tipo = "CIRUGIA",
                Activo = true
            };

            // Act
            var id = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, id);
            mockContext.Verify(c => c.ServiciosClinicos.AddAsync(It.Is<ServicioClinico>(s => 
                s.Codigo.StartsWith("CIR-") && s.Descripcion == command.Descripcion
            ), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_DeberiaLanzarExcepcion_CuandoCodigoEstaDuplicado()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var existingService = new ServicioClinico("CIR-PARA-02", "COLECISTEPTOMIA PARALOSCOPIA", 1500m, "CIRUGIA");
            var serviciosList = new List<ServicioClinico> { existingService }.BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);

            var handler = new CreateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new CreateCatalogItemCommand
            {
                Codigo = "cir-para-02", // Mismo código en minúscula
                Descripcion = "COLECISTEPTOMIA PARALOSCOPICA",
                PrecioUsd = 1600m,
                Tipo = "CIRUGIA",
                Activo = true
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(command, CancellationToken.None));

            Assert.Contains("CIR-PARA-02", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_DeberiaManejarTipoNuloSinLanzarNullReferenceException()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(new List<HonorarioMedicoServicio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);

            var handler = new CreateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new CreateCatalogItemCommand
            {
                Codigo = "SRV-TEST-01",
                Descripcion = "Servicio con Tipo Nulo",
                PrecioUsd = 50m,
                Tipo = null!, // Tipo nulo explícito
                Activo = true
            };

            // Act
            var id = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, id);
        }

        [Fact]
        public async Task UpdateCatalogItemCommandHandler_DeberiaLanzarExcepcion_CuandoNuevoCodigoPerteneceAOtroServicio()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var itemToEdit = new ServicioClinico("CIR-01", "Cirugía Original", 1000m, "CIRUGIA");
            var itemDuplicado = new ServicioClinico("CIR-02", "Otra Cirugía", 1200m, "CIRUGIA");
            var serviciosList = new List<ServicioClinico> { itemToEdit, itemDuplicado }.BuildMockDbSet();

            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);

            var handler = new UpdateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new UpdateCatalogItemCommand
            {
                Id = itemToEdit.Id,
                Codigo = "cir-02", // Intentar cambiar el código al de otra cirugía existente
                Descripcion = "Cirugía Modificada",
                PrecioUsd = 1000m,
                Tipo = "CIRUGIA",
                Activo = true
            };

            // Act & Assert
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(command, CancellationToken.None));

            Assert.Contains("CIR-02", ex.Message, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ServicioClinico_DefaultMostrarEnCompromiso_DeberiaSerFalse_YPermitirModificacion()
        {
            // Arrange & Act
            var servicio = new ServicioClinico("SRV-001", "Servicio Test", 50m, "SERVICIO");

            // Assert
            Assert.False(servicio.MostrarEnCompromiso);

            // Act 2
            servicio.MostrarEnCompromiso = true;

            // Assert 2
            Assert.True(servicio.MostrarEnCompromiso);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_DeberiaGuardarMostrarEnCompromiso()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new CreateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new CreateCatalogItemCommand
            {
                Codigo = "MED-0099",
                Descripcion = "Insumo Especial Reportable",
                PrecioUsd = 25m,
                Tipo = "MEDICAMENTO",
                Activo = true,
                MostrarEnCompromiso = true
            };

            // Act
            var resultId = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, resultId);
            mockContext.Verify(c => c.ServiciosClinicos.AddAsync(It.Is<ServicioClinico>(s => s.MostrarEnCompromiso == true), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateCatalogItemCommandHandler_DeberiaActualizarMostrarEnCompromiso()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var itemToEdit = new ServicioClinico("SRV-01", "Servicio Base", 100m, "SERVICIO")
            {
                MostrarEnCompromiso = false
            };
            var serviciosList = new List<ServicioClinico> { itemToEdit }.BuildMockDbSet();
            var honorariosList = new List<HonorarioMedicoServicio>().BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            mockContext.Setup(c => c.HonorariosMedicosServicios).Returns(honorariosList.Object);
            mockContext.Setup(c => c.ServiciosSugerencias).Returns(new List<ServicioSugerencia>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(new List<ServicioInsumoReceta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new UpdateCatalogItemCommandHandler(mockContext.Object, mockCurrentUser.Object);
            var command = new UpdateCatalogItemCommand
            {
                Id = itemToEdit.Id,
                Codigo = "SRV-01",
                Descripcion = "Servicio Base Actualizado",
                PrecioUsd = 100m,
                Tipo = "SERVICIO",
                Activo = true,
                MostrarEnCompromiso = true
            };

            // Act
            var success = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(success);
            Assert.True(itemToEdit.MostrarEnCompromiso);
        }
    }
}

