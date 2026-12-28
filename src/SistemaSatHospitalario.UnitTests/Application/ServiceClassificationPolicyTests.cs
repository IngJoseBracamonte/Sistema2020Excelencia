using SistemaSatHospitalario.Core.Domain.Enums;
using SistemaSatHospitalario.Core.Domain.Policies;
using Xunit;

namespace SistemaSatHospitalario.UnitTests.Application
{
    public class ServiceClassificationPolicyTests
    {
        [Fact]
        public void ComboBom_NoDebeClasificarseComoConsultaAunqueTipoServicioIdSeaMedico()
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Other, "SERVICIO", 1, tieneRecetaBom: true, requiereInventario: true);

            Assert.False(esConsulta);
            Assert.True(ServiceClassificationPolicy.EsComboBom(3));
            Assert.True(ServiceClassificationPolicy.RequiereDeduccionInventario(false, 3));
        }

        [Fact]
        public void ConsultaReal_DebeSeguirClasificandoseComoConsulta()
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Consultation, "CONSULTA", 1, tieneRecetaBom: false, requiereInventario: false);

            Assert.True(esConsulta);
        }

        [Theory]
        [InlineData("PROCEDIMIENTO")]
        [InlineData("CIRUGIA")]
        [InlineData("SERVICIO")]
        [InlineData("HOSPITALARIO")]
        public void ServicioBase_ConTipoMedicoPeroNaturalezaNoConsulta_NoExigeConsulta(string tipo)
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Other, tipo, 1, tieneRecetaBom: false, requiereInventario: false);

            Assert.False(esConsulta);
        }
    }
}