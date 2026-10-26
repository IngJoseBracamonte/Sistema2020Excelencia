using System;
using SistemaSatHospitalario.Infrastructure.Common.Helpers;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class ConnectionStringHelperTests
    {
        [Fact]
        public void NormalizeMySqlConnectionString_ShouldEnableConvertZeroDateTime()
        {
            // Arrange
            var raw = "Server=localhost;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";

            // Act
            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(raw, forceLowercase: false);

            // Assert
            Assert.Contains("Convert Zero Datetime=True", normalized, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", normalized, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EnhanceForCloud_ShouldEnableConvertZeroDateTime()
        {
            // Arrange
            var raw = "Server=mysql-service.aivencloud.com;Port=12345;Database=SatHospitalario;Uid=avnadmin;Pwd=pass;";

            // Act
            var enhanced = ConnectionStringHelper.EnhanceForCloud(raw);

            // Assert
            Assert.Contains("Convert Zero Datetime=True", enhanced, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", enhanced, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ResolveConnectionStringWithAppConfig_ShouldEnableConvertZeroDateTime_WhenValidStringProvided()
        {
            // Arrange
            var raw = "Server=127.0.0.1;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";

            // Act
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(raw);

            // Assert
            Assert.Contains("Convert Zero Datetime=True", resolved, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", resolved, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("redis:6379")]
        [InlineData("localhost:6379,abortConnect=false")]
        [InlineData("plainstringwithoutequals")]
        public void ResolveConnectionStringWithAppConfig_ShouldReturnOriginalStringWithoutError_WhenNonMySqlFormatProvided(string input)
        {
            // Act
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(input);

            // Assert
            Assert.Equal(input, resolved);
        }

        [Fact]
        public void NormalizeMySqlConnectionString_ShouldConfigureKeepaliveAndConnectionIdleTimeout()
        {
            // Arrange
            var raw = "Server=localhost;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";

            // Act
            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(raw, forceLowercase: false);
            var builder = new MySqlConnector.MySqlConnectionStringBuilder(normalized);

            // Assert
            Assert.True(builder.Keepalive == 30);
            Assert.True(builder.ConnectionIdleTimeout == 60);
        }

        [Fact]
        public void EnhanceForCloud_ShouldConfigureKeepaliveAndConnectionIdleTimeout()
        {
            // Arrange
            var raw = "Server=mysql-service.aivencloud.com;Port=12345;Database=SatHospitalario;Uid=avnadmin;Pwd=pass;";

            // Act
            var enhanced = ConnectionStringHelper.EnhanceForCloud(raw);
            var builder = new MySqlConnector.MySqlConnectionStringBuilder(enhanced);

            // Assert
            Assert.True(builder.Keepalive == 30);
            Assert.True(builder.ConnectionIdleTimeout == 60);
        }

        [Fact]
        public void ResolveConnectionStringWithAppConfig_ShouldConfigureKeepaliveAndConnectionIdleTimeout_WhenValidStringProvided()
        {
            // Arrange
            var raw = "Server=127.0.0.1;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";

            // Act
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(raw);
            var builder = new MySqlConnector.MySqlConnectionStringBuilder(resolved);

            // Assert
            Assert.True(builder.Keepalive == 30);
            Assert.True(builder.ConnectionIdleTimeout == 60);
        }
    }
}



