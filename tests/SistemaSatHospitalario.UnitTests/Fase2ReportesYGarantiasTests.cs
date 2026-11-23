using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class Fase2ReportesYGarantiasTests
    {
        [Fact]
        public async Task ExportGenericList_Appointments_Should_Export_Turnos_And_Audit_Observations()
        {
            // ARRANGE
            var especialidad = new Especialidad("Cardiología");
            var medico = new Medico("DR. CARLOS RUIZ", especialidad.Id, honorarioBase: 40m);
            typeof(Medico).GetProperty(nameof(Medico.Especialidad))?.SetValue(medico, especialidad);

            var paciente = new PacienteAdmision("V-11223344", "MARIA LOPEZ", "04141110000");
            var cuenta = new CuentaServicios(paciente.Id, "Consulta");

            var detalle = cuenta.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA CARDIOLOGIA",
                new ServicioItemPrecios(50m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            detalle.AsignarMedicoResponsable(medico.Id, 40m);

            var fechaCita = new DateTime(2026, 11, 21, 9, 30, 0, DateTimeKind.Unspecified);
            var cita = new CitaMedica(medico.Id, paciente.Id, cuenta.Id, fechaCita, "Paciente en ayunas");
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.Medico))?.SetValue(cita, medico);
            typeof(CitaMedica).GetProperty(nameof(CitaMedica.CuentaServicio))?.SetValue(cita, cuenta);

            var citasMock = new List<CitaMedica> { cita }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { paciente }.BuildMockDbSet();
            var detMock = new List<DetalleServicioCuenta> { detalle }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CitasMedicas).Returns(citasMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);

            DataTable? capturedNormal = null;
            string? capturedSheetNormal = null;
            var excelNormal = new Mock<IExcelService>();
            excelNormal
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, name) =>
                {
                    capturedNormal = dt;
                    capturedSheetNormal = name;
                })
                .Returns(new byte[] { 1, 2, 3 });

            var handlerNormal = new ExportGenericListQueryHandler(mockContext.Object, excelNormal.Object);

            // ACT - Normal
            await handlerNormal.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Appointments,
                StartDate = fechaCita.Date,
                IsAuditMode = false
            }, CancellationToken.None);

            // ASSERT - Normal
            Assert.Equal("Control de Citas", capturedSheetNormal);
            Assert.NotNull(capturedNormal);
            Assert.False(capturedNormal!.Columns.Contains("OBSERVACIONES"));
            Assert.Single(capturedNormal.Rows);
            Assert.Equal(1, capturedNormal.Rows[0]["TURNO"]);
            Assert.Equal("DR. CARLOS RUIZ", capturedNormal.Rows[0]["MEDICO"]);
            Assert.Equal(50m, capturedNormal.Rows[0]["MONTO CONSULTA USD"]);
            Assert.Equal(40m, capturedNormal.Rows[0]["HONORARIO USD"]);

            // ACT - Audit Mode
            DataTable? capturedAudit = null;
            var excelAudit = new Mock<IExcelService>();
            excelAudit
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => capturedAudit = dt)
                .Returns(new byte[] { 1, 2, 3 });

            var handlerAudit = new ExportGenericListQueryHandler(mockContext.Object, excelAudit.Object);
            await handlerAudit.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Appointments,
                StartDate = fechaCita.Date,
                IsAuditMode = true
            }, CancellationToken.None);

            // ASSERT - Audit Mode
            Assert.NotNull(capturedAudit);
            Assert.True(capturedAudit!.Columns.Contains("OBSERVACIONES"));
            Assert.Equal("Paciente en ayunas", capturedAudit.Rows[0]["OBSERVACIONES"]);
        }

        [Fact]
        public async Task ExportGenericList_Billing_Should_Exclude_Annulled_Filter_By_FilterType_And_Resolve_UserName()
        {
            // ARRANGE
            var userId = Guid.NewGuid();
            var mockIdentity = new Mock<IIdentityService>();
            mockIdentity.Setup(s => s.GetUsersAsync()).ReturnsAsync(new List<UserDto>
            {
                new() { Id = userId, FullName = "Ana Cajera", Username = "acajera" }
            });

            var convenio = new SeguroConvenio("MERCANTIL SEGUROS", "J-123456", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, 7);

            var pac1 = new PacienteAdmision("V-10000001", "PACIENTE PARTICULAR", "04141111111");
            var pac2 = new PacienteAdmision("V-20000002", "PACIENTE CONVENIO", "04142222222");
            var pac3 = new PacienteAdmision("V-30000003", "PACIENTE ANULADO", "04143333333");

            var ctaPart = new CuentaServicios(pac1.Id, "Particular");
            var detPart = ctaPart.AgregarServicio(
                Guid.NewGuid(),
                "CONSULTA GENERAL",
                new ServicioItemPrecios(100m, 40m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, UsuarioCargaId: userId));

            var ctaConv = new CuentaServicios(pac2.Id, "Emergencia", convenioId: 7);
            var detConv = ctaConv.AgregarServicio(
                Guid.NewGuid(),
                "PERFIL 20",
                new ServicioItemPrecios(250m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Laboratorio, UsuarioCargaId: userId));

            var ctaAnulada = new CuentaServicios(pac3.Id, "Particular");
            var detAnulada = ctaAnulada.AgregarServicio(
                Guid.NewGuid(),
                "CARGO ANULADO",
                new ServicioItemPrecios(999m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico, UsuarioCargaId: userId));
            ctaAnulada.Anular();

            var detMock = new List<DetalleServicioCuenta> { detPart, detConv, detAnulada }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaPart, ctaConv, ctaAnulada }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pac1, pac2, pac3 }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio> { convenio }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);

            DataTable? captured = null;
            string? capturedSheet = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, name) =>
                {
                    captured = dt;
                    capturedSheet = name;
                })
                .Returns(new byte[] { 1, 2, 3 });

            var handler = new ExportGenericListQueryHandler(mockContext.Object, mockExcel.Object, mockIdentity.Object);
            var startDate = DateTime.UtcNow.Date.AddDays(-1);
            var endDate = DateTime.UtcNow.Date.AddDays(1);

            // ACT - Todos con Auditoría
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Billing,
                StartDate = startDate,
                EndDate = endDate,
                FilterType = "todo",
                IsAuditMode = true
            }, CancellationToken.None);

            // ASSERT - Exclusión de anuladas, TIPO INGRESO, nombre resuelto y TOTAL VENTAS
            Assert.Equal("Reporte de Ventas", capturedSheet);
            Assert.NotNull(captured);
            Assert.Equal(12, captured!.Columns.Count);
            Assert.True(captured.Columns.Contains("TIPO INGRESO"));
            Assert.True(captured.Columns.Contains("USUARIO CARGA"));
            Assert.Equal(3, captured.Rows.Count); // 2 renglones activos + TOTAL VENTAS
            Assert.DoesNotContain(captured.Rows.Cast<DataRow>(), r => r["PACIENTE"]?.ToString() == "PACIENTE ANULADO");
            Assert.All(captured.Rows.Cast<DataRow>().Take(2), r => Assert.Equal("Ana Cajera", r["USUARIO CARGA"]?.ToString()));
            Assert.Equal("TOTAL VENTAS", captured.Rows[2]["PACIENTE"]);
            Assert.Equal(350m, captured.Rows[2]["TOTAL USD"]);

            // ACT - Solo Particulares
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Billing,
                StartDate = startDate,
                EndDate = endDate,
                FilterType = "particular",
                IsAuditMode = false
            }, CancellationToken.None);

            Assert.Equal(11, captured.Columns.Count);
            Assert.Equal(2, captured.Rows.Count); // 1 particular + TOTAL VENTAS
            Assert.Equal("PACIENTE PARTICULAR", captured.Rows[0]["PACIENTE"]);
            Assert.Equal(100m, captured.Rows[1]["TOTAL USD"]);

            // ACT - Solo Convenios
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Billing,
                StartDate = startDate,
                EndDate = endDate,
                FilterType = "convenio",
                IsAuditMode = false
            }, CancellationToken.None);

            Assert.Equal(2, captured.Rows.Count); // 1 convenio + TOTAL VENTAS
            Assert.Equal("PACIENTE CONVENIO", captured.Rows[0]["PACIENTE"]);
            Assert.Equal("MERCANTIL SEGUROS", captured.Rows[0]["CONVENIO"]);
            Assert.Equal("Emergencia", captured.Rows[0]["TIPO INGRESO"]);
            Assert.Equal(250m, captured.Rows[1]["TOTAL USD"]);
        }

        [Fact]
        public async Task ExportGenericList_Guarantees_Should_Export_Active_Guarantees_With_Responsable_And_Totals()
        {
            // ARRANGE
            var pac = new PacienteAdmision("V-44556677", "PEDRO GARANTIA", "04144445566");

            var ctaConGarantia = new CuentaServicios(pac.Id, "Hospitalizacion");
            var ctaSinGarantia = new CuentaServicios(pac.Id, "Consulta");
            var ctaAnulada = new CuentaServicios(pac.Id, "Particular");
            ctaAnulada.Anular();

            var arConGarantia = new CuentaPorCobrar(ctaConGarantia.Id, pac.Id, 500m, 100m);
            arConGarantia.RegistrarCondicionesCompromiso(
                15,
                1,
                SistemaSatHospitalario.Core.Domain.Common.VenezuelaTimeHelper.Today().AddDays(-18),
                null,
                "Solo divisas");
            arConGarantia.MarcarGarantiaGenerada();

            var arSinGarantia = new CuentaPorCobrar(ctaSinGarantia.Id, pac.Id, 200m, 0m);

            var arAnulada = new CuentaPorCobrar(ctaAnulada.Id, pac.Id, 900m, 0m);
            arAnulada.MarcarGarantiaGenerada();

            var garantiaItem = new GarantiaItem(arConGarantia.Id, "Vehículo Toyota", 3000m);
            var responsable = new ResponsableIngreso(ctaConGarantia.Id, "CARLOS GARANTE", "V-99887766", "Hermano", "0414-5556677");

            var arMock = new List<CuentaPorCobrar> { arConGarantia, arSinGarantia, arAnulada }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pac }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaConGarantia, ctaSinGarantia, ctaAnulada }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio>().BuildMockDbSet();
            var garMock = new List<GarantiaItem> { garantiaItem }.BuildMockDbSet();
            var respMock = new List<ResponsableIngreso> { responsable }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(garMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(respMock.Object);

            DataTable? captured = null;
            string? capturedSheet = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, name) =>
                {
                    captured = dt;
                    capturedSheet = name;
                })
                .Returns(new byte[] { 1, 2, 3 });

            var handler = new ExportGenericListQueryHandler(mockContext.Object, mockExcel.Object);

            // ACT
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Guarantees,
                StartDate = DateTime.UtcNow.Date.AddDays(-1),
                EndDate = DateTime.UtcNow.Date.AddDays(1)
            }, CancellationToken.None);

            // ASSERT
            Assert.Equal("Reporte Garantias", capturedSheet);
            Assert.NotNull(captured);
            Assert.Equal(2, captured!.Rows.Count); // 1 cuenta con garantía activa + TOTAL GARANTIAS

            var dataRow = captured.Rows[0];
            Assert.Equal("PEDRO GARANTIA", dataRow["PACIENTE"]);
            Assert.Equal("CARLOS GARANTE", dataRow["RESPONSABLE / GARANTE"]);
            Assert.Equal("0414-5556677", dataRow["TELEFONO GARANTE"]);
            Assert.Contains("Vehículo Toyota", dataRow["BIENES EN GARANTIA"]?.ToString());
            Assert.Equal(500m, dataRow["MONTO CUENTA USD"]);
            Assert.Equal(400m, dataRow["SALDO PENDIENTE USD"]);
            Assert.Equal(3000m, dataRow["VALOR GARANTIA USD"]);
            Assert.Equal("3", dataRow["DIAS VENCIDOS"]);
            Assert.Equal("Solo divisas", dataRow["COMENTARIOS / CONDICIONES"]);

            var totalRow = captured.Rows[1];
            Assert.Equal("TOTAL GARANTIAS", totalRow["PACIENTE"]);
            Assert.Equal(500m, totalRow["MONTO CUENTA USD"]);
            Assert.Equal(400m, totalRow["SALDO PENDIENTE USD"]);
            Assert.Equal(3000m, totalRow["VALOR GARANTIA USD"]);
        }

        [Fact]
        public async Task GetPendingAR_Should_Filter_By_TipoCartera_And_SoloGarantia_And_Project_GarantiasItems()
        {
            // ARRANGE
            var convenio = new SeguroConvenio("MAPFRE", "J-999999", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, 12);

            var pacPart = new PacienteAdmision("V-11110000", "LUIS PARTICULAR", "04140001111");
            var pacSeg = new PacienteAdmision("V-22220000", "ELENA SEGURO", "04140002222");

            var ctaPart = new CuentaServicios(pacPart.Id, "Hospitalizacion");
            var detPart = ctaPart.AgregarServicio(
                Guid.NewGuid(),
                "CIRUGIA MENOR",
                new ServicioItemPrecios(300m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var ctaSeg = new CuentaServicios(pacSeg.Id, "Consulta", convenioId: 12);
            var detSeg = ctaSeg.AgregarServicio(
                Guid.NewGuid(),
                "ATENCION SEGURO",
                new ServicioItemPrecios(450m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));

            var ctaAnulada = new CuentaServicios(pacPart.Id, "Particular");
            var detAnulada = ctaAnulada.AgregarServicio(
                Guid.NewGuid(),
                "ANULADA",
                new ServicioItemPrecios(999m, 0m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Medico));
            ctaAnulada.Anular();

            var arPart = new CuentaPorCobrar(ctaPart.Id, pacPart.Id, 300m, 50m);
            arPart.MarcarGarantiaGenerada();

            var arSeg = new CuentaPorCobrar(ctaSeg.Id, pacSeg.Id, 450m, 0m);

            var arAnulada = new CuentaPorCobrar(ctaAnulada.Id, pacPart.Id, 999m, 0m);
            arAnulada.MarcarGarantiaGenerada();

            var garantiaReloj = new GarantiaItem(arPart.Id, "Reloj Rolex", 600m);

            var arMock = new List<CuentaPorCobrar> { arPart, arSeg, arAnulada }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pacPart, pacSeg }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaPart, ctaSeg, ctaAnulada }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio> { convenio }.BuildMockDbSet();
            var respMock = new List<ResponsableIngreso>().BuildMockDbSet();
            var detMock = new List<DetalleServicioCuenta> { detPart, detSeg, detAnulada }.BuildMockDbSet();
            var recMock = new List<ReciboFactura>().BuildMockDbSet();
            var dpMock = new List<DetallePago>().BuildMockDbSet();
            var garMock = new List<GarantiaItem> { garantiaReloj }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(respMock.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recMock.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(dpMock.Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(garMock.Object);

            var handler = new GetPendingARQueryHandler(mockContext.Object);

            // ACT 1: Sin filtro de cartera (debe excluir anulada y proyectar ambas válidas)
            var todas = await handler.Handle(new GetPendingARQuery { Estado = "Pendiente" }, CancellationToken.None);
            Assert.Equal(2, todas.Count);
            Assert.DoesNotContain(todas, x => x.CuentaId == ctaAnulada.Id);

            // ACT 2: Cartera PARTICULAR
            var particulares = await handler.Handle(new GetPendingARQuery
            {
                Estado = "Pendiente",
                TipoCartera = "PARTICULAR"
            }, CancellationToken.None);
            var particularDto = Assert.Single(particulares);
            Assert.Equal(arPart.Id, particularDto.Id);
            Assert.Null(particularDto.ConvenioId);
            Assert.Single(particularDto.GarantiasItems);
            Assert.Equal("Reloj Rolex", particularDto.GarantiasItems[0].Descripcion);
            Assert.Equal(600m, particularDto.MontoTotalGarantias);

            // ACT 3: Cartera SEGURO
            var seguros = await handler.Handle(new GetPendingARQuery
            {
                Estado = "Pendiente",
                TipoCartera = "SEGURO"
            }, CancellationToken.None);
            var seguroDto = Assert.Single(seguros);
            Assert.Equal(arSeg.Id, seguroDto.Id);
            Assert.Equal(12, seguroDto.ConvenioId);
            Assert.Equal("MAPFRE", seguroDto.SeguroNombre);
            Assert.Empty(seguroDto.GarantiasItems);

            // ACT 4: SoloGarantia = true
            var garantias = await handler.Handle(new GetPendingARQuery
            {
                Estado = "Pendiente",
                SoloGarantia = true
            }, CancellationToken.None);
            var garantiaDto = Assert.Single(garantias);
            Assert.Equal(arPart.Id, garantiaDto.Id);
        }
    }
}
