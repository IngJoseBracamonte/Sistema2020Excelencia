using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.WebAPI.Infrastructure.Security;

namespace SistemaSatHospitalario.UnitTests
{
    public class IdempotencyAndSettleTests
    {
        private static ActionExecutingContext BuildActionContext(string path, string? idempotencyKey)
        {
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Path = path;
            if (idempotencyKey != null)
            {
                httpContext.Request.Headers["X-Idempotency-Key"] = idempotencyKey;
            }

            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            return new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?>(),
                controller: new object());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task IdempotentAttribute_ShouldReturnBadRequest_WhenHeaderMissingOrWhitespace(string? headerValue)
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();
            var ctx = BuildActionContext("/api/Receivables/Settle", headerValue);
            bool invoked = false;

            await filter.OnActionExecutionAsync(ctx, () =>
            {
                invoked = true;
                return Task.FromResult(new ActionExecutedContext(ctx, new List<IFilterMetadata>(), new object()));
            });

            Assert.False(invoked);
            Assert.IsType<BadRequestObjectResult>(ctx.Result);
        }

        [Fact]
        public async Task IdempotentAttribute_ShouldBlockDuplicateOnSamePath_AndAllowDifferentPath()
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();
            var key = Guid.NewGuid().ToString();

            var firstCtx = BuildActionContext("/api/Receivables/Settle", key);
            await filter.OnActionExecutionAsync(firstCtx, () =>
            {
                var executed = new ActionExecutedContext(firstCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { Success = true })
                };
                return Task.FromResult(executed);
            });
            Assert.Null(firstCtx.Result);

            var duplicateCtx = BuildActionContext("/api/Receivables/Settle", key);
            await filter.OnActionExecutionAsync(duplicateCtx, () =>
                Task.FromResult(new ActionExecutedContext(duplicateCtx, new List<IFilterMetadata>(), new object())));
            Assert.IsType<ConflictObjectResult>(duplicateCtx.Result);

            var otherPathCtx = BuildActionContext("/api/CuentasPorPagar/registrar-pago", key);
            bool otherPathExecuted = false;
            await filter.OnActionExecutionAsync(otherPathCtx, () =>
            {
                otherPathExecuted = true;
                return Task.FromResult(new ActionExecutedContext(otherPathCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkResult()
                });
            });
            Assert.True(otherPathExecuted);
            Assert.Null(otherPathCtx.Result);
        }

        [Fact]
        public async Task IdempotentAttribute_ShouldEvictKey_WhenActionFailsWithErrorResultOrException()
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();
            var key = Guid.NewGuid().ToString();

            // 1. Falla con BadRequestObjectResult (ej. validación en controlador)
            var badReqCtx = BuildActionContext("/api/CuentasPorPagar/registrar-pago", key);
            await filter.OnActionExecutionAsync(badReqCtx, () =>
                Task.FromResult(new ActionExecutedContext(badReqCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new BadRequestObjectResult(new { message = "Saldo insuficiente" })
                }));

            // 2. Falla con excepción capturada en ActionExecutedContext.Exception (estándar MVC)
            var exceptionCtx = BuildActionContext("/api/CuentasPorPagar/registrar-pago", key);
            await filter.OnActionExecutionAsync(exceptionCtx, () =>
                Task.FromResult(new ActionExecutedContext(exceptionCtx, new List<IFilterMetadata>(), new object())
                {
                    Exception = new InvalidOperationException("Error transitorio")
                }));

            // 3. Reintento legítimo con la misma llave ahora debe ejecutarse con éxito
            var retryCtx = BuildActionContext("/api/CuentasPorPagar/registrar-pago", key);
            bool retrySucceeded = false;
            await filter.OnActionExecutionAsync(retryCtx, () =>
            {
                retrySucceeded = true;
                return Task.FromResult(new ActionExecutedContext(retryCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { ok = true })
                });
            });

            Assert.True(retrySucceeded);
            Assert.Null(retryCtx.Result);
        }

        [Fact]
        public async Task SettleAR_ShouldIgnoreAnnulledPayments_WhenLiquidatingRemainingBalance()
        {
            var userId = Guid.NewGuid();
            var pac = new PacienteAdmision("V-50505050", "ANGEL OVIEDO", "04145050505");
            var cta = new CuentaServicios(pac.Id, "Particular");
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cta, pac);

            var servicio = new DetalleServicioCuenta(
                cta.Id,
                Guid.NewGuid(),
                "Cirugía Ambulatoria",
                new ServicioItemPrecios(540m, 0m, 1m));

            var recibo = new ReciboFactura(
                cta.Id,
                pac.Id,
                null,
                new ReciboFacturaMontos(926.36m, 540m, 0m),
                EstadoConstants.Borrador,
                "241126-01");

            var efectivoUsd = new CatalogoMetodoPago("EFECTIVO DOLAR", "Efectivo Dólar ($)", grupoMoneda: 1);
            recibo.AgregarDetallePago("EFECTIVO DOLAR", efectivoUsd.Id, "S/R", 150m, 150m, 1m, userId);
            recibo.AgregarDetallePago("EFECTIVO DOLAR", efectivoUsd.Id, "S/R", 240m, 240m, 1m, userId);
            recibo.AgregarDetallePago("EFECTIVO DOLAR", efectivoUsd.Id, "S/R", 40m, 40m, 1m, userId);
            recibo.AgregarDetallePago("EFECTIVO DOLAR", efectivoUsd.Id, "DUP-110", 110m, 110m, 1m, userId);

            var detallesPagoList = new List<DetallePago>(recibo.DetallesPago);
            detallesPagoList[3].Anular(userId, "Pago duplicado anulado");

            // Cuenta quedó con $430 pagados y $110 pendientes tras la anulación
            var ar = new CuentaPorCobrar(cta.Id, pac.Id, 540m, 430m);
            typeof(CuentaPorCobrar).GetProperty(nameof(CuentaPorCobrar.Cuenta))?.SetValue(ar, cta);

            var puntoBs = new CatalogoMetodoPago("PUNTO", "Punto de Venta Bs", grupoMoneda: 2);
            var tasaHoy = new TasaCambio(926.36m);

            var mockContext = new Mock<IApplicationDbContext>();
            var arsDb = new List<CuentaPorCobrar> { ar }.BuildMockDbSet();
            var cuentasDb = new List<CuentaServicios> { cta }.BuildMockDbSet();
            var detallesServicioDb = new List<DetalleServicioCuenta> { servicio }.BuildMockDbSet();
            var recibosDb = new List<ReciboFactura> { recibo }.BuildMockDbSet();
            var detallesPagoDb = detallesPagoList.BuildMockDbSet();
            detallesPagoDb.Setup(d => d.Add(It.IsAny<DetallePago>()))
                .Callback<DetallePago>(dp => detallesPagoList.Add(dp));
            var metodosDb = new List<CatalogoMetodoPago> { puntoBs }.BuildMockDbSet();
            var tasasDb = new List<TasaCambio> { tasaHoy }.BuildMockDbSet();

            mockContext.Setup(c => c.CuentasPorCobrar).Returns(arsDb.Object);
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasDb.Object);
            mockContext.Setup(c => c.DetallesServicioCuenta).Returns(detallesServicioDb.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosDb.Object);
            mockContext.Setup(c => c.DetallesPago).Returns(detallesPagoDb.Object);
            mockContext.Setup(c => c.CatalogoMetodosPago).Returns(metodosDb.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasasDb.Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var mockNotify = new Mock<INotificationService>();
            var mockUser = new Mock<ICurrentUserService>();
            mockUser.Setup(u => u.UserId).Returns(Guid.NewGuid());

            var handler = new SettleARCommandHandler(mockContext.Object, mockNotify.Object, mockUser.Object);

            var ok = await handler.Handle(new SettleARCommand
            {
                ArId = ar.Id,
                Observaciones = "Liquidación saldo tras anulación",
                Payments = new List<PaymentItem>
                {
                    new()
                    {
                        Method = "PUNTO",
                        Amount = 110m,
                        AmountMoneda = 101899.60m,
                        TasaAplicada = 926.36m,
                        Reference = "N/A"
                    }
                }
            }, CancellationToken.None);

            Assert.True(ok);
            Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            Assert.Equal(0m, ar.SaldoPendienteBase);
            Assert.Equal(540m, ar.MontoPagadoBase);
            Assert.Equal(5, detallesPagoList.Count);
        }

        [Fact]
        public async Task IdempotentAttribute_ShouldAcceptBodyIdempotencyKey_WhenProxyStripsHeaders()
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();
            var key = Guid.NewGuid().ToString();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Path = "/api/Receivables/Settle";
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            var command = new SettleARCommand
            {
                ArId = Guid.NewGuid(),
                IdempotencyKey = key
            };

            var firstCtx = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?> { ["command"] = command },
                controller: new object());

            bool invoked = false;
            await filter.OnActionExecutionAsync(firstCtx, () =>
            {
                invoked = true;
                return Task.FromResult(new ActionExecutedContext(firstCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { Success = true })
                });
            });

            Assert.True(invoked);
            Assert.Null(firstCtx.Result);

            var duplicateCtx = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?> { ["command"] = command },
                controller: new object());

            await filter.OnActionExecutionAsync(duplicateCtx, () =>
                Task.FromResult(new ActionExecutedContext(duplicateCtx, new List<IFilterMetadata>(), new object())));

            Assert.IsType<ConflictObjectResult>(duplicateCtx.Result);
        }

        [Fact]
        public async Task IdempotentAttribute_ShouldAcceptQueryIdempotencyKey_AndOtherCommandDtos()
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();
            var queryKey = Guid.NewGuid().ToString();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Path = "/api/CuentasPorPagar/registrar-pago";
            httpContext.Request.QueryString = new QueryString($"?idempotencyKey={queryKey}");
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

            var firstCtx = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?>(),
                controller: new object());

            bool queryInvoked = false;
            await filter.OnActionExecutionAsync(firstCtx, () =>
            {
                queryInvoked = true;
                return Task.FromResult(new ActionExecutedContext(firstCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { ok = true })
                });
            });

            Assert.True(queryInvoked);
            Assert.Null(firstCtx.Result);

            var dtoKey = Guid.NewGuid().ToString();
            var bodyHttpContext = new DefaultHttpContext();
            bodyHttpContext.Request.Path = "/api/CuentasPorPagar/registrar-pago";
            var bodyActionContext = new ActionContext(bodyHttpContext, new RouteData(), new ActionDescriptor());
            var cxpRequest = new SistemaSatHospitalario.Core.Application.DTOs.Inventario.RegistrarPagoProveedorRequest
            {
                OrdenCompraId = Guid.NewGuid(),
                MontoAbonadoUSD = 200m,
                TasaCambio = 920m,
                IdempotencyKey = dtoKey
            };

            var dtoCtx = new ActionExecutingContext(
                bodyActionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?> { ["request"] = cxpRequest },
                controller: new object());

            bool dtoInvoked = false;
            await filter.OnActionExecutionAsync(dtoCtx, () =>
            {
                dtoInvoked = true;
                return Task.FromResult(new ActionExecutedContext(dtoCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { ok = true })
                });
            });

            Assert.True(dtoInvoked);
            Assert.Null(dtoCtx.Result);
        }

        [Fact]
        public async Task IdempotentAttribute_ShouldApplyDeterministicSha256Fallback_WhenLegacyCachedTabSendsBoundCommandWithoutHeaders()
        {
            IdempotentAttribute.ClearCacheForTesting();
            var filter = new IdempotentAttribute();

            var httpContext = new DefaultHttpContext();
            httpContext.Request.Path = "/api/Receivables/Settle";
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());

            var command = new SettleARCommand
            {
                ArId = Guid.NewGuid(),
                Observaciones = "Liquidación desde pestaña en http://192.168.0.2/cxc",
                Payments = new List<PaymentItem>
                {
                    new() { Method = "EFECTIVO DOLAR", Amount = 2000m, AmountMoneda = 2000m, TasaAplicada = 1m, Reference = "TRANS 1" }
                }
            };

            var firstCtx = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?> { ["command"] = command },
                controller: new object());

            bool firstExecuted = false;
            await filter.OnActionExecutionAsync(firstCtx, () =>
            {
                firstExecuted = true;
                return Task.FromResult(new ActionExecutedContext(firstCtx, new List<IFilterMetadata>(), new object())
                {
                    Result = new OkObjectResult(new { Success = true })
                });
            });

            Assert.True(firstExecuted);
            Assert.Null(firstCtx.Result);

            // Un segundo clic idéntico dentro de la ventana de 30s es rechazado con 409 Conflict
            var doubleClickCtx = new ActionExecutingContext(
                actionContext,
                new List<IFilterMetadata>(),
                new Dictionary<string, object?> { ["command"] = command },
                controller: new object());

            await filter.OnActionExecutionAsync(doubleClickCtx, () =>
                Task.FromResult(new ActionExecutedContext(doubleClickCtx, new List<IFilterMetadata>(), new object())));

            Assert.IsType<ConflictObjectResult>(doubleClickCtx.Result);
        }
    }
}
