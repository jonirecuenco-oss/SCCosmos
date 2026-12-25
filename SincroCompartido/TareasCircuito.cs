#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// TAREAS DE CIRCUITO
//
// Lo que eran alertas de preparación (el S-302 y la documentación
// de cada visita, el recordatorio de la asamblea y el mensaje al
// representante de Betel) son tareas de la pestaña «Circuito»: se
// crean el día en que salía la alerta (con los plazos de la página
// Avisos), con un aviso a las 9:00, y quedan hechas al marcar el
// envío en el Calendario o al completarlas a mano.
//
// Las crean los aparatos del SC (la esposa no las ve). Cada tarea
// creada deja en Configuración, que se sincroniza, una marca
// «TareaCircuito|{envío}|{Id}»: con ella no se vuelve a crear
// aunque se borre, y si dos aparatos la crean a la vez se queda
// una sola (la hecha o, si ninguna lo está, la de Id menor).
// ============================================================

public static class TareasCircuito
{
    public const string Categoria = "Circuito";

    // La pestaña de antes, con los mismos trámites: sus tareas pasan a Circuito.
    private const string CategoriaAntigua = "Calendario";

    // El aviso de la tarea: ese día, a esta hora.
    public const string HoraAviso = "09:00";

    private const string PrefijoMarca = "TareaCircuito|";

    // En la marca, lo que se generó (título, descripción y fecha) y si ya se completó sola.
    private const char Separador = '\u001f';

    private static readonly string[] Meses =
    {
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    };

    // Un envío del Calendario: de qué tipo (los de AjustesAvisos.DeCircuito), cuál (para la marca),
    // el martes de su semana, la tarea que le toca y si ya está marcado como enviado.
    private sealed record Envio(string Tipo, string Identidad, DateTime Martes, string Titulo, string Descripcion, bool Hecho);

    // Lo que se pone (o se puso) en la tarea.
    private sealed record Generada(string Titulo, string Descripcion, string Fecha);

    private sealed record Marca(string Clave, string Identidad, long Id, Generada? Generada, bool CompletadaSola);

    private sealed record TareaGuardada(string Titulo, string Descripcion, string FechaInicio, bool Completada, string FechaCreacion);

    // Las órdenes a la base, dentro de la transacción si la hay.
    private sealed class Base
    {
        private readonly SqliteConnection _conexion;

        private readonly SqliteTransaction? _transaccion;

        public Base(SqliteConnection conexion, SqliteTransaction? transaccion)
        {
            _conexion = conexion;
            _transaccion = transaccion;
        }

        public SqliteCommand Comando(string sql, params (string Nombre, object Valor)[] parametros)
        {
            var comando = _conexion.CreateCommand();
            comando.Transaction = _transaccion;
            comando.CommandText = sql;

            foreach (var (nombre, valor) in parametros)
            {
                comando.Parameters.AddWithValue(nombre, valor);
            }

            return comando;
        }

        public int Ejecutar(string sql, params (string Nombre, object Valor)[] parametros)
        {
            using var comando = Comando(sql, parametros);

            return comando.ExecuteNonQuery();
        }

        public object? Escalar(string sql, params (string Nombre, object Valor)[] parametros)
        {
            using var comando = Comando(sql, parametros);

            return comando.ExecuteScalar();
        }
    }


    /// <summary>
    /// Si quien mira («SC» o «Esposa», TareasConyuge) ve una tarea de esta categoría: las de
    /// Circuito, solo el SC (como antes las alertas).
    /// </summary>
    public static bool LaVe(string? categoria, string quienMira) =>
        !string.Equals(categoria?.Trim(), Categoria, StringComparison.OrdinalIgnoreCase)
        || string.Equals(quienMira?.Trim(), TareasConyuge.SC, StringComparison.OrdinalIgnoreCase);


