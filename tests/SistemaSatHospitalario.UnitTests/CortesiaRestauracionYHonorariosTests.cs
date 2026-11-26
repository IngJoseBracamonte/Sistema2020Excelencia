using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admin;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CortesiaRestauracionYHonorariosTests
    {
        [Theory]
        [InlineData(75.00)] // Convenio diferencial (catálogo base es 50.00)
        [InlineData(90.00)] // Consulta consolidada Base + Honorario
        [InlineData(125.50)] // Precio personalizado / estancia por horas
        [InlineData(0.00)] // Cama de emergencia en $0.00 vinculada a servicio con tarifa > 0
        public async Task ActualizarCortesiaDetalle_AlRevertir_DebeRestaurarPrecioExactoAnteriorYNoPrecioBaseCatalogo(decimal precioOriginalDecimal)
        {
            // Arrange
            var servicioId = Guid.NewGuid();
            var paciente = new PacienteAdmision("V-20111222", "PACIENTE CORTESIA", "04141112233");
            var cuenta = new CuentaServicios(paciente.Id, "Seguro");
            var detalle = cuenta.AgregarServicio(
                servicioId,
                "SERVICIO CON TARIFA PREVIA",
                new ServicioItemPrecios(precioOriginalDecimal, 20.00m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var servicioCatalogo = new ServicioClinico("SRV-BASE", "SERVICIO BASE", 50.00m, "MEDICO");
            typeof(ServicioClinico).GetProperty("Id")!.SetValue(servicioCatalogo, servicioId);

            var arAnulada = new CuentaPorCobrar(cuenta.Id, paciente.Id, 999.00m, 0m);
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.Estado))!.SetValue(arAnulada, EstadoConstants.Anulada);
            var arActiva = new CuentaPorCobrar(cuenta.Id, paciente.Id, precioOriginalDecimal, 0m);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(new List<ServicioClinico> { servicioCatalogo }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(new List<CuentaPorCobrar> { arAnulada, arActiva }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var handler = new ActualizarCortesiaDetalleCommandHandler(
                mockContext.Object,
                new Mock<ILogger<ActualizarCortesiaDetalleCommandHandler>>().Object);

            // Act 1: Aplicar cortesía ("Omitir en Corte")
            await handler.Handle(new ActualizarCortesiaDetalleCommand(detalle.Id, true, "admin"), CancellationToken.None);

            Assert.True(detalle.IncluidoEnTarifaBase);
            Assert.Equal(0.00m, detalle.Precio);
            Assert.Equal(precioOriginalDecimal, detalle.PrecioCatalogoHistorico);
            Assert.Equal(20.00m, detalle.Honorario);
            Assert.Equal(0.00m, arActiva.MontoTotalBase);
            Assert.Equal(999.00m, arAnulada.MontoTotalBase);

            // Act 2: Quitar cortesía (incluso con llamada duplicada idempotente)
            await handler.Handle(new ActualizarCortesiaDetalleCommand(detalle.Id, false, "admin"), CancellationToken.None);
            await handler.Handle(new ActualizarCortesiaDetalleCommand(detalle.Id, false, "admin"), CancellationToken.None);

            // Assert: Regresa exactamente al precio que tenía antes, no a PrecioBase (50.00) ni a 0 por doble llamada
            Assert.False(detalle.IncluidoEnTarifaBase);
            Assert.Equal(precioOriginalDecimal, detalle.Precio);
            Assert.Equal(0.00m, detalle.PrecioCatalogoHistorico);
            Assert.Equal(20.00m, detalle.Honorario);
            Assert.Equal(precioOriginalDecimal, arActiva.MontoTotalBase);
            Assert.Equal(999.00m, arAnulada.MontoTotalBase);
        }

        [Fact]
        public void DetalleServicioCuenta_ModificarPreciosAdministrativos_DebeLimpiarEstadoCortesiaCuandoNuevoPrecioEsPositivo()
        {
            var cuenta = new CuentaServicios(Guid.NewGuid(), "Particular");
            var detalle = cuenta.AgregarServicio(Guid.NewGuid(), "ECOGRAFIA", new ServicioItemPrecios(60.00m, 15.00m, 1m));
            detalle.MarcarComoIncluidoEnTarifaBase();

            detalle.ModificarPreciosAdministrativos(85.00m, 25.00m);

            Assert.False(detalle.IncluidoEnTarifaBase);
            Assert.Equal(85.00m, detalle.Precio);
            Assert.Equal(25.00m, detalle.Honorario);
            Assert.Equal(0.00m, detalle.PrecioCatalogoHistorico);
        }

        [Fact]
        public async Task ReportesYQueriesHonorarios_MientrasItemEsteEnCortesia_DebenExcluirHonorarioYReincorporarloAlRevertir()
        {
            // Arrange
            var especialidad = new Especialidad("Medicina Interna");
            var medico = new Medico("DR. CORTESIA HONORARIO", especialidad.Id, honorarioBase: 30.00m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))!.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("V-30222333", "PACIENTE HONORARIOS", "04120001122");
            var cuenta = new CuentaServicios(paciente.Id, "Particular");
            var fechaCita = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Unspecified);

            var cita = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, fechaCita);
            cita.MarcarComoAtendida();
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))!.SetValue(cita, medico);
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.CuentaServicio))!.SetValue(cita, cuenta);

            var consultaDetalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA MEDICA",
                new ServicioItemPrecios(55.00m, 30.00m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            consultaDetalle.AsignarMedicoResponsable(medico.Id, 30.00m);

            var rxDetalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "RX TORAX",
                new ServicioItemPrecios(40.00m, 12.00m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX));
            rxDetalle.AsignarMedicoResponsable(medico.Id, 12.00m);
            rxDetalle.MarcarRealizado(Guid.NewGuid());
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.FechaCarga))!.SetValue(rxDetalle, fechaCita);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.FechaRealizacion))!.SetValue(rxDetalle, fechaCita);

            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.CuentaServicio))!.SetValue(consultaDetalle, cuenta);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.CuentaServicio))!.SetValue(rxDetalle, cuenta);

            // Marcar ambos como Cortesía / Omitir en Corte
            consultaDetalle.MarcarComoIncluidoEnTarifaBase();
            rxDetalle.MarcarComoIncluidoEnTarifaBase();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { cita }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(new List<CuentaServicios> { cuenta }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(new List<PacienteAdmision> { paciente }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico> { medico }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(new List<DetalleServicioCuenta> { consultaDetalle, rxDetalle }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(new List<SeguroConvenio>().BuildMockDbSet().Object);
            mockContext.Setup(c => c.LogsAsignacionHonorario).Returns(new List<LogAsignacionHonorario>().BuildMockDbSet().Object);

            DataTable? exportedDiagnostics = null;
            var excelService = new Mock<IExcelService>();
            excelService
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => exportedDiagnostics = dt)
                .Returns(new byte[] { 1, 2, 3 });

            // Act 1: Consultar honorarios, control de citas y diagnostics mientras está en cortesía
            var honorariumHandler = new GetDoctorHonorariumSummaryQueryHandler(mockContext.Object);
            var controlCitasHandler = new GetControlCitasQueryHandler(mockContext.Object);
            var sinAsignarHandler = new GetServiciosSinAsignarQueryHandler(mockContext.Object);
            var exportHandler = new ExportGenericListQueryHandler(mockContext.Object, excelService.Object);

            var summaryMientrasCortesia = await honorariumHandler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = fechaCita.Date,
                EndDate = fechaCita.Date
            }, CancellationToken.None);

            var citasMientrasCortesia = await controlCitasHandler.Handle(new GetControlCitasQuery
            {
                Date = fechaCita.Date
            }, CancellationToken.None);

            var sinAsignarMientrasCortesia = await sinAsignarHandler.Handle(new GetServiciosSinAsignarQuery(), CancellationToken.None);

            await exportHandler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Diagnostics,
                StartDate = fechaCita.Date,
                EndDate = fechaCita.Date
            }, CancellationToken.None);

            // Assert 1: Ningún honorario debe contabilizarse mientras el ítem está marcado como Cortesía
            Assert.Empty(summaryMientrasCortesia);
            var citaDto = Assert.Single(citasMientrasCortesia);
            Assert.Equal(0.00m, citaDto.MontoUSD);
            Assert.Equal(0.00m, citaDto.MontoHonorario);
            Assert.Empty(sinAsignarMientrasCortesia);
            Assert.NotNull(exportedDiagnostics);
            Assert.Equal(0.00m, Convert.ToDecimal(exportedDiagnostics!.Rows[0]["PRECIO USD"]));
            Assert.Equal(0.00m, Convert.ToDecimal(exportedDiagnostics.Rows[0]["HONORARIO USD"]));

            // Act 2: Revertir cortesía y volver a consultar honorarios
            consultaDetalle.RemoverDeTarifaBase(consultaDetalle.PrecioCatalogoHistorico);
            rxDetalle.RemoverDeTarifaBase(rxDetalle.PrecioCatalogoHistorico);

            var summaryTrasRevertir = await honorariumHandler.Handle(new GetDoctorHonorariumSummaryQuery
            {
                StartDate = fechaCita.Date,
                EndDate = fechaCita.Date
            }, CancellationToken.None);

            // Assert 2: Reaparecen ambos honorarios exactos (30 + 12 = 42) y los precios originales
            var docSummary = Assert.Single(summaryTrasRevertir);
            Assert.Equal(2, docSummary.CantidadServicios);
            Assert.Equal(42.00m, docSummary.TotalHonorarios);
        }

        [Fact]
        public async Task GetDoctorHonorariaReport_DebeExcluirConsultasEnCortesia()
        {
            var especialidad = new Especialidad("Pediatría");
            var medico = new Medico("DR. PEDIATRIA", especialidad.Id, honorarioBase: 25.00m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))!.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("V-31444555", "PACIENTE MES", "04141234567");
            var cuentaCortesia = new CuentaServicios(paciente.Id, "Particular");
            var detalleCortesia = cuentaCortesia.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA PEDIATRIA",
                new ServicioItemPrecios(45.00m, 25.00m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalleCortesia.AsignarMedicoResponsable(medico.Id, 25.00m);
            detalleCortesia.MarcarComoIncluidoEnTarifaBase();

            var fechaActual = DateTime.UtcNow;
            var citaCortesia = new CitaMedica(medico.Id, paciente.Id, cuentaCortesia.Id, fechaActual);
            citaCortesia.MarcarComoAtendida();
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.CuentaServicio))!.SetValue(citaCortesia, cuentaCortesia);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Medicos).Returns(new List<Medico> { medico }.BuildMockDbSet().Object);
            mockContext.Setup(c => c.CitasMedicas).Returns(new List<CitaMedica> { citaCortesia }.BuildMockDbSet().Object);

            var handler = new GetDoctorHonorariaReportQueryHandler(mockContext.Object);
            var report = await handler.Handle(new GetDoctorHonorariaReportQuery(), CancellationToken.None);

            var row = Assert.Single(report);
            Assert.Equal(0, row.TotalConsultasMes);

            detalleCortesia.RemoverDeTarifaBase(detalleCortesia.PrecioCatalogoHistorico);
            var reportTrasRevertir = await handler.Handle(new GetDoctorHonorariaReportQuery(), CancellationToken.None);
            Assert.Equal(1, Assert.Single(reportTrasRevertir).TotalConsultasMes);
        }
    }
}
