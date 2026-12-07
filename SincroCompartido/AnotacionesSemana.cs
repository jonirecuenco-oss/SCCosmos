#nullable enable

using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// LAS ANOTACIONES DE CADA SEMANA
//
// Un texto libre por semana y por perfil (lo que el SC quiere hacer en
// esa visita, esa asamblea…, y aparte lo de su esposa): cada uno ve y
// escribe solo las suyas (el PC es siempre el SC; el móvil, según su
// perfil). Van en su propia tabla, con la semana (la fecha de su martes,
// «yyyy-MM-dd») y el perfil como clave: la misma semana en dos
// dispositivos es la misma fila, y escribir una anotación no pisa los
// demás datos de la semana al sincronizar.
// ============================================================

public static class AnotacionesSemana
{
    public const string Tabla = "AnotacionesSemana";

    public const string PerfilSC = "SC";

    public const string PerfilEsposa = "Esposa";

    public const string CrearTabla =
        "CREATE TABLE IF NOT EXISTS AnotacionesSemana ( Semana TEXT, Perfil TEXT, Texto TEXT, Fecha TEXT, PRIMARY KEY(Semana, Perfil) )";

    /// <summary>La clave de la semana: la fecha de su martes.</summary>
    public static string Clave(DateTime martes) =>
        martes.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// La categoría de los archivos de la anotación de esa semana y perfil en Documentos (con su
    /// contenido: se sincronizan como los demás documentos).
    /// </summary>
    public static string CategoriaArchivos(DateTime martes, string perfil) =>
        $"Anotaciones de la semana|{Clave(martes)}|{perfil}";

    /// <summary>La anotación de la semana de ese perfil («» si no hay).</summary>
    public static string Leer(SqliteConnection conexion, DateTime martes, string perfil)
    {
        try
        {
            using SqliteCommand cmd = conexion.CreateCommand();
            cmd.CommandText = $"SELECT COALESCE(Texto, '') FROM {Tabla} WHERE Semana = $semana AND Perfil = $perfil;";
            cmd.Parameters.AddWithValue("$semana", Clave(martes));
            cmd.Parameters.AddWithValue("$perfil", perfil);
            return cmd.ExecuteScalar() as string ?? "";
        }
        catch (SqliteException)
        {
            // Una base que aún no ha arrancado con esta versión no tiene la tabla.
            return "";
        }
    }

    /// <summary>Guarda la anotación de la semana de ese perfil; solo escribe si cambia (para no sincronizar lo mismo).</summary>
    public static void Guardar(SqliteConnection conexion, DateTime martes, string perfil, string? texto)
    {
        string limpio = (texto ?? "").Trim();

        if (limpio == Leer(conexion, martes, perfil))
        {
            return;
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO {Tabla} (Semana, Perfil, Texto, Fecha) VALUES ($semana, $perfil, $texto, $fecha)
            ON CONFLICT(Semana, Perfil) DO UPDATE SET Texto = excluded.Texto, Fecha = excluded.Fecha;
            """;
        cmd.Parameters.AddWithValue("$semana", Clave(martes));
        cmd.Parameters.AddWithValue("$perfil", perfil);
        cmd.Parameters.AddWithValue("$texto", limpio);
        cmd.Parameters.AddWithValue("$fecha", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }
}
