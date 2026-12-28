using System;
using SistemaSatHospitalario.Infrastructure.Services;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Common
{
    public class CajaTurnoResolverServiceTests
    {
        [Fact]
        public void DebeVencer_NoCortaUnaGuardiaNocturnaDeDoceHoras()
        {
            var aperturaLocal = new DateTime(2026, 12, 27, 19, 0, 0, DateTimeKind.Unspecified);
            var aperturaUtc = TimeZoneInfo.ConvertTimeToUtc(aperturaLocal, TimeZoneInfo.Local);
            var ahoraLocal = aperturaLocal.AddHours(12);

            Assert.False(CajaTurnoResolverService.DebeVencer(aperturaUtc, ahoraLocal));
        }

        [Fact]
        public void DebeVencer_MantieneVigenteElTurnoHastaLasDieciseisHorasExactas()
        {
            var aperturaLocal = new DateTime(2026, 12, 27, 7, 0, 0, DateTimeKind.Unspecified);
            var aperturaUtc = TimeZoneInfo.ConvertTimeToUtc(aperturaLocal, TimeZoneInfo.Local);

            Assert.False(CajaTurnoResolverService.DebeVencer(aperturaUtc, aperturaLocal.AddHours(16)));
            Assert.True(CajaTurnoResolverService.DebeVencer(aperturaUtc, aperturaLocal.AddHours(16).AddTicks(1)));
        }

        [Fact]
        public void DebeVencer_CortaUnTurnoAbandonadoDeMasDeDieciseisHoras()
        {
            var aperturaLocal = new DateTime(2026, 12, 25, 8, 30, 0, DateTimeKind.Unspecified);
            var aperturaUtc = TimeZoneInfo.ConvertTimeToUtc(aperturaLocal, TimeZoneInfo.Local);

            Assert.True(CajaTurnoResolverService.DebeVencer(aperturaUtc, aperturaLocal.AddHours(30)));
        }
    }
}