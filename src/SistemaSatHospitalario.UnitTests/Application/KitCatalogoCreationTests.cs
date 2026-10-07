using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.UnitTests.Common;
using SistemaSatHospitalario.WebAPI.Controllers.Admin;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class KitCatalogoCreationTests
    {
        private static readonly ICurrentUserService _currentUserService = new FakeCurrentUserService(
            userId: Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            userName: "test.admin",
            role: "Administrador"
        );

        private static SatHospitalarioDbContext GetDbContext()
        {
            var databasePassword = DatabaseTestConfiguration.GetRequiredDatabasePassword();
            var systemConn = $"server=localhost;database=SatHospitalario;user=root;password={databasePassword};AllowPublicKeyRetrieval=True;SslMode=None";
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseMySql(systemConn, new MySqlServerVersion(new Version(8, 0, 21)))
                .Options;

            return new SatHospitalarioDbContext(options);
        }

        [Fact]
        public async Task Test_InspectDatabaseForInsumosAndUnits()
        {
            using var context = GetDbContext();
            var insumos = await context.Insumos
                .Include(i => i.UnidadMedidaNav)
                .Take(10)
                .ToListAsync();

            Assert.NotNull(insumos);
            
            // Check if UnidadesMedida has records
            var unidades = await context.UnidadesMedida.ToListAsync();
            Assert.NotEmpty(unidades);

            // Check if CLE insumos exist
            var cleInsumos = await context.Insumos
                .Where(i => i.Codigo.StartsWith("CLE"))
                .ToListAsync();
        }

        [Fact]
        public async Task Test_CreateCatalogItemCommand_WithRecetaInsumos_ShouldPersistSuccessfully()
        {
            using var context = GetDbContext();
            
            // Find or create an insumo to use in the recipe
            var insumo = await context.Insumos.Include(i => i.UnidadMedidaNav).FirstOrDefaultAsync();
            if (insumo == null)
            {
                insumo = new Insumo("INS-TEST-BOM-01", "INSUMO TEST BOM", 100m, UnidadMedidaEnum.UNIDAD, 1.50m);
                context.Insumos.Add(insumo);
                await context.SaveChangesAsync();
            }

            var uniqueCode = $"KIT-TEST-{Guid.NewGuid():N}"[..12].ToUpper();

            var handler = new CreateCatalogItemCommandHandler(context, _currentUserService);

            var command = new CreateCatalogItemCommand
            {
                Codigo = uniqueCode,
                Descripcion = "KIT DE PRUEBA CATALOGO",
                PrecioUsd = 25.00m,
                Tipo = "MEDICAMENTO",
                Activo = true,
                RequiereInventario = true,
                RecetaInsumos = new List<ServicioInsumoRecetaInputDto>
                {
                    new ServicioInsumoRecetaInputDto
                    {
                        InsumoId = insumo.Id,
                        Cantidad = 2,
                        UnidadMedidaConsumo = "Unidad"
                    }
                }
            };

            var newId = await handler.Handle(command, CancellationToken.None);
            Assert.NotEqual(Guid.Empty, newId);

            var createdService = await context.ServiciosClinicos.FirstOrDefaultAsync(s => s.Id == newId);
            Assert.NotNull(createdService);
            Assert.Equal(uniqueCode, createdService.Codigo);

            var recetas = await context.ServiciosInsumoRecetas
                .Where(r => r.ServicioClinicoId == newId)
                .ToListAsync();
            Assert.Single(recetas);
            Assert.Equal(insumo.Id, recetas[0].InsumoId);
            Assert.Equal(2, recetas[0].Cantidad);
            Assert.Equal((int)UnidadMedidaEnum.UNIDAD, recetas[0].UnidadMedidaConsumoId);

            // Cleanup
            context.ServiciosInsumoRecetas.RemoveRange(recetas);
            context.ServiciosClinicos.Remove(createdService);
            await context.SaveChangesAsync();
        }

        [Fact]
        public async Task Test_CreateReceta_InInventoryController_WithDifferentUnitFormats()
        {
            using var context = GetDbContext();
            var insumo = await context.Insumos.Include(i => i.UnidadMedidaNav).FirstOrDefaultAsync();
            if (insumo == null)
            {
                insumo = new Insumo("INS-TEST-BOM-02", "INSUMO TEST BOM 2", 100m, UnidadMedidaEnum.UNIDAD, 1.50m);
                context.Insumos.Add(insumo);
                await context.SaveChangesAsync();
            }

            var uniqueCode = $"KIT-CTRL-{Guid.NewGuid():N}"[..12].ToUpper();
            var servicio = new ServicioClinico(uniqueCode, "KIT TEST CONTROLLER", 15.00m, "MEDICAMENTO");
            context.ServiciosClinicos.Add(servicio);
            await context.SaveChangesAsync();

            try
            {
                // Testing unit parsing with "UND" (which fails if only Enum.TryParse<UnidadMedidaEnum> is used)
                var controller = new InventoryController(context, null!, null!, null!, _currentUserService, null!);

                var dtoUnd = new CreateRecetaDto
                {
                    ServicioClinicoId = servicio.Id,
                    InsumoId = insumo.Id,
                    Cantidad = 1,
                    UnidadMedidaConsumo = "UND" // Notice "UND", common symbol in UI
                };

                // Let's see what happens when calling CreateReceta with "UND"
                var result = await controller.CreateReceta(dtoUnd, CancellationToken.None);
                
                // Let's check if the receta was created and what UnidadMedidaConsumoId it has
                var receta = await context.ServiciosInsumoRecetas
                    .FirstOrDefaultAsync(r => r.ServicioClinicoId == servicio.Id && r.InsumoId == insumo.Id);

                Assert.NotNull(receta);
                Assert.NotEqual(0, receta.UnidadMedidaConsumoId); // It must NOT be 0!
            }
            finally
            {
                var recetas = await context.ServiciosInsumoRecetas.Where(r => r.ServicioClinicoId == servicio.Id).ToListAsync();
                context.ServiciosInsumoRecetas.RemoveRange(recetas);
                context.ServiciosClinicos.Remove(servicio);
                await context.SaveChangesAsync();
            }
        }

        [Fact]
        public async Task Test_SearchColecistAndTestCirugiaCreation()
        {
            using var context = GetDbContext();
            
            // 1. Search for any existing items with COLECIST
            var existingItems = await context.ServiciosClinicos
                .Where(s => s.Descripcion.Contains("COLECIST") || s.Codigo.Contains("COLECIST"))
                .ToListAsync();

            foreach (var item in existingItems)
            {
                Console.WriteLine($"EXISTING FULL: Id={item.Id}, Codigo={item.Codigo}, Descripcion={item.Descripcion}, Tipo={item.TipoServicio}, TipoServicioId={item.TipoServicioId}, Category={item.Category}, Activo={item.Activo}, PrecioBase={item.PrecioBase}, HonorarioBase={item.HonorarioBase}");
                if (item.Codigo == "CIR-PARA-02")
                {
                    item.Descripcion = "COLECISTECTOMÍA LAPAROSCÓPICA (COLECISTEPTOMIA PARALOSCOPICA)";
                }
            }
            await context.SaveChangesAsync();

            // 2. Try creating a surgery with auto-generated code
            var handler = new CreateCatalogItemCommandHandler(context, _currentUserService);
            var commandAuto = new CreateCatalogItemCommand
            {
                Codigo = "", // Auto-generation test
                Descripcion = "COLECISTECTOMÍA CON EXPLORACIÓN DE VÍAS BILIARES",
                PrecioUsd = 1800.00m,
                Tipo = "CIRUGIA",
                Activo = true,
                HonorarioBase = 600.00m,
                RequiereInventario = true
            };

            var id = await handler.Handle(commandAuto, CancellationToken.None);
            Assert.NotEqual(Guid.Empty, id);

            var created = await context.ServiciosClinicos.FirstOrDefaultAsync(s => s.Id == id);
            Assert.NotNull(created);
            Assert.StartsWith("CIR-", created.Codigo);
            Assert.Equal("CIRUGIA", created.TipoServicio);
            Assert.Equal(TipoServicioConstants.Medico, created.TipoServicioId);

            // 3. Test that creating with duplicate code throws InvalidOperationException
            var commandDup = new CreateCatalogItemCommand
            {
                Codigo = created.Codigo,
                Descripcion = "OTRA CIRUGIA DUPLICADA",
                PrecioUsd = 1000m,
                Tipo = "CIRUGIA"
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                handler.Handle(commandDup, CancellationToken.None));

            // Cleanup
            context.ServiciosClinicos.Remove(created);
            await context.SaveChangesAsync();
        }
    }
}
