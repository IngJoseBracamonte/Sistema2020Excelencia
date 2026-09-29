using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Persistence.Contexts;
using SistemaSatHospitalario.UnitTests.Common;
using SistemaSatHospitalario.WebAPI.Controllers.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Controllers
{
    public class SegurosControllerTests
    {
        private readonly Mock<IPdfService> _mockPdfService;
        private readonly ICurrentUserService _currentUserService;

        public SegurosControllerTests()
        {
            _mockPdfService = new Mock<IPdfService>();
            _currentUserService = new FakeCurrentUserService(
                userId: Guid.NewGuid(),
                userName: "admin.test",
                role: "Administrador"
            );
        }

        private SatHospitalarioDbContext CreateInMemoryContext()
        {
            var options = new DbContextOptionsBuilder<SatHospitalarioDbContext>()
                .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
                .Options;

            var context = new SatHospitalarioDbContext(options);

            // Lookup seed
            if (!context.TiposIngreso.Any())
            {
                context.TiposIngreso.Add(new TipoIngreso(TipoIngresoConstants.EmergenciaId, "EMERG", "Emergencia"));
                context.EstadosCuenta.Add(new EstadoCuenta(EstadoCuentaConstants.AbiertaId, "ABIERTA", "Abierta"));
                context.SaveChanges();
            }

            return context;
        }

        [Fact]
        public async Task GetConsolidadoGerencia_ReturnsConsolidadoAgrupadoPorConvenio()
        {
            // Arrange
            using var context = CreateInMemoryContext();

            var convenio1 = new SeguroConvenio("Seguros Caracas", "J-12345678", "Caracas", "0212000000", "seguros@caracas.com");
            var convenio2 = new SeguroConvenio("Mercantil Seguros", "J-87654321", "Caracas", "0212111111", "seguros@mercantil.com");
            context.SegurosConvenios.AddRange(convenio1, convenio2);
            await context.SaveChangesAsync();

            var pacienteId = Guid.NewGuid();

            var cuenta1 = new CuentaServicios(pacienteId, "Emergencia", convenioId: convenio1.Id);
            var cuenta2 = new CuentaServicios(pacienteId, "Emergencia", convenioId: convenio1.Id);
            var cuenta3 = new CuentaServicios(pacienteId, "Emergencia", convenioId: convenio2.Id);
            context.CuentasServicios.AddRange(cuenta1, cuenta2, cuenta3);
            await context.SaveChangesAsync();

            var cxc1 = new CuentaPorCobrar(cuenta1.Id, pacienteId, 500m, 100m);
            var cxc2 = new CuentaPorCobrar(cuenta2.Id, pacienteId, 300m, 50m);
            // Simular cxc2 como caso crítico (> 30 días y pendiente)
            typeof(CuentaPorCobrar).GetProperty("FechaCreacion")!.SetValue(cxc2, DateTime.UtcNow.AddDays(-45));

            var cxc3 = new CuentaPorCobrar(cuenta3.Id, pacienteId, 1000m, 1000m);
            cxc3.MarcarComoCobrada();

            context.CuentasPorCobrar.AddRange(cxc1, cxc2, cxc3);
            await context.SaveChangesAsync();

            var controller = new SegurosController(_mockPdfService.Object, context, _currentUserService);

            // Act
            var actionResult = await controller.GetConsolidadoGerencia();

            // Assert
            var okResult = Assert.IsType<OkObjectResult>(actionResult.Result);
            Assert.NotNull(okResult.Value);

            // Assert strongly-typed DTO
            var items = Assert.IsAssignableFrom<IEnumerable<ConsolidadoGerenciaDto>>(okResult.Value).ToList();
            Assert.Equal(2, items.Count);

            var itemConvenio1 = items.FirstOrDefault(i => i.Nombre == "Seguros Caracas");
            Assert.NotNull(itemConvenio1);
            Assert.Equal(2, itemConvenio1.Pacientes);
            Assert.Equal(650m, itemConvenio1.Monto); // (500-100) + (300-50) = 400 + 250 = 650
            Assert.Equal(1, itemConvenio1.Criticos);

            var itemConvenio2 = items.FirstOrDefault(i => i.Nombre == "Mercantil Seguros");
            Assert.NotNull(itemConvenio2);
            Assert.Equal(1, itemConvenio2.Pacientes);
            Assert.Equal(0m, itemConvenio2.Monto); // 1000 - 1000 = 0
            Assert.Equal(0, itemConvenio2.Criticos);
        }
    }
}
