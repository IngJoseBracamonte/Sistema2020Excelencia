using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.UnitTests.Common;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    /// <summary>
    /// Unit tests for catalog kits and their BOM recipes.
    /// These tests use mocked DbSets and never connect to a developer or production database.
    /// </summary>
    public class KitCatalogoCreationTests
    {
        private static (
            Mock<IApplicationDbContext> Context,
            Mock<DbSet<ServicioClinico>> Services,
            Mock<DbSet<ServicioInsumoReceta>> Recipes
        ) CreateContext()
        {
            var services = new List<ServicioClinico>().BuildMockDbSet();
            var recipes = new List<ServicioInsumoReceta>().BuildMockDbSet();

            var context = new Mock<IApplicationDbContext>();
            context.Setup(db => db.ServiciosClinicos).Returns(services.Object);
            context.Setup(db => db.ServiciosInsumoRecetas).Returns(recipes.Object);
            context.Setup(db => db.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            return (context, services, recipes);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_PersistsBomRecipeFromRecetaInsumos()
        {
            var (context, services, recipes) = CreateContext();
            var insumoId = Guid.NewGuid();
            var handler = new CreateCatalogItemCommandHandler(
                context.Object,
                new FakeCurrentUserService());

            var command = new CreateCatalogItemCommand
            {
                Codigo = "KIT-BOM-UNIT-01",
                Descripcion = "KIT BOM DE PRUEBA",
                PrecioUsd = 25m,
                Tipo = "SERVICIO",
                Activo = true,
                RecetaInsumos = new()
                {
                    new()
                    {
                        InsumoId = insumoId,
                        Cantidad = 2m,
                        UnidadMedidaConsumo = "UND"
                    }
                }
            };

            var serviceId = await handler.Handle(command, CancellationToken.None);

            Assert.NotEqual(Guid.Empty, serviceId);
            services.Verify(db => db.AddAsync(
                It.Is<ServicioClinico>(service =>
                    service.Id == serviceId &&
                    service.Codigo == "KIT-BOM-UNIT-01" &&
                    service.RequiereInventario),
                It.IsAny<CancellationToken>()), Times.Once);

            recipes.Verify(db => db.Add(It.Is<ServicioInsumoReceta>(recipe =>
                recipe.ServicioClinicoId == serviceId &&
                recipe.InsumoId == insumoId &&
                recipe.Cantidad == 2m &&
                recipe.UnidadMedidaConsumoId == (int)UnidadMedidaEnum.UNIDAD)), Times.Once);

            context.Verify(db => db.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreateCatalogItemCommandHandler_PersistsBomRecipeFromLegacyRecetaAlias()
        {
            var (context, services, recipes) = CreateContext();
            var insumoId = Guid.NewGuid();
            var handler = new CreateCatalogItemCommandHandler(
                context.Object,
                new FakeCurrentUserService());

            var command = new CreateCatalogItemCommand
            {
                Codigo = "KIT-BOM-UNIT-02",
                Descripcion = "KIT BOM LEGACY DE PRUEBA",
                PrecioUsd = 15m,
                Tipo = "SERVICIO",
                Activo = true,
                Receta = new()
                {
                    new()
                    {
                        InsumoId = insumoId,
                        Cantidad = 3m,
                        UnidadMedidaConsumo = "Unidad"
                    }
                }
            };

            var serviceId = await handler.Handle(command, CancellationToken.None);

            Assert.NotEqual(Guid.Empty, serviceId);
            services.Verify(db => db.AddAsync(
                It.Is<ServicioClinico>(service =>
                    service.Id == serviceId &&
                    service.RequiereInventario),
                It.IsAny<CancellationToken>()), Times.Once);

            recipes.Verify(db => db.Add(It.Is<ServicioInsumoReceta>(recipe =>
                recipe.ServicioClinicoId == serviceId &&
                recipe.InsumoId == insumoId &&
                recipe.Cantidad == 3m &&
                recipe.UnidadMedidaConsumoId == (int)UnidadMedidaEnum.UNIDAD)), Times.Once);

            context.Verify(db => db.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task InventoryController_CreateReceta_AcceptsUndWithoutDatabaseConnection()
        {
            var servicio = new ServicioClinico(
                "SRV-RECETA-UNIT-01",
                "SERVICIO PARA RECETA DE PRUEBA",
                15m,
                "SERVICIO");
            var insumo = new Insumo(
                "INS-RECETA-UNIT-01",
                "INSUMO PARA RECETA DE PRUEBA",
                10m,
                UnidadMedidaEnum.UNIDAD,
                1.50m);

            var services = new List<ServicioClinico> { servicio }.BuildMockDbSet();
            var insumos = new List<Insumo> { insumo }.BuildMockDbSet();
            var recipes = new List<ServicioInsumoReceta>().BuildMockDbSet();
            var units = new List<UnidadMedidaCatalogo>
            {
                new(1, "UNIDAD", "Unidad", "UND")
            }.BuildMockDbSet();

            var context = new Mock<IApplicationDbContext>();
            context.Setup(db => db.ServiciosClinicos).Returns(services.Object);
            context.Setup(db => db.Insumos).Returns(insumos.Object);
            context.Setup(db => db.ServiciosInsumoRecetas).Returns(recipes.Object);
            context.Setup(db => db.UnidadesMedida).Returns(units.Object);
            context.Setup(db => db.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);

            var controller = new InventoryController(
                context.Object,
                null!,
                null!,
                null!,
                new FakeCurrentUserService(),
                null!);

            var result = await controller.CreateReceta(new CreateRecetaDto
            {
                ServicioClinicoId = servicio.Id,
                InsumoId = insumo.Id,
                Cantidad = 1m,
                UnidadMedidaConsumo = "UND"
            }, CancellationToken.None);

            var response = Assert.IsType<OkObjectResult>(result);
            Assert.Equal(200, response.StatusCode);

            recipes.Verify(db => db.Add(It.Is<ServicioInsumoReceta>(recipe =>
                recipe.ServicioClinicoId == servicio.Id &&
                recipe.InsumoId == insumo.Id &&
                recipe.UnidadMedidaConsumoId == (int)UnidadMedidaEnum.UNIDAD)), Times.Once);

            context.Verify(db => db.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
