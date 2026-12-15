using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// ANOTACIONES DE CADA SEMANA (Android)
// ============================================================================
//
// Un texto libre por actividad del calendario (el Id de su semana) y por
// perfil: la misma tabla y la misma regla que en Windows
// (SincroCompartido/AnotacionesSemana). Este móvil lee y escribe solo las de
// su perfil: las de la esposa en el suyo, las del SC en el de él.

public static partial class DatabaseHelper
{
    /// <summary>El perfil de las anotaciones de este móvil.</summary>
    public static string PerfilAnotaciones =>
        SCCosmos.Mobile.Services.PerfilAccesoService.EsEsposa
            ? AnotacionesSemana.PerfilEsposa
            : AnotacionesSemana.PerfilSC;


    /// <summary>Las de esa actividad («» si no hay o aún no está guardada).</summary>
    public static string ObtenerAnotacionesSemana(
        long semanaId)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return AnotacionesSemana.Leer(
            connection,
            semanaId,
            PerfilAnotaciones);
    }


    public static void GuardarAnotacionesSemana(
        long semanaId,
        string? texto)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        AnotacionesSemana.Guardar(
            connection,
            semanaId,
            PerfilAnotaciones,
            texto);
    }


    /// <summary>
    /// Las actividades guardadas de la semana de ese martes, cada una con su nombre y sus
    /// anotaciones de este perfil (Inicio).
    /// </summary>
    public static List<(long Id, string Nombre, string Texto)>
        ObtenerAnotacionesDeLaSemana(
            DateTime martes)
    {
        try
        {
            using var connection =
                new SqliteConnection(
                    ConnectionString);

            connection.Open();

            return AnotacionesSemana
                .ActividadesDeLaSemana(
                    connection,
                    martes)
                .Select(a => (
                    a.Id,
                    a.Nombre,
                    AnotacionesSemana.Leer(
                        connection,
                        a.Id,
                        PerfilAnotaciones)))
                .ToList();
        }
        catch (SqliteException)
        {
            // Inicio no deja de cargar por las anotaciones.
            return new List<(long Id, string Nombre, string Texto)>();
        }
    }


    /// <summary>
    /// La actividad de esa semana en la que anotar (la primera); si no tiene ninguna
    /// guardada, se guarda una vacía.
    /// </summary>
    public static long ActividadParaAnotar(
        DateTime martes)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return AnotacionesSemana.ActividadParaAnotar(
            connection,
            martes);
    }
}