    /// <summary>
    /// Crea las tareas que tocan, completa las de los envíos ya marcados, ajusta o quita las de
    /// las visitas y asambleas que cambian o desaparecen, y deja una sola si dos aparatos han
    /// creado la misma. Solo en los aparatos del SC. Devuelve si ha cambiado alguna tarea.
    /// </summary>
    public static bool Actualizar(SqliteConnection conexion, DateTime ahora)
    {
        if (!HayTablas(conexion))
        {
            return false;
        }

        // Primero, solo leyendo: casi nunca hay nada que hacer (la campana de Windows lo mira cada
        // minuto), y así no se espera a que la sincronización termine de escribir.
        if (Cambios(new Base(conexion, null), ahora).Count == 0)
        {
            return false;
        }

        // Con el permiso de escritura desde el principio, y mirándolo otra vez dentro: si otro hilo
        // lo ha hecho mientras tanto, ya no hay nada que hacer.
        using var transaccion = conexion.BeginTransaction(deferred: false);
        var bd = new Base(conexion, transaccion);
        var cambios = Cambios(bd, ahora);

        foreach (Action<Base> cambio in cambios)
        {
            cambio(bd);
        }

        transaccion.Commit();

        return cambios.Count > 0;
    }


    // Lo que hay que cambiar, mirado de una vez (para hacerlo después con el permiso de escritura).
    private static List<Action<Base>> Cambios(Base bd, DateTime ahora)
    {
        var cambios = new List<Action<Base>>();
        string momento = ahora.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        DateTime hoy = ahora.Date;

        // Las tareas de la pestaña de antes.
        if (Convert.ToInt64(bd.Escalar("SELECT COUNT(*) FROM Tareas WHERE Categoria = $antigua;", ("$antigua", CategoriaAntigua)), CultureInfo.InvariantCulture) > 0)
        {
            cambios.Add(b => b.Ejecutar(
                "UPDATE Tareas SET Categoria = $nueva, UltimaModificacion = $momento WHERE Categoria = $antigua;",
                ("$nueva", Categoria), ("$momento", momento), ("$antigua", CategoriaAntigua)));
        }

        AjustesAvisos ajustes = AjustesAvisos.Leer(clave =>
            bd.Escalar("SELECT Valor FROM Configuracion WHERE Clave = $clave;", ("$clave", clave)) as string ?? "");

        Dictionary<string, Envio> envios = Envios(bd);
        List<Marca> marcas = Marcas(bd);
        Dictionary<long, TareaGuardada> tareas = Tareas(bd, marcas.Select(m => m.Id));

        foreach (var deUnEnvio in marcas.GroupBy(m => m.Identidad, StringComparer.Ordinal))
        {
            // La misma, creada en dos aparatos a la vez: se queda la hecha o la de Id menor.
            var vivas = deUnEnvio
                .Where(m => tareas.ContainsKey(m.Id))
                .OrderByDescending(m => tareas[m.Id].Completada)
                .ThenBy(m => m.Id)
                .ToList();

            foreach (Marca repetida in vivas.Skip(1))
            {
                cambios.Add(b => Quitar(b, repetida, tarea: true));
            }

            // Sin tarea, la marca se queda: la borró el usuario y no debe volver.
            if (vivas.Count == 0)
            {
                continue;
            }

            Marca marca = vivas[0];
            TareaGuardada guardada = tareas[marca.Id];

            if (!envios.TryGetValue(marca.Identidad, out Envio? envio))
            {
                // La visita o la asamblea ya no está (se ha quitado o ha pasado a otro mes): la que
                // no estaba hecha se quita, y si vuelve, tendrá la suya.
                if (!guardada.Completada)
                {
                    cambios.Add(b => Quitar(b, marca, tarea: true));
                }

                continue;
            }

            if (guardada.Completada)
            {
                continue;
            }

            // Marcado el envío en el Calendario, la tarea queda hecha (una vez: si la reabre el
            // usuario, se queda abierta).
            if (envio.Hecho && !marca.CompletadaSola)
            {
                Generada hecha = marca.Generada ?? new Generada(guardada.Titulo, guardada.Descripcion, guardada.FechaInicio);

                cambios.Add(b =>
                {
                    b.Ejecutar(
                        "UPDATE Tareas SET Completada = 1, UltimaModificacion = $momento WHERE Id = $id;",
                        ("$momento", momento), ("$id", marca.Id));
                    Anotar(b, marca.Clave, hecha, completadaSola: true);
                });

                continue;
            }

            // Si la visita ha cambiado de fecha, la tarea va con ella; si el usuario la ha cambiado a
            // su gusto, no se toca.
            if (marca.Generada is { } anterior
                && guardada.Titulo == anterior.Titulo
                && guardada.Descripcion == anterior.Descripcion
                && guardada.FechaInicio == anterior.Fecha)
            {
                Generada nueva = Generar(envio, ajustes, Dia(guardada.FechaCreacion) ?? hoy);

                if (nueva != anterior)
                {
                    cambios.Add(b =>
                    {
                        b.Ejecutar(
                            "UPDATE Tareas SET Titulo = $titulo, Descripcion = $descripcion, FechaInicio = $fecha, UltimaModificacion = $momento WHERE Id = $id;",
                            ("$titulo", nueva.Titulo), ("$descripcion", nueva.Descripcion), ("$fecha", nueva.Fecha),
                            ("$momento", momento), ("$id", marca.Id));
                        Anotar(b, marca.Clave, nueva, marca.CompletadaSola);
                    });
                }
            }
        }

        // Las que tocan desde hoy: activas en Avisos, sin enviar y dentro del plazo (la semana aún
        // no ha empezado). Una vez por envío.
        var conMarca = new HashSet<string>(marcas.Select(m => m.Identidad), StringComparer.Ordinal);

        foreach (Envio envio in envios.Values)
        {
            int faltan = (envio.Martes.Date - hoy).Days;

            if (conMarca.Contains(envio.Identidad)
                || envio.Hecho
                || !ajustes.AlertaActiva(envio.Tipo)
                || faltan < 0
                || faltan > ajustes.DiasAlerta(envio.Tipo))
            {
                continue;
            }

            Generada generada = Generar(envio, ajustes, hoy);

            cambios.Add(b =>
            {
                long id = Convert.ToInt64(b.Escalar(
                    @"INSERT INTO Tareas
                          (Titulo, Descripcion, FechaInicio, FechaFin, TodoElDia, Hora, AvisoMinutos, Repeticion,
                           Compartida, Completada, Categoria, CreadaPor, FechaCreacion, UltimaModificacion)
                      VALUES
                          ($titulo, $descripcion, $fecha, '', 0, $hora, 0, 'Ninguna', 0, 0, $categoria, $creadaPor, $momento, $momento);
                      SELECT last_insert_rowid();",
                    ("$titulo", generada.Titulo), ("$descripcion", generada.Descripcion), ("$fecha", generada.Fecha),
                    ("$hora", HoraAviso), ("$categoria", Categoria), ("$creadaPor", TareasConyuge.SC), ("$momento", momento)),
                    CultureInfo.InvariantCulture);

                Anotar(b, PrefijoMarca + envio.Identidad + "|" + id.ToString(CultureInfo.InvariantCulture), generada, completadaSola: false);
            });
        }

        return cambios;
    }


