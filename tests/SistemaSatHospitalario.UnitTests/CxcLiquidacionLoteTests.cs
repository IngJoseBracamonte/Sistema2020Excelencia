using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CxcLiquidacionLoteTests
    {
        private static Mock<IApplicationDbContext> CreateMockContext(
            List<CuentaPorCobrar>? ars = null,
            List<CuentaServicios>? cuentas = null,
            List<PacienteAdmision>? pacientes = null,
            List<ReciboFactura>? recibos = null,
            List<DetallePago>? detallesPago = null,
            List<LiquidacionLoteCxC>? lotes = null,
            List<LiquidacionLoteInstrumento>? instrumentos = null,
            List<CatalogoMetodoPago>? metodosPago = null,
            List<TasaCambio>? tasasCambio = null,
            List<ConvenioTasaFija>? tasasFijas = null,
            List<SeguroConvenio>? convenios = null,
            List<AuditLog>? auditLogs = null,
            List<CajaDiaria>? cajas = null,
            List<DetalleServicioCuenta>? detallesServicio = null)
        {
            var arsList = ars ?? new List<CuentaPorCobrar>();
            var cuentasList = cuentas ?? new List<CuentaServicios>();
            var pacientesList = pacientes ?? new List<PacienteAdmision>();
            var recibosList = recibos ?? new List<ReciboFactura>();
            var dpList = detallesPago ?? new List<DetallePago>();
            var lotesList = lotes ?? new List<LiquidacionLoteCxC>();
            var instList = instrumentos ?? new List<LiquidacionLoteInstrumento>();
            var metList = metodosPago ?? new List<CatalogoMetodoPago>();
            var tcList = tasasCambio ?? new List<TasaCambio>();
            var tfList = tasasFijas ?? new List<ConvenioTasaFija>();
            var convList = convenios ?? new List<SeguroConvenio>();
            var auditList = auditLogs ?? new List<AuditLog>();
            var cajasList = cajas ?? new List<CajaDiaria>();
            var detList = detallesServicio ?? new List<DetalleServicioCuenta>();

            var arSet = arsList.BuildMockDbSet();
            var ctaSet = cuentasList.BuildMockDbSet();
            var pacSet = pacientesList.BuildMockDbSet();
            var recSet = recibosList.BuildMockDbSet();
            var dpSet = dpList.BuildMockDbSet();
            var loteSet = lotesList.BuildMockDbSet();
            var instSet = instList.BuildMockDbSet();
            var metSet = metList.BuildMockDbSet();
            var tcSet = tcList.BuildMockDbSet();
            var tfSet = tfList.BuildMockDbSet();
            var convSet = convList.BuildMockDbSet();
            var auditSet = auditList.BuildMockDbSet();
            var cajaSet = cajasList.BuildMockDbSet();
            var detSet = detList.BuildMockDbSet();

            loteSet.Setup(s => s.Add(It.IsAny<LiquidacionLoteCxC>()))
                .Callback<LiquidacionLoteCxC>(l => lotesList.Add(l));
            recSet.Setup(s => s.Add(It.IsAny<ReciboFactura>()))
                .Callback<ReciboFactura>(r => recibosList.Add(r));
            dpSet.Setup(s => s.Add(It.IsAny<DetallePago>()))
                .Callback<DetallePago>(d => dpList.Add(d));
            auditSet.Setup(s => s.Add(It.IsAny<AuditLog>()))
                .Callback<AuditLog>(a => auditList.Add(a));
            auditSet.Setup(s => s.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
                .Callback<AuditLog, CancellationToken>((a, _) => auditList.Add(a));

            var mock = new Mock<IApplicationDbContext>();
            mock.Setup(c => c.CuentasPorCobrar).Returns(arSet.Object);
            mock.Setup(c => c.CuentasServicios).Returns(ctaSet.Object);
            mock.Setup(c => c.PacientesAdmision).Returns(pacSet.Object);
            mock.Setup(c => c.RecibosFactura).Returns(recSet.Object);
            mock.Setup(c => c.DetallesPago).Returns(dpSet.Object);
            mock.Setup(c => c.LiquidacionesLoteCxC).Returns(loteSet.Object);
            mock.Setup(c => c.LiquidacionesLoteInstrumentos).Returns(instSet.Object);
            mock.Setup(c => c.CatalogoMetodosPago).Returns(metSet.Object);
            mock.Setup(c => c.TasaCambio).Returns(tcSet.Object);
            mock.Setup(c => c.ConveniosTasasFijas).Returns(tfSet.Object);
            mock.Setup(c => c.SegurosConvenios).Returns(convSet.Object);
            mock.Setup(c => c.AuditLogs).Returns(auditSet.Object);
            mock.Setup(c => c.CajasDiarias).Returns(cajaSet.Object);
            mock.Setup(c => c.DetallesServicioCuenta).Returns(detSet.Object);
            mock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
            return mock;
        }

        private static Mock<ICurrentUserService> CreateCurrentUserMock()
        {
            var mock = new Mock<ICurrentUserService>();
            mock.Setup(u => u.UserId).Returns(Guid.NewGuid());
            mock.Setup(u => u.UserName).Returns("admin.test");
            mock.Setup(u => u.IsAdmin()).Returns(true);
            return mock;
        }

        private static void LinkNavigation<T>(T target, string propName, object? value)
        {
            typeof(T).GetProperty(propName)?.SetValue(target, value);
        }

        [Fact]
        public async Task SettleBatchAR_TresCuentasParticularConUnSoloPago_CuadraExactoYVincularAlMismoLote()
        {
            // Arrange: 3 cuentas pendientes del mismo paciente ($60, $60, $80 = $200)
            var pac = new PacienteAdmision("V-27655085", "JULIO GONZALEZ", "04141234567");
            var cta1 = new CuentaServicios(pac.Id, "Particular");
            var cta2 = new CuentaServicios(pac.Id, "Particular");
            var cta3 = new CuentaServicios(pac.Id, "Particular");
            LinkNavigation(cta1, nameof(CuentaServicios.Paciente), pac);
            LinkNavigation(cta2, nameof(CuentaServicios.Paciente), pac);
            LinkNavigation(cta3, nameof(CuentaServicios.Paciente), pac);

            var ar1 = new CuentaPorCobrar(cta1.Id, pac.Id, 60m, 0m);
            var ar2 = new CuentaPorCobrar(cta2.Id, pac.Id, 60m, 0m);
            var ar3 = new CuentaPorCobrar(cta3.Id, pac.Id, 80m, 0m);

            var metodoZelle = new CatalogoMetodoPago("Zelle", "ZELLE", 1);
            var tasaBcv = new TasaCambio(500m);

            var lotes = new List<LiquidacionLoteCxC>();
            var recibos = new List<ReciboFactura>();
            var detallesPago = new List<DetallePago>();

            var mockCtx = CreateMockContext(
                ars: new List<CuentaPorCobrar> { ar1, ar2, ar3 },
                cuentas: new List<CuentaServicios> { cta1, cta2, cta3 },
                pacientes: new List<PacienteAdmision> { pac },
                recibos: recibos,
                detallesPago: detallesPago,
                lotes: lotes,
                metodosPago: new List<CatalogoMetodoPago> { metodoZelle },
                tasasCambio: new List<TasaCambio> { tasaBcv });

            var notifier = new Mock<INotificationService>();
            var handler = new SettleBatchARCommandHandler(mockCtx.Object, notifier.Object, CreateCurrentUserMock().Object);

            // Act: 1 solo pago de $200 para las 3 cuentas
            var result = await handler.Handle(new SettleBatchARCommand
            {
                Cuentas = new List<BatchARAllocationItem>
                {
                    new() { ArId = ar1.Id, MontoAplicadoUSD = 60m },
                    new() { ArId = ar2.Id, MontoAplicadoUSD = 60m },
                    new() { ArId = ar3.Id, MontoAplicadoUSD = 80m }
                },
                Payments = new List<PaymentItem>
                {
                    new() { Method = "Zelle", Amount = 200m, AmountMoneda = 200m, TasaAplicada = 500m, Reference = "ZEL-FIN-MES-001" }
                },
                Observaciones = "Liquidación consolidada fin de mes",
                UsuarioCarga = Guid.NewGuid()
            }, CancellationToken.None);

            // Assert
            Assert.NotEqual(Guid.Empty, result.LiquidacionLoteId);
            Assert.StartsWith("LIQ-", result.CodigoLote);
            Assert.Equal(3, result.CantidadCuentas);
            Assert.Equal(200m, result.MontoTotalAplicadoUSD);
            Assert.False(result.EsTasaFija);

            Assert.Equal(EstadoConstants.Cobrada, ar1.Estado);
            Assert.Equal(EstadoConstants.Cobrada, ar2.Estado);
            Assert.Equal(EstadoConstants.Cobrada, ar3.Estado);
            Assert.Equal(0m, ar1.SaldoPendienteBase);
            Assert.Equal(0m, ar2.SaldoPendienteBase);
            Assert.Equal(0m, ar3.SaldoPendienteBase);

            Assert.Single(lotes);
            Assert.Equal(3, detallesPago.Count);
            Assert.All(detallesPago, dp => Assert.Equal(result.LiquidacionLoteId, dp.LiquidacionLoteId));
            Assert.Equal(200m, detallesPago.Sum(dp => dp.EquivalenteAbonadoBase));
        }

        [Fact]
        public async Task SettleBatchAR_PdvsaTasaFijaMultiTasa_RespetaTasaCongeladaDeCadaCuentaEnBs()
        {
            // Arrange: 3 cuentas PDVSA Tasa Fija con 3 tasas congeladas distintas
            // $60 * 480 = 28,800 Bs | $60 * 495 = 29,700 Bs | $60 * 510 = 30,600 Bs -> Total Bs. 89,100.00
            var pdvsa = new SeguroConvenio("PDVSA", "J-00000001-0", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(pdvsa, 7);

            var tf1 = new ConvenioTasaFija(7, 480m);
            var tf2 = new ConvenioTasaFija(7, 495m);
            var tf3 = new ConvenioTasaFija(7, 510m);

            var pac1 = new PacienteAdmision("V-10000001", "PACIENTE UNO", "04141111111");
            var pac2 = new PacienteAdmision("V-10000002", "PACIENTE DOS", "04142222222");
            var pac3 = new PacienteAdmision("V-10000003", "PACIENTE TRES", "04143333333");

            var cta1 = new CuentaServicios(pac1.Id, "Seguro", convenioId: 7);
            var cta2 = new CuentaServicios(pac2.Id, "Seguro", convenioId: 7);
            var cta3 = new CuentaServicios(pac3.Id, "Seguro", convenioId: 7);
            LinkNavigation(cta1, nameof(CuentaServicios.Paciente), pac1);
            LinkNavigation(cta2, nameof(CuentaServicios.Paciente), pac2);
            LinkNavigation(cta3, nameof(CuentaServicios.Paciente), pac3);

            var ar1 = new CuentaPorCobrar(cta1.Id, pac1.Id, 60m, 0m, tf1.Id);
            var ar2 = new CuentaPorCobrar(cta2.Id, pac2.Id, 60m, 0m, tf2.Id);
            var ar3 = new CuentaPorCobrar(cta3.Id, pac3.Id, 60m, 0m, tf3.Id);

            var metodoTransf = new CatalogoMetodoPago("Transferencia Bs", "TRANSF_BS", 2);
            var tasaBcv = new TasaCambio(550m);
            var detallesPago = new List<DetallePago>();

            var mockCtx = CreateMockContext(
                ars: new List<CuentaPorCobrar> { ar1, ar2, ar3 },
                cuentas: new List<CuentaServicios> { cta1, cta2, cta3 },
                pacientes: new List<PacienteAdmision> { pac1, pac2, pac3 },
                detallesPago: detallesPago,
                metodosPago: new List<CatalogoMetodoPago> { metodoTransf },
                tasasCambio: new List<TasaCambio> { tasaBcv },
                tasasFijas: new List<ConvenioTasaFija> { tf1, tf2, tf3 },
                convenios: new List<SeguroConvenio> { pdvsa });

            var handler = new SettleBatchARCommandHandler(mockCtx.Object, new Mock<INotificationService>().Object, CreateCurrentUserMock().Object);

            // Act: 1 transferencia en Bs. por exactamente Bs. 89,100.00
            var result = await handler.Handle(new SettleBatchARCommand
            {
                Cuentas = new List<BatchARAllocationItem>
                {
                    new() { ArId = ar1.Id, MontoAplicadoUSD = 60m },
                    new() { ArId = ar2.Id, MontoAplicadoUSD = 60m },
                    new() { ArId = ar3.Id, MontoAplicadoUSD = 60m }
                },
                Payments = new List<PaymentItem>
                {
                    new() { Method = "Transferencia Bs", Amount = 180m, AmountMoneda = 89100m, TasaAplicada = 495m, Reference = "PDVSA-TRF-89100" }
                },
                TipoAgrupacion = "CONVENIO",
                NombrePagador = "PDVSA",
                UsuarioCarga = Guid.NewGuid()
            }, CancellationToken.None);

            // Assert
            Assert.True(result.EsTasaFija);
            Assert.Equal(89100m, result.MontoTotalAplicadoBs);
            Assert.Equal(180m, result.MontoTotalAplicadoUSD);
            Assert.Equal(3, detallesPago.Count);
            Assert.Equal(89100m, detallesPago.Sum(d => d.MontoAbonadoMoneda));
            Assert.Contains(detallesPago, d => d.TasaCambioAplicada == 480m && d.MontoAbonadoMoneda == 28800m);
            Assert.Contains(detallesPago, d => d.TasaCambioAplicada == 495m && d.MontoAbonadoMoneda == 29700m);
            Assert.Contains(detallesPago, d => d.TasaCambioAplicada == 510m && d.MontoAbonadoMoneda == 30600m);
        }

        [Fact]
        public async Task SettleBatchAR_AbonoParcialPorLote_DejaDosCobradasYUnaParcial()
        {
            // Arrange: 3 cuentas de $50 c/u ($150 total), cliente abona $120 -> $50 + $50 + $20
            var pac = new PacienteAdmision("V-19000111", "MARIA PEREZ", "04145556677");
            var cta1 = new CuentaServicios(pac.Id, "Particular");
            var cta2 = new CuentaServicios(pac.Id, "Particular");
            var cta3 = new CuentaServicios(pac.Id, "Particular");
            LinkNavigation(cta1, nameof(CuentaServicios.Paciente), pac);
            LinkNavigation(cta2, nameof(CuentaServicios.Paciente), pac);
            LinkNavigation(cta3, nameof(CuentaServicios.Paciente), pac);

            var ar1 = new CuentaPorCobrar(cta1.Id, pac.Id, 50m, 0m);
            var ar2 = new CuentaPorCobrar(cta2.Id, pac.Id, 50m, 0m);
            var ar3 = new CuentaPorCobrar(cta3.Id, pac.Id, 50m, 0m);

            var metodo = new CatalogoMetodoPago("Efectivo USD", "EFECTIVO_USD", 1);
            var tasaBcv = new TasaCambio(500m);

            var mockCtx = CreateMockContext(
                ars: new List<CuentaPorCobrar> { ar1, ar2, ar3 },
                cuentas: new List<CuentaServicios> { cta1, cta2, cta3 },
                pacientes: new List<PacienteAdmision> { pac },
                metodosPago: new List<CatalogoMetodoPago> { metodo },
                tasasCambio: new List<TasaCambio> { tasaBcv });

            var handler = new SettleBatchARCommandHandler(mockCtx.Object, new Mock<INotificationService>().Object, CreateCurrentUserMock().Object);

            // Act
            var res = await handler.Handle(new SettleBatchARCommand
            {
                Cuentas = new List<BatchARAllocationItem>
                {
                    new() { ArId = ar1.Id, MontoAplicadoUSD = 50m },
                    new() { ArId = ar2.Id, MontoAplicadoUSD = 50m },
                    new() { ArId = ar3.Id, MontoAplicadoUSD = 20m }
                },
                Payments = new List<PaymentItem>
                {
                    new() { Method = "Efectivo USD", Amount = 120m, AmountMoneda = 120m, TasaAplicada = 500m, Reference = "EF-120" }
                },
                UsuarioCarga = Guid.NewGuid()
            }, CancellationToken.None);

            // Assert
            Assert.Equal(120m, res.MontoTotalAplicadoUSD);
            Assert.Equal(EstadoConstants.Cobrada, ar1.Estado);
            Assert.Equal(EstadoConstants.Cobrada, ar2.Estado);
            Assert.Equal(EstadoConstants.Parcial, ar3.Estado);
            Assert.Equal(30m, ar3.SaldoPendienteBase);
        }

        [Fact]
        public async Task GetPagosPacientes_PagosDelMismoLoteConMismaReferencia_NoDisparaFalsoDuplicado()
        {
            // Arrange: 2 cuentas distintas de $60 c/u pagadas con la MISMA referencia en el MISMO lote
            var pac = new PacienteAdmision("V-22223333", "CARLOS MENDEZ", "04141112233");
            var metodo = new CatalogoMetodoPago("Pago Móvil", "PAGO_MOVIL", 2);
            var lote = new LiquidacionLoteCxC(new LiquidacionLoteDatos(
                "LIQ-202612-0001", "PACIENTE", pac.NombreCorto, pac.CedulaPasaporte, null, false, 120m, 60000m, 2, "REF-BATCH-99"));

            var rec1 = new ReciboFactura(Guid.NewGuid(), pac.Id, null, new ReciboFacturaMontos(500m, 60m, 60m), EstadoConstants.Borrador, "REC-01");
            var rec2 = new ReciboFactura(Guid.NewGuid(), pac.Id, null, new ReciboFacturaMontos(500m, 60m, 60m), EstadoConstants.Borrador, "REC-02");

            var dp1 = new DetallePago(rec1.Id, metodo.Id, "REF-BATCH-99", 30000m, 60m, 500m, null);
            var dp2 = new DetallePago(rec2.Id, metodo.Id, "REF-BATCH-99", 30000m, 60m, 500m, null);
            dp1.VincularLiquidacionLote(lote.Id);
            dp2.VincularLiquidacionLote(lote.Id);
            LinkNavigation(dp1, nameof(DetallePago.ReciboFactura), rec1);
            LinkNavigation(dp2, nameof(DetallePago.ReciboFactura), rec2);
            LinkNavigation(dp1, nameof(DetallePago.MetodoPagoNav), metodo);
            LinkNavigation(dp2, nameof(DetallePago.MetodoPagoNav), metodo);
            LinkNavigation(dp1, nameof(DetallePago.LiquidacionLote), lote);
            LinkNavigation(dp2, nameof(DetallePago.LiquidacionLote), lote);

            var mockCtx = CreateMockContext(
                pacientes: new List<PacienteAdmision> { pac },
                recibos: new List<ReciboFactura> { rec1, rec2 },
                detallesPago: new List<DetallePago> { dp1, dp2 },
                lotes: new List<LiquidacionLoteCxC> { lote });

            var queryHandler = new GetPagosPacientesQueryHandler(mockCtx.Object);

            // Act
            var rows = await queryHandler.Handle(new GetPagosPacientesQuery { Limite = 50 }, CancellationToken.None);

            // Assert
            Assert.Equal(2, rows.Count);
            Assert.All(rows, r =>
            {
                Assert.False(r.EsPosibleDuplicado);
                Assert.Equal(lote.Id, r.LiquidacionLoteId);
                Assert.Equal("LIQ-202612-0001", r.CodigoLote);
            });
        }

        [Fact]
        public async Task AnularLiquidacionLoteCxC_RevierteAtomicamenteTodasLasCuentas_YGeneraPdfEnBs()
        {
            // Arrange
            var pac = new PacienteAdmision("V-30111222", "ANA TORRES", "04148889900");
            var cta1 = new CuentaServicios(pac.Id, "Particular");
            var cta2 = new CuentaServicios(pac.Id, "Particular");
            var ar1 = new CuentaPorCobrar(cta1.Id, pac.Id, 40m, 40m);
            var ar2 = new CuentaPorCobrar(cta2.Id, pac.Id, 60m, 60m);

            var lote = new LiquidacionLoteCxC(new LiquidacionLoteDatos(
                "LIQ-202612-0002", "PACIENTE", pac.NombreCorto, pac.CedulaPasaporte, null, false, 100m, 50000m, 2, "TRF-100", "Pago mensual"));
            lote.AgregarInstrumento(new LiquidacionLoteInstrumentoDatos(null, "Transferencia Bs", 2, "TRF-100", 50000m, 100m, 500m));

            var rec1 = new ReciboFactura(cta1.Id, pac.Id, null, new ReciboFacturaMontos(500m, 40m, 40m), EstadoConstants.Borrador, "REC-101");
            var rec2 = new ReciboFactura(cta2.Id, pac.Id, null, new ReciboFacturaMontos(500m, 60m, 60m), EstadoConstants.Borrador, "REC-102");

            var dp1 = new DetallePago(rec1.Id, null, "TRF-100", 20000m, 40m, 500m, null);
            var dp2 = new DetallePago(rec2.Id, null, "TRF-100", 30000m, 60m, 500m, null);
            dp1.VincularLiquidacionLote(lote.Id);
            dp2.VincularLiquidacionLote(lote.Id);
            LinkNavigation(dp1, nameof(DetallePago.ReciboFactura), rec1);
            LinkNavigation(dp2, nameof(DetallePago.ReciboFactura), rec2);

            var auditLogs = new List<AuditLog>();
            var mockCtx = CreateMockContext(
                ars: new List<CuentaPorCobrar> { ar1, ar2 },
                cuentas: new List<CuentaServicios> { cta1, cta2 },
                pacientes: new List<PacienteAdmision> { pac },
                recibos: new List<ReciboFactura> { rec1, rec2 },
                detallesPago: new List<DetallePago> { dp1, dp2 },
                lotes: new List<LiquidacionLoteCxC> { lote },
                auditLogs: auditLogs);

            // 1. Verificar generación de PDF en Bs. (Regla 21)
            var pdfService = new PdfGenerationService();
            var pdfBytes = pdfService.GenerarLiquidacionLotePdf(new LiquidacionLotePdfDto
            {
                LiquidacionLoteId = lote.Id,
                CodigoLote = lote.CodigoLote,
                FechaLiquidacion = lote.FechaLiquidacion,
                TipoAgrupacion = lote.TipoAgrupacion,
                NombrePagador = lote.NombrePagador,
                IdentificacionPagador = lote.IdentificacionPagador,
                MontoTotalAplicadoUSD = 100m,
                MontoTotalAplicadoBs = 50000m,
                CantidadCuentas = 2,
                Cuentas = new List<LiquidacionLoteCuentaPdfItem>
                {
                    new() { NumeroRecibo = "REC-101", FechaEmision = DateTime.UtcNow, PacienteNombre = pac.NombreCorto, PacienteCedula = pac.CedulaPasaporte, SeguroNombre = "Particular", ConceptoResumen = "RX Tórax", TasaAplicadaBs = 500m, MontoAplicadoUSD = 40m, MontoAplicadoBs = 20000m, SaldoRestanteBs = 0m, EstadoFinal = "Cobrada" },
                    new() { NumeroRecibo = "REC-102", FechaEmision = DateTime.UtcNow, PacienteNombre = pac.NombreCorto, PacienteCedula = pac.CedulaPasaporte, SeguroNombre = "Particular", ConceptoResumen = "Consulta", TasaAplicadaBs = 500m, MontoAplicadoUSD = 60m, MontoAplicadoBs = 30000m, SaldoRestanteBs = 0m, EstadoFinal = "Cobrada" }
                },
                Instrumentos = new List<LiquidacionLoteInstrumentoPdfItem>
                {
                    new() { MetodoPagoNombre = "Transferencia Bs", ReferenciaBancaria = "TRF-100", GrupoMoneda = 2, MontoBs = 50000m, TasaCambioAplicada = 500m }
                }
            });
            Assert.NotNull(pdfBytes);
            Assert.True(pdfBytes.Length > 1000);
            Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 5));

            // 2. Act: Anular lote atómicamente
            var anularHandler = new AnularLiquidacionLoteCxCCommandHandler(
                mockCtx.Object,
                CreateCurrentUserMock().Object,
                new Mock<INotificationService>().Object);
            var ok = await anularHandler.Handle(new AnularLiquidacionLoteCxCCommand
            {
                LiquidacionLoteId = lote.Id,
                Motivo = "Transferencia devuelta por el banco"
            }, CancellationToken.None);

            // Assert
            Assert.True(ok);
            Assert.True(lote.Anulado);
            Assert.True(dp1.Anulado);
            Assert.True(dp2.Anulado);
            Assert.Equal(EstadoConstants.Pendiente, ar1.Estado);
            Assert.Equal(EstadoConstants.Pendiente, ar2.Estado);
            Assert.Equal(40m, ar1.SaldoPendienteBase);
            Assert.Equal(60m, ar2.SaldoPendienteBase);
            Assert.NotEmpty(auditLogs);
        }
    }
}
