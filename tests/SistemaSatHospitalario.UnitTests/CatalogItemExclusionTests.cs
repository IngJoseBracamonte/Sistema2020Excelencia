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
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CatalogItemExclusionTests
    {
        [Fact]
        public async Task GetUnifiedCatalog_CuandoIncluirInactivosEsFalse_NoDebeRetornarServiciosInactivos()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var mockLegacy = new Mock<ILegacyLabRepository>();
            var mockLogger = new Mock<ILogger<GetUnifiedCatalogQueryHandler>>();

            var activo = new ServicioClinico("CLE00060-SERV", "MACROGOTEROS ACTIVO", 10m, "Insumo / Medicamento")
            {
                Activo = true
            };
            var inactivo = new ServicioClinico("INS-AUT-6689", "MACROGOTEROS", 0m, "Insumo / Medicamento")
            {
                Activo = false
            };

            var serviciosList = new List<ServicioClinico> { activo, inactivo };
            var serviciosDbSet = serviciosList.BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosDbSet.Object);

            var tasasList = new List<TasaCambio>
            {
                new(850m)
            };
            mockContext.Setup(c => c.TasaCambio).Returns(tasasList.BuildMockDbSet().Object);

            var insumosList = new List<Insumo>();
            mockContext.Setup(c => c.Insumos).Returns(insumosList.BuildMockDbSet().Object);

            var recetasList = new List<ServicioInsumoReceta>();
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetasList.BuildMockDbSet().Object);

            var conveniosPreciosList = new List<PrecioServicioConvenio>();
            mockContext.Setup(c => c.PreciosServicioConvenio).Returns(conveniosPreciosList.BuildMockDbSet().Object);

            mockLegacy.Setup(l => l.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PerfilLegacy>());

            var handler = new GetUnifiedCatalogQueryHandler(mockContext.Object, mockLegacy.Object, mockLogger.Object);
            var query = new GetUnifiedCatalogQuery
            {
                IncluirInactivos = false
            };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.Contains(result, r => r.Codigo == "CLE00060-SERV");
            Assert.DoesNotContain(result, r => r.Codigo == "INS-AUT-6689");
            Assert.DoesNotContain(result, r => !r.Activo);
        }

        [Fact]
        public async Task DeleteCatalogItem_CuandoNoTieneUsoEnCuentas_DebeEliminarFisicamente()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();

            var stub = new ServicioClinico("INS-AUT-6689", "MACROGOTEROS", 0m, "Insumo / Medicamento")
            {
                Activo = false
            };

            var serviciosList = new List<ServicioClinico> { stub };
            var mockServicios = serviciosList.BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(mockServicios.Object);
            mockContext.Setup(c => c.ServiciosClinicos.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(stub);

            var detallesCuenta = new List<DetalleServicioCuenta>();
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesCuenta.BuildMockDbSet().Object);

            var recetas = new List<ServicioInsumoReceta>
            {
                new(stub.Id, Guid.NewGuid(), 1m, UnidadMedidaEnum.UNIDAD)
            };
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.BuildMockDbSet().Object);

            mockContext.Setup(c => c.ServiciosClinicos.Remove(It.IsAny<ServicioClinico>()))
                .Callback<ServicioClinico>(s => serviciosList.Remove(s));
            mockContext.Setup(c => c.ServiciosInsumoRecetas.RemoveRange(It.IsAny<IEnumerable<ServicioInsumoReceta>>()))
                .Callback<IEnumerable<ServicioInsumoReceta>>(r => { foreach (var item in r.ToList()) recetas.Remove(item); });

            var handler = new DeleteCatalogItemCommandHandler(mockContext.Object);
            var command = new DeleteCatalogItemCommand { Id = stub.Id, UsuarioId = "Admin" };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            mockContext.Verify(c => c.ServiciosClinicos.Remove(stub), Times.Once);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteCatalogItem_CuandoTieneUsoEnCuentas_DebeHacerSoftDeleteDesactivando()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();

            var servicioEnUso = new ServicioClinico("SERV-HIST", "SERVICIO HISTORICO", 50m, "Consulta")
            {
                Activo = true
            };

            var serviciosList = new List<ServicioClinico> { servicioEnUso };
            var mockServicios = serviciosList.BuildMockDbSet();
            mockContext.Setup(c => c.ServiciosClinicos).Returns(mockServicios.Object);
            mockContext.Setup(c => c.ServiciosClinicos.FindAsync(It.IsAny<object[]>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(servicioEnUso);

            // Simular uso en cuenta
            var detalle = new DetalleServicioCuenta(Guid.NewGuid(), servicioEnUso.Id, "SERVICIO HISTORICO", new ServicioItemPrecios(50m, 0m, 1m));
            var detallesCuenta = new List<DetalleServicioCuenta> { detalle };
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesCuenta.BuildMockDbSet().Object);

            var recetas = new List<ServicioInsumoReceta>();
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.BuildMockDbSet().Object);

            var handler = new DeleteCatalogItemCommandHandler(mockContext.Object);
            var command = new DeleteCatalogItemCommand { Id = servicioEnUso.Id, UsuarioId = "Admin" };

            // Act
            var result = await handler.Handle(command, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.False(servicioEnUso.Activo);
            mockContext.Verify(c => c.ServiciosClinicos.Remove(It.IsAny<ServicioClinico>()), Times.Never);
            mockContext.Verify(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
