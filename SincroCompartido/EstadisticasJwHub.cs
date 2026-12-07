#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// LAS ESTADÍSTICAS DE JW HUB (Field Service de cada congregación)
//
// Lo que JW Hub muestra de cada congregación y mes: los publicadores
// activos, la asistencia media del fin de semana y, de los publicadores,
// los auxiliares y los regulares, sus informes, horas y cursos bíblicos.
// Las saca el móvil (donde está la sesión de JW Hub) y se sincronizan.
// La clave es la de los datos (congregación y mes «yyyy-MM»): el mismo
// mes en dos dispositivos es la misma fila. Un dato que JW Hub no
// muestra queda en NULL.
// ============================================================

public static class EstadisticasJwHub
{
    public const string Tabla = "EstadisticasJwHub";

    public const string CrearTabla =
        "CREATE TABLE IF NOT EXISTS EstadisticasJwHub ( CongreCodigo TEXT, Mes TEXT, Publicadores INTEGER, AsistenciaFinSemana REAL, "
        + "PublicadoresInformes INTEGER, PublicadoresCursos INTEGER, AuxiliaresInformes INTEGER, AuxiliaresHoras REAL, AuxiliaresCursos INTEGER, "
        + "RegularesInformes INTEGER, RegularesHoras REAL, RegularesCursos INTEGER, Fecha TEXT, PRIMARY KEY(CongreCodigo, Mes) )";

    /// <summary>Meses de los que se saca la media de auxiliares de Inicio (como ResumenActividadInicio).</summary>
    public const int MesesMedia = ResumenActividadInicio.MesesMedia;

    /// <summary>Lo de una congregación en un mes («yyyy-MM»).</summary>
    public sealed record Mes(
        string CongreCodigo,
        string MesReferencia,
        int? Publicadores,
        double? AsistenciaFinSemana,
        int? PublicadoresInformes,
        int? PublicadoresCursos,
        int? AuxiliaresInformes,
        double? AuxiliaresHoras,
        int? AuxiliaresCursos,
        int? RegularesInformes,
        double? RegularesHoras,
        int? RegularesCursos)
    {
        /// <summary>Los cursos bíblicos de todos: publicadores, auxiliares y regulares.</summary>
        public int CursosBiblicos => (PublicadoresCursos ?? 0) + (AuxiliaresCursos ?? 0) + (RegularesCursos ?? 0);

        public DateTime? Fecha =>
            DateTime.TryParseExact(MesReferencia, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime f) ? f : null;
    }

    /// <summary>Las cifras del circuito para Inicio (todas las congregaciones).</summary>
    public sealed record Resumen(
        DateTime Mes,
        int Publicadores,
        int CursosBiblicos,
        double MediaAuxiliares,
        int MesesMediaAuxiliares);


    /// <summary>Un dato de la tarjeta de un mes en JW Hub: su rótulo y su valor (null si no tiene).</summary>
    public sealed record Dato(string Rotulo, double? Valor);

    /// <summary>Un grupo de datos de la tarjeta («Publishers», «Auxiliary Pioneers», «Regular Pioneers»).</summary>
    public sealed record Grupo(string Nombre, IReadOnlyList<Dato> Datos);


