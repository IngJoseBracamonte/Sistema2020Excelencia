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
        [InlineData("INSUMO")]
        [InlineData("LABORATORIO")]
        [InlineData("RX")]
        [InlineData("TOMO")]
        public void ServicioBase_ConTipoMedicoPeroNaturalezaNoConsulta_NoExigeConsulta(string tipo)
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Other, tipo, 1, tieneRecetaBom: false, requiereInventario: false);

            Assert.False(esConsulta);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(6)]
        public void TipoTecnico_NoSeClasificaComoConsulta_AunqueLaCategoriaSeaConsulta(int tipoServicioId)
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Consultation, "CONSULTA", tipoServicioId,
                tieneRecetaBom: false, requiereInventario: false);

            Assert.False(esConsulta);
        }

        [Theory]
        [InlineData("CONSULTA")]
        [InlineData("CITAS")]
        public void NaturalezaTextualCanonica_SeClasificaComoConsulta(string tipo)
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Other, tipo, 1, tieneRecetaBom: false, requiereInventario: false);

            Assert.True(esConsulta);
        }

        [Fact]
        public void ConsultaConInventario_NoSeClasificaComoConsulta()
        {
            var esConsulta = ServiceClassificationPolicy.EsConsultaMedica(
                ServiceCategoryConstants.Consultation, "CONSULTA", 1,
                tieneRecetaBom: false, requiereInventario: true);

            Assert.False(esConsulta);
        }
    }
}