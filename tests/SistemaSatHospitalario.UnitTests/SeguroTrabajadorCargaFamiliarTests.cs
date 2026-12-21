using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class SeguroTrabajadorCargaFamiliarTests
    {
        [Fact]
        public async Task GetPendingAR_BuscarPorCedulaTrabajador_RetornaTodaSuCargaFamiliar()
        {
            // Arrange
            const string cedulaTrabajador = "V-12345678";
            const string nombreTrabajador = "CARLOS MENDOZA";

            var convenio = new SeguroConvenio("PDVSA", "J-00000000-0", null, null, null);
            typeof(SeguroConvenio).GetProperty("Id")!.SetValue(convenio, 1);

            var hijo = new PacienteAdmision("V-30111222", "LUCAS MENDOZA", "04141112222");
            var conyuge = new PacienteAdmision("V-14999888", "MARIA LOPEZ", "04149998888");
            var otroPaciente = new PacienteAdmision("V-99888777", "PEDRO PEREZ", "04120001111");

            var ctaHijo = new CuentaServicios(hijo.Id, "Seguro", convenioId: 1);
            var ctaConyuge = new CuentaServicios(conyuge.Id, "Seguro", convenioId: 1);
            var ctaOtro = new CuentaServicios(otroPaciente.Id, "Seguro", convenioId: 1);

            var respHijo = ctaHijo.RegistrarResponsableIngreso(
                nombreTrabajador, cedulaTrabajador, "Hijo(a)", "0414-5550000");
            var respConyuge = ctaConyuge.RegistrarResponsableIngreso(
                nombreTrabajador, cedulaTrabajador, "Cónyuge", "0414-5550000");
            var respOtro = ctaOtro.RegistrarResponsableIngreso(
                "OTRO TITULAR", "V-11111111", "Titular", "0412-0000000");

            var arHijo = new CuentaPorCobrar(ctaHijo.Id, hijo.Id, 100m, 0m);
            var arConyuge = new CuentaPorCobrar(ctaConyuge.Id, conyuge.Id, 150m, 0m);
            var arOtro = new CuentaPorCobrar(ctaOtro.Id, otroPaciente.Id, 80m, 0m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { arHijo, arConyuge, arOtro }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { ctaHijo, ctaConyuge, ctaOtro }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { hijo, conyuge, otroPaciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio> { convenio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso> { respHijo, respConyuge, respOtro }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(new List<GarantiaItem>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConveniosTasasFijas).Returns(new List<ConvenioTasaFija>().BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetPendingARQuery { SearchTerm = cedulaTrabajador }, CancellationToken.None);

            // Assert
            Assert.Equal(2, result.Count);
            Assert.Contains(result, r => r.PacienteCedula == "V-30111222" && r.ResponsableCedula == cedulaTrabajador && r.ResponsableParentesco == "Hijo(a)");
            Assert.Contains(result, r => r.PacienteCedula == "V-14999888" && r.ResponsableCedula == cedulaTrabajador && r.ResponsableParentesco == "Cónyuge");
            Assert.DoesNotContain(result, r => r.PacienteCedula == "V-99888777");
        }

        [Fact]
        public async Task GetPendingAR_BuscarPorNombreTrabajador_RetornaDependientes()
        {
            // Arrange
            var hijo = new PacienteAdmision("V-30111222", "LUCAS MENDOZA", "04141112222");
            var convenio = new SeguroConvenio("PDVSA", "J-00000000-0", null, null, null);
            typeof(SeguroConvenio).GetProperty("Id")!.SetValue(convenio, 1);

            var ctaHijo = new CuentaServicios(hijo.Id, "Seguro", convenioId: 1);
            var respHijo = ctaHijo.RegistrarResponsableIngreso(
                "CARLOS MENDOZA", "V-12345678", "Hijo(a)", "0414-5550000");
            var arHijo = new CuentaPorCobrar(ctaHijo.Id, hijo.Id, 120m, 0m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { arHijo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { ctaHijo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { hijo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio> { convenio }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(new List<ResponsableIngreso> { respHijo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(new List<ReciboFactura>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesPago).Returns(new List<DetallePago>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(new List<GarantiaItem>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.ConveniosTasasFijas).Returns(new List<ConvenioTasaFija>().BuildMockDbSet().Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);

            // Act
            var result = await handler.Handle(new GetPendingARQuery { SearchTerm = "CARLOS MENDOZA" }, CancellationToken.None);

            // Assert
            Assert.Single(result);
            Assert.Equal("V-12345678", result[0].ResponsableCedula);
            Assert.Equal("V-30111222", result[0].PacienteCedula);
        }
    }
}