    /// <summary>
    /// La tarjeta de un mes de JW Hub (Field Service), como se guarda: el título («Octubre de
    /// 2026»), los datos generales (los publicadores activos y la asistencia) y los grupos. Cada
    /// dato, por su rótulo (en inglés o en español) y, si no se reconoce, por su orden. Null si el
    /// título no es un mes.
    /// </summary>
    public static Mes? DesdeTarjeta(string congreCodigo, string titulo, IReadOnlyList<Dato> generales, IReadOnlyList<Grupo> grupos)
    {
        if (MesDesdeTexto(titulo) is not DateTime mes)
        {
            return null;
        }

        static double? Valor(IReadOnlyList<Dato> datos, int posicion, params string[] rotulos)
        {
            Dato? porRotulo = datos.FirstOrDefault(d => rotulos.Any(r => d.Rotulo.IndexOf(r, StringComparison.OrdinalIgnoreCase) >= 0));
            return porRotulo is not null ? porRotulo.Valor : posicion < datos.Count ? datos[posicion].Valor : null;
        }

        IReadOnlyList<Dato> DelGrupo(int posicion, params string[] nombres) =>
            (grupos.FirstOrDefault(g => nombres.Any(n => g.Nombre.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0))
             ?? (posicion < grupos.Count ? grupos[posicion] : null))?.Datos
            ?? Array.Empty<Dato>();

        static int? Entero(double? valor) => valor is double v ? (int)Math.Round(v) : null;

        var publicadores = DelGrupo(0, "Publishers", "Publicadores");
        var auxiliares = DelGrupo(1, "Auxiliary", "auxiliar");
        var regulares = DelGrupo(2, "Regular");
        string[] informes = { "Report", "informe" };
        string[] horas = { "Hour", "hora" };
        string[] cursos = { "Bible", "curso", "estudio" };

        return new Mes(
            (congreCodigo ?? "").Trim(),
            mes.ToString("yyyy-MM", CultureInfo.InvariantCulture),
            Entero(Valor(generales, 0, "Active", "activos")),
            Valor(generales, 1, "Attendance", "asistencia"),
            Entero(Valor(publicadores, 0, informes)),
            Entero(Valor(publicadores, 1, cursos)),
            Entero(Valor(auxiliares, 0, informes)),
            Valor(auxiliares, 1, horas),
            Entero(Valor(auxiliares, 2, cursos)),
            Entero(Valor(regulares, 0, informes)),
            Valor(regulares, 1, horas),
            Entero(Valor(regulares, 2, cursos)));
    }


    private static readonly string[] MesesEs =
    {
        "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    };

    private static readonly string[] MesesEn =
    {
        "january", "february", "march", "april", "may", "june", "july", "august", "september", "october", "november", "december"
    };

    /// <summary>«Octubre de 2026» (o «October 2026») → 1 de octubre de 2026; null si no es un mes.</summary>
    public static DateTime? MesDesdeTexto(string? texto)
    {
        var m = System.Text.RegularExpressions.Regex.Match(
            (texto ?? "").Trim().ToLowerInvariant(), @"^([a-záéíóúñ]+)(?:\s+de)?\s+(\d{4})$");

        if (!m.Success)
        {
            return null;
        }

        int numero = Array.IndexOf(MesesEs, m.Groups[1].Value) + 1;

        if (numero == 0)
        {
            numero = Array.IndexOf(MesesEn, m.Groups[1].Value) + 1;
        }

        return numero == 0 ? null : new DateTime(int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), numero, 1);
    }


    /// <summary>Lo guardado (de una congregación o de todas), del mes más reciente al más antiguo.</summary>
    public static List<Mes> Leer(SqliteConnection conexion, string? congreCodigo = null)
    {
        var meses = new List<Mes>();

        try
        {
            using SqliteCommand cmd = conexion.CreateCommand();
            cmd.CommandText = $"""
                SELECT CongreCodigo, Mes, Publicadores, AsistenciaFinSemana, PublicadoresInformes, PublicadoresCursos,
                       AuxiliaresInformes, AuxiliaresHoras, AuxiliaresCursos, RegularesInformes, RegularesHoras, RegularesCursos
                FROM {Tabla}
                WHERE $codigo IS NULL OR CongreCodigo = $codigo
                ORDER BY Mes DESC, CongreCodigo;
                """;
            cmd.Parameters.AddWithValue("$codigo", (object?)congreCodigo ?? DBNull.Value);

            using SqliteDataReader lector = cmd.ExecuteReader();

            while (lector.Read())
            {
                int? Entero(int i) => lector.IsDBNull(i) ? null : Convert.ToInt32(lector.GetValue(i), CultureInfo.InvariantCulture);
                double? Real(int i) => lector.IsDBNull(i) ? null : Convert.ToDouble(lector.GetValue(i), CultureInfo.InvariantCulture);

                meses.Add(new Mes(
                    lector.GetString(0), lector.GetString(1),
                    Entero(2), Real(3), Entero(4), Entero(5), Entero(6), Real(7), Entero(8), Entero(9), Real(10), Entero(11)));
            }
        }
        catch (SqliteException)
        {
            // Una base que aún no ha arrancado con esta versión no tiene la tabla.
        }

        return meses;
    }


