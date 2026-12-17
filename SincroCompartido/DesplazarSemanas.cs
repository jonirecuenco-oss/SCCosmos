#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// DESPLAZAR SEMANAS DEL CALENDARIO
//
// Desde una semana (hasta otra o hasta el final), todas sus actividades
// pasan a la semana siguiente o a la anterior. La semana a la que se
// corre el bloque (la de después del final o la de antes del principio)
// tiene que estar libre: sin actividad ni anotaciones; sus filas vacías
// se quitan. Solo de la semana actual en adelante. Con «hasta» lo que
// viene después (una asamblea, la Conmemoración…) se queda donde está.
//
// Cada actividad es su fila de Semanas (cambia su FechaMartes): lo que
// va por su Id va con ella (anotaciones, notas de la visita). El día de
// la asamblea («Sábado 3 de abril») se vuelve a escribir. Si una visita
// cambia de mes, lo suyo que va por congregación y mes (el programa, el
// formulario de los ancianos, las fichas de ese mes, su registro de
// territorios, su agenda, su S-303 y sus archivos) cambia de mes con
// ella. Lo ya enviado (S-302, aviso, documentación) sigue marcado: se
// avisa para enviarlo de nuevo. Todo en una transacción: o todo o nada.
// ============================================================

public static class DesplazarSemanas
{
    /// <summary>Lo que se hará (Simular) o se ha hecho (Aplicar).</summary>
    public sealed class Resultado
    {
        /// <summary>Si se puede (o se ha podido) hacer; si no, Motivo.</summary>
        public bool Posible { get; set; }

        public string Motivo { get; set; } = "";

        /// <summary>Cuántas actividades (filas con actividad) se mueven.</summary>
        public int Actividades { get; set; }

        /// <summary>Una línea por actividad: «3 feb → 10 feb: Visita SC · …».</summary>
        public List<string> Detalle { get; } = new();

        /// <summary>Lo que hay que saber: lo ya enviado, lo que cambia de mes…</summary>
        public List<string> Avisos { get; } = new();
    }

    private sealed class Fila
    {
        public long Id;
        public DateTime Martes;
        public string Actividad = "";
        public string Congregacion = "";
        public string Tipo = "";
        public string FechaAsamblea = "";
        public bool S302;
        public bool Documentacion;
        public bool Notificacion;
        public bool Recordatorio;

        public string Nombre =>
            AnotacionesSemana.NombreActividad(Actividad, Congregacion, Tipo, FechaAsamblea);
    }

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    /// <summary>El martes de la semana (de lunes a domingo) de ese día: la fecha con la que se guardan.</summary>
    public static DateTime MartesDe(DateTime dia) =>
        dia.Date.AddDays(1 - (((int)dia.DayOfWeek + 6) % 7));

