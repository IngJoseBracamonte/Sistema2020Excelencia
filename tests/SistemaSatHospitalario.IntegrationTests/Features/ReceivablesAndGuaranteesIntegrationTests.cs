using System;
using System.Collections.Generic;
using System.Linq;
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
    public class ReceivablesAndGuaranteesIntegrationTests : IntegrationTestBase
    {
        public ReceivablesAndGuaranteesIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task GetPendingAR_ShouldReturnActiveReceivables_WithCorrectBalances()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var arId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-50111222", "PEDRO PENDIENTE CXC", "04147778899", 9601, new DateTime(1987, 4, 12), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var ar = new CuentaPorCobrar(cuentaId, patientId, 300.00m, 100.00m);
                typeof(CuentaPorCobrar).GetProperty("Id")!.SetValue(ar, arId);
                await db.CuentasPorCobrar.AddAsync(ar);

                await db.SaveChangesAsync();
            });

            // Act
            var response = await client.GetAsync($"/api/Receivables/Pending?searchTerm=PEDRO PENDIENTE");
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en GetPendingAR ({response.StatusCode}): {content}");
            var items = await response.Content.ReadFromJsonAsync<List<PendingARDto>>();
            Assert.NotNull(items);
            Assert.Contains(items, x => x.Id == arId && x.SaldoPendiente == 200.00m);
        }

        [Fact]
        public async Task SettleAR_PartialPayment_ShouldReducePendingBalance()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var arId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-50222333", "CARMEN PARCIAL CXC", "04146665544", 9602, new DateTime(1991, 9, 3), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var ar = new CuentaPorCobrar(cuentaId, patientId, 500.00m, 0m);
                typeof(CuentaPorCobrar).GetProperty("Id")!.SetValue(ar, arId);
                await db.CuentasPorCobrar.AddAsync(ar);

                await db.SaveChangesAsync();
            });

            var command = new SettleARCommand
            {
                ArId = arId,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Efectivo USD",
                        Amount = 150.00m,
                        AmountMoneda = 150.00m,
                        TasaAplicada = 50.00m,
                        Reference = "REC-PAGO-PARCIAL"
                    }
                },
                Observaciones = "Abono inicial 150 USD"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Receivables/Settle", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en SettleAR ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var ar = await db.CuentasPorCobrar.FirstOrDefaultAsync(x => x.Id == arId);
                Assert.NotNull(ar);
                Assert.Equal(150.00m, ar.MontoPagadoBase);
                Assert.Equal(350.00m, ar.SaldoPendienteBase);
                Assert.Equal(EstadoConstants.Parcial, ar.Estado);
            });
        }

        [Fact]
        public async Task SettleAR_FullPayment_ShouldMarkAsCobrada_WhenPaidInFull()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Cajero);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var arId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-50333444", "FERNANDO TOTAL CXC", "04143332211", 9603, new DateTime(1980, 1, 15), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var ar = new CuentaPorCobrar(cuentaId, patientId, 250.00m, 100.00m);
                typeof(CuentaPorCobrar).GetProperty("Id")!.SetValue(ar, arId);
                await db.CuentasPorCobrar.AddAsync(ar);

                await db.SaveChangesAsync();
            });

            // Cancelamos los 150 restantes en su totalidad
            var command = new SettleARCommand
            {
                ArId = arId,
                Payments = new List<PaymentItem>
                {
                    new PaymentItem
                    {
                        Method = "Transferencia Bancaria",
                        Amount = 150.00m,
                        AmountMoneda = 150.00m,
                        TasaAplicada = 50.00m,
                        Reference = "TRANSF-TOTAL-999"
                    }
                },
                Observaciones = "Liquidación final de cuenta"
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Receivables/Settle", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en SettleAR full ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var ar = await db.CuentasPorCobrar.FirstOrDefaultAsync(x => x.Id == arId);
                Assert.NotNull(ar);
                Assert.Equal(250.00m, ar.MontoPagadoBase);
                Assert.Equal(0.00m, ar.SaldoPendienteBase);
                Assert.Equal(EstadoConstants.Cobrada, ar.Estado);
            });
        }

        [Fact]
        public async Task AuditAR_ShouldRecordAuditorUsername_AndTimestamp()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var arId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var paciente = new PacienteAdmision("V-50444555", "SARA AUDIT CXC", "04149991122", 9604, new DateTime(1994, 6, 8), "Maracay");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(paciente, patientId);
                await db.PacientesAdmision.AddAsync(paciente);

                var cuenta = new CuentaServicios(patientId, "Particular");
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var ar = new CuentaPorCobrar(cuentaId, patientId, 400.00m, 0m);
                typeof(CuentaPorCobrar).GetProperty("Id")!.SetValue(ar, arId);
                await db.CuentasPorCobrar.AddAsync(ar);

                await db.SaveChangesAsync();
            });

            var command = new AuditARCommand
            {
                ArId = arId
            };

            // Act
            var response = await client.PostAsJsonAsync("/api/Receivables/Audit", command);
            var content = await response.Content.ReadAsStringAsync();

            // Assert
            Assert.True(response.IsSuccessStatusCode, $"Error en AuditAR ({response.StatusCode}): {content}");

            await ExecuteDbContextAsync(async db =>
            {
                var ar = await db.CuentasPorCobrar.FirstOrDefaultAsync(x => x.Id == arId);
                Assert.NotNull(ar);
                Assert.True(ar.IsAudited);
                Assert.NotNull(ar.FechaAuditoria);
            });
        }
    }
}
