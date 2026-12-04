using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// ANOTACIONES DE CADA SEMANA (Android)
// ============================================================================
//
// Un texto libre por semana y por perfil, por la fecha de su martes: la misma
// tabla y la misma regla que en Windows (SincroCompartido/AnotacionesSemana).
// Este móvil lee y escribe solo las de su perfil: las de la esposa en el suyo,
// las del SC en el de él.

public static partial class DatabaseHelper
{
    /// <summary>El perfil de las anotaciones de este móvil.</summary>
    public static string PerfilAnotaciones =>
        SCCosmos.Mobile.Services.PerfilAccesoService.EsEsposa
            ? AnotacionesSemana.PerfilEsposa
            : AnotacionesSemana.PerfilSC;


    public static string ObtenerAnotacionesSemana(
        DateTime martes)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return AnotacionesSemana.Leer(
            connection,
            martes,
            PerfilAnotaciones);
    }


    public static void GuardarAnotacionesSemana(
        DateTime martes,
        string? texto)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        AnotacionesSemana.Guardar(
            connection,
            martes,
            PerfilAnotaciones,
            texto);
    }
}
