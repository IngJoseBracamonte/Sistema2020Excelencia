using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace SistemaSatHospitalario.WebAPI.Infrastructure;

/// <summary>
/// Removes exact patient names from user/tool messages before any content reaches an LLM provider.
/// </summary>
public interface IPromptPatientNameRedactor
{
    Task<int> RedactKnownPatientNamesAsync(
        IList<JsonObject> messages,
        CancellationToken cancellationToken);
}