    /// <summary>
    /// Las semanas con alguna actividad desde esa (para elegir «hasta»), cada una con sus
    /// actividades: «Visita», «Asamblea de circuito + Asamblea de circuito»…
    /// </summary>
    public static List<(DateTime Martes, string Actividades)> SemanasConActividad(SqliteConnection conexion, DateTime desde)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT date(FechaMartes), group_concat(trim(Actividad), ' + ') FROM Semanas
            WHERE date(FechaMartes) >= $desde AND trim(COALESCE(Actividad, '')) <> ''
            GROUP BY date(FechaMartes) ORDER BY 1;
            """;
        cmd.Parameters.AddWithValue("$desde", Fecha(MartesDe(desde)));

        var semanas = new List<(DateTime Martes, string Actividades)>();
        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            semanas.Add((DateTime.ParseExact(lector.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture), lector.GetString(1)));
        }

        return semanas;
    }

    /// <summary>Lo que pasaría, sin tocar nada (para confirmarlo).</summary>
    public static Resultado Simular(SqliteConnection conexion, DateTime desde, DateTime? hasta, int sentido, DateTime hoy) =>
        Hacer(conexion, desde, hasta, sentido, hoy, aplicar: false);

    /// <summary>Lo hace (si se puede: si no, Posible es false y no se toca nada).</summary>
    public static Resultado Aplicar(SqliteConnection conexion, DateTime desde, DateTime? hasta, int sentido, DateTime hoy) =>
        Hacer(conexion, desde, hasta, sentido, hoy, aplicar: true);

    /// <summary>
    /// El día de la asamblea en su nueva semana: «Sábado 3 de abril» → «Sábado 10 de abril» (con
    /// la mayúscula como estaba). Lo que no empieza por un día de la semana se queda igual.
    /// </summary>
    public static string DiaAsamblea(string? texto, DateTime martesNuevo)
    {
        int indice = IndiceDia(texto, out string primera);

        if (indice < 0)
        {
            return texto ?? "";
        }

        // Desde el martes de su semana (el lunes, el día antes).
        DateTime dia = martesNuevo.Date.AddDays(indice - 1);
        string nombreDia = dia.ToString("dddd", Es);

        if (char.IsUpper(primera[0]))
        {
            nombreDia = char.ToUpper(nombreDia[0], Es) + nombreDia[1..];
        }

        return $"{nombreDia} {dia.Day} de {dia.ToString("MMMM", Es)}";
    }

    // El día de la semana con el que empieza el texto (0 lunes … 6 domingo), o -1.
    private static int IndiceDia(string? texto, out string primera)
    {
        string[] dias = { "lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo" };
        string limpia = (texto ?? "").Trim();
        primera = limpia.Split(' ', ',')[0];
        string palabra = primera;

        return palabra.Length == 0
            ? -1
            : Array.FindIndex(dias, d => string.Compare(d, palabra, Es, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0);
    }

    private static Resultado Hacer(SqliteConnection conexion, DateTime desde, DateTime? hasta, int sentido, DateTime hoy, bool aplicar)
    {
        if (sentido != 1 && sentido != -1)
        {
            throw new ArgumentOutOfRangeException(nameof(sentido), "Una semana más tarde (1) o una antes (-1).");
        }

        var r = new Resultado();
        DateTime inicio = MartesDe(desde);
        DateTime actual = MartesDe(hoy);

        if (inicio < actual)
        {
            return No(r, "Las semanas pasadas no se desplazan: elige esta semana o una posterior.");
        }

        if (sentido < 0 && inicio.AddDays(-7) < actual)
        {
            return No(r, "Es la semana actual: sus actividades no pueden pasar a la anterior, que ya ha pasado.");
        }

        List<Fila> siguientes = LeerFilas(conexion, inicio, null);
        DateTime fin = hasta is DateTime h
            ? MartesDe(h)
            : siguientes.Count > 0 ? siguientes.Max(f => f.Martes) : inicio;

        if (fin < inicio)
        {
            return No(r, "La última semana no puede ser anterior a la primera.");
        }

        List<Fila> bloque = siguientes.Where(f => f.Martes <= fin).ToList();

        if (!bloque.Any(f => f.Actividad.Length > 0))
        {
            return No(r, "No hay actividades que desplazar en esas semanas.");
        }

        // La semana a la que se corre el bloque tiene que estar libre.
        DateTime borde = sentido > 0 ? fin.AddDays(7) : inicio.AddDays(-7);
        List<Fila> enBorde = LeerFilas(conexion, borde, borde);

        if (enBorde.FirstOrDefault(f => f.Actividad.Length > 0) is Fila ocupada)
        {
            return No(r,
                $"La semana del {Dia(borde)} tiene «{ocupada.Nombre}»: para correr las semanas hacia ella tiene que estar libre "
                + (sentido > 0 ? "(vacíala antes o elige otra última semana)." : "(vacíala antes)."));
        }

        if (enBorde.Any(f => TieneAnotaciones(conexion, f.Id)))
        {
            return No(r, $"La semana del {Dia(borde)} no tiene actividad, pero sí anotaciones: bórralas antes para correr las semanas hacia ella.");
        }

        // Las visitas que cambian de mes: lo suyo que va por congregación y mes, con ellas.
        var cambiosMes = new List<(string Codigo, string Viejo, string Nuevo, string Congregacion)>();

        foreach (Fila f in bloque.Where(EsVisita))
        {
            string viejo = Mes(f.Martes);
            string nuevo = Mes(f.Martes.AddDays(7 * sentido));

            if (viejo == nuevo)
            {
                continue;
            }

            string codigo = CodigoCongregacion(conexion, f.Congregacion);

            if (codigo.Length == 0)
            {
                r.Avisos.Add($"«{f.Congregacion}» no está en Congregaciones: lo de su visita que va por mes no cambia de mes.");
                continue;
            }

            if (!cambiosMes.Any(m => m.Codigo == codigo && m.Viejo == viejo))
            {
                cambiosMes.Add((codigo, viejo, nuevo, f.Congregacion));
            }
        }

        var origenes = cambiosMes.Select(m => (m.Codigo, m.Viejo)).ToHashSet();

        foreach (var m in cambiosMes)
        {
            // Si ese mes también se va (otra visita suya que se mueve), no choca.
            if (!origenes.Contains((m.Codigo, m.Nuevo)) && DatosDelMes(conexion, m.Codigo, m.Nuevo) is string choque)
            {
                return No(r,
                    $"La visita a {m.Congregacion} pasaría a {MesTexto(m.Nuevo)}, y esa congregación ya tiene {choque} de ese mes. No se ha movido nada.");
            }
        }

        foreach (Fila f in bloque.Where(f => f.Actividad.Length > 0))
        {
            r.Actividades++;
            r.Detalle.Add($"{Corta(f.Martes)} → {Corta(f.Martes.AddDays(7 * sentido))}: {f.Nombre}");

            var enviado = new List<string>();
            if (f.S302) enviado.Add("el S-302");
            if (f.Notificacion) enviado.Add("el aviso");
            if (f.Recordatorio) enviado.Add("el recordatorio");
            if (f.Documentacion) enviado.Add("la documentación");

            if (enviado.Count > 0)
            {
                r.Avisos.Add($"{f.Nombre}: ya se había enviado {Unir(enviado)} con la fecha de antes.");
            }

            if (f.FechaAsamblea.Trim().Length > 0 && IndiceDia(f.FechaAsamblea, out _) < 0)
            {
                r.Avisos.Add($"{f.Nombre}: el día de la asamblea no empieza por un día de la semana y se queda como está; revísalo.");
            }
        }

        foreach (var m in cambiosMes)
        {
            if (DatosDelMes(conexion, m.Codigo, m.Viejo) is string datos)
            {
                r.Avisos.Add($"{m.Congregacion}: {datos} pasa de {MesTexto(m.Viejo)} a {MesTexto(m.Nuevo)}.");
            }
        }

        r.Posible = true;

        if (!aplicar)
        {
            return r;
        }

        // Antes de la transacción (dentro, cada orden tiene que ir con ella).
        bool programaAntiguo = Hay(conexion, "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = 'ProgramaVisita';");

        using SqliteTransaction transaccion = conexion.BeginTransaction();

        // 1. La semana a la que se corre el bloque: sus filas vacías (y sus anotaciones vacías) fuera.
        foreach (Fila f in enBorde)
        {
            Ejecutar(conexion, transaccion, $"DELETE FROM {AnotacionesSemana.Tabla} WHERE Semana = $semana;", ("$semana", AnotacionesSemana.Clave(f.Id)));
            Ejecutar(conexion, transaccion, "DELETE FROM Semanas WHERE Id = $id;", ("$id", f.Id));
        }

        // 2. Cada actividad, a su nueva semana (y el día de la asamblea con ella).
        foreach (Fila f in bloque)
        {
            DateTime nuevo = f.Martes.AddDays(7 * sentido);

            Ejecutar(conexion, transaccion, "UPDATE Semanas SET FechaMartes = $fecha WHERE Id = $id;", ("$fecha", nuevo), ("$id", f.Id));

            if (f.FechaAsamblea.Trim().Length > 0)
            {
                Ejecutar(conexion, transaccion, "UPDATE Semanas SET FechaAsamblea = $dia WHERE Id = $id;", ("$dia", DiaAsamblea(f.FechaAsamblea, nuevo)), ("$id", f.Id));
            }
        }

        // 3. Lo de cada visita que cambia de mes. Primero el mes más lejano en el sentido del
        //    movimiento: si otra visita de la misma congregación pasa al mes que este deja, ya está libre.
        foreach (var m in sentido > 0 ? cambiosMes.OrderByDescending(m => m.Viejo) : cambiosMes.OrderBy(m => m.Viejo))
        {
            MoverMes(conexion, transaccion, m.Codigo, m.Viejo, m.Nuevo, programaAntiguo);
        }

        transaccion.Commit();
        return r;
    }

    private static Resultado No(Resultado r, string motivo)
    {
        r.Posible = false;
        r.Motivo = motivo;
        return r;
    }

    // Las filas de Semanas de esas semanas (hasta null: hasta el final), por fecha y Id.
    private static List<Fila> LeerFilas(SqliteConnection conexion, DateTime desde, DateTime? hasta)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FechaMartes, COALESCE(Actividad, ''), COALESCE(Congregacion, ''), COALESCE(Tipo, ''), COALESCE(FechaAsamblea, ''),
                   COALESCE(S302Enviado, 0), COALESCE(DocEnviada, 0), COALESCE(NotificacionEnviada, 0), COALESCE(RecordatorioEnviado, 0)
            FROM Semanas
            WHERE date(FechaMartes) >= $desde AND ($hasta IS NULL OR date(FechaMartes) <= $hasta)
            ORDER BY date(FechaMartes), Id;
            """;
        cmd.Parameters.AddWithValue("$desde", Fecha(desde));
        cmd.Parameters.AddWithValue("$hasta", hasta is DateTime h ? Fecha(h) : DBNull.Value);

