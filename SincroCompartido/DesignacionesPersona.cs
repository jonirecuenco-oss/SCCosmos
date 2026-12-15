#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// LAS DESIGNACIONES DE JW HUB
//
// En JW Hub, en el «Estado» de cada persona, «Designaciones»: Betel,
// voluntarios, familia Betel… y también los precursores. Se guardan
// (Personas.Designaciones, una por línea) todas menos «Precursor
// regular» y «Precursor especial», que ya van en Servicio. Solo las
// escribe la sincronización con JW Hub (PC y móvil), en la ficha
// actual de cada persona; no se editan a mano. «Betel» de Inicio
// cuenta a quien tiene alguna de las de Betel
// (ResumenActividadInicio.DesignacionesBetel).
// ============================================================

/// <summary>Lo que se lee del «Estado» de una persona en JW Hub (PC y móvil).</summary>
public static class EstadoJwHub
{
    /// <summary>
    /// «Fecha de nacimiento (edad)» y «Fecha de bautismo (edad)»: «22 de febrero de 2005 (21.8)»
    /// → «22/02/2005». «» si no es una fecha completa (entonces se queda la aproximada de la edad).
    /// </summary>
    public static string Fecha(string? texto)
    {
        string limpio = (texto ?? "").Replace("​", "");
        int parentesis = limpio.IndexOf('(');

        if (parentesis >= 0)
        {
            limpio = limpio[..parentesis];
        }

        Match m = Regex.Match(
            Regex.Replace(limpio, @"\s+", " ").Trim(),
            @"^(\d{1,2}) de (\p{L}+)\.? (?:del? )?(\d{4})$",
            RegexOptions.IgnoreCase);

        if (!m.Success)
        {
            return "";
        }

        string nombreMes = m.Groups[2].Value.ToLowerInvariant();
        int mes = Array.FindIndex(Meses, x => nombreMes.StartsWith(x, StringComparison.Ordinal)) + 1;
        int dia = int.Parse(m.Groups[1].Value);
        int anio = int.Parse(m.Groups[3].Value);

        return mes >= 1 && anio is >= 1900 and <= 2100 && dia >= 1 && dia <= DateTime.DaysInMonth(anio, mes)
            ? $"{dia:00}/{mes:00}/{anio}"
            : "";
    }


    // Por sus tres primeras letras (también «sept»).
    private static readonly string[] Meses =
        { "ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic" };
}


public static class DesignacionesPersona
{
    /// <summary>Las que no se guardan (ya van en Servicio).</summary>
    public static readonly string[] Excluidas = { "Precursor regular", "Precursor especial" };


    /// <summary>
    /// Las designaciones leídas, sin las de precursor, sin repetir y una por línea
    /// («» si no tiene ninguna).
    /// </summary>
    public static string Filtrar(IEnumerable<string?> leidas) =>
        string.Join(
            "\n",
            leidas
                .Select(d => Regex.Replace(d ?? "", @"[\s​]+", " ").Trim())
                .Where(d => d.Length > 0 && !Excluidas.Any(e => e.Equals(d, StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase));


    /// <summary>
    /// Guarda las designaciones leídas en JW Hub en la ficha actual de cada persona,
    /// por su nombre de JW Hub (solo si hay una ficha con él). Null: no se pudo leer
    /// su «Estado» (no se toca). Devuelve cuántas fichas cambian. Con los disparadores
    /// de la sincronización: llegan a los demás dispositivos.
    /// </summary>
    public static int Guardar(SqliteConnection conexion, IEnumerable<(string? NombreJWHub, string? Designaciones)> leidas)
    {
        int cambiadas = 0;

        foreach (var (nombre, designaciones) in leidas)
        {
            if (designaciones is null || string.IsNullOrWhiteSpace(nombre))
            {
                continue;
            }

            var ids = new List<long>();

            using (SqliteCommand buscar = conexion.CreateCommand())
            {
                buscar.CommandText = """
                    SELECT Id FROM Personas
                    WHERE NombreJWHub = $nombre
                      AND MesHistorico IS NULL
                      AND (FechaEliminacion IS NULL OR trim(FechaEliminacion) = '')
                    LIMIT 2;
                    """;
                buscar.Parameters.AddWithValue("$nombre", nombre.Trim());

                using SqliteDataReader lector = buscar.ExecuteReader();

                while (lector.Read())
                {
                    ids.Add(lector.GetInt64(0));
                }
            }

            if (ids.Count == 1)
            {
                cambiadas += GuardarEnFicha(conexion, ids[0], designaciones);
            }
        }

        return cambiadas;
    }


    /// <summary>Las de una ficha concreta (la de una persona recién dada de alta desde JW Hub). 1 si cambian.</summary>
    public static int GuardarEnFicha(SqliteConnection conexion, long personaId, string designaciones)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            UPDATE Personas SET Designaciones = $designaciones
            WHERE Id = $id AND COALESCE(Designaciones, '') <> $designaciones;
            """;
        cmd.Parameters.AddWithValue("$designaciones", designaciones ?? "");
        cmd.Parameters.AddWithValue("$id", personaId);
        return cmd.ExecuteNonQuery();
    }
}
