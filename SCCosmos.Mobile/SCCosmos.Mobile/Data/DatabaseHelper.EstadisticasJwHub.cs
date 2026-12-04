using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// ESTADÍSTICAS DE JW HUB (Android)
// ============================================================================
//
// Lo que JW Hub muestra de cada congregación y mes (Field Service): la misma
// tabla y la misma regla que en Windows (SincroCompartido/EstadisticasJwHub).

public static partial class DatabaseHelper
{
    /// <summary>Los meses de una congregación (o de todas), del más reciente al más antiguo.</summary>
    public static List<EstadisticasJwHub.Mes> ObtenerEstadisticasJwHub(
        string? congreCodigo = null)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return EstadisticasJwHub.Leer(
            connection,
            string.IsNullOrWhiteSpace(congreCodigo)
                ? null
                : congreCodigo.Trim());
    }


    /// <summary>Guarda los meses leídos de JW Hub; devuelve cuántos han cambiado.</summary>
    public static int GuardarEstadisticasJwHub(
        IEnumerable<EstadisticasJwHub.Mes> meses)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using SqliteTransaction transaccion =
            connection.BeginTransaction();

        int escritos =
            EstadisticasJwHub.Guardar(
                connection,
                meses);

        transaccion.Commit();

        return escritos;
    }
}