    /// <summary>Guarda los meses leídos; solo escribe los que cambian (para no sincronizar lo mismo cada noche).</summary>
    public static int Guardar(SqliteConnection conexion, IEnumerable<Mes> meses)
    {
        var guardados = Leer(conexion).ToDictionary(m => (m.CongreCodigo, m.MesReferencia));
        int escritos = 0;

        foreach (Mes mes in meses)
        {
            if (guardados.TryGetValue((mes.CongreCodigo, mes.MesReferencia), out Mes? antes) && antes == mes)
            {
                continue;
            }

            using SqliteCommand cmd = conexion.CreateCommand();
            cmd.CommandText = $"""
                INSERT INTO {Tabla} (CongreCodigo, Mes, Publicadores, AsistenciaFinSemana, PublicadoresInformes, PublicadoresCursos,
                                     AuxiliaresInformes, AuxiliaresHoras, AuxiliaresCursos, RegularesInformes, RegularesHoras, RegularesCursos, Fecha)
                VALUES ($c, $m, $p, $a, $pi, $pc, $ai, $ah, $ac, $ri, $rh, $rc, $f)
                ON CONFLICT(CongreCodigo, Mes) DO UPDATE SET
                    Publicadores = excluded.Publicadores, AsistenciaFinSemana = excluded.AsistenciaFinSemana,
                    PublicadoresInformes = excluded.PublicadoresInformes, PublicadoresCursos = excluded.PublicadoresCursos,
                    AuxiliaresInformes = excluded.AuxiliaresInformes, AuxiliaresHoras = excluded.AuxiliaresHoras, AuxiliaresCursos = excluded.AuxiliaresCursos,
                    RegularesInformes = excluded.RegularesInformes, RegularesHoras = excluded.RegularesHoras, RegularesCursos = excluded.RegularesCursos,
                    Fecha = excluded.Fecha;
                """;

            void Poner(string nombre, object? valor) => cmd.Parameters.AddWithValue(nombre, valor ?? DBNull.Value);

            Poner("$c", mes.CongreCodigo);
            Poner("$m", mes.MesReferencia);
            Poner("$p", mes.Publicadores);
            Poner("$a", mes.AsistenciaFinSemana);
            Poner("$pi", mes.PublicadoresInformes);
            Poner("$pc", mes.PublicadoresCursos);
            Poner("$ai", mes.AuxiliaresInformes);
            Poner("$ah", mes.AuxiliaresHoras);
            Poner("$ac", mes.AuxiliaresCursos);
            Poner("$ri", mes.RegularesInformes);
            Poner("$rh", mes.RegularesHoras);
            Poner("$rc", mes.RegularesCursos);
            Poner("$f", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
            escritos++;
        }

        return escritos;
    }


    /// <summary>
    /// Las cifras del circuito: del último mes completo de JW Hub, los publicadores activos y los
    /// cursos bíblicos (sumando las congregaciones), y la media de auxiliares de los 6 meses que
    /// acaban en él (la suma entre 6). Completo: con al menos tantas congregaciones como el
    /// anterior (un mes que acaba de cerrarse lo tienen solo las que ya han informado: con él, el
    /// circuito salía con los publicadores de una congregación). Null si no hay nada de JW Hub
    /// (entonces Inicio calcula con los informes de SCCosmos).
    /// </summary>
    public static Resumen? ResumenCircuito(IEnumerable<Mes> meses)
    {
        var porMes = meses
            .Where(m => m.Fecha is not null)
            .GroupBy(m => m.Fecha!.Value)
            .OrderByDescending(g => g.Key)
            .ToList();

        if (porMes.Count == 0)
        {
            return null;
        }

        static int Congregaciones(IEnumerable<Mes> mes) => mes.Select(m => m.CongreCodigo).Distinct().Count();

        var ultimo = porMes
            .Where((g, i) => i == porMes.Count - 1 || Congregaciones(g) >= Congregaciones(porMes[i + 1]))
            .First();

        var paraMedia = porMes
            .Where(g => g.Key <= ultimo.Key && g.Key > ultimo.Key.AddMonths(-MesesMedia))
            .ToList();

        return new Resumen(
            ultimo.Key,
            ultimo.Sum(m => m.Publicadores ?? 0),
            ultimo.Sum(m => m.CursosBiblicos),
            paraMedia.Average(g => g.Sum(m => m.AuxiliaresInformes ?? 0)),
            paraMedia.Count);
    }
}
