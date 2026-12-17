#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LAS ACTIVIDADES DE UNA SEMANA
//
// Una semana puede tener varias: dos visitas a la vez (la del superintendente
// y la de su sustituto) o dos asambleas el mismo fin de semana. Cada una es
// una fila de Semanas, con el mismo martes.
//
// Manda la del superintendente: de ella son el programa del día, el tiempo, el
// widget y lo que se abre desde un aviso. La de su sustituto va detrás, aunque
// se creara antes.
// =============================================================

public static class ActividadesSemana
{
    /// <summary>Una actividad y cómo se enseña: «Visita · Cantavieja (SCS)», «Asamblea de circuito · Sección A»…</summary>
    public sealed record Actividad(long Id, DateTime Martes, string Nombre, bool EsVisita);

    private const string VisitaDelSustituto = "Visita de SCS";


    /// <summary>
    /// Para el ORDER BY de una consulta de Semanas: primero la del superintendente; luego, la de su sustituto, y al
    /// final, una fila vacía (la que se crea para las anotaciones).
    /// </summary>
    public static string Orden(string alias = "")
    {
        string a = alias.Length > 0 ? alias + "." : "";

        return $"CASE WHEN trim(COALESCE({a}Actividad, '')) = '' AND trim(COALESCE({a}Tipo, '')) = '' THEN 2 "
             + $"WHEN trim(COALESCE({a}Tipo, '')) = '{VisitaDelSustituto}' COLLATE NOCASE THEN 1 ELSE 0 END, {a}Id";
    }


    /// <summary>Las de la semana de ese martes, la principal primero.</summary>
    public static List<Actividad> DeLaSemana(SqliteConnection conexion, DateTime martes) =>
        Leer(conexion, "date(FechaMartes) = date($martes)", martes);


    /// <summary>Las de la primera semana con algo programado después de la de ese martes (la «Próxima» de Inicio).</summary>
    public static List<Actividad> Proximas(SqliteConnection conexion, DateTime martes) =>
        Leer(
            conexion,
            "date(FechaMartes) = (SELECT MIN(date(FechaMartes)) FROM Semanas WHERE date(FechaMartes) > date($martes) AND trim(COALESCE(Actividad, '')) <> '')",
            martes);


    private static List<Actividad> Leer(SqliteConnection conexion, string cuales, DateTime martes)
    {
        var filas = new List<(long Id, DateTime Martes, string Actividad, string Congregacion, string Tipo, string Seccion, string Fecha)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = $"""
            SELECT Id, date(FechaMartes), Actividad, Congregacion, Tipo, SeccionAsamblea, FechaAsamblea
            FROM Semanas
            WHERE {cuales} AND trim(COALESCE(Actividad, '')) <> ''
            ORDER BY {Orden()};
            """;
        cmd.Parameters.AddWithValue("$martes", martes.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        using (SqliteDataReader lector = cmd.ExecuteReader())
        {
            while (lector.Read())
            {
                string Texto(int i) => lector.IsDBNull(i) ? "" : (Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture) ?? "").Trim();

                filas.Add((lector.GetInt64(0), DateTime.ParseExact(Texto(1), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Texto(2), Texto(3), Texto(4), Texto(5), Texto(6)));
            }
        }

        return filas
            .Select(f => new Actividad(
                f.Id,
                f.Martes,
                // El día de la asamblea, solo para distinguirla de la otra.
                Nombre(f.Actividad, f.Congregacion, f.Tipo, f.Seccion, filas.Count > 1 ? f.Fecha : ""),
                EsVisita(f.Actividad)))
            .ToList();
    }

    private static bool EsVisita(string actividad) =>
        string.Equals(actividad, "Visita", StringComparison.OrdinalIgnoreCase);

    private static string Nombre(string actividad, string congregacion, string tipo, string seccion, string fecha)
    {
        if (EsVisita(actividad) && congregacion.Length > 0)
        {
            // «Visita de SCS» → «(SCS)»; «Visita (con SCS)» → «(con SCS)»; la de siempre, sin nada.
            string detalle = string.Equals(tipo, VisitaDelSustituto, StringComparison.OrdinalIgnoreCase)
                ? " (SCS)"
                : Regex.Match(tipo, @"\(.+\)$") is { Success: true } m ? " " + m.Value : "";

            return $"Visita · {congregacion}{detalle}";
        }

        if (string.Equals(actividad, "Asamblea de circuito", StringComparison.OrdinalIgnoreCase) && seccion.Length > 0)
        {
            actividad = $"Asamblea de circuito · Sección {seccion}";
        }

        return fecha.Length > 0 ? $"{actividad} · {char.ToLower(fecha[0], CultureInfo.GetCultureInfo("es-ES"))}{fecha[1..]}" : actividad;
    }


    /// <summary>«Próxima: Visita · Cantavieja» o, si son varias, «Próximas:» y una por línea; vacío, si no hay ninguna.</summary>
    public static string TextoProximas(IReadOnlyList<Actividad> actividades) =>
        Lista(actividades.Count > 1 ? "Próximas" : "Próxima", actividades);


    /// <summary>
    /// Lo que la tarjeta de esta semana no enseña, si hay varias actividades: con una visita (la tarjeta es suya), las
    /// demás; con dos asambleas, las dos, que en la tarjeta no se distinguen. Vacío, si solo hay una.
    /// </summary>
    public static string TextoDeEstaSemana(IReadOnlyList<Actividad> actividades) =>
        actividades.Count < 2 ? ""
        : actividades[0].EsVisita ? Lista("También", actividades.Skip(1).ToList())
        : Lista("Esta semana", actividades);


    private static string Lista(string titulo, IReadOnlyList<Actividad> actividades) =>
        actividades.Count switch
        {
            0 => "",
            1 => $"{titulo}: {actividades[0].Nombre}",
            _ => $"{titulo}:\n" + string.Join("\n", actividades.Select(a => "• " + a.Nombre))
        };
}