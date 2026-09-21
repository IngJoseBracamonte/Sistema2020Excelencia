using System;
using System.Text.Json;
using SistemaSatHospitalario.WebAPI.Infrastructure.Json;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class GlobalJsonConvertersTests
    {
        private class TestModel
        {
            public DateTime? FechaNullable { get; set; }
            public DateTime FechaRequired { get; set; }
            public Guid IdRequired { get; set; }
            public Guid? IdNullable { get; set; }
        }

        private readonly JsonSerializerOptions _options;

        public GlobalJsonConvertersTests()
        {
            _options = new JsonSerializerOptions();
            _options.Converters.Add(new NullableDateTimeJsonConverter());
            _options.Converters.Add(new DateTimeJsonConverter());
            _options.Converters.Add(new GuidJsonConverter());
            _options.Converters.Add(new NullableGuidJsonConverter());
        }

        [Theory]
        [InlineData("{\"FechaNullable\":\"\"}", null)]
        [InlineData("{\"FechaNullable\":\"   \"}", null)]
        [InlineData("{\"FechaNullable\":null}", null)]
        [InlineData("{\"FechaNullable\":\"0000-00-00\"}", null)]
        [InlineData("{\"FechaNullable\":\"0000-00-00 00:00:00\"}", null)]
        [InlineData("{\"FechaNullable\":\"fecha-invalida\"}", null)]
        public void NullableDateTimeJsonConverter_Should_ReturnNull_For_InvalidOrEmptyStrings(string json, DateTime? expected)
        {
            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.Equal(expected, model.FechaNullable);
        }

        [Fact]
        public void NullableDateTimeJsonConverter_Should_ParseValidDate()
        {
            // Arrange
            var json = "{\"FechaNullable\":\"2026-09-20T14:30:00Z\"}";

            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.True(model.FechaNullable.HasValue);
            Assert.Equal(2026, model.FechaNullable.Value.Year);
            Assert.Equal(9, model.FechaNullable.Value.Month);
            Assert.Equal(20, model.FechaNullable.Value.Day);
        }

        [Theory]
        [InlineData("{\"FechaRequired\":\"\"}")]
        [InlineData("{\"FechaRequired\":\"   \"}")]
        [InlineData("{\"FechaRequired\":\"0000-00-00\"}")]
        [InlineData("{\"FechaRequired\":\"invalido\"}")]
        public void DateTimeJsonConverter_Should_ReturnDateTimeMinValue_For_InvalidOrEmptyStrings(string json)
        {
            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.Equal(DateTime.MinValue, model.FechaRequired);
        }

        [Theory]
        [InlineData("{\"IdRequired\":\"\"}")]
        [InlineData("{\"IdRequired\":\"   \"}")]
        [InlineData("{\"IdRequired\":\"invalido\"}")]
        public void GuidJsonConverter_Should_ReturnGuidEmpty_For_InvalidOrEmptyStrings(string json)
        {
            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.Equal(Guid.Empty, model.IdRequired);
        }

        [Fact]
        public void GuidJsonConverter_Should_ParseValidGuid()
        {
            // Arrange
            var validGuid = Guid.Parse("2ca8928c-f044-456c-8a10-9ac5579a063f");
            var json = $"{{\"IdRequired\":\"{validGuid}\"}}";

            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.Equal(validGuid, model.IdRequired);
        }

        [Theory]
        [InlineData("{\"IdNullable\":\"\"}", null)]
        [InlineData("{\"IdNullable\":\"   \"}", null)]
        [InlineData("{\"IdNullable\":null}", null)]
        [InlineData("{\"IdNullable\":\"invalido\"}", null)]
        public void NullableGuidJsonConverter_Should_ReturnNull_For_InvalidOrEmptyStrings(string json, Guid? expected)
        {
            // Act
            var model = JsonSerializer.Deserialize<TestModel>(json, _options);

            // Assert
            Assert.NotNull(model);
            Assert.Equal(expected, model.IdNullable);
        }
    }
}
