using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;
using SCCosmos.Mobile.Services;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// QUÉ HAY GUARDADO DE CADA VISITA (Android)
// ============================================================================
//
// La regla es la de Windows (SincroCompartido/VisitasGuardadas). Con el
// perfil limitado solo cuenta lo que puede ver.

public static partial class DatabaseHelper
{
    /// <summary>
    /// Las visitas de cada congregación (por su nombre), con lo que hay de cada una. Si no se
    /// pudiera leer, vacío: el Calendario y Circuito no dejan de cargar por los enlaces.
    /// </summary>
    public static Dictionary<string, List<VisitaGuardada>> ObtenerVisitasGuardadas()
    {
        try
        {
            return EnArchivo(c =>
                VisitasGuardadas.Leer(
                    c,
                    PerfilAccesoService.AccesoCompleto,
                    PerfilAnotaciones));
        }
        catch (SqliteException ex)
        {
            RegistroErrores.Anotar(
                ex,
                "Visitas.Guardadas");

            return new Dictionary<string, List<VisitaGuardada>>();
        }
    }


    /// <summary>Los archivos de las anotaciones de esa semana (se suben en Windows).</summary>
    public static List<(int Id, string Nombre)> ObtenerArchivosAnotacionesSemana(
        long semanaId) =>
        EnArchivo(c =>
            ArchivoCircuitoDatos.DeCategoria(
                c,
                AnotacionesSemana.CategoriaArchivos(
                    semanaId,
                    PerfilAnotaciones)));
}
