using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetUnifiedCatalogQueryHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILegacyLabRepository> _mockLegacyRepository;
        private readonly Mock<ILogger<GetUnifiedCatalogQueryHandler>> _mockLogger;

        public GetUnifiedCatalogQueryHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLegacyRepository = new Mock<ILegacyLabRepository>();
            _mockLogger = new Mock<ILogger<GetUnifiedCatalogQueryHandler>>();
        }

        [Fact]
        public async Task Handle_Should_Include_Inactive_Items_When_IncluirInactivos_Is_True()
        {
            // Arrange
            var itemActivo = new ServicioClinico("ACT-001", "Servicio Activo", 100m, "CONSULTA");
            var itemInactivo = new ServicioClinico("INACT-001", "Servicio Inactivo", 50m, "CONSULTA");
            itemInactivo.Desactivar("UsuarioTest");

            var serviciosList = new List<ServicioClinico> { itemActivo, itemInactivo }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);
            Assert.Contains(result, r => r.Codigo == "ACT-001" && r.Activo);
            Assert.Contains(result, r => r.Codigo == "INACT-001" && !r.Activo);
        }

        [Fact]
        public async Task Handle_Should_Exclude_Inactive_Items_When_IncluirInactivos_Is_False()
        {
            // Arrange
            var itemActivo = new ServicioClinico("ACT-002", "Servicio Activo", 100m, "CONSULTA");
            var itemInactivo = new ServicioClinico("INACT-002", "Servicio Inactivo", 50m, "CONSULTA");
            itemInactivo.Desactivar("UsuarioTest");

            var serviciosList = new List<ServicioClinico> { itemActivo, itemInactivo }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = false };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal("ACT-002", result[0].Codigo);
            Assert.True(result[0].Activo);
        }

        [Fact]
        public async Task Handle_Should_Map_Legacy_Profiles_Correctly_With_TipoServicioId_And_Laboratory()
        {
            // Arrange
            var perfilesLegacy = new List<SistemaSatHospitalario.Core.Domain.Entities.Legacy.PerfilLegacy>
            {
                new() { IdPerfil = 101, Descripcion = "Perfil Hematológico", Precio = 365m, PrecioDolar = 10m, Estado = 1 },
                new() { IdPerfil = 102, Descripcion = "Perfil Lipídico Inactivo", Precio = 730m, PrecioDolar = 20m, Estado = 0 }
            };

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();
            var conveniosPerfil = new List<ConvenioPerfilPrecio>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(conveniosPerfil.Object);

            _mockLegacyRepository.Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(perfilesLegacy);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);

            var activoItem = result.FirstOrDefault(r => r.Id == "101");
            Assert.NotNull(activoItem);
            Assert.Equal("LAB-101", activoItem.Codigo);
            Assert.Equal("Perfil Hematológico", activoItem.Descripcion);
            Assert.Equal("LABORATORIO", activoItem.Tipo);
            Assert.Equal("LABORATORIO", activoItem.EditorType);
            Assert.Equal(SistemaSatHospitalario.Core.Domain.Constants.TipoServicioConstants.Laboratorio, activoItem.TipoServicioId);
            Assert.Equal((int)SistemaSatHospitalario.Core.Domain.Enums.ServiceCategoryConstants.Laboratory, activoItem.CategoryId);
            Assert.True(activoItem.EsLegacy);
            Assert.True(activoItem.Activo);
            Assert.Equal(10m, activoItem.PrecioUsd);

            var inactivoItem = result.FirstOrDefault(r => r.Id == "102");
            Assert.NotNull(inactivoItem);
            Assert.False(inactivoItem.Activo);
        }

        [Fact]
        public async Task Handle_Should_Exclude_Inactive_Legacy_Profiles_When_IncluirInactivos_Is_False()
        {
            // Arrange
            var perfilesLegacy = new List<SistemaSatHospitalario.Core.Domain.Entities.Legacy.PerfilLegacy>
            {
                new() { IdPerfil = 201, Descripcion = "Perfil Activo", Precio = 100m, PrecioDolar = 5m, Estado = 1 },
                new() { IdPerfil = 202, Descripcion = "Perfil Desactivado", Precio = 200m, PrecioDolar = 10m, Estado = 0 }
            };

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();
            var conveniosPerfil = new List<ConvenioPerfilPrecio>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(conveniosPerfil.Object);

            _mockLegacyRepository.Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(perfilesLegacy);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = false };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal("201", result[0].Id);
            Assert.True(result[0].Activo);
        }

        [Fact]
        public async Task Handle_Should_Sanitize_Null_Or_Empty_Legacy_Profile_Description()
        {
            // Arrange
            var perfilesLegacy = new List<SistemaSatHospitalario.Core.Domain.Entities.Legacy.PerfilLegacy>
            {
                new() { IdPerfil = 301, Descripcion = null!, Precio = 100m, PrecioDolar = 5m, Estado = 1 },
                new() { IdPerfil = 302, Descripcion = "   ", Precio = 100m, PrecioDolar = 5m, Estado = 1 }
            };

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();
            var conveniosPerfil = new List<ConvenioPerfilPrecio>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(conveniosPerfil.Object);

            _mockLegacyRepository.Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(perfilesLegacy);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { IncluirInactivos = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);
            Assert.Equal("Perfil #301", result[0].Descripcion);
            Assert.Equal("Perfil #302", result[1].Descripcion);
        }

        [Fact]
        public async Task Handle_Should_Handle_Duplicate_Convenio_Perfil_Precios_Gracefully()
        {
            // Arrange
            var perfilesLegacy = new List<SistemaSatHospitalario.Core.Domain.Entities.Legacy.PerfilLegacy>
            {
                new() { IdPerfil = 401, Descripcion = "Perfil Convenio", Precio = 100m, PrecioDolar = 10m, Estado = 1 }
            };

            // Simular registros duplicados en BD para el mismo PerfilId en el mismo Convenio
            var conveniosPerfil = new List<ConvenioPerfilPrecio>
            {
                new(convenioId: 5, perfilId: 401, precioHnl: 350m, precioUsd: 8m),
                new(convenioId: 5, perfilId: 401, precioHnl: 360m, precioUsd: 9m)
            }.BuildMockDbSet();

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo>().BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);
            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(conveniosPerfil.Object);

            _mockLegacyRepository.Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(perfilesLegacy);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { ConvenioId = 5, IncluirInactivos = true };

            // Act - Should not throw System.ArgumentException: An item with the same key has already been added.
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
            Assert.Equal("401", result[0].Id);
            Assert.True(result[0].PrecioUsd > 0);
        }

        [Fact]
        public async Task Handle_Should_Include_StockActual_Per_Sede_When_SedeId_Is_Provided()
        {
            // Arrange
            var sedeEmergenciaId = Guid.NewGuid();
            var insumoConStock = new Insumo("INS-001", "Gasa Estéril", 100m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 1.5m);
            // Stock en Emergencia es 15
            insumoConStock.StocksPorSede.Add(new StockSede(insumoConStock.Id, sedeEmergenciaId, 15m));

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo> { insumoConStock }.BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { SedeId = sedeEmergenciaId };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            var catalogItem = Assert.Single(result, r => r.Codigo == "INS-001");
            Assert.True(catalogItem.EsInventariable);
            Assert.Equal(15m, catalogItem.StockActual);
        }

        [Fact]
        public async Task Handle_Should_Filter_Out_Insumos_With_Zero_Stock_When_SoloConStock_Is_True()
        {
            // Arrange
            var sedeEmergenciaId = Guid.NewGuid();
            var insumoConStock = new Insumo("INS-001", "Lapiz Electrobisturi MC", 50m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 2.9m);
            insumoConStock.StocksPorSede.Add(new StockSede(insumoConStock.Id, sedeEmergenciaId, 5m));

            var insumoSinStock = new Insumo("INS-002", "Lapiz Electrobisturi Generico", 0m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 2.0m);
            // Stock en Emergencia es 0
            insumoSinStock.StocksPorSede.Add(new StockSede(insumoSinStock.Id, sedeEmergenciaId, 0m));

            var consultaMedica = new ServicioClinico("CON-001", "Consulta General", 40m, "CONSULTA");

            var serviciosList = new List<ServicioClinico> { consultaMedica }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo> { insumoConStock, insumoSinStock }.BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { SedeId = sedeEmergenciaId, SoloConStock = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            // La consulta médica no es inventariable, debe mantenerse
            Assert.Contains(result, r => r.Codigo == "CON-001");
            // El insumo con stock debe incluirse
            Assert.Contains(result, r => r.Codigo == "INS-001" && r.StockActual == 5m);
            // El insumo sin stock debe haber sido excluido
            Assert.DoesNotContain(result, r => r.Codigo == "INS-002");
        }

        [Fact]
        public async Task Handle_Should_Return_Only_Emergencia_Stock_And_Not_Total_When_SedeId_Is_Emergencia()
        {
            // Arrange
            var sedeEmergenciaId = Guid.NewGuid();
            var sedeAlmacenPrincipalId = Guid.NewGuid();
            var sedeHospitalizacionId = Guid.NewGuid();

            var macrogoteros = new Insumo("CLE00060", "MACROGOTEROS", 0.28m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 0.28m);
            // Stock distribuido: 10 en Emergencia, 150 en Almacén Principal, 42 en Hospitalización = Total 202
            macrogoteros.StocksPorSede.Add(new StockSede(macrogoteros.Id, sedeEmergenciaId, 10m));
            macrogoteros.StocksPorSede.Add(new StockSede(macrogoteros.Id, sedeAlmacenPrincipalId, 150m));
            macrogoteros.StocksPorSede.Add(new StockSede(macrogoteros.Id, sedeHospitalizacionId, 42m));

            var serviciosList = new List<ServicioClinico>().BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var preciosConvenio = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo> { macrogoteros }.BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(serviciosList.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(preciosConvenio.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var query = new GetUnifiedCatalogQuery { SedeId = sedeEmergenciaId, SoloConStock = true };

            // Act
            var result = await handler.Handle(query, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            var item = Assert.Single(result, r => r.Codigo == "CLE00060");
            Assert.Equal(10m, item.StockActual);
            Assert.NotEqual(202m, item.StockActual);
        }

        [Fact]
        public async Task Handle_Should_Map_Bom_Inventory_And_Limiting_Stock_For_Service()
        {
            var sedeId = Guid.NewGuid();
            var servicio = new ServicioClinico("COMBO-001", "KIT DE PRUEBA", 25m, "SERVICIO")
            {
                TipoServicioId = 1,
                RequiereInventario = false
            };
            var insumo = new Insumo("INS-COMP-001", "COMPONENTE BOM", 10m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 1m);
            insumo.StocksPorSede.Add(new StockSede(insumo.Id, sedeId, 20m));
            var receta = new ServicioInsumoReceta(servicio.Id, insumo.Id, 3m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD);
            typeof(ServicioInsumoReceta).GetProperty(nameof(ServicioInsumoReceta.UnidadMedidaNav))!
                .SetValue(receta, new UnidadMedidaCatalogo(1, "UNIDAD", "Unidad", "UND"));

            var servicios = new List<ServicioClinico> { servicio }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var precios = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta> { receta }.BuildMockDbSet();
            var insumos = new List<Insumo> { insumo }.BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(servicios.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(precios.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var result = await handler.Handle(new GetUnifiedCatalogQuery { SedeId = sedeId }, CancellationToken.None);

            var combo = Assert.Single(result, item => item.Codigo == "COMBO-001");
            Assert.True(combo.RequiereInventario);
            Assert.True(combo.EsInventariable);
            Assert.True(combo.EsComboBom);
            Assert.Single(combo.RecetaInsumos);
            Assert.False(combo.IsConsultation);
            Assert.Equal(6m, combo.StockActual);
        }

        [Fact]
        public async Task Handle_Should_NotLet_InactiveServiceCode_Hide_ActiveInventoryItem()
        {
            var sedeId = Guid.NewGuid();
            var servicioInactivo = new ServicioClinico("KIT-ANES-16G", "KIT ANESTESIA INACTIVO", 5m, "SERVICIO");
            servicioInactivo.Desactivar("test");
            var insumoActivo = new Insumo("KIT-ANES-16G", "KIT ANESTESIA EPIDURAL 16G", 5m, Core.Domain.Enums.UnidadMedidaEnum.UNIDAD, 5m);
            insumoActivo.StocksPorSede.Add(new StockSede(insumoActivo.Id, sedeId, 4m));

            var servicios = new List<ServicioClinico> { servicioInactivo }.BuildMockDbSet();
            var tasas = new List<TasaCambio> { new TasaCambio(36.5m) }.BuildMockDbSet();
            var precios = new List<PrecioServicioConvenio>().BuildMockDbSet();
            var recetas = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var insumos = new List<Insumo> { insumoActivo }.BuildMockDbSet();

            _mockContext.Setup(c => c.ServiciosClinicos).Returns(servicios.Object);
            _mockContext.Setup(c => c.TasaCambio).Returns(tasas.Object);
            _mockContext.Setup(c => c.PreciosServicioConvenio).Returns(precios.Object);
            _mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recetas.Object);
            _mockContext.Setup(c => c.Insumos).Returns(insumos.Object);

            var handler = new GetUnifiedCatalogQueryHandler(_mockContext.Object, _mockLegacyRepository.Object, _mockLogger.Object);
            var result = await handler.Handle(new GetUnifiedCatalogQuery { SedeId = sedeId, IncluirInactivos = true }, CancellationToken.None);

            Assert.Contains(result, item => item.Id == servicioInactivo.Id.ToString() && !item.Activo);
            Assert.Contains(result, item => item.Id == insumoActivo.Id.ToString() && item.Activo && item.StockActual == 4m);
        }
    }
}
