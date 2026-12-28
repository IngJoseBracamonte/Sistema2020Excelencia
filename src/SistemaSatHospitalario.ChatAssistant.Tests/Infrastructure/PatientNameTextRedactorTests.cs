using System.Collections.Generic;
using SistemaSatHospitalario.WebAPI.Infrastructure;
using Xunit;

namespace SistemaSatHospitalario.ChatAssistant.Tests.Infrastructure;

public class PatientNameTextRedactorTests
{
    [Theory]
    [InlineData("¿Cuánto debe María Pérez?", "MARIA PEREZ", "¿Cuánto debe [NOMBRE_REDACTADO]?")]
    [InlineData("Cuenta de JOSE RAMIREZ", "José Ramírez", "Cuenta de [NOMBRE_REDACTADO]")]
    [InlineData("Paciente: Maria-Perez", "María Pérez", "Paciente: [NOMBRE_REDACTADO]")]
    public void Redact_ReplacesKnownNames_WithoutDependingOnAccentsOrCase(
        string prompt,
        string knownName,
        string expected)
    {
        var result = PatientNameTextRedactor.Redact(prompt, new[] { knownName });

        Assert.Equal(expected, result.Text);
        Assert.Equal(1, result.RedactedCount);
    }

    [Fact]
    public void Redact_HandlesEmojiAndSurrogatePairsWithoutThrowing()
    {
        var result = PatientNameTextRedactor.Redact(
            "🙂 ¿Cuánto debe María Pérez?",
            new[] { "María Pérez" });

        Assert.Equal("🙂 ¿Cuánto debe [NOMBRE_REDACTADO]?", result.Text);
        Assert.Equal(1, result.RedactedCount);
    }

    [Fact]
    public void Redact_DoesNotReplacePartialWordsOrUnknownNames()
    {
        var result = PatientNameTextRedactor.Redact(
            "Mariana preguntó por María Perezada y Juan Desconocido.",
            new[] { "María Pérez" });

        Assert.Equal("Mariana preguntó por María Perezada y Juan Desconocido.", result.Text);
        Assert.Equal(0, result.RedactedCount);
    }

    [Fact]
    public void Redact_ReplacesAllOccurrences_AndPrefersTheLongestName()
    {
        var result = PatientNameTextRedactor.Redact(
            "María Pérez debe revisar la cuenta de María.",
            new[] { "María Pérez", "José Ramírez" });

        Assert.Equal("[NOMBRE_REDACTADO] debe revisar la cuenta de [NOMBRE_REDACTADO].", result.Text);
        Assert.Equal(2, result.RedactedCount);
    }

    [Fact]
    public void Redact_MatchesFirstAndSurnameWhenStoredNameContainsAMiddleName()
    {
        var result = PatientNameTextRedactor.Redact(
            "¿Cuánto debe María Pérez?",
            new[] { "María del Carmen Pérez" });

        Assert.Equal("¿Cuánto debe [NOMBRE_REDACTADO]?", result.Text);
        Assert.Equal(1, result.RedactedCount);
    }

    [Fact]
    public void Redact_MatchesNameAndSurnameWhenStoredInReverseOrder()
    {
        var result = PatientNameTextRedactor.Redact(
            "¿Cuánto debe María Pérez?",
            new[] { "Pérez María", "Pérez Ana" });

        Assert.Equal("¿Cuánto debe [NOMBRE_REDACTADO]?", result.Text);
        Assert.Equal(1, result.RedactedCount);
    }

    [Fact]
    public void Redact_MasksSingleNameTokensEvenWhenSharedAcrossPatients()
    {
        var unique = PatientNameTextRedactor.Redact(
            "¿Cuánto debe María?",
            new[] { "María Pérez", "José Ramírez" });
        var common = PatientNameTextRedactor.Redact(
            "¿Cuánto debe María?",
            new[] { "María Pérez", "María Rojas" });

        Assert.Equal("¿Cuánto debe [NOMBRE_REDACTADO]?", unique.Text);
        Assert.Equal("¿Cuánto debe [NOMBRE_REDACTADO]?", common.Text);
    }

    [Fact]
    public void Redact_LeavesTextUnchangedWhenNoKnownNamesExist()
    {
        const string prompt = "Consulta el saldo pendiente de la cuenta abierta.";

        var result = PatientNameTextRedactor.Redact(prompt, new List<string?>());

        Assert.Equal(prompt, result.Text);
        Assert.Equal(0, result.RedactedCount);
    }
}
