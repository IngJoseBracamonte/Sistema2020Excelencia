using System.Linq;
using SistemaSatHospitalario.WebAPI.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.ChatAssistant.Tests.Infrastructure;

public class ChatAssistantQueryCatalogTests
{
    [Fact]
    public void Catalog_ContainsExactlyEightDomainsAndThirtyFourNamedQueries()
    {
        Assert.Equal(8, ChatAssistantQueryCatalog.Domains.Count);
        Assert.Equal(34, ChatAssistantQueryCatalog.TotalQueryCount);

        var allQueries = ChatAssistantQueryCatalog.Domains.Values.SelectMany(items => items).ToList();
        Assert.Equal(34, allQueries.Distinct().Count());
        Assert.All(allQueries, query => Assert.False(string.IsNullOrWhiteSpace(query)));
    }

    [Fact]
    public void DocumentDomain_ExposesTwoClosedQueriesAndSixDocumentTypes()
    {
        Assert.Equal(
            new[] { "documentos_disponibles", "descarga_pdf_documento" },
            ChatAssistantQueryCatalog.Domains["paciente_documentos"]);

        Assert.Equal(
            new[]
            {
                "cortes_cuenta",
                "recibos_emitidos",
                "compromisos_pago",
                "garantias",
                "conformidades_seguro",
                "lotes_cxc"
            },
            ChatAssistantQueryCatalog.PatientDocumentTypes);
    }

    [Fact]
    public void Catalog_DomainQueryListsCannotBeMutated()
    {
        var patientQueries = ChatAssistantQueryCatalog.Domains["paciente_medico"];

        Assert.IsAssignableFrom<System.Collections.ObjectModel.ReadOnlyCollection<string>>(patientQueries);
        Assert.Throws<System.NotSupportedException>(() =>
            ((System.Collections.Generic.IList<string>)patientQueries)[0] = "invented_query");
        Assert.Equal(34, ChatAssistantQueryCatalog.TotalQueryCount);
    }

    [Theory]
    [InlineData("paciente_documentos", "documentos_disponibles", true)]
    [InlineData("paciente_documentos", "descarga_pdf_documento", true)]
    [InlineData("paciente_documentos", "generar_excel_aleatorio", false)]
    [InlineData("inventario_total", "inventario_completo_desconocido", false)]
    [InlineData("dominio_inventado", "documentos_disponibles", false)]
    public void IsAllowed_RejectsAnyQueryOutsideTheCatalog(string domain, string query, bool expected)
    {
        Assert.Equal(expected, ChatAssistantQueryCatalog.IsAllowed(domain, query));
    }
}
