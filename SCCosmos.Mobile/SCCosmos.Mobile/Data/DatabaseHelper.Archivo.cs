using Microsoft.Data.Sqlite;

using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// ARCHIVO DEL CIRCUITO (Android)
// ============================================================================
//
// Todo está en la base, como en Windows (ArchivoCircuitoDatos), y se sincroniza.

public static partial class DatabaseHelper
{
    /// <summary>Hace algo con la base abierta y devuelve lo que dé.</summary>
    public static T EnArchivo<T>(Func<SqliteConnection, T> hacer)
    {
        using var conexion = new SqliteConnection(ConnectionString);
        conexion.Open();
        return hacer(conexion);
    }

    public static void EnArchivo(Action<SqliteConnection> hacer) =>
        EnArchivo(conexion =>
        {
            hacer(conexion);
            return true;
        });


    private const string ArchivoAntiguoPasado = "ArchivoCircuito_CarpetaPasada";

    /// <summary>
    /// Hasta la v2.1.144 el Archivo estaba en la carpeta sincronizada: lo que haya allí pasa a la base
    /// (una vez; repetirlo, o hacerlo también en el PC, no duplica nada).
    /// </summary>
    public static async Task PasarArchivoAntiguoAsync()
    {
        if (Preferences.Default.Get(ArchivoAntiguoPasado, false)
            || !Services.SyncFolderService.EstaConfigurada)
        {
            return;
        }

        string raiz = ObtenerConfiguracion("RutaArchivoCircuito", "").Trim();
        string fisicos = raiz.Length == 0 ? "ArchivosGuardados" : raiz.TrimEnd('/') + "/ArchivosGuardados";

        Task<string> Leer(string nombre) => Services.SyncFolderService.LeerTextoAsync(raiz, nombre);

        string secciones = await Leer("Archivo_SeccionesVFS.json");
        string carpetas = await Leer("Archivo_CarpetasVFS.json");
        string archivos = await Leer("Archivo_FicherosVFS.json");
        string potencial = await Leer("Archivo_HermanosPotencial.json");
        string problemas = await Leer("Archivo_ProblemasPendientes.json");

        await Task.Run(() => EnArchivo(conexion => ArchivoCircuitoDatos.Migrar(
            conexion, secciones, carpetas, archivos, potencial, problemas,
            nombre => Services.SyncFolderService.LeerArchivoAsync(fisicos, nombre).GetAwaiter().GetResult())));

        Preferences.Default.Set(ArchivoAntiguoPasado, true);
    }
}