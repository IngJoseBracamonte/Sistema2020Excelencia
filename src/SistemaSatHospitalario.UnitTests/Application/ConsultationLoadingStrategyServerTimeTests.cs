using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MediatR;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Strategies;
using SistemaSatHospitalario.Core.Domain.Interfaces;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ConsultationLoadingStrategyServerTimeTests
    {
        [Fact]
        public async Task ResolverHoraCitaAsync_Should_Use_Injected_Server_Time_For_WalkIn()
        {
            var serverNow = new DateTime(2026, 12, 24, 10, 42, 17, DateTimeKind.Unspecified);
            var provider = new Mock<IServerTimeProvider>();
            provider.Setup(x => x.GetNowAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(serverNow);

            var repository = new Mock<IBillingRepository>();
            repository.Setup(x => x.ExisteCitaSimultaneaAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var context = new Mock<IApplicationDbContext>();
            var strategy = new ConsultationLoadingStrategy(
                repository.Object,
                context.Object,
                new Mock<IMediator>().Object,
                provider.Object);

            var method = typeof(ConsultationLoadingStrategy).GetMethod(
                "ResolverHoraCitaAsync",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(method);

            var pending = method!.Invoke(
                strategy,
                new object?[] { Guid.NewGuid(), null, CancellationToken.None }) as Task<DateTime>;
            Assert.NotNull(pending);

            var actual = await pending!;
            Assert.Equal(serverNow, actual);
            provider.Verify(x => x.GetNowAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
