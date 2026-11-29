using System;
using SistemaSatHospitalario.Core.Domain.Constants;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Domain
{
    public class SystemVersionInfoTests
    {
        [Fact]
        public void Version_ShouldBe_4_0_0_AndIncludeDefaultPrWhenEnvNotSet()
        {
            var prevPr = Environment.GetEnvironmentVariable("SYSTEM_LAST_PR");
            var prevTitle = Environment.GetEnvironmentVariable("SYSTEM_LAST_PR_TITLE");
            try
            {
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR", null);
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR_TITLE", null);

                Assert.Equal("4.0.0", SystemVersionInfo.Version);
                Assert.Equal(SystemVersionInfo.DefaultLastPr, SystemVersionInfo.LastPr);
                Assert.Equal($"4.0.0 (PR {SystemVersionInfo.DefaultLastPr})", SystemVersionInfo.FullVersion);
                Assert.Contains(SystemVersionInfo.DefaultLastPr, SystemVersionInfo.LastChange);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR", prevPr);
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR_TITLE", prevTitle);
            }
        }

        [Fact]
        public void FullVersion_ShouldUseEnvironmentVariables_WhenConfigured()
        {
            var prevPr = Environment.GetEnvironmentVariable("SYSTEM_LAST_PR");
            var prevTitle = Environment.GetEnvironmentVariable("SYSTEM_LAST_PR_TITLE");
            try
            {
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR", "116");
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR_TITLE", "chore(version): actualizar a 4.0.0");

                Assert.Equal("#116", SystemVersionInfo.LastPr);
                Assert.Equal("4.0.0 (PR #116)", SystemVersionInfo.FullVersion);
                Assert.Equal("PR #116: chore(version): actualizar a 4.0.0", SystemVersionInfo.LastChange);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR", prevPr);
                Environment.SetEnvironmentVariable("SYSTEM_LAST_PR_TITLE", prevTitle);
            }
        }
    }
}
