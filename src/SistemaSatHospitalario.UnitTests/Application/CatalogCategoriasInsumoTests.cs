using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Common.Services;
using SistemaSatHospitalario.Core.Domain.Constants;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class CatalogCategoriasInsumoTests
    {
        [Fact]
        public async Task GetCategoriasInsumoAsync_Should_Return_Existing_Active_Categories()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var memoryCache = new MemoryCache(new MemoryCacheOptions());

            var categorias = new List<CategoriaInsumo>
            {
                new CategoriaInsumo("Medicamento", "MED", SeedConstants.CategoriaId_Medicamento),
                new CategoriaInsumo("Descartable", "DESC", SeedConstants.CategoriaId_Descartable)
            };

            var mockDbSet = categorias.BuildMockDbSet();
            mockContext.Setup(c => c.CategoriasInsumo).Returns(mockDbSet.Object);

            var service = new CatalogLookupService(mockContext.Object, memoryCache);

            // Act
            var result = await service.GetCategoriasInsumoAsync(CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);
            Assert.Contains(result, c => c.Nombre == "Medicamento");
            Assert.Contains(result, c => c.Nombre == "Descartable");
        }

        [Fact]
        public async Task GetCategoriasInsumoAsync_When_Empty_Should_AutoSeed_And_Return_Base_Categories()
        {
            // Arrange
            var mockContext = new Mock<IApplicationDbContext>();
            var memoryCache = new MemoryCache(new MemoryCacheOptions());

            var categoriasList = new List<CategoriaInsumo>();
            var mockDbSet = categoriasList.BuildMockDbSet();

            mockDbSet.Setup(m => m.AddRange(It.IsAny<IEnumerable<CategoriaInsumo>>()))
                .Callback<IEnumerable<CategoriaInsumo>>(cats => categoriasList.AddRange(cats));

            mockContext.Setup(c => c.CategoriasInsumo).Returns(categoriasList.BuildMockDbSet().Object);
            mockContext.Setup(c => c.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(6);

            var service = new CatalogLookupService(mockContext.Object, memoryCache);

            // Act
            var result = await service.GetCategoriasInsumoAsync(CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Count >= 6);
            Assert.Contains(result, c => c.Nombre == "Medicamento");
            Assert.Contains(result, c => c.Nombre == "Descartable");
            Assert.Contains(result, c => c.Nombre == "Material Médico");
            Assert.Contains(result, c => c.Nombre == "Reactivo");
            Assert.Contains(result, c => c.Nombre == "Material Quirúrgico");
            Assert.Contains(result, c => c.Nombre == "Otro");
        }
    }
}
