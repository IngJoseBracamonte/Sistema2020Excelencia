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

namespace SistemaSatHospitalario.UnitTests
{
    public class CorteCuentaFechaAbonosTests
    {
        [Fact]
        public async Task Handle_Should_Use_Each_DetallePago_FechaPago_Instead_Of_Recibo_FechaEmision()
        {
            // ARRANGE
            var paciente = new PacienteAdmision("31067113", "JOSE DOLORES CORDERO MATERAN", "04141234567");
            var cuenta = new CuentaServicios(paciente.Id, "Hospitalización");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);

            var fechaIngresoUtc = new DateTime(2026, 11, 16, 16, 13, 0, DateTimeKind.Utc);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.FechaCarga))?.SetValue(cuenta, fechaIngresoUtc);

            var recibo = new ReciboFactura(cuenta.Id, paciente.Id, null, new ReciboFacturaMontos(852.41m, 800m, 0m), EstadoConstants.Borrador, "161126-01");
            typeof(ReciboFactura).GetProperty(nameof(ReciboFactura.FechaEmision))?.SetValue(recibo, fechaIngresoUtc);

            var metodoId = Guid.NewGuid();
            recibo.AgregarDetallePago("Dolar Efectivo", metodoId, "EFECTIVO/SIN REF", 160m, 160m, 1m, Guid.NewGuid());
            recibo.AgregarDetallePago("Zelle", metodoId, "1409", 300m, 300m, 1m, Guid.NewGuid());

            var detalles = recibo.DetallesPago.ToList();
            var abono1Utc = new DateTime(2026, 11, 16, 16, 14, 0, DateTimeKind.Utc); // 12:14 VET
            var abono2Utc = new DateTime(2026, 11, 19, 14, 30, 0, DateTimeKind.Utc); // 10:30 VET (3 días después)
            typeof(DetallePago).GetProperty(nameof(DetallePago.FechaPago))?.SetValue(detalles[0], abono1Utc);
            typeof(DetallePago).GetProperty(nameof(DetallePago.FechaPago))?.SetValue(detalles[1], abono2Utc);

            var cuentasMock = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var tasaMock = new List<TasaCambio> { new(852.41m) }.BuildMockDbSet();
            var recibosMock = new List<ReciboFactura> { recibo }.BuildMockDbSet();
            var responsablesMock = new List<ResponsableIngreso>().BuildMockDbSet();
            var arMock = new List<CuentaPorCobrar>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasaMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesMock.Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // ACT
            var result = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = cuenta.Id }, CancellationToken.None);

            // ASSERT
            Assert.NotNull(result);
            Assert.Equal(2, result.Pagos.Count);
            Assert.Equal(new DateTime(2026, 11, 16, 12, 14, 0), result.Pagos[0].Fecha);
            Assert.Equal(new DateTime(2026, 11, 19, 10, 30, 0), result.Pagos[1].Fecha);
        }
    }
}
