using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Infrastructure.Services;
using SistemaSatHospitalario.WebAPI.Controllers.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ExportFinancialReportTests
    {
        [Fact]
        public async Task Handle_WithoutDateRange_Should_GenerateValidClosedXmlWorkbook_WithRealPaymentsAndTotals()
        {
            // ARRANGE
            var auditorId = Guid.NewGuid();
            var mockIdentity = new Mock<IIdentityService>();
            mockIdentity.Setup(s => s.GetUsersAsync()).ReturnsAsync(new List<UserDto>
            {
                new() { Id = auditorId, FullName = "Carlos Auditor", Username = "cauditor" }
            });

            var convenio = new SeguroConvenio("MERCANTIL SEGUROS", "J-123456", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, 15);

            var pacPart = new PacienteAdmision("V-10101010", "MARIA CORREA", "04141010101");
            var pacSeg = new PacienteAdmision("V-20202020", "JOSE PEREZ", "04142020202");
            var pacAnul = new PacienteAdmision("V-30303030", "PACIENTE ANULADO", "04143030303");

            var ctaPart = new CuentaServicios(pacPart.Id, "Hospitalizacion");
            var ctaSeg = new CuentaServicios(pacSeg.Id, "Emergencia", convenioId: 15);
            var ctaAnul = new CuentaServicios(pacAnul.Id, "Consulta");
            ctaAnul.Anular();

            var fechaCompromisoPart = VenezuelaTimeHelper.Today().AddDays(-20);
            var arPart = new CuentaPorCobrar(ctaPart.Id, pacPart.Id, 800m, 160m);
            arPart.RegistrarCondicionesCompromiso(
                diasLiquidar: 15,
                cuotas: 2,
                fechaCompromiso: fechaCompromisoPart,
                fechaVencimiento: null,
                informacionAdicional: "Pago 50% divisas y 50% Bs.");
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.FechaCreacion))
                ?.SetValue(arPart, new DateTime(2026, 11, 16, 16, 13, 0, DateTimeKind.Utc));

            var arSeg = new CuentaPorCobrar(ctaSeg.Id, pacSeg.Id, 500m, 0m);
            arSeg.MarcarComoAuditada(auditorId);
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.FechaCreacion))
                ?.SetValue(arSeg, new DateTime(2026, 11, 17, 14, 0, 0, DateTimeKind.Utc));

            var arAnul = new CuentaPorCobrar(ctaAnul.Id, pacAnul.Id, 999m, 0m);

            var metodoZelle = new CatalogoMetodoPago("ZELLE", "Zelle", grupoMoneda: 1);
            var reciboActivo = new ReciboFactura(ctaPart.Id, pacPart.Id, null, new ReciboFacturaMontos(852.41m, 800m, 0m), EstadoConstants.Borrador, "161126-01");
            reciboActivo.AgregarDetallePago("Zelle", metodoZelle.Id, "1409", 160m, 160m, 1m, auditorId);
            var dpActivo = reciboActivo.DetallesPago.Single();
            typeof(DetallePago).GetProperty(nameof(DetallePago.FechaPago))
                ?.SetValue(dpActivo, new DateTime(2026, 11, 18, 16, 30, 0, DateTimeKind.Utc)); // 12:30 VET
            typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dpActivo, reciboActivo);
            typeof(DetallePago).GetProperty(nameof(DetallePago.MetodoPagoNav))?.SetValue(dpActivo, metodoZelle);

            var reciboAnulado = new ReciboFactura(ctaPart.Id, pacPart.Id, null, new ReciboFacturaMontos(852.41m, 500m, 0m), EstadoConstants.Borrador, "161126-02");
            reciboAnulado.AgregarDetallePago("Zelle", metodoZelle.Id, "ANUL-999", 500m, 500m, 1m, auditorId);
            reciboAnulado.Anular();
            var dpAnulado = reciboAnulado.DetallesPago.Single();
            typeof(DetallePago).GetProperty(nameof(DetallePago.ReciboFactura))?.SetValue(dpAnulado, reciboAnulado);
            typeof(DetallePago).GetProperty(nameof(DetallePago.MetodoPagoNav))?.SetValue(dpAnulado, metodoZelle);

            var arMock = new List<CuentaPorCobrar> { arPart, arSeg, arAnul }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pacPart, pacSeg, pacAnul }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaPart, ctaSeg, ctaAnul }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio> { convenio }.BuildMockDbSet();
            var dpMock = new List<DetallePago> { dpActivo, dpAnulado }.BuildMockDbSet();
            var garMock = new List<GarantiaItem>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(dpMock.Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(garMock.Object);

            var realExcelService = new ExcelService();
            var handler = new ExportFinancialReportQueryHandler(mockContext.Object, realExcelService, mockIdentity.Object);

            // ACT 1: Modo Normal sin rango de fechas (DESDE: TODAS / HASTA: TODAS)
            var bytesNormal = await handler.Handle(new ExportFinancialReportQuery
            {
                StartDate = null,
                EndDate = null,
                IsAuditMode = false
            }, CancellationToken.None);

            // ASSERT 1
            mockIdentity.Verify(s => s.GetUsersAsync(), Times.Never);
            Assert.NotNull(bytesNormal);
            Assert.NotEmpty(bytesNormal);

            using (var ms = new MemoryStream(bytesNormal))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.True(wb.TryGetWorksheet("Cartera y Auditoría", out var ws));
                Assert.Equal("CARTERA", ws.Cell(1, 4).GetString());
                Assert.Equal("SEGURO / CONVENIO", ws.Cell(1, 5).GetString());
                Assert.Equal("MONTO TOTAL", ws.Cell(1, 6).GetString());
                Assert.Equal("ABONADO", ws.Cell(1, 7).GetString());
                Assert.Equal("SALDO PENDIENTE", ws.Cell(1, 8).GetString());
                Assert.Equal("PLAZO (DÍAS)", ws.Cell(1, 10).GetString());
                Assert.Equal("FECHA VENCIMIENTO", ws.Cell(1, 11).GetString());
                Assert.Equal("DÍAS VENCIDOS", ws.Cell(1, 12).GetString());
                Assert.Equal("COMENTARIOS / CONDICIONES", ws.Cell(1, 13).GetString());
                Assert.Equal("AUDITADO", ws.Cell(1, 14).GetString());
                Assert.True(ws.Cell(1, 15).IsEmpty());

                var allStrings = ws.CellsUsed().Select(c => c.GetString()).ToList();
                Assert.DoesNotContain(allStrings, s => s.Contains("PACIENTE ANULADO"));
                Assert.DoesNotContain(allStrings, s => s.Contains("ANUL-999"));

                // José Pérez (histórico sin compromiso/vencimiento -> "-")
                Assert.Equal("JOSE PEREZ", ws.Cell(2, 2).GetString());
                Assert.Equal("Seguro", ws.Cell(2, 4).GetString());
                Assert.Equal("MERCANTIL SEGUROS", ws.Cell(2, 5).GetString());
                Assert.Equal(500m, ws.Cell(2, 6).GetValue<decimal>());
                Assert.Equal(0m, ws.Cell(2, 7).GetValue<decimal>());
                Assert.Equal(500m, ws.Cell(2, 8).GetValue<decimal>());
                Assert.Equal("Pendiente", ws.Cell(2, 9).GetString());
                Assert.Equal("-", ws.Cell(2, 10).GetString());
                Assert.Equal("-", ws.Cell(2, 11).GetString());
                Assert.Equal("-", ws.Cell(2, 12).GetString());
                Assert.Equal("-", ws.Cell(2, 13).GetString());

                // María Correa (compromiso a 15 días vencido hace 5 días + condiciones)
                Assert.Equal("MARIA CORREA", ws.Cell(3, 2).GetString());
                Assert.Equal("Particular", ws.Cell(3, 4).GetString());
                Assert.Equal(800m, ws.Cell(3, 6).GetValue<decimal>());
                Assert.Equal(160m, ws.Cell(3, 7).GetValue<decimal>());
                Assert.Equal(640m, ws.Cell(3, 8).GetValue<decimal>());
                Assert.Equal("Parcial", ws.Cell(3, 9).GetString());
                Assert.Equal(15, ws.Cell(3, 10).GetValue<int>());
                Assert.Equal(fechaCompromisoPart.AddDays(15).Date, ws.Cell(3, 11).GetDateTime().Date);
                Assert.Equal(5, ws.Cell(3, 12).GetValue<int>());
                Assert.True(ws.Cell(3, 12).Style.Font.Bold);
                Assert.Equal("Pago 50% divisas y 50% Bs.", ws.Cell(3, 13).GetString());

                Assert.Equal("└─ DETALLE DE PAGOS:", ws.Cell(4, 2).GetString());
                var pagoText = ws.Cell(5, 2).GetString();
                Assert.Contains("ZELLE", pagoText);
                Assert.Contains("Ref: 1409", pagoText);
                Assert.Contains("[18/11/2026 12:30]", pagoText);
                Assert.Equal(160m, ws.Cell(5, 7).GetValue<decimal>());

                // Fila final TOTAL CARTERA
                Assert.Equal("TOTAL CARTERA", ws.Cell(6, 2).GetString());
                Assert.Equal("2 cuentas", ws.Cell(6, 3).GetString());
                Assert.Equal(1300m, ws.Cell(6, 6).GetValue<decimal>());
                Assert.Equal(160m, ws.Cell(6, 7).GetValue<decimal>());
                Assert.Equal(1140m, ws.Cell(6, 8).GetValue<decimal>());
            }

            // ACT 2: Modo Auditoría sin rango de fechas
            var bytesAudit = await handler.Handle(new ExportFinancialReportQuery
            {
                StartDate = null,
                EndDate = null,
                IsAuditMode = true
            }, CancellationToken.None);

            // ASSERT 2
            mockIdentity.Verify(s => s.GetUsersAsync(), Times.Once);

            using (var msAudit = new MemoryStream(bytesAudit))
            using (var wbAudit = new XLWorkbook(msAudit))
            {
                var wsAudit = wbAudit.Worksheet("Cartera y Auditoría");
                Assert.Equal("USUARIO INGRESO", wsAudit.Cell(1, 15).GetString());
                Assert.Equal("FECHA INGRESO", wsAudit.Cell(1, 16).GetString());
                Assert.Equal("USUARIO AUDITORIA", wsAudit.Cell(1, 17).GetString());
                Assert.Equal("FECHA AUDITORIA", wsAudit.Cell(1, 18).GetString());

                // José Pérez tiene UsuarioAuditoria y FechaAuditoria
                Assert.Equal("JOSE PEREZ", wsAudit.Cell(2, 2).GetString());
                Assert.Equal("Carlos Auditor", wsAudit.Cell(2, 17).GetString());
                Assert.False(wsAudit.Cell(2, 18).IsEmpty());

                // María Correa tiene FechaAuditoria == null
                Assert.Equal("MARIA CORREA", wsAudit.Cell(3, 2).GetString());
                Assert.Equal("N/A", wsAudit.Cell(3, 17).GetString());
                Assert.True(wsAudit.Cell(3, 18).IsEmpty());
            }
        }

        [Fact]
        public async Task Handle_Filters_Should_FilterBy_TipoCartera_Estado_SoloGarantia_And_SearchTerm_WithRealExcelService()
        {
            // ARRANGE
            var convenio = new SeguroConvenio("MAPFRE", "J-999999", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, 22);

            var pacPartGar = new PacienteAdmision("V-1111", "ANA GARANTIA", "04141111111");
            var pacPartSaldada = new PacienteAdmision("V-2222", "LUIS SALDADO", "04142222222");
            var pacSegPend = new PacienteAdmision("V-3333", "PEDRO SEGURO", "04143333333");

            var ctaPartGar = new CuentaServicios(pacPartGar.Id, "Hospitalizacion");
            var ctaPartSaldada = new CuentaServicios(pacPartSaldada.Id, "Consulta");
            var ctaSegPend = new CuentaServicios(pacSegPend.Id, "Emergencia", convenioId: 22);

            var arPartGar = new CuentaPorCobrar(ctaPartGar.Id, pacPartGar.Id, 400m, 100m);
            var arPartSaldada = new CuentaPorCobrar(ctaPartSaldada.Id, pacPartSaldada.Id, 200m, 200m);
            arPartSaldada.RegistrarCondicionesCompromiso(10, 1, VenezuelaTimeHelper.Today().AddDays(-25), null, "Saldada tras compromiso");

            var arSegPend = new CuentaPorCobrar(ctaSegPend.Id, pacSegPend.Id, 600m, 0m);
            arSegPend.MarcarGarantiaGenerada();

            var garantiaItem = new GarantiaItem(arPartGar.Id, "Monitor PC", 450m);

            var arMock = new List<CuentaPorCobrar> { arPartGar, arPartSaldada, arSegPend }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pacPartGar, pacPartSaldada, pacSegPend }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaPartGar, ctaPartSaldada, ctaSegPend }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio> { convenio }.BuildMockDbSet();
            var dpMock = new List<DetallePago>().BuildMockDbSet();
            var garMock = new List<GarantiaItem> { garantiaItem }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.SegurosConvenios).Returns(convMock.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(dpMock.Object);
            mockContext.Setup(c => c.GarantiasItems).Returns(garMock.Object);

            var handler = new ExportFinancialReportQueryHandler(mockContext.Object, new ExcelService());

            // ACT 1: TipoCartera = PARTICULAR + Estado = Pendiente
            var bytesPartPend = await handler.Handle(new ExportFinancialReportQuery
            {
                TipoCartera = "PARTICULAR",
                Estado = "Pendiente"
            }, CancellationToken.None);

            using (var wb = new XLWorkbook(new MemoryStream(bytesPartPend)))
            {
                var ws = wb.Worksheet("Cartera y Auditoría");
                Assert.Equal("ANA GARANTIA", ws.Cell(2, 2).GetString());
                Assert.Equal("TOTAL CARTERA", ws.Cell(3, 2).GetString());
                Assert.Equal("1 cuentas", ws.Cell(3, 3).GetString());
                Assert.Equal(400m, ws.Cell(3, 6).GetValue<decimal>());
            }

            // ACT 2: TipoCartera = SEGURO
            var bytesSeguro = await handler.Handle(new ExportFinancialReportQuery
            {
                TipoCartera = "SEGURO"
            }, CancellationToken.None);

            using (var wb = new XLWorkbook(new MemoryStream(bytesSeguro)))
            {
                var ws = wb.Worksheet("Cartera y Auditoría");
                Assert.Equal("PEDRO SEGURO", ws.Cell(2, 2).GetString());
                Assert.Equal("MAPFRE", ws.Cell(2, 5).GetString());
                Assert.Equal("1 cuentas", ws.Cell(3, 3).GetString());
                Assert.Equal(600m, ws.Cell(3, 6).GetValue<decimal>());
            }

            // ACT 3: Estado = Cobrada (aunque la fecha límite haya pasado, días vencidos debe ser 0 por estar saldada)
            var bytesCobradas = await handler.Handle(new ExportFinancialReportQuery
            {
                Estado = "Cobrada"
            }, CancellationToken.None);

            using (var wb = new XLWorkbook(new MemoryStream(bytesCobradas)))
            {
                var ws = wb.Worksheet("Cartera y Auditoría");
                Assert.Equal("LUIS SALDADO", ws.Cell(2, 2).GetString());
                Assert.Equal(0m, ws.Cell(3, 8).GetValue<decimal>());
                Assert.Equal(0, ws.Cell(2, 12).GetValue<int>());
                Assert.Equal("Saldada tras compromiso", ws.Cell(2, 13).GetString());
                Assert.Equal("1 cuentas", ws.Cell(3, 3).GetString());
            }

            // ACT 4: SoloGarantia = true
            var bytesGarantias = await handler.Handle(new ExportFinancialReportQuery
            {
                SoloGarantia = true
            }, CancellationToken.None);

            using (var wb = new XLWorkbook(new MemoryStream(bytesGarantias)))
            {
                var ws = wb.Worksheet("Cartera y Auditoría");
                var names = ws.Column(2).CellsUsed().Select(c => c.GetString()).ToList();
                Assert.Contains("ANA GARANTIA", names);
                Assert.Contains("PEDRO SEGURO", names);
                Assert.DoesNotContain("LUIS SALDADO", names);
                Assert.Equal("2 cuentas", ws.Cell(4, 3).GetString());
                Assert.Equal(1000m, ws.Cell(4, 6).GetValue<decimal>());
            }

            // ACT 5: SearchTerm por cédula
            var bytesSearch = await handler.Handle(new ExportFinancialReportQuery
            {
                SearchTerm = "V-2222"
            }, CancellationToken.None);

            using (var wb = new XLWorkbook(new MemoryStream(bytesSearch)))
            {
                var ws = wb.Worksheet("Cartera y Auditoría");
                Assert.Equal("LUIS SALDADO", ws.Cell(2, 2).GetString());
                Assert.Equal("1 cuentas", ws.Cell(3, 3).GetString());
            }
        }

        [Fact]
        public async Task SegurosController_GenerarCompromisoPago_Should_PersistCustomDaysAndConditions_And_ReprintFaithfully()
        {
            // ARRANGE
            var pac = new PacienteAdmision("V-31067113", "JOSE CORDERO", "04141234567");
            var cta = new CuentaServicios(pac.Id, "Hospitalizacion");
            var cxc = new CuentaPorCobrar(cta.Id, pac.Id, 800m, 200m);

            var arMock = new List<CuentaPorCobrar> { cxc }.BuildMockDbSet();
            arMock.Setup(d => d.FindAsync(It.IsAny<object[]>()))
                .ReturnsAsync((object[] keys) => keys.Length > 0 && keys[0] is Guid id && id == cxc.Id ? cxc : null);

            var configMock = new List<ConfiguracionGeneral>().BuildMockDbSet();
            var logsMock = new List<DocumentLog>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arMock.Object);
            mockContext.Setup(c => c.ConfiguracionGeneral).Returns(configMock.Object);
            mockContext.Setup(c => c.DocumentLogs).Returns(logsMock.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockCurrentUser = new Mock<ICurrentUserService>();
            mockCurrentUser.Setup(u => u.UserId).Returns(Guid.NewGuid());
            mockCurrentUser.Setup(u => u.UserName).Returns("admin");

            CompromisoPagoDto? lastPdfDto = null;
            var spyPdfService = new Mock<IPdfService>();
            var realPdfService = new PdfGenerationService();
            spyPdfService
                .Setup(p => p.GenerarCompromisoPagoPdf(It.IsAny<CompromisoPagoDto>(), It.IsAny<string?>()))
                .Callback<CompromisoPagoDto, string?>((dto, _) => lastPdfDto = dto)
                .Returns((CompromisoPagoDto dto, string? logo) => realPdfService.GenerarCompromisoPagoPdf(dto, logo));

            var controller = new SegurosController(spyPdfService.Object, mockContext.Object, mockCurrentUser.Object);
            var fechaEmision = new DateTime(2026, 11, 23);

            // ACT 1: Emitir compromiso con 45 días, 3 cuotas y condición explícita
            var firstResult = await controller.GenerarCompromisoPago(new CompromisoPagoDto
            {
                CuentaPorCobrarId = cxc.Id,
                NombrePaciente = pac.NombreCorto,
                CedulaPaciente = pac.CedulaPasaporte,
                Conceptos = "APENDICE CIRUGIA",
                MontoTotal = 800m,
                DiasLiquidar = 45,
                Cuotas = 3,
                FechaCompromiso = fechaEmision,
                InformacionAdicional = "Solo pago en divisas / 50 y 50"
            });

            // ASSERT 1
            var fileFirst = Assert.IsType<FileContentResult>(firstResult);
            Assert.NotEmpty(fileFirst.FileContents);
            Assert.Equal(0x25, fileFirst.FileContents[0]); // '%PDF'
            Assert.True(cxc.CompromisoGenerado);
            Assert.Equal(45, cxc.DiasLiquidar);
            Assert.Equal(3, cxc.Cuotas);
            Assert.Equal(fechaEmision.Date, cxc.FechaCompromiso);
            Assert.Equal(fechaEmision.Date.AddDays(45), cxc.FechaVencimiento);
            Assert.Equal("Solo pago en divisas / 50 y 50", cxc.InformacionAdicional);
            Assert.NotNull(lastPdfDto);
            Assert.Equal(45, lastPdfDto!.DiasLiquidar);
            Assert.Equal(fechaEmision.Date.AddDays(45), lastPdfDto.FechaVencimiento);

            // ACT 2: Simular reimpresión sin enviar días ni notas en el payload -> debe recuperar los 45 días y condiciones persistidas
            var reprintResult = await controller.GenerarCompromisoPago(new CompromisoPagoDto
            {
                CuentaPorCobrarId = cxc.Id,
                NombrePaciente = pac.NombreCorto,
                CedulaPaciente = pac.CedulaPasaporte,
                Conceptos = "APENDICE CIRUGIA",
                MontoTotal = 800m,
                DiasLiquidar = 0,
                InformacionAdicional = null
            });

            // ASSERT 2
            var fileReprint = Assert.IsType<FileContentResult>(reprintResult);
            Assert.NotEmpty(fileReprint.FileContents);
            Assert.NotNull(lastPdfDto);
            Assert.Equal(45, lastPdfDto!.DiasLiquidar);
            Assert.Equal(3, lastPdfDto.Cuotas);
            Assert.Equal(fechaEmision.Date.AddDays(45), lastPdfDto.FechaVencimiento);
            Assert.Equal("Solo pago en divisas / 50 y 50", lastPdfDto.InformacionAdicional);
        }

        [Fact]
        public async Task GetPendingAR_Should_Project_DiasLiquidar_FechaVencimiento_DiasVencidos_And_InformacionAdicional()
        {
            // ARRANGE
            var pac = new PacienteAdmision("V-909090", "CARLOS MORA", "04149090909");
            var cta = new CuentaServicios(pac.Id, "Hospitalizacion");
            var ar = new CuentaPorCobrar(cta.Id, pac.Id, 350m, 50m);
            var fechaBase = VenezuelaTimeHelper.Today().AddDays(-12);
            ar.RegistrarCondicionesCompromiso(10, 2, fechaBase, null, "50% divisas y 50% Bs.");

            var arMock = new List<CuentaPorCobrar> { ar }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pac }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { cta }.BuildMockDbSet();
            var convMock = new List<SeguroConvenio>().BuildMockDbSet();
            var respMock = new List<ResponsableIngreso>().BuildMockDbSet();
            var detMock = new List<DetalleServicioCuenta>().BuildMockDbSet();
            var recMock = new List<ReciboFactura>().BuildMockDbSet();
            var dpMock = new List<DetallePago>().BuildMockDbSet();
            var garMock = new List<GarantiaItem>().BuildMockDbSet();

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

            // ACT
            var list = await handler.Handle(new GetPendingARQuery { Estado = "Pendiente" }, CancellationToken.None);

            // ASSERT
            var dto = Assert.Single(list);
            Assert.Equal(10, dto.DiasLiquidar);
            Assert.Equal(2, dto.Cuotas);
            Assert.Equal(fechaBase, dto.FechaCompromiso);
            Assert.Equal(fechaBase.AddDays(10), dto.FechaVencimiento);
            Assert.Equal(2, dto.DiasVencidos);
            Assert.Equal("50% divisas y 50% Bs.", dto.InformacionAdicional);
        }
    }
}
