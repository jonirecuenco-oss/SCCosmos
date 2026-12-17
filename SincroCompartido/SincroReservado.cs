using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LO QUE NO SALE DE LOS DISPOSITIVOS DEL SUPERINTENDENTE
//
// «Archivos judiciales», «Asuntos complejos», «Hermanos con potencial» y
// «Problemas pendientes», del Archivo del circuito: sus listas, sus archivos y
// sus carpetas (el nombre ya dice algo). No llegan al dispositivo de su esposa.
//
// En la sincronización de siempre, por la red y por la carpeta, de estas
// filas solo va un aviso sin contenido (tipo «P»), que nadie guarda. El
// contenido va aparte, en mensajes «reservado»: solo por conexión directa y
// solo a quien dice en el saludo que es del superintendente. Quien no lo dice
// (el de ella, o uno sin actualizar) no lo recibe.
// =============================================================

/// <summary>De quién es un dispositivo, para la sincronización.</summary>
public enum PerfilSincro
{
    /// <summary>Aún sin perfil, o sin su código: no recibe lo reservado.</summary>
    SinPerfil,

    Superintendente,

    /// <summary>Tampoco lo recibe y, si tuviera algo de antes, se quita.</summary>
    Esposa
}


public static class SincroReservado
{
    /// <summary>Lo que dice en el saludo un dispositivo del superintendente.</summary>
    public const string EnElSaludo = "SC";

    /// <summary>El tipo de los cambios que se anuncian sin su contenido.</summary>
    public const string Aviso = "P";

    private const string TablaArchivos = "Documentos";
    private const string TablaCarpetas = "Configuracion";


