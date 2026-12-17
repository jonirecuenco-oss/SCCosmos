#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// QUÉ HAY GUARDADO DE CADA VISITA
//
// La misma regla en Windows y en Android. Cada visita enseña lo suyo: las
// personas de entonces (InstantaneasVisita), su registro de territorios
// (TerritoriosImportados), las cuentas y la asistencia hasta su mes, su
// programa, sus notas y anotaciones, su agenda, y su S-303 con las cartas y
// el mensaje que se envió (EnviosS303).
//
// Sin nada guardado no se entra en la visita: su botón sale en gris y en
// Calendario no hay enlace. En una visita pasada, tampoco en las pestañas de
// las que no hay nada: nunca se enseña lo de ahora como si fuera de entonces.
//
// Una visita es «pasada» una semana después de su domingo: hasta entonces se
// puede terminar lo que quede (el S-303 y su mensaje).
// =============================================================

/// <summary>Una visita del calendario (su fila de Semanas). El mes, «yyyy-MM».</summary>
public sealed record VisitaCalendario(long SemanaId, string Mes, DateTime Martes, bool DeSustituto, bool Importada);


[Flags]
public enum PartesVisita
{
    Nada = 0,
    Publicadores = 1,
    Programa = 2,
    Reuniones = 4,
    Cuentas = 8,
    Notas = 16,
    Anotaciones = 32,
    Territorios = 64,
    Agenda = 128,
    S303 = 256
}


/// <summary>Una visita con lo que tiene: su número («Visita 1» es la primera del calendario) y sus partes con datos.</summary>
public sealed record VisitaGuardada(string Codigo, int Numero, VisitaCalendario Semana, PartesVisita Partes, bool ConDatos)
{
    public const int DiasHastaPasada = 7;

    public string Mes => Semana.Mes;

    public DateTime Martes => Semana.Martes;

    public DateTime Domingo => Semana.Martes.AddDays(5);

    /// <summary>El último mes con asistencia en los doce que acaban en el de la visita; null si no hay.</summary>
    public string? UltimaAsistencia { get; init; }

    /// <summary>El último mes con cuentas, igual.</summary>
    public string? UltimasCuentas { get; init; }

    public static bool EsPasada(DateTime martes, DateTime hoy) => hoy.Date > martes.Date.AddDays(5 + DiasHastaPasada);

    public bool Pasada(DateTime hoy) => EsPasada(Martes, hoy);

    /// <summary>Si se puede abrir esa pestaña. Notas, anotaciones y S-303, siempre: son lo que escribe uno mismo.</summary>
    public bool SeVe(PartesVisita parte, DateTime hoy) =>
        !Pasada(hoy)
        || (Partes & parte) != 0
        || parte is PartesVisita.Notas or PartesVisita.Anotaciones or PartesVisita.S303;

    /// <summary>El día al que se refieren sus datos: su domingo si ya ha pasado (las edades, los territorios caducados…).</summary>
    public DateTime Referencia(DateTime hoy) => Pasada(hoy) ? Domingo : hoy.Date;
}


public sealed record BotonVisita(string Texto, VisitaGuardada Visita, bool Elegida, string Detalle)
{
    public bool ConDatos => Visita.ConDatos;
}


public static class VisitasGuardadas
{
    private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");


    // =========================================================
    // BOTONES Y ENLACES
    // =========================================================

    /// <summary>
    /// Un botón por cada visita hecha (en gris si no hay nada de ella), las que vengan si ya tienen algo
    /// y la que se está viendo.
    /// </summary>
    public static List<BotonVisita> Botones(IEnumerable<VisitaGuardada> visitas, string mesElegido, DateTime hoy) =>
        visitas
            .Where(v => v.Martes <= hoy.Date || v.ConDatos || v.Mes == mesElegido)
            .Select(v => new BotonVisita($"Visita {v.Numero}", v, v.Mes == mesElegido, Detalle(v)))
            .ToList();

    private static string Detalle(VisitaGuardada v) =>
        $"Del {v.Martes.ToString("d 'de' MMMM", Espanol)} al {v.Domingo.ToString("d 'de' MMMM 'de' yyyy", Espanol)}"
        + (v.Semana.DeSustituto ? " · la hizo el sustituto (SCS)" : "")
        + (v.ConDatos ? "" : " · no hay nada guardado de esta visita");

    /// <summary>Si se puede entrar en la visita de esa semana a esa congregación.</summary>
    public static bool ConDatos(Dictionary<string, List<VisitaGuardada>> visitas, string? congregacion, DateTime martes) =>
        visitas.GetValueOrDefault((congregacion ?? "").Trim())?.Any(v => v.ConDatos && v.Martes == martes.Date) == true;

    /// <summary>La última hecha (o la de esta semana) que tenga algo; si no, la primera que venga con algo; si no, ninguna.</summary>
    public static VisitaGuardada? Ultima(IEnumerable<VisitaGuardada> visitas, DateTime hoy)
    {
        List<VisitaGuardada> conDatos = visitas.Where(v => v.ConDatos).ToList();
        return conDatos.LastOrDefault(v => v.Martes <= hoy.Date) ?? conDatos.FirstOrDefault();
    }


