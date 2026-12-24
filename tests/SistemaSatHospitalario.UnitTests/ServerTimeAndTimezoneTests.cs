using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Common;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Infrastructure.Persistence.Conventions;
using SistemaSatHospitalario.Infrastructure.Services;
using SistemaSatHospitalario.WebAPI.Infrastructure.Json;
using Xunit;

namespace SistemaSatHospitalario.UnitTests
{
    public class ServerTimeAndTimezoneTests
    {
        private readonly JsonSerializerOptions _jsonOptions;

        public ServerTimeAndTimezoneTests()
        {
            _jsonOptions = new JsonSerializerOptions();
            _jsonOptions.Converters.Add(new DateTimeJsonConverter());
            _jsonOptions.Converters.Add(new NullableDateTimeJsonConverter());
        }

        [Fact]
        public async Task ServerTimeProvider_Should_Use_Local_Server_Clock_When_Database_Fallback_Is_Disabled()
        {
            var context = new Mock<IApplicationDbContext>();
            var configuration = new ConfigurationBuilder().Build();
            var provider = new ServerTimeProvider(
                context.Object,
                configuration,
                NullLogger<ServerTimeProvider>.Instance);

            var before = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
            var now = await provider.GetNowAsync();
            var after = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);

            Assert.Equal(DateTimeKind.Unspecified, now.Kind);
            Assert.InRange(now, before, after);
        }

        [Fact]
        public void DateTimeZeroConverter_Should_Restore_UtcKind_When_Reading_From_MySql_So_Json_Includes_Z_Suffix()
        {
            // Arrange: MySQL DATETIME(6) strips DateTimeKind.Utc and returns DateTimeKind.Unspecified
            // 17:53 UTC corresponds to 01:53 PM Venezuela time (UTC-4)
            var rawFromMySql = new DateTime(2026, 11, 6, 17, 53, 0, DateTimeKind.Unspecified);
            var converter = new DateTimeZeroConverter();
            var fromProvider = (Func<DateTime, DateTime>)converter.ConvertFromProviderExpression.Compile();

            // Act
            var materialized = fromProvider(rawFromMySql);
            var json = JsonSerializer.Serialize(materialized, _jsonOptions);

            // Assert
            Assert.Equal(DateTimeKind.Utc, materialized.Kind);
            Assert.Equal("\"2026-11-06T17:53:00.000Z\"", json);
        }

        [Fact]
        public void NullableDateTimeZeroConverter_Should_Restore_UtcKind_When_Reading_From_MySql()
        {
            // Arrange: 16:59 UTC corresponds to 12:59 PM Venezuela time (UTC-4)
            DateTime? rawFromMySql = new DateTime(2026, 11, 6, 16, 59, 0, DateTimeKind.Unspecified);
            var converter = new NullableDateTimeZeroConverter();
            var fromProvider = (Func<DateTime?, DateTime?>)converter.ConvertFromProviderExpression.Compile();

            // Act
            var materialized = fromProvider(rawFromMySql);
            var json = JsonSerializer.Serialize(materialized, _jsonOptions);

            // Assert
            Assert.True(materialized.HasValue);
            Assert.Equal(DateTimeKind.Utc, materialized.Value.Kind);
            Assert.Equal("\"2026-11-06T16:59:00.000Z\"", json);
        }

        [Fact]
        public void LocalDateTimeZeroConverter_Should_Preserve_UnspecifiedKind_For_Appointment_Schedule_Slots()
        {
            // Arrange: CitaMedica.HoraPautada (08:00 AM local hospital time)
            var rawSlotFromMySql = new DateTime(2026, 11, 6, 8, 0, 0, DateTimeKind.Unspecified);
            var converter = new LocalDateTimeZeroConverter();
            var fromProvider = (Func<DateTime, DateTime>)converter.ConvertFromProviderExpression.Compile();

            // Act
            var materialized = fromProvider(rawSlotFromMySql);
            var json = JsonSerializer.Serialize(materialized, _jsonOptions);

            // Assert: Must remain Unspecified so JSON does NOT append 'Z' (keeping 08:00 intact)
            Assert.Equal(DateTimeKind.Unspecified, materialized.Kind);
            Assert.Equal("\"2026-11-06T08:00:00\"", json);
        }

        [Fact]
        public void VenezuelaTimeHelper_Now_Should_Use_Local_Server_Clock_And_Unspecified_Kind()
        {
            var before = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);

            var now = VenezuelaTimeHelper.Now();

            var after = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
            Assert.Equal(DateTimeKind.Unspecified, now.Kind);
            Assert.InRange(now, before, after);
        }

        [Fact]
        public void VenezuelaTimeHelper_ToVenezuelaTime_Should_Convert_Utc_To_Local_Server_Time_And_Preserve_Unspecified()
        {
            // Arrange
            var utcTimestamp = new DateTime(2026, 11, 6, 17, 53, 0, DateTimeKind.Utc);
            var localWallClock = new DateTime(2026, 11, 6, 8, 30, 0, DateTimeKind.Unspecified);

            // Act
            var convertedFromUtc = VenezuelaTimeHelper.ToVenezuelaTime(utcTimestamp);
            var preservedLocal = VenezuelaTimeHelper.ToVenezuelaTime(localWallClock);

            // Assert
            Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(utcTimestamp, TimeZoneInfo.Local), convertedFromUtc);
            Assert.Equal(DateTimeKind.Local, convertedFromUtc.Kind);
            Assert.Equal(new DateTime(2026, 11, 6, 8, 30, 0), preservedLocal);
        }

        [Fact]
        public async Task GetCorteCuentaPdfQueryHandler_Should_Convert_Utc_FechaCarga_To_Venezuela_Local_Time()
        {
            // Arrange
            var paciente = new PacienteAdmision("6684269", "ELICIA GODOY", "04141234567");
            var cuenta = new CuentaServicios(paciente.Id, "Emergencia");
            var utcAdmission = new DateTime(2026, 11, 6, 17, 53, 0, DateTimeKind.Utc);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.FechaCarga))?.SetValue(cuenta, utcAdmission);
            typeof(CuentaServicios).GetProperty(nameof(CuentaServicios.Paciente))?.SetValue(cuenta, paciente);

            var cuentasMock = new List<CuentaServicios> { cuenta }.BuildMockDbSet();
            var tasaMock = new List<TasaCambio> { new(852.41m) }.BuildMockDbSet();
            var recibosMock = new List<ReciboFactura>().BuildMockDbSet();
            var responsablesMock = new List<ResponsableIngreso>().BuildMockDbSet();

            var mockContext = new Mock<IApplicationDbContext>();
            mockContext.Setup(c => c.CuentasServicios).Returns(cuentasMock.Object);
            mockContext.Setup(c => c.TasaCambio).Returns(tasaMock.Object);
            mockContext.Setup(c => c.RecibosFactura).Returns(recibosMock.Object);
            mockContext.Setup(c => c.ResponsablesIngreso).Returns(responsablesMock.Object);

            var handler = new GetCorteCuentaPdfQueryHandler(mockContext.Object);

            // Act
            var dto = await handler.Handle(new GetCorteCuentaPdfQuery { CuentaId = cuenta.Id }, CancellationToken.None);

            // Assert: UTC is converted using the timezone configured on the executing server.
            Assert.NotNull(dto);
            Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(utcAdmission, TimeZoneInfo.Local), dto.FechaIngreso);
        }
    }
}

