using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Inventario;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class Fase3CajaRxCxpTrasladosInventarioTests
    {
        [Fact]
        public async Task ExportCashierAudit_Should_Resolve_UserFullName_WithoutGuids_And_Match_Vueltos_DbDriven()
        {
            // ARRANGE
            var userId = Guid.NewGuid();
            var mockIdentity = new Mock<IIdentityService>();
            mockIdentity.Setup(s => s.GetUsersAsync()).ReturnsAsync(new List<UserDto>
            {
                new() { Id = userId, FullName = "Carlos Cajero", Username = "ccajero" }
            });

            var metodoUsd = new CatalogoMetodoPago("EFECTIVO USD ($)", "Divisa Manual", 1, esVuelto: false, orden: 1);
            var metodoVueltoUsd = new CatalogoMetodoPago("RETORNO DIVISA", "Cambio Retorno", 1, esVuelto: true, orden: 2);
            var metodoBs = new CatalogoMetodoPago("TRANSFERENCIA BS", "Transferencia BS", 2, esVuelto: false, orden: 3);
            var catalogoMock = new List<CatalogoMetodoPago> { metodoUsd, metodoVueltoUsd, metodoBs }.BuildMockDbSet();

            var paciente = new PacienteAdmision("V-12345678", "JOSE PEREZ", "04141234567");
            var cuenta = new CuentaServicios(paciente.Id, "Particular");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);

            var caja = new CajaDiaria(0m, 0m, userId.ToString(), "ccajero");
            var recibo = new ReciboFactura(
                cuenta.Id,
                paciente.Id,
                caja.Id,
                new ReciboFacturaMontos(50m, 100m, 10m),
                EstadoConstants.Pagada,
                "REC-100");
            typeof(ReciboFactura).GetProperty(nameof(ReciboFactura.CuentaServicio))?.SetValue(recibo, cuenta);
            typeof(ReciboFactura).GetProperty(nameof(ReciboFactura.EstadoFiscalNav))
                ?.SetValue(recibo, new EstadoFiscal(1, "PAGADA", EstadoConstants.Pagada));

            recibo.AgregarDetallePago("Divisa Manual", metodoUsd.Id, "SIN REF", 110m, 110m, 50m, userId);
            recibo.AgregarDetallePago("Cambio Retorno", metodoVueltoUsd.Id, "VUELTO", -10m, -10m, 50m, userId);

            var fechaPagoUtc = new DateTime(2026, 11, 21, 16, 0, 0, DateTimeKind.Utc);
            foreach (var dp in recibo.DetallesPago)
            {
                typeof(DetallePago).GetProperty(nameof(DetallePago.FechaPago))?.SetValue(dp, fechaPagoUtc);
            }

            var cajasMock = new List<CajaDiaria> { caja }.BuildMockDbSet();
            var decMock = new List<CajaDeclaracionMetodo>().BuildMockDbSet();
            var recMock = new List<ReciboFactura> { recibo }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CajasDiarias).Returns(cajasMock.Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(catalogoMock.Object);
            mockContext.Setup(c => c.CajasDeclaracionesMetodos).Returns(decMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recMock.Object);

            List<CajeroReportDto>? capturedReport = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateDetailedCashierReport(It.IsAny<IEnumerable<CajeroReportDto>>(), It.IsAny<decimal>(), It.IsAny<decimal>()))
                .Callback<IEnumerable<CajeroReportDto>, decimal, decimal>((data, _, _) => capturedReport = data.ToList())
                .Returns(new byte[] { 1, 2, 3 });

            var handler = new ExportCashierAuditQueryHandler(mockContext.Object, mockExcel.Object, mockIdentity.Object);

            // ACT
            await handler.Handle(new ExportCashierAuditQuery
            {
                UserId = userId.ToString(),
                Date = DateTime.UtcNow.Date,
                IsAuditMode = true
            }, CancellationToken.None);

            // ASSERT
            Assert.NotNull(capturedReport);
            var cajeroDto = Assert.Single(capturedReport!);
            Assert.Equal("Carlos Cajero", cajeroDto.FullName);

            var pago = Assert.Single(cajeroDto.Pagos);
            Assert.Equal("Carlos Cajero", pago.IngresadoPor);
            Assert.Equal("Carlos Cajero", pago.VueltoDadoPor);
            Assert.DoesNotContain(userId.ToString(), pago.IngresadoPor);
            Assert.Equal(VenezuelaTimeHelper.ToVenezuelaTime(fechaPagoUtc), pago.Fecha);

            var desgloseUsd = cajeroDto.Desglose.Single(d => d.Metodo == "Divisa Manual");
            Assert.Equal(100m, desgloseUsd.Esperado);
        }

        [Fact]
        public async Task ExportGenericList_Diagnostics_Should_Export_ExactColumns_Medico_Honorario_And_ExcludeAnnulled()
        {
            // ARRANGE
            var esp = new Especialidad("Imagenología");
            var medico = new Medico("DRA. SOFIA IMAG", esp.Id, 25m);
            var tecnicoId = Guid.NewGuid();
            var cargaId = Guid.NewGuid();

            var mockIdentity = new Mock<IIdentityService>();
            mockIdentity.Setup(s => s.GetUsersAsync()).ReturnsAsync(new List<UserDto>
            {
                new() { Id = tecnicoId, FullName = "Juan Técnico", Username = "jtecnico" },
                new() { Id = cargaId, FullName = "Maria Admision", Username = "madmision" }
            });

            var pac = new PacienteAdmision("V-33445566", "CARLOS ESTUDIO", "04143334455");
            var ctaActiva = new CuentaServicios(pac.Id, "Ambulatorio");
            var detRx = ctaActiva.AgregarServicio(
                Guid.NewGuid(),
                "RX TORAX PA",
                new ServicioItemPrecios(80m, 20m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, UsuarioCargaId: cargaId));
            detRx.AsignarMedicoResponsable(medico.Id, 20m);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.Realizado))?.SetValue(detRx, true);
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.FechaRealizacion))
                ?.SetValue(detRx, new DateTime(2026, 11, 21, 15, 0, 0, DateTimeKind.Utc));
            typeof(DetalleServicioCuenta).GetProperty(nameof(DetalleServicioCuenta.UsuarioTecnicoId))?.SetValue(detRx, tecnicoId);

            var detTomo = ctaActiva.AgregarServicio(
                Guid.NewGuid(),
                "TOMOGRAFIA CRANEO",
                new ServicioItemPrecios(150m, 45m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.Tomo, UsuarioCargaId: cargaId));
            detTomo.AsignarMedicoResponsable(medico.Id, 45m);

            var ctaAnulada = new CuentaServicios(pac.Id, "Particular");
            var detAnulada = ctaAnulada.AgregarServicio(
                Guid.NewGuid(),
                "RX ANULADO",
                new ServicioItemPrecios(500m, 100m, 1m),
                new DetalleServicioConfig(TipoServicioId: TipoServicioConstants.RX, UsuarioCargaId: cargaId));
            ctaAnulada.Anular();

            var detMock = new List<DetalleServicioCuenta> { detRx, detTomo, detAnulada }.BuildMockDbSet();
            var ctaMock = new List<CuentaServicios> { ctaActiva, ctaAnulada }.BuildMockDbSet();
            var pacMock = new List<PacienteAdmision> { pac }.BuildMockDbSet();
            var medMock = new List<Medico> { medico }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detMock.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.PacientesAdmision).Returns(pacMock.Object);
            mockContext.Setup(c => c.Medicos).Returns(medMock.Object);

            DataTable? captured = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => captured = dt)
                .Returns(new byte[] { 1, 2, 3 });

            var handler = new ExportGenericListQueryHandler(mockContext.Object, mockExcel.Object, mockIdentity.Object);

            // ACT 1 - Normal Mode filtro RX
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Diagnostics,
                StartDate = DateTime.UtcNow.Date.AddDays(-1),
                EndDate = DateTime.UtcNow.Date.AddDays(1),
                FilterType = "RX",
                IsAuditMode = false
            }, CancellationToken.None);

            // ASSERT 1
            Assert.NotNull(captured);
            Assert.Equal(10, captured!.Columns.Count);
            Assert.Equal(2, captured.Rows.Count); // 1 RX + TOTAL ESTUDIOS
            Assert.Equal("DRA. SOFIA IMAG", captured.Rows[0]["MEDICO / INTERPRETE"]);
            Assert.Equal(80m, captured.Rows[0]["PRECIO USD"]);
            Assert.Equal(20m, captured.Rows[0]["HONORARIO USD"]);
            Assert.Equal("TOTAL ESTUDIOS", captured.Rows[1]["PACIENTE"]);

            // ACT 2 - Audit Mode todos (RX + TOMO, excluyendo anulada)
            await handler.Handle(new ExportGenericListQuery
            {
                Type = ReportType.Diagnostics,
                StartDate = DateTime.UtcNow.Date.AddDays(-1),
                EndDate = DateTime.UtcNow.Date.AddDays(1),
                FilterType = null,
                IsAuditMode = true
            }, CancellationToken.None);

            // ASSERT 2
            Assert.Equal(13, captured.Columns.Count);
            Assert.Equal(3, captured.Rows.Count); // RX + TOMO + TOTAL ESTUDIOS
            Assert.DoesNotContain(captured.Rows.Cast<DataRow>(), r => r["ESTUDIO"]?.ToString() == "RX ANULADO");
            var rowRx = captured.Rows.Cast<DataRow>().Single(r => r["ESTUDIO"]?.ToString() == "RX TORAX PA");
            Assert.Equal("Juan Técnico", rowRx["TECNICO"]);
            Assert.Equal("Maria Admision", rowRx["USUARIO CARGA"]);
            Assert.Equal(230m, captured.Rows[2]["PRECIO USD"]);
            Assert.Equal(65m, captured.Rows[2]["HONORARIO USD"]);
        }

        [Fact]
        public async Task ExportCuentasPorPagar_Should_Build_DataTable_With_Totals_And_Filter_State()
        {
            // ARRANGE
            var prov = new Proveedor("J-30123456-7", "DROGUERIA EXCELENCIA");
            var ordenActiva = new OrdenCompraInventario(
                "FAC-001",
                new DateTime(2026, 11, 20, 14, 0, 0, DateTimeKind.Utc),
                200m,
                prov.Id,
                "Compra de reactivos",
                50m);
            typeof(OrdenCompraInventario).GetProperty(nameof(OrdenCompraInventario.Proveedor))?.SetValue(ordenActiva, prov);

            var ordenAnulada = new OrdenCompraInventario(
                "FAC-002",
                new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc),
                999m,
                prov.Id,
                "Anulada",
                50m);
            typeof(OrdenCompraInventario).GetProperty(nameof(OrdenCompraInventario.Proveedor))?.SetValue(ordenAnulada, prov);
            ordenAnulada.Anular(Guid.NewGuid(), "Duplicada");

            var ordenesMock = new List<OrdenCompraInventario> { ordenActiva, ordenAnulada }.BuildMockDbSet();
            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.OrdenesCompraInventario).Returns(ordenesMock.Object);

            DataTable? captured = null;
            string? sheetName = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, name) =>
                {
                    captured = dt;
                    sheetName = name;
                })
                .Returns(new byte[] { 1, 2, 3 });

            var handler = new ExportCuentasPorPagarQueryHandler(mockContext.Object, mockExcel.Object);

            // ACT
            await handler.Handle(new ExportCuentasPorPagarQuery
            {
                Estado = "PorPagar",
                SoloAnuladas = false
            }, CancellationToken.None);

            // ASSERT
            Assert.Equal("Cuentas por Pagar", sheetName);
            Assert.NotNull(captured);
            Assert.Equal(14, captured!.Columns.Count);
            Assert.Equal(2, captured.Rows.Count); // 1 orden + fila total
            Assert.Equal("FAC-001", captured.Rows[0]["NRO FACTURA"]);
            Assert.Equal("DROGUERIA EXCELENCIA", captured.Rows[0]["PROVEEDOR"]);
            Assert.Equal(200m, captured.Rows[0]["SALDO PENDIENTE USD"]);
            Assert.Equal("TOTAL CUENTAS POR PAGAR", captured.Rows[1]["PROVEEDOR"]);
            Assert.Equal(200m, captured.Rows[1]["SALDO PENDIENTE USD"]);
        }

        [Fact]
        public async Task RegistrarTrasladoArea_Should_Resolve_CatalogTariff_When_MontoIsZero()
        {
            // ARRANGE
            var pacienteId = Guid.NewGuid();
            var cuenta = new CuentaServicios(pacienteId, "Emergencia");
            var servicioUci = new ServicioClinico("HOSP-UCI-01", "Estancia Cuidados Intensivos", 650m, "Hospitalario");
            var camaDestino = new AreaClinica(
                SeedConstants.SedeId_UCI,
                "UCI-1",
                "Cama UCI 1",
                esAreaAdmision: false,
                servicioTarifaBaseId: servicioUci.Id);

            var ctaMock = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var areaMock = new List<AreaClinica> { camaDestino }.BuildMockDbSet();
            var srvMock = new List<ServicioClinico> { servicioUci }.BuildMockDbSet();
            var detMock = new List<DetalleServicioCuenta>().BuildMockDbSet();
            var logMock = new List<AuditLog>().BuildMockDbSet();
            var sedeMock = new List<Sede>().BuildMockDbSet();

            DetalleServicioCuenta? detalleAgregado = null;
            detMock
                .Setup(d => d.AddAsync(It.IsAny<DetalleServicioCuenta>(), It.IsAny<CancellationToken>()))
                .Callback<DetalleServicioCuenta, CancellationToken>((det, _) => detalleAgregado = det);

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(ctaMock.Object);
            mockContext.Setup(c => c.AreasClinicas).Returns(areaMock.Object);
            mockContext.Setup(c => c.ServiciosClinicos).Returns(srvMock.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detMock.Object);
            mockContext.Setup(c => c.AuditLogs).Returns(logMock.Object);
            mockContext.Setup(c => c.Sedes).Returns(sedeMock.Object);

            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new RegistrarTrasladoAreaCommandHandler(mockContext.Object, mockUser.Object);

            // ACT
            var result = await handler.Handle(new RegistrarTrasladoAreaCommand
            {
                CuentaId = cuenta.Id,
                AreaDestino = "UCI",
                CamaDestinoId = camaDestino.Id,
                CantidadHoras = 24,
                MontoACobrarUsd = 0m
            }, CancellationToken.None);

            // ASSERT
            Assert.True(result.Exitoso);
            Assert.Equal(650m, result.MontoCargadoUsd);
            Assert.NotNull(detalleAgregado);
            Assert.Equal(650m, detalleAgregado!.Precio);
        }

        [Fact]
        public async Task ExportInventoryReport_Should_Generate_Excel_And_ValidPdf_With_Sede_Categoria_Existencia_And_MaestroCode()
        {
            // ARRANGE
            var sede = new Sede("SEDE-EMG", "Área de Emergencia", false, SeedConstants.SedeId_Emergencia);
            var catMed = new CategoriaInsumo("Medicamentos", "MED");
            var catDesc = new CategoriaInsumo("Descartables", "DESC");

            var insConStock = new Insumo("MED-001", "Paracetamol 500mg", 20m, UnidadMedidaEnum.UNIDAD, 1.50m, false, sede.Id);
            insConStock.AsignarCategoria(catMed);

            var insAgotado = new Insumo("MED-002", "Ibuprofeno 400mg", 0m, UnidadMedidaEnum.UNIDAD, 2.00m, false, sede.Id);
            insAgotado.AsignarCategoria(catMed);

            var insOtraCategoria = new Insumo("DESC-001", "Jeringa 5cc", 15m, UnidadMedidaEnum.UNIDAD, 0.50m, false, sede.Id);
            insOtraCategoria.AsignarCategoria(catDesc);

            var srvMaestro = new ServicioClinico("MS-PARA-01", "Paracetamol 500mg", 3.00m, "Insumo/Medicamento");
            var receta = new ServicioInsumoReceta(srvMaestro.Id, insConStock.Id, 1m, UnidadMedidaEnum.UNIDAD);
            typeof(ServicioInsumoReceta).GetProperty(nameof(ServicioInsumoReceta.ServicioClinico))?.SetValue(receta, srvMaestro);

            var sedesMock = new List<Sede> { sede }.BuildMockDbSet();
            var catMock = new List<CategoriaInsumo> { catMed, catDesc }.BuildMockDbSet();
            var insMock = new List<Insumo> { insConStock, insAgotado, insOtraCategoria }.BuildMockDbSet();
            var recMock = new List<ServicioInsumoReceta> { receta }.BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.Sedes).Returns(sedesMock.Object);
            mockContext.Setup(c => c.CategoriasInsumo).Returns(catMock.Object);
            mockContext.Setup(c => c.Insumos).Returns(insMock.Object);
            mockContext.Setup(c => c.ServiciosInsumoRecetas).Returns(recMock.Object);

            DataTable? captured = null;
            var mockExcel = new Mock<IExcelService>();
            mockExcel
                .Setup(e => e.GenerateExcel(It.IsAny<DataTable>(), It.IsAny<string>()))
                .Callback<DataTable, string>((dt, _) => captured = dt)
                .Returns(new byte[] { 1, 2, 3 });

            var pdfService = new PdfGenerationService();
            var handler = new ExportInventoryReportQueryHandler(mockContext.Object, mockExcel.Object, pdfService);

            // ACT 1 - Excel filtrado por Sede + División Medicamentos + SoloConExistencia
            await handler.Handle(new ExportInventoryReportQuery
            {
                SedeId = sede.Id,
                CategoriaInsumoId = catMed.Id,
                SoloConExistencia = true,
                Formato = "excel"
            }, CancellationToken.None);

            // ASSERT 1
            Assert.NotNull(captured);
            Assert.Equal(2, captured!.Rows.Count); // Solo insConStock + TOTAL INVENTARIO
            Assert.Equal("MED-001", captured.Rows[0]["CODIGO"]);
            Assert.Equal("MS-PARA-01", captured.Rows[0]["COD. MAESTRO SERVICIOS"]);
            Assert.Equal("Medicamentos", captured.Rows[0]["DIVISION / CATEGORIA"]);
            Assert.Equal("Área de Emergencia", captured.Rows[0]["SEDE"]);
            Assert.Equal(30.00m, captured.Rows[0]["VALOR TOTAL USD"]);
            Assert.Equal("TOTAL INVENTARIO", captured.Rows[1]["INSUMO"]);
            Assert.Equal(30.00m, captured.Rows[1]["VALOR TOTAL USD"]);

            // ACT 2 - PDF válido
            var pdfBytes = await handler.Handle(new ExportInventoryReportQuery
            {
                SedeId = sede.Id,
                CategoriaInsumoId = catMed.Id,
                SoloConExistencia = true,
                Formato = "pdf"
            }, CancellationToken.None);

            // ASSERT 2
            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 100);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
        }
    }
}
