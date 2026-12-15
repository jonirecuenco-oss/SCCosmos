using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// DESPLAZAR SEMANAS DEL CALENDARIO (Android), como en Windows
// ============================================================================
//
// Lo común: SincroCompartido/DesplazarSemanas.cs.

public static partial class DatabaseHelper
{
    /// <summary>Las semanas con actividad desde esa (para elegir «hasta»).</summary>
    public static List<(DateTime Martes, string Actividades)>
        SemanasConActividadDesde(
            DateTime desde)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return DesplazarSemanas.SemanasConActividad(
            connection,
            desde);
    }


    /// <summary>Lo que pasaría (aplicar: false) o lo hace.</summary>
    public static DesplazarSemanas.Resultado
        DesplazarSemanasMobile(
            DateTime desde,
            DateTime? hasta,
            int sentido,
            bool aplicar)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return aplicar
            ? DesplazarSemanas.Aplicar(
                connection,
                desde,
                hasta,
                sentido,
                DateTime.Today)
            : DesplazarSemanas.Simular(
                connection,
                desde,
                hasta,
                sentido,
                DateTime.Today);
    }
}