        var filas = new List<Fila>();
        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            if (!DateTime.TryParse(Convert.ToString(lector.GetValue(1), CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime martes))
            {
                continue;
            }

            filas.Add(new Fila
            {
                Id = lector.GetInt64(0),
                Martes = martes.Date,
                Actividad = lector.GetString(2).Trim(),
                Congregacion = lector.GetString(3).Trim(),
                Tipo = lector.GetString(4).Trim(),
                FechaAsamblea = lector.GetString(5),
                S302 = lector.GetInt64(6) != 0,
                Documentacion = lector.GetInt64(7) != 0,
                Notificacion = lector.GetInt64(8) != 0,
                Recordatorio = lector.GetInt64(9) != 0
            });
        }

        return filas;
    }

    private static bool EsVisita(Fila f) =>
        f.Congregacion.Length > 0
        && (f.Actividad.Equals("Visita", StringComparison.OrdinalIgnoreCase) || f.Tipo.StartsWith("Visita", StringComparison.OrdinalIgnoreCase));

    // Si una fila vacía tiene algo que se perdería al quitarla.
    private static bool TieneAnotaciones(SqliteConnection conexion, long id) =>
        Hay(conexion, $"SELECT 1 FROM {AnotacionesSemana.Tabla} WHERE Semana = $v AND trim(COALESCE(Texto, '')) <> '' LIMIT 1;", ("$v", AnotacionesSemana.Clave(id)))
        || Hay(conexion, "SELECT 1 FROM NotasVisita WHERE SemanaId = $v LIMIT 1;", ("$v", id))
        || Hay(conexion, "SELECT 1 FROM Documentos WHERE Categoria LIKE $v LIMIT 1;", ("$v", "Anotaciones de la semana|" + AnotacionesSemana.Clave(id) + "|%"));

    private static string CodigoCongregacion(SqliteConnection conexion, string nombre)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(Codigo, '') FROM Congregaciones WHERE trim(Nombre) = trim($nombre) COLLATE NOCASE LIMIT 1;";
        cmd.Parameters.AddWithValue("$nombre", nombre);
        return (cmd.ExecuteScalar() as string ?? "").Trim();
    }

    // Lo que una congregación tiene de la visita de ese mes («su programa y el formulario de los
    // ancianos»…), o null si nada.
    private static string? DatosDelMes(SqliteConnection conexion, string codigo, string mes)
    {
        var datos = new List<string>();

        if (Hay(conexion, "SELECT 1 FROM ProgramaVisitaV2 WHERE CongreCodigo = $c AND MesReferencia = $m LIMIT 1;", ("$c", codigo), ("$m", mes))
            || Hay(conexion, "SELECT 1 FROM ProgramaVisita WHERE CongreCodigo = $c AND MesReferencia = $m LIMIT 1;", ("$c", codigo), ("$m", mes)))
        {
            datos.Add("el programa de la visita");
        }

        if (Hay(conexion, "SELECT 1 FROM Configuracion WHERE Clave GLOB $g LIMIT 1;", ("$g", GlobProgramaWeb(codigo, mes))))
        {
            datos.Add("el formulario de los ancianos");
        }

        if (Hay(conexion, "SELECT 1 FROM Personas WHERE CongregacionCodigo = $c AND MesHistorico = $m LIMIT 1;", ("$c", codigo), ("$m", mes)))
        {
            datos.Add("las fichas de las personas de ese mes");
        }

        return datos.Count == 0 ? null : Unir(datos);
    }

    // Las claves del formulario de los ancianos de esa visita: «ProgramaWeb_{lo que sea}_{código}_{mes}»
    // (ProgramaWeb.ClaveCodigo, ClaveRecibido…). Con GLOB: en LIKE «_» es un comodín.
    private static string GlobProgramaWeb(string codigo, string mes) =>
        $"ProgramaWeb_*_{EscaparGlob(codigo)}_{mes}";

    private static string EscaparGlob(string texto) =>
        string.Concat(texto.Select(c => c is '*' or '?' or '[' ? $"[{c}]" : c.ToString()));

    private static void MoverMes(SqliteConnection conexion, SqliteTransaction transaccion, string codigo, string viejo, string nuevo, bool programaAntiguo)
    {
        Ejecutar(conexion, transaccion, "UPDATE ProgramaVisitaV2 SET MesReferencia = $n WHERE CongreCodigo = $c AND MesReferencia = $v;", ("$n", nuevo), ("$c", codigo), ("$v", viejo));

        // El programa antiguo: no todas las bases lo tienen.
        if (programaAntiguo)
        {
            Ejecutar(conexion, transaccion, "UPDATE ProgramaVisita SET MesReferencia = $n WHERE CongreCodigo = $c AND MesReferencia = $v;", ("$n", nuevo), ("$c", codigo), ("$v", viejo));
        }
        Ejecutar(conexion, transaccion, "UPDATE Personas SET MesHistorico = $n WHERE CongregacionCodigo = $c AND MesHistorico = $v;", ("$n", nuevo), ("$c", codigo), ("$v", viejo));

        // Su registro de territorios (si es el que hay ahora), su agenda, su S-303 y sus archivos.
        Ejecutar(conexion, transaccion, "UPDATE Configuracion SET Valor = $n WHERE Clave = $c AND Valor = $v;", ("$n", nuevo), ("$c", TerritoriosImportados.ClaveVisita(codigo)), ("$v", viejo));
        Ejecutar(conexion, transaccion, "UPDATE Documentos SET Categoria = $n WHERE Categoria = $v;", ("$n", AgendasVisita.Categoria(codigo, nuevo)), ("$v", AgendasVisita.Categoria(codigo, viejo)));
        Ejecutar(conexion, transaccion, "UPDATE Documentos SET Categoria = $n WHERE Categoria = $v;",
            ("$n", ArchivoCircuitoDatos.PrefijoCategoria + ArchivoCircuitoDatos.CarpetaVisita(codigo, nuevo)), ("$v", ArchivoCircuitoDatos.PrefijoCategoria + ArchivoCircuitoDatos.CarpetaVisita(codigo, viejo)));
        Ejecutar(conexion, transaccion, "UPDATE Documentos SET NombreArchivo = $n WHERE Categoria = $s AND NombreArchivo = $v;",
            ("$n", ArchivoCircuitoDatos.NombreS303(codigo, nuevo)), ("$s", ArchivoCircuitoDatos.CategoriaS303), ("$v", ArchivoCircuitoDatos.NombreS303(codigo, viejo)));

        // Las claves del formulario, del S-303 enviado y de la visita cerrada: la misma con el mes nuevo (la clave es la de la fila: nueva y fuera la vieja).
        var claves = new List<(string Clave, object Valor)>();

        using (SqliteCommand leer = conexion.CreateCommand())
        {
            leer.Transaction = transaccion;
            leer.CommandText = "SELECT Clave, Valor FROM Configuracion WHERE Clave GLOB $g OR Clave IN ($s, $x);";
            leer.Parameters.AddWithValue("$g", GlobProgramaWeb(codigo, viejo));
            leer.Parameters.AddWithValue("$s", EnviosS303.Clave(codigo, viejo));
            leer.Parameters.AddWithValue("$x", InstantaneasVisita.ClaveCerrada(codigo, viejo));

            using SqliteDataReader lector = leer.ExecuteReader();

            while (lector.Read())
            {
                claves.Add((lector.GetString(0), lector.GetValue(1)));
            }
        }

        foreach (var (clave, valor) in claves)
        {
            string nueva = clave[..^viejo.Length] + nuevo;
            Ejecutar(conexion, transaccion, "INSERT INTO Configuracion (Clave, Valor) VALUES ($c, $v);", ("$c", nueva), ("$v", valor));
            Ejecutar(conexion, transaccion, "DELETE FROM Configuracion WHERE Clave = $c;", ("$c", clave));
        }
    }

    private static bool Hay(SqliteConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        try
        {
            using SqliteCommand cmd = conexion.CreateCommand();
            cmd.CommandText = sql;

            foreach (var (nombre, valor) in parametros)
            {
                cmd.Parameters.AddWithValue(nombre, valor);
            }

            return cmd.ExecuteScalar() is not null;
        }
        catch (SqliteException)
        {
            // Una tabla que esta base aún no tiene: no hay nada.
            return false;
        }
    }

    private static void Ejecutar(SqliteConnection conexion, SqliteTransaction transaccion, string sql, params (string Nombre, object Valor)[] parametros)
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

    private static string Fecha(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Mes(DateTime d) => d.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static string MesTexto(string mes) =>
        DateTime.ParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture).ToString("MMMM 'de' yyyy", Es);

    private static string Dia(DateTime d) => d.ToString("d 'de' MMMM 'de' yyyy", Es);

    private static string Corta(DateTime d) => d.ToString("d MMM yyyy", Es);

    private static string Unir(List<string> partes) =>
        partes.Count <= 1 ? string.Concat(partes) : string.Join(", ", partes.Take(partes.Count - 1)) + " y " + partes[^1];
}