    // Quita la marca y, si se pide, su tarea.
    private static void Quitar(Base bd, Marca marca, bool tarea)
    {
        if (tarea)
        {
            bd.Ejecutar("DELETE FROM Tareas WHERE Id = $id;", ("$id", marca.Id));
        }

        bd.Ejecutar("DELETE FROM Configuracion WHERE Clave = $clave;", ("$clave", marca.Clave));
    }


    // Guarda la marca con lo que se ha puesto en la tarea.
    private static void Anotar(Base bd, string clave, Generada generada, bool completadaSola) =>
        bd.Ejecutar(
            "INSERT INTO Configuracion (Clave, Valor) VALUES ($clave, $valor) "
            + "ON CONFLICT(Clave) DO UPDATE SET Valor = excluded.Valor WHERE Valor IS NOT excluded.Valor;",
            ("$clave", clave),
            ("$valor", string.Join(Separador, generada.Titulo, generada.Descripcion, generada.Fecha, completadaSola ? "1" : "0")));


    // La tarea de un envío: el día en que salía la alerta (el plazo de Avisos antes de la semana),
    // o el de crearla si ese ya había pasado.
    private static Generada Generar(Envio envio, AjustesAvisos ajustes, DateTime creada)
    {
        DateTime dia = envio.Martes.Date.AddDays(-ajustes.DiasAlerta(envio.Tipo));

        if (dia < creada.Date)
        {
            dia = creada.Date;
        }

        return new Generada(envio.Titulo, envio.Descripcion, dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }


    // Los envíos de todas las semanas del Calendario, por cuál es (el primero, si se repite).
    private static Dictionary<string, Envio> Envios(Base bd)
    {
        var codigos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using (var leer = bd.Comando("SELECT Nombre, Codigo FROM Congregaciones;"))
        using (var lector = leer.ExecuteReader())
        {
            while (lector.Read())
            {
                string nombre = lector.IsDBNull(0) ? "" : lector.GetString(0).Trim();
                string codigo = lector.IsDBNull(1) ? "" : lector.GetString(1).Trim();

                if (nombre.Length > 0 && codigo.Length > 0)
                {
                    codigos.TryAdd(nombre, codigo);
                }
            }
        }

        // Las bases de antes de alguna columna: lo que falta, como no enviado.
        var columnas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var info = bd.Comando("PRAGMA table_info(Semanas);"))
        using (var lector = info.ExecuteReader())
        {
            while (lector.Read())
            {
                columnas.Add(lector.GetString(1));
            }
        }

        string Columna(string nombre) => columnas.Contains(nombre) ? nombre : "NULL";

        var envios = new Dictionary<string, Envio>(StringComparer.Ordinal);

        using (var leer = bd.Comando(
                   $"SELECT FechaMartes, Actividad, Congregacion, {Columna("SeccionAsamblea")}, {Columna("S302Enviado")}, {Columna("DocEnviada")}, "
                   + $"{Columna("RecordatorioEnviado")}, {Columna("TipoAsamblea")}, {Columna("RepBetelMensajeEnviado")} FROM Semanas ORDER BY FechaMartes, Id;"))
        using (var lector = leer.ExecuteReader())
        {
            while (lector.Read())
            {
                string Texto(int i) => lector.IsDBNull(i) ? "" : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)?.Trim() ?? "";
                bool Marcado(int i) => !lector.IsDBNull(i) && Convert.ToInt64(lector.GetValue(i), CultureInfo.InvariantCulture) == 1;

                if (Dia(Texto(0)) is not { } martes)
                {
                    continue;
                }

                string actividad = Texto(1);
                string congregacion = Texto(2);
                string seccion = Texto(3);

                void Anadir(string tipo, string identidad, string titulo, string descripcion, bool hecho) =>
                    envios.TryAdd(identidad, new Envio(tipo, identidad, martes, titulo, descripcion, hecho));

                // Por el mes (en un mes no hay dos visitas a la misma congregación ni dos asambleas de
                // la misma sección): si cambia de semana dentro del mes, es el mismo envío.
                string mes = martes.ToString("yyyy-MM", CultureInfo.InvariantCulture);

                if (string.Equals(actividad, "Visita", StringComparison.OrdinalIgnoreCase) && congregacion.Length > 0)
                {
                    string codigo = codigos.TryGetValue(congregacion, out string? c) ? c : congregacion;
                    string visita = $"Visita {Rango(martes)}.";

                    Anadir("S302", $"S302|{codigo}|{mes}", $"Enviar el S-302 a {congregacion}", visita, Marcado(4));
                    Anadir("Documentacion", $"Documentacion|{codigo}|{mes}", $"Enviar la documentación a {congregacion}", visita, Marcado(5));
                }
                else if (string.Equals(actividad, "Asamblea de circuito", StringComparison.OrdinalIgnoreCase))
                {
                    string asamblea = $"Asamblea en la semana {Rango(martes)}.";

                    Anadir("Recordatorio", $"Recordatorio|{seccion}|{mes}",
                        "Enviar el recordatorio de la asamblea" + (seccion.Length > 0 ? $" a la sección {seccion}" : ""),
                        asamblea, Marcado(6));

                    if (string.Equals(Texto(7), "AC-BR", StringComparison.OrdinalIgnoreCase))
                    {
                        Anadir("RepBetel", $"RepBetel|{seccion}|{mes}",
                            "Enviar el mensaje al representante de Betel" + (seccion.Length > 0 ? $" (asamblea de la sección {seccion})" : ""),
                            asamblea, Marcado(8));
                    }
                }
            }
        }

