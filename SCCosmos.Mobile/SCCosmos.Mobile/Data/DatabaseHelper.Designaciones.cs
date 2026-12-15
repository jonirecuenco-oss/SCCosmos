using Microsoft.Data.Sqlite;

using SCCosmos.Mobile.Models;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// DESIGNACIONES DE JW HUB (Personas.Designaciones), como en Windows
//
// Las escribe solo la sincronización con JW Hub, directamente en la ficha
// actual de cada persona. Lo común: SincroCompartido/DesignacionesPersona.cs.
// ============================================================================

public static partial class DatabaseHelper
{
    /// <summary>Las de las personas leídas en JW Hub (por su nombre de JW Hub). Devuelve cuántas fichas cambian.</summary>
    public static int GuardarDesignacionesJwHubMobile(IEnumerable<Persona> leidas)
    {
        using var connection =
            new SqliteConnection(ConnectionString);

        connection.Open();

        return DesignacionesPersona.Guardar(
            connection,
            leidas
                .Where(p => p is not null)
                .Select(p => ((string?)p.NombreJWHub, p.Designaciones))
                .ToList());
    }
}
