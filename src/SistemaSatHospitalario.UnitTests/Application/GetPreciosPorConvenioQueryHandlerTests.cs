using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MockQueryable.Moq;
using Moq;
using SistemaSatHospitalario.Core.Application.Common.Interfaces;
using SistemaSatHospitalario.Core.Application.Queries.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Admision;
using SistemaSatHospitalario.Core.Domain.Entities.Legacy;
using SistemaSatHospitalario.Core.Domain.Interfaces.Legacy;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class GetPreciosPorConvenioQueryHandlerTests
    {
        private readonly Mock<IApplicationDbContext> _mockContext;
        private readonly Mock<ILegacyLabRepository> _mockLegacyRepo;
        private readonly GetPreciosPorConvenioQueryHandler _handler;

        public GetPreciosPorConvenioQueryHandlerTests()
        {
            _mockContext = new Mock<IApplicationDbContext>();
            _mockLegacyRepo = new Mock<ILegacyLabRepository>();
            _handler = new GetPreciosPorConvenioQueryHandler(_mockContext.Object, _mockLegacyRepo.Object);
        }

        [Fact]
        public async Task Handle_Should_Sanitize_Null_Or_Empty_Profile_Description_To_Prevent_UI_Crash()
        {
            // Arrange
            var legacyProfiles = new List<PerfilLegacy>
            {
                new() { IdPerfil = 501, Descripcion = null!, Precio = 100m, PrecioDolar = 10m },
                new() { IdPerfil = 502, Descripcion = "Perfil Normal", Precio = 200m, PrecioDolar = 20m }
            };

            var emptyPrecios = new List<ConvenioPerfilPrecio>().BuildMockDbSet();

            _mockLegacyRepo
                .Setup(r => r.GetAvailableProfilesAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(legacyProfiles);

            _mockContext.Setup(c => c.ConvenioPerfilPrecios).Returns(emptyPrecios.Object);

            // Act
            var result = await _handler.Handle(new GetPreciosPorConvenioQuery(1), CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(2, result.Count);

            var first = result.First(r => r.PerfilId == 501);
            Assert.NotNull(first.NombrePerfil);
            Assert.Equal("Perfil #501", first.NombrePerfil);

            var second = result.First(r => r.PerfilId == 502);
            Assert.Equal("Perfil Normal", second.NombrePerfil);
        }
    }
}
