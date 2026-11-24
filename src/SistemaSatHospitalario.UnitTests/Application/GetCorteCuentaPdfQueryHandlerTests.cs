using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetCorteCuentaPdfQueryHandlerTests
    {
        [Fact]
        public async Task Handle_Should_Return_CorteCuentaPdfDto_With_Correct_Totals_And_Bolivares_Conversion()
        {
            // ARRANGE
            var paciente = new PacienteAdmision("20431404", "VICTOR GARCIA", "04141234567");
            var especialidad = new Especialidad("Traumatología");
            var medico = new Medico("DR. RAFAEL FLORES", especialidad.Id, honorarioBase: 50.00m, telefono: "04147654321");
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var area = new AreaClinica(Guid.NewGuid(), "HAB-011", "ÁREA DE HOSPITALIZACIÓN - CAMA 011");
            const decimal tasaBcv = 852.41m;

            var cuenta = new CuentaServicios(paciente.Id, "Hospitalización");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Medico))?.SetValue(cuenta, medico);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.AreaClinica))?.SetValue(cuenta, area);

            // Detalle 1: Cirugía / Médico ($1,500.00)
            var detalle1 = cuenta.AgregarServicio(
                servicioId: Guid.NewGuid(),
                descripcion: "-FRACTURA DE HUMERO",
                precios: new ServicioItemPrecios(1500.00m, 1500.00m, 1.0m),
                config: new DetalleServicioConfig(TipoServicioTexto: "Medico", UsuarioCargaId: Guid.NewGuid())
            );
            detalle1.AsignarMedicoResponsable(medico.Id, 1500.00m);

            // Detalle 2: Insumo en Cortesía ($50.00)
            var detalle2 = cuenta.AgregarServicio(
                servicioId: Guid.NewGuid(),
                descripcion: "SOLUCION FISIOLOGICA 0.9%",
                precios: new ServicioItemPrecios(25.00m, 0m, 2.0m),
                config: new DetalleServicioConfig(TipoServicioTexto: "Insumo", UsuarioCargaId: Guid.NewGuid())
            );
            detalle2.MarcarComoIncluidoEnTarifaBase();

            // Responsable de cuenta
            var responsable = cuenta.RegistrarResponsableIngreso("MARIA GARCIA", "18234567", "Esposa", "0414-9998877");

            var cuentasMock = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var tasaMock = new List<TasaCambio> { new(tasaBcv) }.BuildMockDbSet();
            var recibosMock = new List<ReciboFactura>().BuildMockDbSet();
            var responsablesMock = new List<ResponsableIngreso> { responsable }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasaMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesMock.Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // ACT
            var result = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = cuenta.Id }, CancellationToken.None);

            // ASSERT
            Assert.NotNull(result);
            Assert.Equal(cuenta.Id, result.CuentaId);
            Assert.Equal("VICTOR GARCIA", result.PacienteNombre);
            Assert.Equal("20431404", result.PacienteCedula);
            Assert.Equal("ÁREA DE HOSPITALIZACIÓN - CAMA 011", result.UbicacionCama);
            Assert.Equal("DR. RAFAEL FLORES", result.MedicoTratante);
            Assert.Equal("MARIA GARCIA", result.ResponsableNombre);
            Assert.Equal(tasaBcv, result.TasaBcv);

            // Totales USD (los ítems marcados como omitidos/cortesía no se muestran ni suman en Corte de Cuenta)
            Assert.Equal(1500.00m, result.SubtotalServiciosUSD);
            Assert.Equal(0.00m, result.CortesiasUSD);
            Assert.Equal(1500.00m, result.TotalNetoUSD);
            Assert.Equal(0m, result.TotalAbonadoUSD);
            Assert.Equal(1500.00m, result.SaldoPendienteUSD);

            // Totales Bs. (Regla 21)
            Assert.Equal(1500.00m * tasaBcv, result.SubtotalServiciosBS);
            Assert.Equal(0.00m, result.CortesiasBS);
            Assert.Equal(1500.00m * tasaBcv, result.TotalNetoBS);
            Assert.Equal(0m, result.TotalAbonadoBS);
            Assert.Equal(1500.00m * tasaBcv, result.SaldoPendienteBS);

            // Ítems: solo el ítem activo aparece en el Corte de Cuenta
            var itemFractura = Assert.Single(result.Items);
            Assert.Contains("FRACTURA", itemFractura.Descripcion);
            Assert.False(itemFractura.EsCortesia);
            Assert.Equal(1500.00m * tasaBcv, itemFractura.SubtotalBS);
        }

        [Fact]
        public async Task Handle_Should_Return_Null_When_Account_Does_Not_Exist()
        {
            // ARRANGE
            var cuentasMock = new List<CuentaServicios>().BuildMockDbSet();
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // ACT
            var result = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = Guid.NewGuid() }, CancellationToken.None);

            // ASSERT
            Assert.Null(result);
        }
    }
}
