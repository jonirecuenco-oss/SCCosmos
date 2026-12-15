#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// LAS ANOTACIONES DE CADA SEMANA
//
// Un texto libre por actividad del calendario y por perfil (lo que el SC
// quiere hacer en esa visita, esa asamblea…, y aparte lo de su esposa):
// cada uno ve y escribe solo las suyas (el PC es siempre el SC; el móvil,
// según su perfil). Van en su propia tabla, con la actividad (el Id de su
// fila de Semanas, el mismo en todos los dispositivos) y el perfil como
// clave: escribir una anotación no pisa los demás datos de la semana al
// sincronizar, y una semana con dos actividades (la asamblea del sábado y
// la del domingo, la visita del SC y la del SCS) tiene las de cada una. Al
// desplazar las semanas (DesplazarSemanas) van con su actividad.
//
// Hasta la v2.1.129 la clave era la fecha del martes («yyyy-MM-dd») y las
// actividades de una misma semana compartían la anotación: Migrar las
// pasa a cada actividad de su semana.
// ============================================================

public static class AnotacionesSemana
{
    public const string Tabla = "AnotacionesSemana";

    public const string PerfilSC = "SC";

    public const string PerfilEsposa = "Esposa";

    public const string CrearTabla =
        "CREATE TABLE IF NOT EXISTS AnotacionesSemana ( Semana TEXT, Perfil TEXT, Texto TEXT, Fecha TEXT, PRIMARY KEY(Semana, Perfil) )";

    private const string PrefijoCategoria = "Anotaciones de la semana|";

    /// <summary>La clave de una actividad del calendario: el Id de su fila de Semanas.</summary>
    public static string Clave(long semanaId) =>
        semanaId.ToString(CultureInfo.InvariantCulture);

    // La de antes (la fecha del martes): solo para Migrar.
    private static string ClaveFecha(DateTime martes) =>
        martes.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// La categoría de los archivos de la anotación de esa actividad y perfil en Documentos (con su
    /// contenido: se sincronizan como los demás documentos).
    /// </summary>
    public static string CategoriaArchivos(long semanaId, string perfil) =>
        $"{PrefijoCategoria}{Clave(semanaId)}|{perfil}";

    /// <summary>La anotación de esa actividad y perfil («» si no hay o la actividad aún no está guardada).</summary>
    public static string Leer(SqliteConnection conexion, long semanaId, string perfil)
    {
        if (semanaId <= 0)
        {
            return "";
        }

        try
        {
            using SqliteCommand cmd = conexion.CreateCommand();
            cmd.CommandText = $"SELECT COALESCE(Texto, '') FROM {Tabla} WHERE Semana = $semana AND Perfil = $perfil;";
            cmd.Parameters.AddWithValue("$semana", Clave(semanaId));
            cmd.Parameters.AddWithValue("$perfil", perfil);
            return cmd.ExecuteScalar() as string ?? "";
        }
        catch (SqliteException)
        {
            // Una base que aún no ha arrancado con esta versión no tiene la tabla.
            return "";
        }
    }

    /// <summary>
    /// Guarda la anotación de esa actividad y perfil; solo escribe si cambia (para no sincronizar
    /// lo mismo). La actividad tiene que estar guardada (ActividadParaAnotar).
    /// </summary>
    public static void Guardar(SqliteConnection conexion, long semanaId, string perfil, string? texto)
    {
        if (semanaId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(semanaId), "La semana aún no está guardada en el calendario.");
        }

        string limpio = (texto ?? "").Trim();