        return envios;
    }


    private static List<Marca> Marcas(Base bd)
    {
        var marcas = new List<Marca>();

        using var leer = bd.Comando(
            "SELECT Clave, Valor FROM Configuracion WHERE substr(Clave, 1, $largo) = $prefijo;",
            ("$largo", PrefijoMarca.Length), ("$prefijo", PrefijoMarca));
        using var lector = leer.ExecuteReader();

        while (lector.Read())
        {
            string clave = lector.GetString(0);
            int barra = clave.LastIndexOf('|');

            if (barra <= PrefijoMarca.Length
                || !long.TryParse(clave.AsSpan(barra + 1), NumberStyles.None, CultureInfo.InvariantCulture, out long id))
            {
                continue;
            }

            string[] partes = (lector.IsDBNull(1) ? "" : lector.GetString(1)).Split(Separador);

            marcas.Add(new Marca(
                clave,
                clave[PrefijoMarca.Length..barra],
                id,
                partes.Length == 4 ? new Generada(partes[0], partes[1], partes[2]) : null,
                partes.Length == 4 && partes[3] == "1"));
        }

        return marcas;
    }


    private static Dictionary<long, TareaGuardada> Tareas(Base bd, IEnumerable<long> ids)
    {
        var tareas = new Dictionary<long, TareaGuardada>();
        string lista = string.Join(",", ids.Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture)));

        if (lista.Length == 0)
        {
            return tareas;
        }

        using var leer = bd.Comando($"SELECT Id, Titulo, Descripcion, FechaInicio, Completada, FechaCreacion FROM Tareas WHERE Id IN ({lista});");
        using var lector = leer.ExecuteReader();

        while (lector.Read())
        {
            string Texto(int i) => lector.IsDBNull(i) ? "" : lector.GetString(i);

            tareas[lector.GetInt64(0)] = new TareaGuardada(
                Texto(1),
                Texto(2),
                Texto(3),
                !lector.IsDBNull(4) && lector.GetInt64(4) == 1,
                Texto(5));
        }

        return tareas;
    }


    // Las tablas que hacen falta, con la columna de la categoría (la añade cada app al abrir las tareas).
    private static bool HayTablas(SqliteConnection conexion)
    {
        using var comando = conexion.CreateCommand();
        comando.CommandText =
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('Tareas', 'Semanas', 'Configuracion', 'Congregaciones');";

        if (Convert.ToInt64(comando.ExecuteScalar(), CultureInfo.InvariantCulture) != 4)
        {
            return false;
        }

        comando.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Tareas') WHERE name = 'Categoria';";

        return Convert.ToInt64(comando.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
    }


    // «2027-01-05», «2027-01-05 00:00:00»… → el día; null si no es una fecha.
    private static DateTime? Dia(string texto) =>
        DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime fecha)
            ? fecha.Date
            : null;


    // «del 12 al 17 de enero de 2027», del martes al domingo.
    private static string Rango(DateTime martes)
    {
        DateTime domingo = martes.AddDays(5);
        string fin = $"{domingo.Day} de {Meses[domingo.Month - 1]} de {domingo.Year}";

        return martes.Year != domingo.Year
            ? $"del {martes.Day} de {Meses[martes.Month - 1]} de {martes.Year} al {fin}"
            : martes.Month != domingo.Month
                ? $"del {martes.Day} de {Meses[martes.Month - 1]} al {fin}"
                : $"del {martes.Day} al {fin}";
    }
}