    /// <summary>Si esa fila es de una sección reservada.</summary>
    /// <param name="secciones">La sección de cada carpeta propia (Secciones): solo se pide si hace falta.</param>
    /// <param name="sinSaberlo">
    /// La respuesta para un archivo de una carpeta que aún no ha llegado. Al enviarlo, sí: ante la duda no
    /// sale. Al recibirlo, no: si fuera reservado habría llegado sin contenido.
    /// </param>
    internal static bool Es(string tabla, IReadOnlyDictionary<string, object?> fila, Func<Dictionary<string, string>> secciones, bool sinSaberlo)
    {
        string Texto(string columna) => fila.TryGetValue(columna, out object? valor) ? valor as string ?? "" : "";

        if (string.Equals(tabla, TablaArchivos, StringComparison.OrdinalIgnoreCase))
        {
            return Texto("Categoria") is var categoria
                && categoria.StartsWith(ArchivoCircuitoDatos.PrefijoCategoria, StringComparison.Ordinal)
                && EsDestino(categoria[ArchivoCircuitoDatos.PrefijoCategoria.Length..], secciones, sinSaberlo);
        }

        if (!string.Equals(tabla, TablaCarpetas, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string clave = Texto("Clave");

        return ArchivoCircuitoDatos.ListasReservadas.Any(l => clave.StartsWith(l, StringComparison.Ordinal))
            || (clave.StartsWith(ArchivoCircuitoDatos.ClaveCarpeta, StringComparison.Ordinal)
                && ArchivoCircuitoDatos.SeccionesReservadas.Contains(SeccionDe(Texto("Valor"))));
    }

    private static bool EsDestino(string destino, Func<Dictionary<string, string>> secciones, bool sinSaberlo)
    {
        // Solo las carpetas propias («f-…») dependen de su sección; las del calendario («c794|2026-05») son de «S-303 y S-2».
        if (!destino.StartsWith("f-", StringComparison.Ordinal))
        {
            return ArchivoCircuitoDatos.SeccionesReservadas.Contains(destino);
        }

        return secciones().TryGetValue(destino, out string? seccion)
            ? ArchivoCircuitoDatos.SeccionesReservadas.Contains(seccion)
            : sinSaberlo;
    }

    private static string SeccionDe(string datos)
    {
        try
        {
            return JsonNode.Parse(datos) is JsonObject carpeta ? ArchivoCircuitoDatos.Texto(carpeta, "seccion") : "";
        }
        catch (System.Text.Json.JsonException)
        {
            return "";
        }
    }

    // En un dispositivo que no guarda lo reservado, las carpetas reservadas de las que ha sabido: sus archivos
    // pueden llegar después (de un dispositivo sin actualizar) y, sin la carpeta, no se sabría de dónde son.
    private const string EstadoCarpeta = "CarpetaReservada::";

    /// <summary>Si esa fila es una carpeta, la recuerda como reservada y devuelve cuál es; si no, null.</summary>
    internal static string? RecordarCarpeta(SqliteConnection conexion, SqliteTransaction transaccion, string tabla, string clave)
    {
        if (!string.Equals(tabla, TablaCarpetas, StringComparison.OrdinalIgnoreCase)
            || !clave.StartsWith(ArchivoCircuitoDatos.ClaveCarpeta, StringComparison.Ordinal))
        {
            return null;
        }

        string carpeta = clave[ArchivoCircuitoDatos.ClaveCarpeta.Length..];

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = "INSERT OR IGNORE INTO SCCosmos_SincroEstado (Clave, Valor) VALUES ($clave, '1');";
        cmd.Parameters.AddWithValue("$clave", EstadoCarpeta + carpeta);
        cmd.ExecuteNonQuery();

        return carpeta;
    }

    /// <summary>La sección de cada carpeta propia del Archivo del circuito (y las reservadas que se recuerdan).</summary>
    internal static Dictionary<string, string> Secciones(SqliteConnection conexion, SqliteTransaction? transaccion = null)
    {
        var secciones = new Dictionary<string, string>();

        using (SqliteCommand recordadas = conexion.CreateCommand())
        {
            recordadas.Transaction = transaccion;
            recordadas.CommandText = $"SELECT substr(Clave, {EstadoCarpeta.Length + 1}) FROM SCCosmos_SincroEstado WHERE substr(Clave, 1, {EstadoCarpeta.Length}) = '{EstadoCarpeta}';";

            using SqliteDataReader suyas = recordadas.ExecuteReader();

            while (suyas.Read())
            {
                secciones[suyas.GetString(0)] = ArchivoCircuitoDatos.SeccionesReservadas.First();
            }
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"SELECT Clave, COALESCE(Valor, '') FROM {TablaCarpetas} WHERE substr(Clave, 1, length($prefijo)) = $prefijo;";
        cmd.Parameters.AddWithValue("$prefijo", ArchivoCircuitoDatos.ClaveCarpeta);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            secciones[lector.GetString(0)[ArchivoCircuitoDatos.ClaveCarpeta.Length..]] = SeccionDe(lector.GetString(1));
        }

        return secciones;
    }

    /// <summary>Las filas reservadas que hay en esta base: su tabla y su clave, como en el registro de cambios.</summary>
    internal static List<(string Tabla, string Clave)> Filas(SqliteConnection conexion, SqliteTransaction? transaccion = null)
    {
        Dictionary<string, string> secciones = Secciones(conexion, transaccion);

        // (Una carpeta recordada que ya no está no molesta: no tiene fila ni cambio.)
        List<(string Tabla, string Clave)> filas = secciones
            .Where(c => ArchivoCircuitoDatos.SeccionesReservadas.Contains(c.Value))
            .Select(c => (TablaCarpetas, ArchivoCircuitoDatos.ClaveCarpeta + c.Key))
            .ToList();

        foreach (string lista in ArchivoCircuitoDatos.ListasReservadas)
        {
            using SqliteCommand suyas = conexion.CreateCommand();
            suyas.Transaction = transaccion;
            suyas.CommandText = $"SELECT Clave FROM {TablaCarpetas} WHERE substr(Clave, 1, length($prefijo)) = $prefijo;";
            suyas.Parameters.AddWithValue("$prefijo", lista);

            using SqliteDataReader claves = suyas.ExecuteReader();

            while (claves.Read())
            {
                filas.Add((TablaCarpetas, claves.GetString(0)));
            }
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"SELECT Id, Categoria FROM {TablaArchivos} WHERE substr(Categoria, 1, length($prefijo)) = $prefijo;";
        cmd.Parameters.AddWithValue("$prefijo", ArchivoCircuitoDatos.PrefijoCategoria);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            if (EsDestino(lector.GetString(1)[ArchivoCircuitoDatos.PrefijoCategoria.Length..], () => secciones, sinSaberlo: false))
            {
                filas.Add((TablaArchivos, lector.GetInt64(0).ToString(CultureInfo.InvariantCulture)));
            }
        }

        return filas;
    }
}
