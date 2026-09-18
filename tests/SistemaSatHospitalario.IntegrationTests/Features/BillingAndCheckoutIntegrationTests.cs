using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SistemaSatHospitalario.Core.Application.Commands.Admision;
using SistemaSatHospitalario.Core.Application.DTOs.Admision;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.IntegrationTests.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.IntegrationTests.Features
{
    public class BillingAndCheckoutIntegrationTests : IntegrationTestBase
    {
        public BillingAndCheckoutIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task SincronizarCarrito_ShouldUpdateCartAndReturnTotals_WhenPayloadIsValid()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var service1Id = Guid.NewGuid();
            var service2Id = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40111222", "PATRICIA TEST CARRITO", "04140001122", 9501, new DateTime(1992, 5, 14), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var s1 = new ServicioClinico("LAB-HEMATO", "HEMATOLOGIA COMPLETA", 15.00m, "LABORATORIO");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s1, service1Id);
                s1.Activo = true;
                await db.ServiciosClinicos.AddAsync(s1);

                var s2 = new ServicioClinico("RX-TORAX", "RADIOGRAFIA DE TORAX", 25.00m, "IMAGENOLOGIA");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s2, service2Id);
                s2.Activo = true;
                await db.ServiciosClinicos.AddAsync(s2);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var command = new SyncCarritoCommand
            {
                PacienteId = patientId,
                CuentaId = cuentaId,
                TipoIngreso = "Particular",
                Items = new List<ServicioCarritoDto>
                {
                    new ServicioCarritoDto
                    {
                        ServicioId = service1Id.ToString(),
                        Descripcion = "HEMATOLOGIA COMPLETA",
                        Precio = 15.00m,
                        Cantidad = 1,
                        TipoServicio = "LABORATORIO"
                    },
                    new ServicioCarritoDto
                    {
                        ServicioId = service2Id.ToString(),
                        Descripcion = "RADIOGRAFIA DE TORAX",
                        Precio = 25.00m,
                        Cantidad = 2,
                        TipoServicio = "IMAGENOLOGIA"
                    }
                }
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/Billing/SincronizarCarrito")
            {
                Content = JsonContent.Create(command)
            };
            request.Headers.Add("X-Idempotency-Key", Guid.NewGuid().ToString());

            // Act
            var response = await client.SendAsync(request);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en SincronizarCarrito ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var cuentaActualizada = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuentaActualizada);
                Assert.Equal(2, cuentaActualizada.Detalles.Count);
                // 15 + (25 * 2) = 65.00 USD
                Assert.Equal(65.00m, cuentaActualizada.CalcularTotal());
            });
        }

        [Fact]
        public async Task SincronizarCarrito_WithoutIdempotencyKey_ShouldReturnBadRequest()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var command = new SyncCarritoCommand
            {
                PacienteId = Guid.NewGuid(),
                TipoIngreso = "Particular",
                Items = new List<ServicioCarritoDto>()
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "/api/Billing/SincronizarCarrito")
            {
                Content = JsonContent.Create(command)
            };
            // No agregamos header X-Idempotency-Key

            // Act
            var response = await client.SendAsync(request);

            // Assert
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        [Fact]
        public async Task CerrarCuenta_ShouldTransitionToFacturada_AndGenerateRecibo_WhenPaidInFull()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40222333", "ALBERTO CAJERO PAGO", "04141112233", 9502, new DateTime(1988, 8, 20), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var s = new ServicioClinico("CONS-PAGO", "CONSULTA GENERAL", 50.00m, "CONSULTA");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s, serviceId);
                s.Activo = true;
                await db.ServiciosClinicos.AddAsync(s);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.AgregarServicio(serviceId, "CONSULTA GENERAL", 50.00m, 0m, 1, "CONSULTA", null);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var closeCommand = new CloseAccountCommand
            {
                CuentaId = cuentaId,
                TasaCambio = 50.00m,
                Pagos = new List<DetallePagoDto>
                {
                    new DetallePagoDto
                    {
                        MetodoPago = "Efectivo USD",
                        ReferenciaBancaria = "EFECTIVO-001",
                        MontoAbonadoMoneda = 50.00m,
                        EquivalenteAbonadoBase = 50.00m,
                        TasaCambioAplicada = 50.00m
                    }
                },
                MantenerCuentaAbierta = false,
                CerrarConSaldoPendiente = false,
                UsuarioId = "admin_user",
                UsuarioCajero = "admin_cajero"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Billing/CloseAccount", closeCommand);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CloseAccount ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("reciboId", out var reciboProp));
            Assert.NotNull(reciboProp.GetString());

            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cuenta);
                Assert.Equal(EstadoCuentaConstants.FacturadaId, cuenta.EstadoId);
            });
        }

        [Fact]
        public async Task CerrarCuenta_WithUnpaidBalance_ShouldGenerateCuentaPorCobrar()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40333444", "LUIS CREDITO PENDIENTE", "04142223344", 9503, new DateTime(1985, 3, 15), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var s = new ServicioClinico("CIR-PARCIAL", "PROCEDIMIENTO MENOR", 200.00m, "PROCEDIMIENTO");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s, serviceId);
                s.Activo = true;
                await db.ServiciosClinicos.AddAsync(s);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.AgregarServicio(serviceId, "PROCEDIMIENTO MENOR", 200.00m, 0m, 1, "PROCEDIMIENTO", null);
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Solo abonamos 50 USD de 200 USD y marcamos CerrarConSaldoPendiente = true
            var closeCommand = new CloseAccountCommand
            {
                CuentaId = cuentaId,
                TasaCambio = 50.00m,
                Pagos = new List<DetallePagoDto>
                {
                    new DetallePagoDto
                    {
                        MetodoPago = "Efectivo USD",
                        ReferenciaBancaria = "ABONO-001",
                        MontoAbonadoMoneda = 50.00m,
                        EquivalenteAbonadoBase = 50.00m,
                        TasaCambioAplicada = 50.00m
                    }
                },
                MantenerCuentaAbierta = false,
                CerrarConSaldoPendiente = true,
                UsuarioId = "cajero_user",
                UsuarioCajero = "cajero_user"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Billing/CloseAccount", closeCommand);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en CloseAccount con saldo pendiente ({response.StatusCode}): {content}");
            var json = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(json.TryGetProperty("cuentaPorCobrarId", out var cxcProp));
            Assert.NotNull(cxcProp.GetString());

            await ExecuteDbContextAsync(async db =>
            {
                var cxc = await db.CuentasPorCobrar.FirstOrDefaultAsync(c => c.CuentaServicioId == cuentaId);
                Assert.NotNull(cxc);
                Assert.Equal(150.00m, cxc.SaldoPendienteBase);
            });
        }

        [Fact]
        public async Task RevertirCheckOut_ShouldReopenAccount_WhenAuthorizedByPrivilegedUser()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40444555", "ANA REVERSION TEST", "04143334455", 9504, new DateTime(1993, 11, 25), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.Facturar(); // Cambiar estado a Facturada
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var command = new RevertirCheckOutCommand(cuentaId, "admin_user");

            // Act
            var response = await client.PostAsJsonAsync("/api/Billing/revertir-checkout", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en revertir-checkout ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios.FirstOrDefaultAsync(c => c.Id == cuentaId);
                Assert.NotNull(cuenta);
                Assert.Equal(EstadoCuentaConstants.AbiertaId, cuenta.EstadoId);
            });
        }

        [Fact]
        public async Task RemoveServicio_ShouldRemoveItemAndDeductFromTotal_WhenAccountIsOpen()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            Guid detalleId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40555666", "ROBERTO REMOVE TEST", "04144445566", 9505, new DateTime(1996, 7, 18), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var s = new ServicioClinico("SRV-DEL", "SERVICIO A REMOVER", 75.00m, "GENERAL");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s, serviceId);
                s.Activo = true;
                await db.ServiciosClinicos.AddAsync(s);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                var det = cuenta.AgregarServicio(serviceId, "SERVICIO A REMOVER", 75.00m, 0m, 1, "GENERAL", null);
                detalleId = det.Id;
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.DeleteAsync($"/api/Billing/RemoveServicio?cuentaId={cuentaId}&detalleId={detalleId}");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en RemoveServicio ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var cuenta = await db.CuentasServicios
                    .Include(c => c.Detalles)
                    .FirstOrDefaultAsync(c => c.Id == cuentaId);

                Assert.NotNull(cuenta);
                Assert.Empty(cuenta.Detalles);
                Assert.Equal(0.00m, cuenta.CalcularTotal());
            });
        }

        [Fact]
        public async Task ActualizarCortesiaDetalle_ShouldMarkServiceAsCourtesy_AndZeroOutCost()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var serviceId = Guid.NewGuid();
            Guid detalleId = Guid.Empty;

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-40666777", "GLORIA CORTESIA TEST", "04145556677", 9506, new DateTime(1982, 12, 10), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var s = new ServicioClinico("SRV-CORTESIA", "ECOGRAFIA CORTESIA", 45.00m, "ECOGRAFIA");
                typeof(ServicioClinico).GetProperty("Id")!.SetValue(s, serviceId);
                s.Activo = true;
                await db.ServiciosClinicos.AddAsync(s);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                var det = cuenta.AgregarServicio(serviceId, "ECOGRAFIA CORTESIA", 45.00m, 0m, 1, "ECOGRAFIA", null);
                detalleId = det.Id;
                await db.CuentasServicios.AddAsync(cuenta);

                await db.SaveChangesAsync();
            });

            var command = new ActualizarCortesiaDetalleCommand(detalleId, true, "admin_user");

            // Act
            var response = await client.PostAsJsonAsync("/api/Billing/actualizar-cortesia-detalle", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en actualizar-cortesia-detalle ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var det = await db.DetallesServicioCuenta.FirstOrDefaultAsync(d => d.Id == detalleId);
                Assert.NotNull(det);
                Assert.True(det.IncluidoEnTarifaBase);
                Assert.Equal(0.00m, det.Precio);
            });
        }
    }
}
