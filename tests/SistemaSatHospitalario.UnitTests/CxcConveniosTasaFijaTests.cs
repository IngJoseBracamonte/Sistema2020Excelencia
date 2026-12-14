using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Application.Features.Admision;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class CxcConveniosTasaFijaTests
    {
        private static SeguroConvenio CreateConvenio(int id, string nombre)
        {
            var convenio = new SeguroConvenio(nombre, $"J-{id:D8}-0", null, null, null);
            typeof(SeguroConvenio).GetProperty(nameof(SeguroConvenio.Id))?.SetValue(convenio, id);
            return convenio;
        }

        private static Mock<IApplicationDbContext> CreateContextMock(
            List<SeguroConvenio>? convenios = null,
            List<ConvenioTasaFija>? tasasFijas = null,
            List<CuentaPorCobrar>? ars = null,
            List<CuentaServicios>? cuentas = null,
            List<PacienteAdmision>? pacientes = null,
            List<DetalleServicioCuenta>? detallesServicio = null,
            List<ReciboFactura>? recibos = null,
            List<DetallePago>? detallesPago = null,
            List<GarantiaItem>? garantias = null,
            List<CatalogoMetodoPago>? metodosPago = null,
            List<TasaCambio>? tasasCambio = null,
            List<ResponsableIngreso>? responsables = null)
        {
            var convSet = (convenios ?? new List<SeguroConvenio>()).BuildMockDbSet();
            var tasaFijaSet = (tasasFijas ?? new List<ConvenioTasaFija>()).BuildMockDbSet();
            var arSet = (ars ?? new List<CuentaPorCobrar>()).BuildMockDbSet();
            var ctaSet = (cuentas ?? new List<CuentaServicios>()).BuildMockDbSet();
            var pacSet = (pacientes ?? new List<PacienteAdmision>()).BuildMockDbSet();
            var detSet = (detallesServicio ?? new List<DetalleServicioCuenta>()).BuildMockDbSet();
            var recSet = (recibos ?? new List<ReciboFactura>()).BuildMockDbSet();
            var dpSet = (detallesPago ?? new List<DetallePago>()).BuildMockDbSet();
            var garSet = (garantias ?? new List<GarantiaItem>()).BuildMockDbSet();
            var metSet = (metodosPago ?? new List<CatalogoMetodoPago>()).BuildMockDbSet();
            var tcSet = (tasasCambio ?? new List<TasaCambio>()).BuildMockDbSet();
            var respSet = (responsables ?? new List<ResponsableIngreso>()).BuildMockDbSet();

            var mock = new Mock<IApplicationDbContext>();
            mock.Setup(c => c.SegurosConvenios).Returns(convSet.Object);
            mock.Setup(c => c.ConveniosTasasFijas).Returns(tasaFijaSet.Object);
            mock.Setup(c => c.CuentasPorCobrar).Returns(arSet.Object);
            mock.Setup(c => c.CuentasServicios).Returns(ctaSet.Object);
            mock.Setup(c => c.PacientesAdmision).Returns(pacSet.Object);
            mock.Setup(c => c.DetallesServicioCuenta).Returns(detSet.Object);
            mock.Setup(c => c.RecibosFactura).Returns(recSet.Object);
            mock.Setup(c => c.DetallesPago).Returns(dpSet.Object);
            mock.Setup(c => c.GarantiasItems).Returns(garSet.Object);
            mock.Setup(c => c.CatalogoMetodosPago).Returns(metSet.Object);
            mock.Setup(c => c.TasaCambio).Returns(tcSet.Object);
            mock.Setup(c => c.ResponsablesIngreso).Returns(respSet.Object);
            mock.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
            return mock;
        }

        [Fact]
        public async Task SaveBatch_Should_RotateVigencias_And_OnlyLinkAccountsWithoutHistoricalRate()
        {
            // ARRANGE
            var convA = CreateConvenio(10, "SEGUROS CARACAS");
            var convB = CreateConvenio(20, "MAPFRE");

            var vigenciaHistoricaA = new ConvenioTasaFija(10, 500m);
            var tasas = new List<ConvenioTasaFija> { vigenciaHistoricaA };

            var pac1 = new PacienteAdmision("V-11111111", "ANA LOPEZ", "04141111111");
            var pac2 = new PacienteAdmision("V-22222222", "LUIS DIAZ", "04142222222");
            var ctaHistorica = new CuentaServicios(pac1.Id, "Hospitalizacion", convenioId: 10);
            var ctaSinTasa = new CuentaServicios(pac2.Id, "Emergencia", convenioId: 20);

            var arHistorica = new CuentaPorCobrar(ctaHistorica.Id, pac1.Id, 200m, 0m, vigenciaHistoricaA.Id);
            var arSinTasa = new CuentaPorCobrar(ctaSinTasa.Id, pac2.Id, 300m, 0m, null);

            var mockContext = CreateContextMock(
                convenios: new List<SeguroConvenio> { convA, convB },
                tasasFijas: tasas,
                ars: new List<CuentaPorCobrar> { arHistorica, arSinTasa },
                cuentas: new List<CuentaServicios> { ctaHistorica, ctaSinTasa });

            var addedRates = new List<ConvenioTasaFija>();
            mockContext.Setup(c => c.ConveniosTasasFijas.AddAsync(It.IsAny<ConvenioTasaFija>(), It.IsAny<CancellationToken>()))
                .Callback<ConvenioTasaFija, CancellationToken>((entity, _) => addedRates.Add(entity));

            var handler = new SaveConveniosTasaFijaBatchCommandHandler(mockContext.Object);

            // ACT
            var count = await handler.Handle(new SaveConveniosTasaFijaBatchCommand
            {
                UsuarioConfiguroId = Guid.NewGuid(),
                Items = new List<ConvenioTasaFijaBatchItemDto>
                {
                    new() { ConvenioId = 10, TasaFijaBs = 620m },
                    new() { ConvenioId = 20, TasaFijaBs = 580m }
                }
            }, CancellationToken.None);

            // ASSERT
            Assert.Equal(2, count);
            Assert.False(vigenciaHistoricaA.Vigente);
            Assert.NotNull(vigenciaHistoricaA.FechaFinVigencia);
            Assert.Equal(vigenciaHistoricaA.Id, arHistorica.ConvenioTasaFijaId); // Inmutabilidad de cuentas ya emitidas
            Assert.Equal(2, addedRates.Count);

            var nuevaB = addedRates.Single(x => x.ConvenioId == 20);
            Assert.Equal(nuevaB.Id, arSinTasa.ConvenioTasaFijaId); // Se vincula cuenta abierta sin tasa previa
        }

        [Fact]
        public async Task GetPendingAR_Should_StrictlySeparateStandardAndFixedRate_WithImmutableBsProjection()
        {
            // ARRANGE
            var convFijo = CreateConvenio(31, "QUALITAS TASA FIJA");
            var convNormal = CreateConvenio(32, "VUMI ESTANDAR");

            var tasaFija31 = new ConvenioTasaFija(31, 450m);

            var pacFijo = new PacienteAdmision("V-31313131", "CARLOS RIVAS", "04143131313");
            var pacNormal = new PacienteAdmision("V-32323232", "ELENA GOMEZ", "04143232323");

            var ctaFijo = new CuentaServicios(pacFijo.Id, "Hospitalizacion", convenioId: 31);
            var ctaNormal = new CuentaServicios(pacNormal.Id, "Emergencia", convenioId: 32);

            var arFijo = new CuentaPorCobrar(ctaFijo.Id, pacFijo.Id, 100m, 20m, tasaFija31.Id);
            var arNormal = new CuentaPorCobrar(ctaNormal.Id, pacNormal.Id, 250m, 0m, null);

            var mockContext = CreateContextMock(
                convenios: new List<SeguroConvenio> { convFijo, convNormal },
                tasasFijas: new List<ConvenioTasaFija> { tasaFija31 },
                ars: new List<CuentaPorCobrar> { arFijo, arNormal },
                cuentas: new List<CuentaServicios> { ctaFijo, ctaNormal },
                pacientes: new List<PacienteAdmision> { pacFijo, pacNormal },
                tasasCambio: new List<TasaCambio> { new TasaCambio(999m) }); // Tasa diaria distinta no debe afectar tasa fija

            var handler = new GetPendingARQueryHandler(mockContext.Object);

            // ACT
            var standardResults = await handler.Handle(new GetPendingARQuery { SoloTasaFija = false }, CancellationToken.None);
            var fixedResults = await handler.Handle(new GetPendingARQuery { SoloTasaFija = true }, CancellationToken.None);

            // ASSERT
            var std = Assert.Single(standardResults);
            Assert.Equal(arNormal.Id, std.Id);
            Assert.False(std.EsTasaFija);
            Assert.Null(std.TasaFijaBs);

            var fx = Assert.Single(fixedResults);
            Assert.Equal(arFijo.Id, fx.Id);
            Assert.True(fx.EsTasaFija);
            Assert.Equal(450m, fx.TasaFijaBs);
            Assert.Equal(100m, fx.MontoTotal);
            Assert.Equal(45000m, fx.MontoTotalBs);
            Assert.Equal(9000m, fx.MontoAbonadoBs);
            Assert.Equal(36000m, fx.SaldoPendienteBs);
        }

        [Fact]
        public async Task SettleAR_Should_UseFixedRateForBolivaresPayment_IgnoringDailyRate()
        {
            // ARRANGE
            var tasaFija = new ConvenioTasaFija(40, 500m);
            var pac = new PacienteAdmision("V-40404040", "SOFIA MARQUEZ", "04144040404");
            var cta = new CuentaServicios(pac.Id, "Emergencia", convenioId: 40);
            var ar = new CuentaPorCobrar(cta.Id, pac.Id, 100m, 0m, tasaFija.Id);

            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.Cuenta))?.SetValue(ar, cta);
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.ConvenioTasaFija))?.SetValue(ar, tasaFija);

            var pagoMovil = new CatalogoMetodoPago("PAGO MOVIL BS", "Pago Móvil (Bs.)", grupoMoneda: 2);
            var mockContext = CreateContextMock(
                tasasFijas: new List<ConvenioTasaFija> { tasaFija },
                ars: new List<CuentaPorCobrar> { ar },
                cuentas: new List<CuentaServicios> { cta },
                pacientes: new List<PacienteAdmision> { pac },
                metodosPago: new List<CatalogoMetodoPago> { pagoMovil },
                tasasCambio: new List<TasaCambio> { new TasaCambio(900m) }); // Tasa diaria del día es 900, pero convenio pactó 500

            var detallesAgregados = new List<DetallePago>();
            mockContext.Setup(c => c.DetallesPago.Add(It.IsAny<DetallePago>()))
                .Callback<DetallePago>(d => detallesAgregados.Add(d));

            var mockNotify = new Mock<INotificationService>();
            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new SettleARCommandHandler(mockContext.Object, mockNotify.Object, mockUser.Object);

            // ACT: Paciente/convenio paga Bs. 50,000 exactos (100 USD * 500 Bs/$)
            var result = await handler.Handle(new SettleARCommand
            {
                ArId = ar.Id,
                Observaciones = "Liquidación Convenio Tasa Fija",
                Payments = new List<PaymentItem>
                {
                    new()
                    {
                        Method = "PAGO MOVIL BS",
                        Amount = 100m,
                        AmountMoneda = 50000m,
                        TasaAplicada = 900m, // incluso si viniera alterada, backend impone la tasa fija
                        Reference = "REF-FIJA-01"
                    }
                }
            }, CancellationToken.None);

            // ASSERT
            Assert.True(result);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(0m, ar.SaldoPendienteBase);
            Assert.Equal(100m, ar.MontoPagadoBase);

            var detalle = Assert.Single(detallesAgregados);
            Assert.Equal(500m, detalle.TasaCambioAplicada);
            Assert.Equal(100m, detalle.EquivalenteAbonadoBase);
            Assert.Equal(50000m, detalle.MontoAbonadoMoneda);
        }

        [Fact]
        public void GenerateFixedRateFinancialReport_Should_ProduceWorksheetWithFixedRateBsAndUsdColumns()
        {
            // ARRANGE
            var service = new ExcelService();
            var items = new List<FinancialReportItemDto>
            {
                new()
                {
                    FechaEmision = new DateTime(2026, 11, 25),
                    PacienteNombre = "PEDRO SUAREZ",
                    PacienteCedula = "V-55555555",
                    TipoCartera = "SEGURO / CONVENIO",
                    ConvenioNombre = "MERCANTIL FIJA",
                    TasaFijaBs = 520m,
                    MontoTotal = 150m,
                    MontoAbonado = 50m,
                    SaldoPendiente = 100m,
                    MontoTotalBs = 78000m,
                    MontoAbonadoBs = 26000m,
                    SaldoPendienteBs = 52000m,
                    Estado = "Parcial"
                }
            };

            // ACT
            var bytes = service.GenerateFixedRateFinancialReport(items, isAuditMode: false);

            // ASSERT
            using var stream = new MemoryStream(bytes);
            using var workbook = new XLWorkbook(stream);
            var ws = workbook.Worksheet("CxC Tasa Fija");

            Assert.Contains("TASA FIJA (BS/$)", ws.Cell(1, 6).GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("MONTO TOTAL (BS)", ws.Cell(1, 7).GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("SALDO PENDIENTE (BS)", ws.Cell(1, 9).GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("CANTIDAD ($ USD)", ws.Cell(1, 10).GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("POR COBRAR ($ USD)", ws.Cell(1, 12).GetString(), StringComparison.OrdinalIgnoreCase);

            Assert.Equal(520m, ws.Cell(2, 6).GetValue<decimal>());
            Assert.Equal(78000m, ws.Cell(2, 7).GetValue<decimal>());
            Assert.Equal(26000m, ws.Cell(2, 8).GetValue<decimal>());
            Assert.Equal(52000m, ws.Cell(2, 9).GetValue<decimal>());
            Assert.Equal(150m, ws.Cell(2, 10).GetValue<decimal>());
            Assert.Equal(50m, ws.Cell(2, 11).GetValue<decimal>());
            Assert.Equal(100m, ws.Cell(2, 12).GetValue<decimal>());

            Assert.Equal(78000m, ws.Cell(3, 7).GetValue<decimal>());
            Assert.Equal(52000m, ws.Cell(3, 9).GetValue<decimal>());
            Assert.Equal(150m, ws.Cell(3, 10).GetValue<decimal>());
            Assert.Equal(100m, ws.Cell(3, 12).GetValue<decimal>());
        }

        [Fact]
        public async Task PdvsaNuevasCuentas_DebenCongelarTasaBcvDelDiaAutomaticamente_SinMigrarHistoricasNiOtrosSeguros()
        {
            // ARRANGE
            var convPdvsa = CreateConvenio(77, "PDVSA");
            var convMercantil = CreateConvenio(78, "MERCANTIL SEGUROS");

            var tasasFijasList = new List<ConvenioTasaFija>();
            var arsList = new List<CuentaPorCobrar>();

            // Cuenta histórica previa de PDVSA en Estándar ($) (ConvenioTasaFijaId == null) que NO debe migrarse
            var pacViejo = new PacienteAdmision("27655085", "JULIO GONZALEZ HISTORICO", "04141234567");
            var ctaVieja = new CuentaServicios(pacViejo.Id, "Seguro", convenioId: 77);
            ctaVieja.Facturar();
            var arVieja = new CuentaPorCobrar(ctaVieja.Id, pacViejo.Id, 60m, 0m, convenioTasaFijaId: null);
            arsList.Add(arVieja);

            // Nueva cuenta Día 1 (BCV = 852.41 Bs/$) para PDVSA y otra para Mercantil
            var pacDia1 = new PacienteAdmision("27655086", "PACIENTE PDVSA DIA 1", "04141112233");
            var ctaDia1 = new CuentaServicios(pacDia1.Id, "Seguro", convenioId: 77);

            var pacMercantil = new PacienteAdmision("27655087", "PACIENTE MERCANTIL", "04149998877");
            var ctaMercantil = new CuentaServicios(pacMercantil.Id, "Seguro", convenioId: 78);

            // Nueva cuenta Día 2 (BCV sube a 910.25 Bs/$) para PDVSA
            var pacDia2 = new PacienteAdmision("27655088", "PACIENTE PDVSA DIA 2", "04143334455");
            var ctaDia2 = new CuentaServicios(pacDia2.Id, "Seguro", convenioId: 77);

            var tasasCambioList = new List<TasaCambio> { new TasaCambio(852.41m) };

            var mockContext = CreateContextMock(
                convenios: new List<SeguroConvenio> { convPdvsa, convMercantil },
                tasasFijas: tasasFijasList,
                ars: arsList,
                cuentas: new List<CuentaServicios> { ctaVieja, ctaDia1, ctaMercantil, ctaDia2 },
                pacientes: new List<PacienteAdmision> { pacViejo, pacDia1, pacMercantil, pacDia2 },
                tasasCambio: tasasCambioList);

            void RefreshTasasFijasDbSet()
            {
                var setMock = tasasFijasList.BuildMockDbSet();
                setMock.Setup(d => d.Add(It.IsAny<ConvenioTasaFija>()))
                    .Callback<ConvenioTasaFija>(entity =>
                    {
                        tasasFijasList.Add(entity);
                        RefreshTasasFijasDbSet();
                    });
                mockContext.Setup(x => x.ConveniosTasasFijas).Returns(setMock.Object);
            }
            RefreshTasasFijasDbSet();

            // ACT 1: Emitir cuenta PDVSA en Día 1 (BCV 852.41) y cuenta Mercantil
            var tfIdDia1 = await SistemaSatHospitalario.Core.Application.Common.Helpers.ConvenioTasaFijaHelper
                .ResolverIdVigenteAsync(mockContext.Object, 77, CancellationToken.None, tasaCambioDiaOverride: 852.41m);
            var tfIdMercantil = await SistemaSatHospitalario.Core.Application.Common.Helpers.ConvenioTasaFijaHelper
                .ResolverIdVigenteAsync(mockContext.Object, 78, CancellationToken.None, tasaCambioDiaOverride: 852.41m);

            Assert.NotNull(tfIdDia1);
            Assert.Null(tfIdMercantil); // Solo PDVSA se congela automáticamente

            var arDia1 = new CuentaPorCobrar(ctaDia1.Id, pacDia1.Id, 60m, 0m, tfIdDia1);
            var arMercantil = new CuentaPorCobrar(ctaMercantil.Id, pacMercantil.Id, 60m, 0m, tfIdMercantil);
            arsList.Add(arDia1);
            arsList.Add(arMercantil);

            // ACT 2: Al día siguiente cambia el BCV a 910.25 Bs/$; nueva orden de PDVSA congela 910.25 sin alterar Día 1
            var tfIdDia2 = await SistemaSatHospitalario.Core.Application.Common.Helpers.ConvenioTasaFijaHelper
                .ResolverIdVigenteAsync(mockContext.Object, 77, CancellationToken.None, tasaCambioDiaOverride: 910.25m);

            Assert.NotNull(tfIdDia2);
            Assert.NotEqual(tfIdDia1, tfIdDia2);
            var arDia2 = new CuentaPorCobrar(ctaDia2.Id, pacDia2.Id, 100m, 0m, tfIdDia2);
            arsList.Add(arDia2);

            mockContext.Setup(x => x.CuentasPorCobrar).Returns(arsList.BuildMockDbSet().Object);

            var queryHandler = new GetPendingARQueryHandler(mockContext.Object);
            var standardCxc = await queryHandler.Handle(new GetPendingARQuery { SoloTasaFija = false }, CancellationToken.None);
            var fixedRateCxc = await queryHandler.Handle(new GetPendingARQuery { SoloTasaFija = true }, CancellationToken.None);

            // ASSERT: En Estándar ($) quedan solo la cuenta histórica de PDVSA y Mercantil
            Assert.Equal(2, standardCxc.Count);
            Assert.Contains(standardCxc, x => x.Id == arVieja.Id && !x.EsTasaFija);
            Assert.Contains(standardCxc, x => x.Id == arMercantil.Id && !x.EsTasaFija);

            // ASSERT: En Tasa Fija (Bs.) aparecen las dos nuevas de PDVSA, cada una con la tasa BCV congelada de su día
            Assert.Equal(2, fixedRateCxc.Count);
            var resDia1 = Assert.Single(fixedRateCxc, x => x.Id == arDia1.Id);
            Assert.Equal(852.41m, resDia1.TasaFijaBs);
            Assert.Equal(Math.Round(60m * 852.41m, 2), resDia1.MontoTotalBs);

            var resDia2 = Assert.Single(fixedRateCxc, x => x.Id == arDia2.Id);
            Assert.Equal(910.25m, resDia2.TasaFijaBs);
            Assert.Equal(Math.Round(100m * 910.25m, 2), resDia2.MontoTotalBs);
        }
    }
}