        if (limpio == Leer(conexion, semanaId, perfil))
        {
            return;
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO {Tabla} (Semana, Perfil, Texto, Fecha) VALUES ($semana, $perfil, $texto, $fecha)
            ON CONFLICT(Semana, Perfil) DO UPDATE SET Texto = excluded.Texto, Fecha = excluded.Fecha;
            """;
        cmd.Parameters.AddWithValue("$semana", Clave(semanaId));
        cmd.Parameters.AddWithValue("$perfil", perfil);
        cmd.Parameters.AddWithValue("$texto", limpio);
        cmd.Parameters.AddWithValue("$fecha", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Las actividades guardadas de la semana de ese martes, por orden (el de su Id, como en el
    /// Calendario), con un nombre para distinguirlas (NombreActividad). Vacía si no tiene ninguna.
    /// </summary>
    public static List<(long Id, string Nombre)> ActividadesDeLaSemana(SqliteConnection conexion, DateTime martes) =>
        ActividadesDeLaSemana(conexion, null, martes);

    private static List<(long Id, string Nombre)> ActividadesDeLaSemana(SqliteConnection conexion, SqliteTransaction? transaccion, DateTime martes)
    {
        var actividades = new List<(long Id, string Nombre)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            SELECT Id, Actividad, Congregacion, Tipo, FechaAsamblea FROM Semanas
            WHERE date(FechaMartes) = $fecha
            ORDER BY Id;
            """;
        cmd.Parameters.AddWithValue("$fecha", ClaveFecha(martes));

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            string Texto(int i) => lector.IsDBNull(i) ? "" : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture) ?? "";

