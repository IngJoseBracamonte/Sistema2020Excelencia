using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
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
    public class InsuranceBillingAndSettingsIntegrationTests : IntegrationTestBase
    {
        public InsuranceBillingAndSettingsIntegrationTests(CustomWebApplicationFactory<Program> factory) : base(factory)
        {
        }

        [Fact]
        public async Task Convenios_CRUD_ShouldManageCorporateInsuranceAgreements()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var uniqueName = $"SEGUROS MERCANTIL {Guid.NewGuid():N}"[..25].ToUpper();

            // Act 1: Crear convenio
            var createCmd = new CreateConvenioCommand
            {
                Nombre = uniqueName,
                Rtn = "J-12345678-9",
                Direccion = "Torre Mercantil Caracas",
                Telefono = "02125031111",
                Email = "corporativo@mercantilseguros.com"
            };
            var createRes = await client.PostAsJsonAsync("/api/Convenios", createCmd);
            var createContent = await createRes.Content.ReadAsStringAsync();
            Assert.True(createRes.IsSuccessStatusCode, $"Error en create Convenio ({createRes.StatusCode}): {createContent}");
            var convenioId = await createRes.Content.ReadFromJsonAsync<int>();
            Assert.True(convenioId > 0);

            // Act 2: Listar convenios
            var listRes = await client.GetAsync("/api/Convenios");
            listRes.EnsureSuccessStatusCode();
            var list = await listRes.Content.ReadFromJsonAsync<List<SeguroConvenioDto>>();
            Assert.NotNull(list);
            Assert.Contains(list, c => c.Id == convenioId && c.Nombre == uniqueName);

            // Act 3: Consultar precios por convenio
            var preciosRes = await client.GetAsync($"/api/Convenios/{convenioId}/precios");
            preciosRes.EnsureSuccessStatusCode();

            // Act 4: Actualizar convenio
            var updateCmd = new UpdateConvenioCommand
            {
                Id = convenioId,
                Nombre = $"{uniqueName} MOD",
                Rtn = "J-12345678-9",
                Direccion = "Torre Mercantil Caracas Piso 12",
                Telefono = "02125032222",
                Email = "contacto@mercantilseguros.com",
                Activo = true
            };
            var putRes = await client.PutAsJsonAsync("/api/Convenios", updateCmd);
            Assert.True(putRes.IsSuccessStatusCode);

            // Act 5: Eliminar / Desactivar convenio
            var delRes = await client.DeleteAsync($"/api/Convenios/{convenioId}");
            Assert.True(delRes.IsSuccessStatusCode);
        }

        [Fact]
        public async Task GlobalSettings_ConfigAndTasa_ShouldManageExchangeRateAndSystemParameters()
        {
            // Arrange
            var anonClient = Factory.CreateClient();
            var adminClient = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);

            // Act 1: Consultar tasa anónimamente
            var getTasaRes = await anonClient.GetAsync("/api/global-settings/tasa");
            getTasaRes.EnsureSuccessStatusCode();
            var tasaJson = await getTasaRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(tasaJson.TryGetProperty("monto", out var montoElem));
            Assert.True(montoElem.GetDecimal() > 0);

            // Act 2: Actualizar tasa como Administrador
            var updateTasaCmd = new UpdateTasaCambioCommand { Monto = 68.75m };
            var postTasaRes = await adminClient.PostAsJsonAsync("/api/global-settings/tasa", updateTasaCmd);
            var postTasaContent = await postTasaRes.Content.ReadAsStringAsync();
            Assert.True(postTasaRes.IsSuccessStatusCode, $"Error en update tasa ({postTasaRes.StatusCode}): {postTasaContent}");

            // Act 3: Verificar que la nueva tasa se refleja públicamente
            var checkTasaRes = await anonClient.GetAsync("/api/global-settings/tasa");
            checkTasaRes.EnsureSuccessStatusCode();
            var updatedTasaJson = await checkTasaRes.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(68.75m, updatedTasaJson.GetProperty("monto").GetDecimal());

            // Act 4: Consultar configuración global
            var configRes = await adminClient.GetAsync("/api/global-settings/config");
            configRes.EnsureSuccessStatusCode();
        }

        [Fact]
        public async Task ReciboFactura_FiscalEmission_And_PdfGeneration()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var reciboId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE RECIBO FISCAL", "04149991122", 8850, new DateTime(1980, 2, 14), "Caracas");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, EstadoConstants.Particular);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                cuenta.Facturar();
                await db.CuentasServicios.AddAsync(cuenta);

                var recibo = new ReciboFactura(cuentaId, patientId, null, 68.75m, 120.00m, 0.00m, EstadoConstants.Borrador);
                typeof(ReciboFactura).GetProperty("Id")!.SetValue(recibo, reciboId);
                await db.RecibosFactura.AddAsync(recibo);

                await db.SaveChangesAsync();
            });

            // Act 1: Emitir factura fiscal
            var emitCmd = new EmitirFacturaFiscalCommand
            {
                ReciboId = reciboId,
                NroControlFiscal = $"00-{Guid.NewGuid():N}"[..12].ToUpper()
            };
            var emitRes = await client.PostAsJsonAsync("/api/ReciboFactura/EmitirFactura", emitCmd);
            var emitContent = await emitRes.Content.ReadAsStringAsync();
            Assert.True(emitRes.IsSuccessStatusCode, $"Error en emitir factura ({emitRes.StatusCode}): {emitContent}");

            // Act 2: Consultar datos de impresión
            var printRes = await client.GetAsync($"/api/ReciboFactura/{reciboId}/Print");
            printRes.EnsureSuccessStatusCode();
            var printData = await printRes.Content.ReadFromJsonAsync<ReciboPdfDto>();
            Assert.NotNull(printData);
            Assert.Equal(reciboId, printData.Id);

            // Act 3: Descargar PDF generado
            var downloadRes = await client.GetAsync($"/api/ReciboFactura/{reciboId}/Download");
            downloadRes.EnsureSuccessStatusCode();
            Assert.Equal("application/pdf", downloadRes.Content.Headers.ContentType?.MediaType);
            var pdfBytes = await downloadRes.Content.ReadAsByteArrayAsync();
            Assert.NotEmpty(pdfBytes);
        }

        [Fact]
        public async Task Seguros_CompromisoAndGarantia_ShouldGenerateLegalPdfs()
        {
            // Arrange
            var client = await GetAuthenticatedClientAsync(AuthorizationConstants.Administrador);
            var patientId = Guid.NewGuid();
            var cuentaId = Guid.NewGuid();
            var cxcId = Guid.NewGuid();

            await ExecuteDbContextAsync(async db =>
            {
                var pac = new PacienteAdmision($"V-{Guid.NewGuid():N}"[..10], "PACIENTE SEGUROS LEGAL", "04245556677", 8851, new DateTime(1987, 8, 25), "Valencia");
                typeof(PacienteAdmision).GetProperty("Id")!.SetValue(pac, patientId);
                await db.PacientesAdmision.AddAsync(pac);

                var cuenta = new CuentaServicios(patientId, EstadoConstants.Particular);
                typeof(CuentaServicios).GetProperty("Id")!.SetValue(cuenta, cuentaId);
                await db.CuentasServicios.AddAsync(cuenta);

                var cxc = new CuentaPorCobrar(cuentaId, patientId, 350.00m, 50.00m);
                typeof(CuentaPorCobrar).GetProperty("Id")!.SetValue(cxc, cxcId);
                await db.CuentasPorCobrar.AddAsync(cxc);

                await db.SaveChangesAsync();
            });

            // Act 1: Generar Compromiso de Pago PDF
            var compromisoDto = new CompromisoPagoDto
            {
                NombreResponsable = "JUAN REPRESENTANTE",
                RelacionResponsable = "Padre",
                CedulaResponsable = "V-12345678",
                DireccionResponsable = "Av. Bolívar Valencia",
                TelefonoResponsable = "04141234567",
                CuentaPorCobrarId = cxcId,
                NombrePaciente = "PACIENTE SEGUROS LEGAL",
                EdadPaciente = 39,
                CedulaPaciente = "V-8851000",
                MontoTotal = 300.00m,
                DiasLiquidar = 15,
                Cuotas = 2,
                Conceptos = "HOSPITALIZACION Y MEDICAMENTOS",
                FechaCompromiso = DateTime.Today,
                FechaVencimiento = DateTime.Today.AddDays(15)
            };

            var compromisoRes = await client.PostAsJsonAsync("/api/Seguros/compromiso-pago", compromisoDto);
            var compromisoContent = await compromisoRes.Content.ReadAsStringAsync();
            Assert.True(compromisoRes.IsSuccessStatusCode, $"Error en compromiso-pago ({compromisoRes.StatusCode}): {compromisoContent}");
            Assert.Equal("application/pdf", compromisoRes.Content.Headers.ContentType?.MediaType);

            // Act 2: Generar Garantía de Pago con ítems prendarios
            compromisoDto.AnexarGarantia = true;
            compromisoDto.GarantiasItems = new List<GarantiaItemDto>
            {
                new GarantiaItemDto { Descripcion = "VEHICULO TOYOTA COROLLA 2012", ValorEstimado = 4500.00m },
                new GarantiaItemDto { Descripcion = "TELEFONO IPHONE 13 PRO", ValorEstimado = 500.00m }
            };

            var garantiaRes = await client.PostAsJsonAsync("/api/Seguros/garantia-pago", compromisoDto);
            Assert.True(garantiaRes.IsSuccessStatusCode);
            Assert.Equal("application/pdf", garantiaRes.Content.Headers.ContentType?.MediaType);

            // Act 3: Consultar ítems de garantía guardados para reimpresión
            var itemsRes = await client.GetAsync($"/api/Seguros/garantias-items/{cxcId}");
            itemsRes.EnsureSuccessStatusCode();
            var savedItems = await itemsRes.Content.ReadFromJsonAsync<List<GarantiaItemDto>>();
            Assert.NotNull(savedItems);
            Assert.Contains(savedItems, i => i.Descripcion.Contains("TOYOTA COROLLA"));
        }
    }
}