    // =========================================================
    // LEER
    // =========================================================

    /// <summary>
    /// Todas las visitas de cada congregación (por su nombre), de la primera a la última del calendario.
    /// Con acceso limitado solo cuenta lo que ese perfil puede ver.
    /// </summary>
    public static Dictionary<string, List<VisitaGuardada>> Leer(
        SqliteConnection conexion,
        bool accesoCompleto = true,
        string perfilAnotaciones = AnotacionesSemana.PerfilSC)
    {
        var instantaneas = Meses(conexion, "SELECT DISTINCT trim(CongregacionCodigo), MesHistorico FROM Personas WHERE COALESCE(MesHistorico, '') <> '';");
        var programa = Meses(conexion, "SELECT DISTINCT trim(CongreCodigo), MesReferencia FROM ProgramaVisitaV2;");
        var asistencia = Meses(conexion, "SELECT DISTINCT trim(CongreCodigo), MesReferencia FROM AsistenciaReuniones WHERE COALESCE(Reuniones, 0) <> 0 OR COALESCE(Asistencia, 0) <> 0;");
        var cuentas = Meses(conexion,
            """
            SELECT DISTINCT trim(CongreCodigo), MesReferencia FROM ContabilidadMes
            WHERE COALESCE(Gastos, 0) <> 0 OR COALESCE(Mantenimiento, 0) <> 0 OR COALESCE(ObraMundial, 0) <> 0
               OR COALESCE(ObraResolucion, 0) <> 0 OR COALESCE(Saldo, 0) <> 0;
            """);

        var recibido = new HashSet<(string Codigo, string Mes)>();
        var agenda = new HashSet<(string Codigo, string Mes)>();
        var s303 = new HashSet<(string Codigo, string Mes)>();
        var cerradas = new HashSet<(string Codigo, string Mes)>();
        var territorios = new HashSet<(string Codigo, string Mes)>();
        var conNotas = new HashSet<long>();
        var conAnotaciones = new HashSet<long>();

        // «[]»: los puntos de la agenda, si se han quitado todos.
        foreach (string clave in Textos(conexion, "SELECT Clave FROM Configuracion WHERE COALESCE(Valor, '') NOT IN ('', '[]') AND (Clave GLOB 'ProgramaWeb_Recibido_*' OR Clave GLOB 'ProgramaWeb_AgendaPuntos_*' OR Clave GLOB 'Visita_S303_*' OR Clave GLOB 'Visita_Cerrada_*');"))
        {
            if (Regex.Match(clave, @"^(ProgramaWeb_Recibido|ProgramaWeb_AgendaPuntos|Visita_S303|Visita_Cerrada)_(.+)_(\d{4}-\d{2})$") is { Success: true } m)
            {
                (m.Groups[1].Value switch { "ProgramaWeb_Recibido" => recibido, "Visita_S303" => s303, "Visita_Cerrada" => cerradas, _ => agenda }).Add((m.Groups[2].Value, m.Groups[3].Value));
            }
        }

        using (SqliteCommand cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                SELECT DISTINCT Categoria, CASE WHEN Categoria = 'S-303' THEN COALESCE(NombreArchivo, '') ELSE '' END FROM Documentos
                WHERE length(ContenidoArchivo) > 0
                  AND (Categoria = 'S-303' OR Categoria GLOB 'Archivo del circuito|c*|[0-9]*' OR Categoria GLOB 'Agenda de la visita|*'
                       OR Categoria GLOB 'Territorios de la visita|*' OR Categoria GLOB 'Anotaciones de la semana|*');
                """;

            using SqliteDataReader lector = cmd.ExecuteReader();

            while (lector.Read())
            {
                string categoria = lector.GetString(0);

                if (ArchivoCircuitoDatos.VisitaDeS303(lector.GetString(1)) is { } visita)
                {
                    s303.Add(visita);
                }
                else if (Regex.Match(categoria, @"^(Archivo del circuito\|c|Agenda de la visita\||Territorios de la visita\|)(.+)\|(\d{4}-\d{2})$") is { Success: true } m)
                {
                    (m.Groups[1].Value[0] switch { 'T' => territorios, _ => categoria.StartsWith("Agenda", StringComparison.Ordinal) ? agenda : s303 }).Add((m.Groups[2].Value, m.Groups[3].Value));
                }
                else if (categoria.Split('|') is [_, string semana, string perfil] && perfil == perfilAnotaciones && long.TryParse(semana, NumberStyles.None, CultureInfo.InvariantCulture, out long id))
                {
                    conAnotaciones.Add(id);
                }
            }
        }

        foreach (string semana in Textos(conexion, "SELECT DISTINCT CAST(SemanaId AS TEXT) FROM NotasVisita WHERE trim(COALESCE(Respuesta, '')) <> '' OR COALESCE(EsAlerta, 0) = 1;"))
        {
            conNotas.Add(long.Parse(semana, CultureInfo.InvariantCulture));
        }

        foreach (string semana in Textos(conexion, $"SELECT Semana FROM {AnotacionesSemana.Tabla} WHERE Perfil = $v AND trim(COALESCE(Texto, '')) <> '';", perfilAnotaciones))
        {
            if (long.TryParse(semana, NumberStyles.None, CultureInfo.InvariantCulture, out long id))
            {
                conAnotaciones.Add(id);
            }
        }

        foreach ((string codigo, string mes) in TerritoriosImportados.VisitasActuales(conexion))
        {
            territorios.Add((codigo, mes));
        }

        Dictionary<string, string> codigos = ArchivoCircuitoDatos.LeerCongregaciones(conexion)
            .GroupBy(c => c.Value, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Key, StringComparer.CurrentCultureIgnoreCase);

        var resultado = new Dictionary<string, List<VisitaGuardada>>(StringComparer.CurrentCultureIgnoreCase);

        foreach ((string congregacion, List<VisitaCalendario> visitas) in ArchivoCircuitoDatos.Visitas(conexion))
        {
            string codigo = codigos.GetValueOrDefault(congregacion, "");

            resultado[congregacion] = visitas.Select((v, i) =>
            {
                (string, string) clave = (codigo, v.Mes);
                var partes = PartesVisita.Nada;

                void Si(bool hay, PartesVisita parte) => partes |= hay ? parte : PartesVisita.Nada;

                string? ultimaAsistencia = UltimoEnSuAnio(asistencia[codigo], v.Martes);
                string? ultimasCuentas = UltimoEnSuAnio(cuentas[codigo], v.Martes);

                // Las de la última importada hasta ella; si es una cerrada (InstantaneasVisita), solo son las suyas.
                string? importada = instantaneas[codigo].Where(m => string.CompareOrdinal(m, v.Mes) <= 0).Max();
                Si(importada is not null && (importada == v.Mes || !cerradas.Contains((codigo, importada))), PartesVisita.Publicadores);
                Si(programa[codigo].Contains(v.Mes) || recibido.Contains(clave), PartesVisita.Programa);
                Si(ultimaAsistencia is not null, PartesVisita.Reuniones);
                Si(ultimasCuentas is not null, PartesVisita.Cuentas);
                Si(conNotas.Contains(v.SemanaId), PartesVisita.Notas);
                Si(conAnotaciones.Contains(v.SemanaId), PartesVisita.Anotaciones);
                Si(territorios.Contains(clave), PartesVisita.Territorios);
                Si(agenda.Contains(clave) || recibido.Contains(clave), PartesVisita.Agenda);
                Si(s303.Contains(clave), PartesVisita.S303);

                // Las cuentas y la asistencia van por meses: que haya de los de antes no dice que haya algo de
                // esta visita. Y las personas, solo si se importaron para ella.
                const PartesVisita suyas = PartesVisita.Programa | PartesVisita.Anotaciones;
                const PartesVisita soloSC = PartesVisita.Notas | PartesVisita.Territorios | PartesVisita.Agenda | PartesVisita.S303;

                bool conDatos = codigo.Length > 0
                    && (v.Importada
                        || instantaneas[codigo].Contains(v.Mes)
                        || (partes & suyas) != 0
                        || (accesoCompleto && (partes & soloSC) != 0));

                return new VisitaGuardada(codigo, i + 1, v, partes, conDatos) { UltimaAsistencia = ultimaAsistencia, UltimasCuentas = ultimasCuentas };
            }).ToList();
        }

        return resultado;
    }

    /// <summary>Las de una congregación; vacía si no tiene ninguna en el calendario.</summary>
    public static List<VisitaGuardada> Leer(
        SqliteConnection conexion,
        string? congregacion,
        bool accesoCompleto = true,
        string perfilAnotaciones = AnotacionesSemana.PerfilSC) =>
        Leer(conexion, accesoCompleto, perfilAnotaciones).GetValueOrDefault((congregacion ?? "").Trim()) ?? new List<VisitaGuardada>();

    // El último de los doce meses que acaban en el de la visita.
    private static string? UltimoEnSuAnio(IEnumerable<string> meses, DateTime martes)
    {
        string desde = martes.AddMonths(-11).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        string hasta = martes.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return meses.Where(m => string.CompareOrdinal(m, desde) >= 0 && string.CompareOrdinal(m, hasta) <= 0).Max();
    }

    private static ILookup<string, string> Meses(SqliteConnection conexion, string sql)
    {
        var filas = new List<(string Codigo, string Mes)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = sql;
        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            if (!lector.IsDBNull(0) && !lector.IsDBNull(1))
            {
                filas.Add((lector.GetString(0), lector.GetString(1)));
            }
        }

        return filas.ToLookup(f => f.Codigo, f => f.Mes);
    }

    private static List<string> Textos(SqliteConnection conexion, string sql, string? valor = null)
    {
        var textos = new List<string>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = sql;

        if (valor is not null)
        {
            cmd.Parameters.AddWithValue("$v", valor);
        }

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            if (!lector.IsDBNull(0))
            {
                textos.Add(lector.GetString(0));
            }
        }

        return textos;
    }
}