            actividades.Add((lector.GetInt64(0), NombreActividad(Texto(1), Texto(2), Texto(3), Texto(4))));
        }

        return actividades;
    }

    /// <summary>
    /// Para distinguir las actividades de una semana: «Visita SC · Congregación», «Asamblea de
    /// circuito · Sábado 3 de abril», «Vacaciones»…
    /// </summary>
    public static string NombreActividad(string? actividad, string? congregacion, string? tipo, string? fechaAsamblea)
    {
        string a = (actividad ?? "").Trim();
        string t = (tipo ?? "").Trim();

        if (a.Length == 0)
        {
            return "Sin actividad";
        }

        // El tipo de visita dice más que «Visita».
        string nombre = t.Length > 0 && t.StartsWith(a, StringComparison.OrdinalIgnoreCase) ? t : a;

        foreach (string? detalle in new[] { congregacion, fechaAsamblea })
        {
            if (!string.IsNullOrWhiteSpace(detalle))
            {
                nombre += " · " + detalle.Trim();
            }
        }

        return nombre;
    }

    /// <summary>
    /// La actividad de esa semana en la que anotar cuando no se sabe cuál (la primera); si la
    /// semana no tiene ninguna guardada, se guarda una vacía (la anotación necesita su fila).
    /// </summary>
    public static long ActividadParaAnotar(SqliteConnection conexion, DateTime martes)
    {
        List<(long Id, string Nombre)> actividades = ActividadesDeLaSemana(conexion, martes);

        if (actividades.Count > 0)
        {
            return actividades[0].Id;
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo, Acompanante, Alojamiento)
            VALUES ($fecha, '', '', '', '', '');
            SELECT last_insert_rowid();
            """;
        // Como lo guardan el PC y el móvil (un DateTime: «yyyy-MM-dd 00:00:00»).
        cmd.Parameters.AddWithValue("$fecha", martes.Date);
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Las anotaciones de antes (por la fecha del martes) pasan a cada actividad guardada de su
    /// semana (sin pisar las que ya tengan, salvo que sean más antiguas) y sus archivos, a la
    /// primera. Las de una semana sin actividades guardadas esperan (puede que aún no hayan
    /// llegado). Al arrancar y al recibir cambios (SincroAlmacen.AplicarLote). Devuelve cuántas pasan.
    /// </summary>
    public static int Migrar(SqliteConnection conexion)
    {
        try
        {
            var antiguas = new List<(string Semana, string Perfil, string Texto, string Fecha)>();

            using (SqliteCommand leer = conexion.CreateCommand())
            {
                leer.CommandText = $"""
                    SELECT Semana, Perfil, COALESCE(Texto, ''), COALESCE(Fecha, '') FROM {Tabla}
                    WHERE Semana GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]';
                    """;

                using SqliteDataReader lector = leer.ExecuteReader();

                while (lector.Read())
                {
                    antiguas.Add((lector.GetString(0), lector.GetString(1), lector.GetString(2), lector.GetString(3)));
                }
            }

            var archivos = new List<string>();

            try
            {
                using SqliteCommand leer = conexion.CreateCommand();
                leer.CommandText = $"""
                    SELECT DISTINCT Categoria FROM Documentos
                    WHERE Categoria GLOB '{PrefijoCategoria}[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]|*';
                    """;

                using SqliteDataReader lector = leer.ExecuteReader();

                while (lector.Read())
                {
                    archivos.Add(lector.GetString(0));
                }
            }
            catch (SqliteException)
            {
                // Sin Documentos todavía: solo el texto.
            }

            if (antiguas.Count == 0 && archivos.Count == 0)
            {
                return 0;
            }

            // Las nuevas se anotan como cambio: un dispositivo nuevo las recibe con el historial (el de
            // las antiguas ya no las trae: se envían las filas como están). Quitar las antiguas y pasar
            // sus archivos, no (como RellenarCreditoDesdeNotas en EsquemaBase): cada dispositivo lo hace
            // con las suyas, uno sin actualizar sigue viendo las suyas, y los archivos no se reenvían
            // enteros. En una transacción: si algo falla, no queda nada a medias (ni el silencio
            // puesto) y se repite en el siguiente arranque.
            using SqliteTransaction transaccion = conexion.BeginTransaction();

            void Ejecutar(string sql, params (string Nombre, object Valor)[] parametros)
            {
                using SqliteCommand cmd = conexion.CreateCommand();
                cmd.Transaction = transaccion;
                cmd.CommandText = sql;

                foreach (var (nombre, valor) in parametros)
                {
                    cmd.Parameters.AddWithValue(nombre, valor);
                }

                cmd.ExecuteNonQuery();
            }

            int pasadas = 0;
            var quitar = new List<(string Semana, string Perfil)>();

            foreach (var antigua in antiguas)
            {
                if (!DateTime.TryParseExact(antigua.Semana, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime martes))
                {
                    continue;
                }

                List<(long Id, string Nombre)> actividades = ActividadesDeLaSemana(conexion, transaccion, martes);

                if (actividades.Count == 0)
                {
                    continue;
                }

                // Sin pisar una más reciente (la de un dispositivo sin actualizar, escrita después
                // de pasar las suyas, sí: es lo último que se escribió).
                foreach (var (id, _) in actividades)
                {
                    Ejecutar(
                        $"""
                        INSERT INTO {Tabla} (Semana, Perfil, Texto, Fecha) VALUES ($semana, $perfil, $texto, $fecha)
                        ON CONFLICT(Semana, Perfil) DO UPDATE SET Texto = excluded.Texto, Fecha = excluded.Fecha
                        WHERE excluded.Fecha > COALESCE({Tabla}.Fecha, '');
                        """,
                        ("$semana", Clave(id)), ("$perfil", antigua.Perfil), ("$texto", antigua.Texto), ("$fecha", antigua.Fecha));
                }

                quitar.Add((antigua.Semana, antigua.Perfil));
                pasadas++;
            }

            // Desde aquí, sin anotarse.
            Ejecutar("CREATE TABLE IF NOT EXISTS SCCosmos_Silencio (Id INTEGER PRIMARY KEY);");
            Ejecutar("INSERT OR IGNORE INTO SCCosmos_Silencio (Id) VALUES (1);");

            foreach (var (semana, perfil) in quitar)
            {
                Ejecutar($"DELETE FROM {Tabla} WHERE Semana = $semana AND Perfil = $perfil;", ("$semana", semana), ("$perfil", perfil));
            }

            foreach (string categoria in archivos)
            {
                // «Anotaciones de la semana|yyyy-MM-dd|Perfil»
                string[] partes = categoria.Split('|');

                if (partes.Length != 3
                    || !DateTime.TryParseExact(partes[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime martes))
                {
                    continue;
                }

                List<(long Id, string Nombre)> actividades = ActividadesDeLaSemana(conexion, transaccion, martes);

                if (actividades.Count > 0)
                {
                    Ejecutar("UPDATE Documentos SET Categoria = $nueva WHERE Categoria = $antigua;",
                        ("$nueva", CategoriaArchivos(actividades[0].Id, partes[2])), ("$antigua", categoria));
                }
            }

            Ejecutar("DELETE FROM SCCosmos_Silencio;");
            transaccion.Commit();
            return pasadas;
        }
        catch (Exception)
        {
            // Va al arrancar: nunca debe impedirlo. Sin Semanas o sin la tabla todavía, se
            // intentará en el siguiente arranque.
            return 0;
        }
    }
}
