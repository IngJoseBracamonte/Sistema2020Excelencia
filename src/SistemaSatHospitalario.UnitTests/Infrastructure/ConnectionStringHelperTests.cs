using System;
using MySqlConnector;
using SistemaSatHospitalario.Infrastructure.Common.Helpers;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class ConnectionStringHelperTests
    {
        [Fact]
        public void NormalizeMySqlConnectionString_ShouldEnableConvertZeroDateTime()
        {
            var raw = "Server=localhost;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";
            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(raw, forceLowercase: false);

            Assert.Contains("Convert Zero Datetime=True", normalized, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", normalized, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void EnhanceForCloud_ShouldEnableConvertZeroDateTime()
        {
            var raw = "Server=mysql-service.aivencloud.com;Port=12345;Database=SatHospitalario;Uid=avnadmin;Pwd=pass;";
            var enhanced = ConnectionStringHelper.EnhanceForCloud(raw);

            Assert.Contains("Convert Zero Datetime=True", enhanced, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", enhanced, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void ResolveConnectionStringWithAppConfig_ShouldEnableConvertZeroDateTime_WhenValidStringProvided()
        {
            var raw = "Server=127.0.0.1;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(raw);

            Assert.Contains("Convert Zero Datetime=True", resolved, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Allow User Variables=True", resolved, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("redis:6379")]
        [InlineData("localhost:6379,abortConnect=false")]
        [InlineData("plainstringwithoutequals")]
        public void ResolveConnectionStringWithAppConfig_ShouldReturnOriginalStringWithoutError_WhenNonMySqlFormatProvided(string input)
        {
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(input);
            Assert.Equal(input, resolved);
        }

        [Fact]
        public void NormalizeMySqlConnectionString_ShouldConfigureKeepaliveAndConnectionIdleTimeout()
        {
            var raw = "Server=localhost;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";
            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(raw, forceLowercase: false);
            var builder = new MySqlConnectionStringBuilder(normalized);

            Assert.Equal(30, builder.Keepalive);
            Assert.Equal(60, builder.ConnectionIdleTimeout);
        }

        [Fact]
        public void EnhanceForCloud_ShouldConfigureKeepaliveAndConnectionIdleTimeout()
        {
            var raw = "Server=mysql-service.aivencloud.com;Port=12345;Database=SatHospitalario;Uid=avnadmin;Pwd=pass;";
            var enhanced = ConnectionStringHelper.EnhanceForCloud(raw);
            var builder = new MySqlConnectionStringBuilder(enhanced);

            Assert.Equal(30, builder.Keepalive);
            Assert.Equal(60, builder.ConnectionIdleTimeout);
        }

        [Fact]
        public void ResolveConnectionStringWithAppConfig_ShouldConfigureKeepaliveAndConnectionIdleTimeout_WhenValidStringProvided()
        {
            var raw = "Server=127.0.0.1;Port=3306;Database=SatHospitalario;Uid=root;Pwd=pass;";
            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(raw);
            var builder = new MySqlConnectionStringBuilder(resolved);

            Assert.Equal(30, builder.Keepalive);
            Assert.Equal(60, builder.ConnectionIdleTimeout);
        }

        [Fact]
        public void NormalizeMySqlConnectionString_ShouldConvertTiDbUriAndRequireVerifiedTls()
        {
            const string raw = "mysql://testuser:pass%40word@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/SatHospitalario?ssl-mode=VERIFY_IDENTITY";

            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(raw, forceLowercase: false);
            var builder = new MySqlConnectionStringBuilder(normalized);

            Assert.Equal("gateway01.us-west-2.prod.aws.tidbcloud.com", builder.Server);
            Assert.Equal((uint)4000, builder.Port);
            Assert.Equal("testuser", builder.UserID);
            Assert.Equal("pass@word", builder.Password);
            Assert.Equal("SatHospitalario", builder.Database);
            Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
            Assert.Equal(30, builder.Keepalive);
            Assert.True(builder.ConvertZeroDateTime);
        }

        [Fact]
        public void ResolveConnectionStringWithAppConfig_ShouldPreserveTiDbUriHostAndPort()
        {
            const string raw = "mysql://testuser:testpass@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/testdb";

            var resolved = ConnectionStringHelper.ResolveConnectionStringWithAppConfig(raw);
            var builder = new MySqlConnectionStringBuilder(resolved);

            Assert.Equal("gateway01.us-west-2.prod.aws.tidbcloud.com", builder.Server);
            Assert.Equal((uint)4000, builder.Port);
            Assert.Equal("testdb", builder.Database);
            Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
        }

        [Fact]
        public void EnhanceForCloud_ShouldRequireVerifiedTlsForTiDbHost()
        {
            const string raw = "Server=gateway01.us-west-2.prod.aws.tidbcloud.com;Port=4000;Database=testdb;User ID=testuser;Password=testpass;";

            var enhanced = ConnectionStringHelper.EnhanceForCloud(raw);
            var builder = new MySqlConnectionStringBuilder(enhanced);

            Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
        }

        [Fact]
        public void ConvertToMySqlConnectorConnectionString_ShouldConvertTiDbUriAndEnforceVerifiedTls()
        {
            const string raw = "mysql://testuser:pass%40word@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/SatHospitalario";

            var converted = ConnectionStringHelper.ConvertToMySqlConnectorConnectionString(raw);
            var builder = new MySqlConnectionStringBuilder(converted);

            Assert.Equal("gateway01.us-west-2.prod.aws.tidbcloud.com", builder.Server);
            Assert.Equal((uint)4000, builder.Port);
            Assert.Equal("testuser", builder.UserID);
            Assert.Equal("pass@word", builder.Password);
            Assert.Equal("SatHospitalario", builder.Database);
            Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
            Assert.True(builder.ConvertZeroDateTime);
        }

        [Fact]
        public void ConvertToMySqlConnectorConnectionString_ShouldKeepExplicitHostFromKeyValueString()
        {
            const string raw = "Server=gateway01.us-west-2.prod.aws.tidbcloud.com;Port=4000;Database=testdb;User ID=testuser;Password=testpass;";

            var converted = ConnectionStringHelper.ConvertToMySqlConnectorConnectionString(raw);
            var builder = new MySqlConnectionStringBuilder(converted);

            Assert.Equal("gateway01.us-west-2.prod.aws.tidbcloud.com", builder.Server);
            Assert.Equal((uint)4000, builder.Port);
            Assert.Equal(MySqlSslMode.VerifyFull, builder.SslMode);
        }

        [Fact]
        public void ConvertToMySqlConnectorConnectionString_ShouldRejectUriWithPwdSuffixWithoutLeakingCredentials()
        {
            const string secret = "testpass";
            const string raw = "mysql://testuser:testpass@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/testdb;pwd";

            var exception = Assert.Throws<FormatException>(
                () => ConnectionStringHelper.ConvertToMySqlConnectorConnectionString(raw));

            Assert.DoesNotContain(secret, exception.Message, StringComparison.Ordinal);
            Assert.Contains("No agregues ';pwd'", exception.Message, StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("mysql://testuser:testpass@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/testdb;pwd")]
        [InlineData("mysql://testuser:testpass@gateway01.us-west-2.prod.aws.tidbcloud.com:4000/")]
        public void NormalizeMySqlConnectionString_ShouldLeaveMalformedUriUnchanged(string input)
        {
            var normalized = ConnectionStringHelper.NormalizeMySqlConnectionString(input);
            Assert.Equal(input, normalized);
        }
    }
}