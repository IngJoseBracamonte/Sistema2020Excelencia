using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using SistemaSatHospitalario.Infrastructure.Persistence.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Infrastructure
{
    public class CachedLegacyLabRepositoryTests
    {
        private readonly Mock<ILegacyLabRepository> _innerRepoMock;
        private readonly IMemoryCache _memoryCache;
        private readonly CachedLegacyLabRepository _cachedRepo;

        public CachedLegacyLabRepositoryTests()
        {
            _innerRepoMock = new Mock<ILegacyLabRepository>();
            _memoryCache = new MemoryCache(new MemoryCacheOptions());
            _cachedRepo = new CachedLegacyLabRepository(_innerRepoMock.Object, _memoryCache);
        }

        [Fact]
        public async Task GetAvailableProfilesAsync_Should_Not_Cache_Empty_List_When_Repository_Returns_Empty()
        {
            // Arrange
            _innerRepoMock
                .SetupSequence(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PerfilLegacy>()) // First call: fails / returns empty
                .ReturnsAsync(new List<PerfilLegacy>    // Second call: succeeds with 1 item
                {
                    new PerfilLegacy { IdPerfil = 1, Descripcion = "Perfil Test", Precio = 100m, PrecioDolar = 10m, Estado = 1 }
                });

            // Act - First call
            var firstResult = await _cachedRepo.GetAvailableProfilesAsync(CancellationToken.None);

            // Assert - First call
            Assert.NotNull(firstResult);
            Assert.Empty(firstResult);

            // Act - Second call (should NOT be stuck returning empty cached list)
            var secondResult = await _cachedRepo.GetAvailableProfilesAsync(CancellationToken.None);

            // Assert - Second call should hit repository and return the recovered profiles
            Assert.NotNull(secondResult);
            Assert.Single(secondResult);
            Assert.Equal("Perfil Test", secondResult[0].Descripcion);
            _innerRepoMock.Verify(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task GetAvailableProfilesAsync_Should_Cache_Non_Empty_List()
        {
            // Arrange
            var profiles = new List<PerfilLegacy>
            {
                new PerfilLegacy { IdPerfil = 1, Descripcion = "Hemograma", Precio = 50m, PrecioDolar = 5m, Estado = 1 }
            };

            _innerRepoMock
                .Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(profiles);

            // Act - First call
            var firstResult = await _cachedRepo.GetAvailableProfilesAsync(CancellationToken.None);
            // Act - Second call
            var secondResult = await _cachedRepo.GetAvailableProfilesAsync(CancellationToken.None);

            // Assert
            Assert.NotNull(firstResult);
            Assert.NotNull(secondResult);
            Assert.Single(firstResult);
            Assert.Single(secondResult);
            Assert.Equal("Hemograma", secondResult[0].Descripcion);
            // Verifies that repository was invoked only once because it was cached
            _innerRepoMock.Verify(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
