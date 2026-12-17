#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// EL ARCHIVO DEL CIRCUITO, DENTRO DE LA BASE
//
// Los archivos van en Documentos, con su contenido, como los de
// Correspondencia: categoría «Archivo del circuito|{dónde está}». Las
// secciones y carpetas propias, en Configuracion, una clave cada una. Todo se
// sincroniza y no hace falta ninguna carpeta del PC ni del móvil.
//
// Las secciones de siempre no se guardan (solo si se renombran o se borran):
// son las mismas, con el mismo Id, en todos los dispositivos.
//
// Las carpetas de «S-303 y S-2» salen del calendario: cada congregación, con
// «Entre visitas» y sus visitas. El S-303 de una visita es el mismo documento
// de Visitas › S-303 (categoría «S-303», «S-303_{código}_{aaaa-MM}.pdf»): no
// hay dos copias.
// =============================================================

public sealed class SeccionVfs
{
    public string Id { get; set; } = "";

    public string NombreLimpio { get; set; } = "";

    /// <summary>El número de las de siempre (10, SCS; 12, hermanos con potencial…); 0 en las propias.</summary>
    public int IdEspecial { get; set; }

    public long Orden { get; set; }
}

public sealed class CarpetaVfs
{
    public string Id { get; set; } = "";

    public string SeccionId { get; set; } = "";

    /// <summary>La carpeta que la contiene; null, en el primer nivel de la sección.</summary>
    public string? ParentId { get; set; }

    public string Nombre { get; set; } = "";

    public int Orden { get; set; }

    /// <summary>Sale del calendario (una congregación, una visita): no se renombra ni se borra.</summary>
    public bool Fija { get; set; }
}

public sealed class ArchivoVfs
{
    /// <summary>Su Id en Documentos.</summary>
    public int DocumentoId { get; set; }

    public string Id => "d" + DocumentoId.ToString(CultureInfo.InvariantCulture);

    public string SeccionId { get; set; } = "";

    /// <summary>La carpeta que lo contiene; null, en el primer nivel de la sección.</summary>
    public string? CarpetaId { get; set; }

    public string NombreOriginal { get; set; } = "";

    /// <summary>Cómo se llama en Documentos (el S-303 de una visita se enseña con el nombre de la congregación).</summary>
    public string NombreArchivo { get; set; } = "";

    /// <summary>El S-303 de una visita (el mismo de Visitas › S-303): no se renombra.</summary>
    public bool EsS303 { get; set; }
}

public sealed class ContenidoArchivo
{
    public List<SeccionVfs> Secciones { get; } = new();

    public List<CarpetaVfs> Carpetas { get; } = new();

    public List<ArchivoVfs> Archivos { get; } = new();
}

public sealed record FilaPotencial(string Id, int PersonaId, string Descripcion);

public sealed record FilaProblema(string Id, string Congregacion, string Descripcion);


public static class ArchivoCircuitoDatos
{
    public const string PrefijoCategoria = "Archivo del circuito|";

    public const string CategoriaS303 = "S-303";

    /// <summary>La sección «S-303 y S-2».</summary>
    public const string SeccionS303 = "s1";

    /// <summary>
    /// «Archivos judiciales», «Asuntos complejos», «Hermanos con potencial» y «Problemas pendientes»: no llegan al
    /// dispositivo de la esposa (SincroReservado).
    /// </summary>
    internal static readonly IReadOnlySet<string> SeccionesReservadas = new HashSet<string> { "s3", "s6", "s12", "s14" };

    /// <summary>Lo máximo por archivo: la sincronización no admite mensajes de más de 32 MB (ya codificados).</summary>
    public const int MaxBytes = 20 * 1024 * 1024;

    private const string ClaveSeccion = "Archivo_Seccion_";
    internal const string ClaveCarpeta = "Archivo_Carpeta_";
    private const string ClavePotencial = "Archivo_Potencial_";
    private const string ClaveProblema = "Archivo_Problema_";
    private const string EntreVisitas = "entre";

    /// <summary>Las listas de «Hermanos con potencial» y «Problemas pendientes» (una clave por fila), también reservadas.</summary>
    internal static readonly string[] ListasReservadas = { ClavePotencial, ClaveProblema };

    private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

    private static readonly (int Id, string Nombre)[] SeccionesDeSiempre =
    {
        (1, "S-303 Y S-2"),
        (3, "ARCHIVOS JUDICIALES"),
        (4, "ORADORES ASAMBLEAS"),
        (6, "ASUNTOS COMPLEJOS"),
        (7, "INSTRUCTORES ESP"),
        (8, "ORGANIZACIÓN ASAMBLEAS"),
        (9, "SC QUE COMPARTEN SALÓN"),
        (10, "SCS"),
        (11, "CORRESPONDENCIA EER (SKE)"),
        (12, "HERMANOS CON POTENCIAL"),
        (13, "HISTÓRICO CONGREGACIONES VISITADAS"),
        (14, "PROBLEMAS PENDIENTES"),
        (15, "CEH"),
        (16, "ÚLTIMO INFORME S-318"),
        (17, "FORMULARIOS CO-14")
    };


    // =========================================================
    // LEER
    // =========================================================

    /// <summary>Todas las secciones, carpetas y archivos (de estos, solo el nombre: el contenido, con LeerArchivo).</summary>
    public static ContenidoArchivo Leer(SqliteConnection conexion)
    {
        var contenido = new ContenidoArchivo();

        contenido.Secciones.AddRange(LeerSecciones(conexion));

        var documentos = LeerDocumentos(conexion);

        List<CarpetaVfs> propias = LeerClaves(conexion, ClaveCarpeta)
            .Select(c => new CarpetaVfs
            {
                Id = c.Id,
                SeccionId = Texto(c.Datos, "seccion"),
                ParentId = Texto(c.Datos, "padre") is { Length: > 0 } padre ? padre : null,
                Nombre = Texto(c.Datos, "nombre"),
                Orden = 1000
            })
            .ToList();

        contenido.Carpetas.AddRange(CarpetasDelCalendario(conexion, documentos.Select(d => d.Destino).Concat(propias.Select(c => c.ParentId ?? "")).ToList()));
        contenido.Carpetas.AddRange(propias);

        // Cada archivo, en su carpeta o, si está en el primer nivel, en su sección.
        var seccionDe = contenido.Carpetas
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => g.First().SeccionId);
        var secciones = contenido.Secciones.Select(s => s.Id).ToHashSet();

        foreach ((int id, string destino, string nombre, string nombreArchivo, bool esS303) in documentos)
        {
            bool enCarpeta = seccionDe.TryGetValue(destino, out string? seccion);

            if (enCarpeta || secciones.Contains(destino))
            {
                contenido.Archivos.Add(new ArchivoVfs
                {
                    DocumentoId = id,
                    SeccionId = enCarpeta ? seccion! : destino,
                    CarpetaId = enCarpeta ? destino : null,
                    NombreOriginal = nombre,
                    NombreArchivo = nombreArchivo,
                    EsS303 = esS303
                });
            }
        }

        return contenido;
    }

    private static List<SeccionVfs> LeerSecciones(SqliteConnection conexion)
    {
        var secciones = SeccionesDeSiempre
            .Select((s, i) => new SeccionVfs { Id = "s" + s.Id, NombreLimpio = s.Nombre, IdEspecial = s.Id, Orden = i })
            .ToDictionary(s => s.Id);

        foreach ((string id, JsonObject datos) in LeerClaves(conexion, ClaveSeccion))
        {
            if (Texto(datos, "borrada") == "1")
            {
                secciones.Remove(id);
                continue;
            }

            if (!secciones.TryGetValue(id, out SeccionVfs? seccion))
            {
                // Las propias, detrás de las de siempre, por orden de creación.
                secciones[id] = seccion = new SeccionVfs { Id = id, Orden = Numero(datos, "orden") };
            }

            seccion.NombreLimpio = Texto(datos, "nombre");
        }

        return secciones.Values.OrderBy(s => s.Orden).ThenBy(s => s.NombreLimpio, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // Los archivos con contenido: dónde está cada uno y cómo se llama.
    private static List<(int Id, string Destino, string Nombre, string NombreArchivo, bool EsS303)> LeerDocumentos(SqliteConnection conexion)
    {
        var lista = new List<(int Id, string Destino, string Nombre, string NombreArchivo, bool EsS303)>();
        Dictionary<string, string> congregaciones = LeerCongregaciones(conexion);

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT Id, Categoria, COALESCE(NombreArchivo, '') FROM Documentos
            WHERE (Categoria = $s303 OR substr(Categoria, 1, length($prefijo)) = $prefijo)
              AND length(ContenidoArchivo) > 0
            ORDER BY Id;
            """;
        cmd.Parameters.AddWithValue("$s303", CategoriaS303);
        cmd.Parameters.AddWithValue("$prefijo", PrefijoCategoria);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            int id = lector.GetInt32(0);
            string categoria = lector.GetString(1);
            string nombre = lector.GetString(2);

            if (categoria != CategoriaS303)
            {
                lista.Add((id, categoria[PrefijoCategoria.Length..], nombre, nombre, false));
            }
            else if (VisitaDeS303(nombre) is var (codigo, mes))
            {
                lista.Add((id, CarpetaVisita(codigo, mes), $"S-303 - {congregaciones.GetValueOrDefault(codigo, codigo)}.pdf", nombre, true));
            }
        }

        return lista;
    }

    internal static Dictionary<string, string> LeerCongregaciones(SqliteConnection conexion)
    {
        var congregaciones = new Dictionary<string, string>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT trim(Codigo), trim(Nombre) FROM Congregaciones WHERE COALESCE(trim(Codigo), '') <> '';";

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            congregaciones[lector.GetString(0)] = lector.IsDBNull(1) ? "" : lector.GetString(1);
        }

        return congregaciones;
    }


    // =========================================================
    // «S-303 Y S-2»: CADA CONGREGACIÓN Y SUS VISITAS
    // =========================================================

    /// <summary>La carpeta de una visita («aaaa-MM»).</summary>
    public static string CarpetaVisita(string codigo, string mes) => $"c{codigo}|{mes}";

    /// <summary>La carpeta de lo que no es de ninguna visita.</summary>
    public static string CarpetaEntreVisitas(string codigo) => $"c{codigo}|{EntreVisitas}";

    /// <summary>El nombre con el que se guarda el S-303 de una visita (el mismo de Visitas › S-303).</summary>
    public static string NombreS303(string codigo, string mes) => $"S-303_{codigo}_{mes}.pdf";

    /// <summary>De quién es y de qué mes, por ese nombre.</summary>
    public static (string Codigo, string Mes)? VisitaDeS303(string? nombre)
    {
        Match partes = Regex.Match(nombre ?? "", @"^S-303_(.+)_(\d{4}-\d{2})(?!\d)", RegexOptions.IgnoreCase);
        return partes.Success ? (partes.Groups[1].Value, partes.Groups[2].Value) : null;
    }

    private static (string Codigo, string Mes)? VisitaDeCarpeta(string? id)
    {
        Match partes = Regex.Match(id ?? "", @"^c(.+)\|(\d{4}-\d{2})$");
        return partes.Success ? (partes.Groups[1].Value, partes.Groups[2].Value) : null;
    }

    /// <summary>
    /// Las visitas de cada congregación (por su nombre), de la primera a la última del calendario: la
    /// «Visita 1» es la primera, también en la página Visitas.
    /// </summary>
    public static Dictionary<string, List<VisitaCalendario>> Visitas(SqliteConnection conexion)
    {
        var visitas = new Dictionary<string, List<VisitaCalendario>>(StringComparer.CurrentCultureIgnoreCase);

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT trim(Congregacion), date(FechaMartes), COALESCE(Tipo, ''), Id, COALESCE(DatosImportados, 0) FROM Semanas
            WHERE COALESCE(trim(Congregacion), '') <> ''
              AND (Actividad LIKE 'Visita%' OR Tipo LIKE 'Visita%')
              AND date(FechaMartes) IS NOT NULL
            ORDER BY date(FechaMartes), Id;
            """;

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            // Una fila suelta que no es de un martes no es una visita.
            if (!DateTime.TryParseExact(lector.GetString(1), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime martes)
                || martes.DayOfWeek != DayOfWeek.Tuesday)
            {
                continue;
            }

            string congregacion = lector.GetString(0);
            string mes = martes.ToString("yyyy-MM", CultureInfo.InvariantCulture);

            if (!visitas.TryGetValue(congregacion, out var suyas))
            {
                visitas[congregacion] = suyas = new List<VisitaCalendario>();
            }

            if (!suyas.Any(v => v.Mes == mes))
            {
                suyas.Add(new VisitaCalendario(lector.GetInt64(3), mes, martes, lector.GetString(2).Contains("de SCS", StringComparison.OrdinalIgnoreCase), lector.GetInt64(4) == 1));
            }
        }

        return visitas;
    }

    private static IEnumerable<CarpetaVfs> CarpetasDelCalendario(
        SqliteConnection conexion,
        List<string> ocupadas)
    {
        Dictionary<string, string> congregaciones = LeerCongregaciones(conexion);
        var visitas = Visitas(conexion);

        // Lo guardado de una visita que ya no está en el calendario (o de una congregación borrada) también se ve.
        var conArchivos = ocupadas
            .Select(VisitaDeCarpeta)
            .OfType<(string Codigo, string Mes)>()
            .ToLookup(v => v.Codigo, v => v.Mes);
        var codigosConArchivos = ocupadas
            .Select(c => Regex.Match(c, @"^c([^|]+)(\||$)"))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value);

        foreach (string codigo in congregaciones.Keys.Union(codigosConArchivos).ToList())
        {
            string nombre = congregaciones.GetValueOrDefault(codigo, "Congregación " + codigo);
            string raiz = "c" + codigo;

            yield return new CarpetaVfs { Id = raiz, SeccionId = SeccionS303, Nombre = nombre, Fija = true };
            yield return new CarpetaVfs { Id = CarpetaEntreVisitas(codigo), SeccionId = SeccionS303, ParentId = raiz, Nombre = "Entre visitas", Fija = true };

            List<VisitaCalendario> suyas = visitas.GetValueOrDefault(nombre) ?? new();

            for (int i = 0; i < suyas.Count; i++)
            {
                yield return new CarpetaVfs
                {
                    Id = CarpetaVisita(codigo, suyas[i].Mes),
                    SeccionId = SeccionS303,
                    ParentId = raiz,
                    Nombre = $"Visita {i + 1} · {NombreMes(suyas[i].Mes)}{(suyas[i].DeSustituto ? " (SCS)" : "")}",
                    Orden = i + 1,
                    Fija = true
                };
            }

            int orden = suyas.Count;

            foreach (string mes in conArchivos[codigo].Distinct().Where(m => !suyas.Any(v => v.Mes == m)).OrderBy(m => m))
            {
                yield return new CarpetaVfs
                {
                    Id = CarpetaVisita(codigo, mes),
                    SeccionId = SeccionS303,
                    ParentId = raiz,
                    Nombre = $"{NombreMes(mes)} (sin visita en el calendario)",
                    Orden = ++orden,
                    Fija = true
                };
            }
        }
    }

    private static string NombreMes(string mes) =>
        DateTime.TryParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha)
            ? fecha.ToString("MMMM 'de' yyyy", Espanol)
            : mes;

    /// <summary>El Id del S-303 de una visita; null si no hay (o está vacío).</summary>
    public static int? IdS303(SqliteConnection conexion, string codigo, string mes)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            SELECT Id FROM Documentos
            WHERE Categoria = $s303 AND substr(NombreArchivo, 1, length($visita)) = $visita AND length(ContenidoArchivo) > 0
            ORDER BY Id DESC LIMIT 1;
            """;
        cmd.Parameters.AddWithValue("$s303", CategoriaS303);
        cmd.Parameters.AddWithValue("$visita", $"S-303_{codigo}_{mes}");

        return cmd.ExecuteScalar() is long id ? (int)id : null;
    }

    /// <summary>Si ese archivo, puesto ahí, es el S-303 de la visita (y no otro documento suyo).</summary>
    public static bool EsS303DeVisita(string destino, string nombre) =>
        VisitaDeCarpeta(destino) is not null
        && Regex.IsMatch(nombre, @"S-?303", RegexOptions.IgnoreCase)
        && nombre.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Si esa visita ya tiene su S-303.</summary>
    public static bool HayS303(SqliteConnection conexion, string destino) =>
        VisitaDeCarpeta(destino) is var (codigo, mes) && IdS303(conexion, codigo, mes) is not null;


    // =========================================================
    // ARCHIVOS
    // =========================================================

    /// <summary>
    /// Guarda un archivo en esa carpeta (o sección, si va en el primer nivel). El S-303 de una visita
    /// pasa a ser el de Visitas › S-303, en lugar del que hubiera.
    /// </summary>
    public static int GuardarArchivo(SqliteConnection conexion, string destino, string nombre, byte[] contenido)
    {
        ComprobarTamano(nombre, contenido);

        string categoria = PrefijoCategoria + destino;

        if (EsS303DeVisita(destino, nombre) && VisitaDeCarpeta(destino) is var (codigo, mes))
        {
            if (IdS303(conexion, codigo, mes) is int actual)
            {
                CambiarContenido(conexion, actual, contenido);
                return actual;
            }

            categoria = CategoriaS303;
            nombre = NombreS303(codigo, mes);
        }

        return Insertar(conexion, categoria, nombre, contenido);
    }

    private static int Insertar(SqliteConnection conexion, string categoria, string nombre, byte[] contenido)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Documentos (Categoria, NombreArchivo, RutaLocal, ContenidoArchivo) VALUES ($categoria, $nombre, '', $contenido);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$categoria", categoria);
        cmd.Parameters.AddWithValue("$nombre", nombre);
        cmd.Parameters.AddWithValue("$contenido", contenido);

        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Los archivos con contenido de una categoría de Documentos, por orden.</summary>
    internal static List<(int Id, string Nombre)> DeCategoria(SqliteConnection conexion, string categoria)
    {
        var archivos = new List<(int Id, string Nombre)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT Id, COALESCE(NombreArchivo, '') FROM Documentos WHERE Categoria = $categoria AND length(ContenidoArchivo) > 0 ORDER BY Id;";
        cmd.Parameters.AddWithValue("$categoria", categoria);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            archivos.Add((lector.GetInt32(0), lector.GetString(1)));
        }

        return archivos;
    }

    /// <summary>Guarda un archivo en una categoría de Documentos, en lugar del que haya en ella con ese nombre.</summary>
    internal static int Sustituir(SqliteConnection conexion, string categoria, string nombre, byte[] contenido)
    {
        ComprobarTamano(nombre, contenido);

        (int Id, string Nombre) anterior = DeCategoria(conexion, categoria).FirstOrDefault(a => string.Equals(a.Nombre, nombre, StringComparison.OrdinalIgnoreCase));

        if (anterior.Id == 0)
        {
            return Insertar(conexion, categoria, nombre, contenido);
        }

        CambiarContenido(conexion, anterior.Id, contenido);
        return anterior.Id;
    }

    private static void ComprobarTamano(string nombre, byte[] contenido)
    {
        if (contenido.Length == 0)
        {
            throw new InvalidOperationException($"«{nombre}» está vacío.");
        }

        if (contenido.Length > MaxBytes)
        {
            throw new InvalidOperationException(
                $"«{nombre}» ocupa {contenido.Length / 1048576.0:0.#} MB y el máximo por archivo es {MaxBytes / 1048576} MB.");
        }
    }

    /// <summary>El contenido de un archivo; vacío si ya no está.</summary>
    public static byte[] LeerArchivo(SqliteConnection conexion, int documentoId)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT ContenidoArchivo FROM Documentos WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", documentoId);

        return cmd.ExecuteScalar() as byte[] ?? Array.Empty<byte>();
    }

    /// <summary>Cambia el contenido de un archivo, solo si es distinto.</summary>
    public static bool CambiarContenido(SqliteConnection conexion, int documentoId, byte[] contenido)
    {
        ComprobarTamano("El archivo", contenido);

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "UPDATE Documentos SET ContenidoArchivo = $contenido WHERE Id = $id AND ContenidoArchivo IS NOT $contenido;";
        cmd.Parameters.AddWithValue("$id", documentoId);
        cmd.Parameters.AddWithValue("$contenido", contenido);

        return cmd.ExecuteNonQuery() > 0;
    }

    public static void RenombrarArchivo(SqliteConnection conexion, int documentoId, string nombre) =>
        Ejecutar(conexion, "UPDATE Documentos SET NombreArchivo = $nombre WHERE Id = $id;", ("$id", documentoId), ("$nombre", nombre));

    public static void EliminarArchivo(SqliteConnection conexion, int documentoId) =>
        Ejecutar(conexion, "DELETE FROM Documentos WHERE Id = $id;", ("$id", documentoId));


    // =========================================================
    // SECCIONES Y CARPETAS
    // =========================================================

    public static string CrearSeccion(SqliteConnection conexion, string nombre)
    {
        string id = "s-" + Guid.NewGuid().ToString("N");
        Poner(conexion, ClaveSeccion + id, new JsonObject { ["nombre"] = nombre, ["orden"] = DateTime.UtcNow.Ticks });
        return id;
    }

    public static void RenombrarSeccion(SqliteConnection conexion, SeccionVfs seccion, string nombre) =>
        Poner(conexion, ClaveSeccion + seccion.Id, new JsonObject { ["nombre"] = nombre, ["orden"] = seccion.Orden });

    /// <summary>La sección, con todo lo suyo. «S-303 y S-2» no se puede: sus carpetas son las visitas.</summary>
    public static void EliminarSeccion(SqliteConnection conexion, SeccionVfs seccion)
    {
        if (seccion.Id == SeccionS303)
        {
            throw new InvalidOperationException("Esta sección tiene los S-303 de las visitas: no se puede eliminar.");
        }

        ContenidoArchivo contenido = Leer(conexion);
        using SqliteTransaction transaccion = conexion.BeginTransaction();

        BorrarCarpetasYArchivos(conexion, contenido, contenido.Carpetas.Where(c => c.SeccionId == seccion.Id).Select(c => c.Id).Append(seccion.Id).ToHashSet());

        if (seccion.IdEspecial > 0)
        {
            Poner(conexion, ClaveSeccion + seccion.Id, new JsonObject { ["borrada"] = "1" });
        }
        else
        {
            Quitar(conexion, ClaveSeccion + seccion.Id);
        }

        transaccion.Commit();
    }

    public static string CrearCarpeta(SqliteConnection conexion, string seccionId, string? padreId, string nombre)
    {
        string id = "f-" + Guid.NewGuid().ToString("N");
        PonerCarpeta(conexion, id, seccionId, padreId, nombre);
        return id;
    }

    public static void RenombrarCarpeta(SqliteConnection conexion, CarpetaVfs carpeta, string nombre)
    {
        if (!carpeta.Fija)
        {
            PonerCarpeta(conexion, carpeta.Id, carpeta.SeccionId, carpeta.ParentId, nombre);
        }
    }

    private static void PonerCarpeta(SqliteConnection conexion, string id, string seccionId, string? padreId, string nombre) =>
        Poner(conexion, ClaveCarpeta + id, new JsonObject { ["seccion"] = seccionId, ["padre"] = padreId ?? "", ["nombre"] = nombre });

    /// <summary>La carpeta, con sus subcarpetas y sus archivos (las del calendario no se borran).</summary>
    public static void EliminarCarpeta(SqliteConnection conexion, CarpetaVfs carpeta)
    {
        if (carpeta.Fija)
        {
            return;
        }

        ContenidoArchivo contenido = Leer(conexion);
        var suyas = new HashSet<string> { carpeta.Id };

        while (contenido.Carpetas.FirstOrDefault(c => c.ParentId is not null && suyas.Contains(c.ParentId) && !suyas.Contains(c.Id)) is { } hija)
        {
            suyas.Add(hija.Id);
        }

        using SqliteTransaction transaccion = conexion.BeginTransaction();
        BorrarCarpetasYArchivos(conexion, contenido, suyas);
        transaccion.Commit();
    }

    private static void BorrarCarpetasYArchivos(SqliteConnection conexion, ContenidoArchivo contenido, HashSet<string> suyas)
    {
        foreach (ArchivoVfs archivo in contenido.Archivos.Where(a => suyas.Contains(a.CarpetaId ?? a.SeccionId)))
        {
            EliminarArchivo(conexion, archivo.DocumentoId);
        }

        foreach (string id in suyas)
        {
            Quitar(conexion, ClaveCarpeta + id);
        }
    }


    // =========================================================
    // HERMANOS CON POTENCIAL Y PROBLEMAS PENDIENTES
    // =========================================================

    public static List<FilaPotencial> LeerPotencial(SqliteConnection conexion) =>
        LeerClaves(conexion, ClavePotencial)
            .OrderBy(f => Numero(f.Datos, "orden"))
            .Select(f => new FilaPotencial(f.Id, (int)Numero(f.Datos, "persona"), Texto(f.Datos, "descripcion")))
            .ToList();

    public static void GuardarPotencial(SqliteConnection conexion, FilaPotencial fila) =>
        PonerFila(conexion, ClavePotencial + fila.Id, new JsonObject { ["persona"] = fila.PersonaId, ["descripcion"] = fila.Descripcion });

    public static void EliminarPotencial(SqliteConnection conexion, string id) =>
        Quitar(conexion, ClavePotencial + id);

    public static List<FilaProblema> LeerProblemas(SqliteConnection conexion) =>
        LeerClaves(conexion, ClaveProblema)
            .OrderBy(f => Numero(f.Datos, "orden"))
            .Select(f => new FilaProblema(f.Id, Texto(f.Datos, "congregacion"), Texto(f.Datos, "descripcion")))
            .ToList();

    public static void GuardarProblema(SqliteConnection conexion, FilaProblema fila) =>
        PonerFila(conexion, ClaveProblema + fila.Id, new JsonObject { ["congregacion"] = fila.Congregacion, ["descripcion"] = fila.Descripcion });

    public static void EliminarProblema(SqliteConnection conexion, string id) =>
        Quitar(conexion, ClaveProblema + id);

    // Cada fila conserva su sitio.
    private static void PonerFila(SqliteConnection conexion, string clave, JsonObject datos)
    {
        JsonObject? antes = LeerClave(conexion, clave);
        datos["orden"] = antes is null ? DateTime.UtcNow.Ticks : Numero(antes, "orden");
        Poner(conexion, clave, datos);
    }


    // =========================================================
    // LO DE ANTES: ARCHIVOS SUELTOS EN UNA CARPETA DEL PC O DEL MÓVIL
    // =========================================================

    /// <summary>
    /// Pasa a la base lo que las versiones anteriores guardaban en una carpeta: «Archivo_*.json» y
    /// los archivos (los lee «leer», por su nombre físico). Repetirlo, o hacerlo en dos dispositivos,
    /// no duplica nada. Las secciones y carpetas creadas solas no hace falta pasarlas.
    /// </summary>
    public static (int Archivos, int NoEncontrados) Migrar(
        SqliteConnection conexion,
        string? secciones,
        string? carpetas,
        string? archivos,
        string? potencial,
        string? problemas,
        Func<string, byte[]?> leer)
    {
        Dictionary<string, string> codigos = LeerCongregaciones(conexion)
            .GroupBy(c => c.Value, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Key, StringComparer.CurrentCultureIgnoreCase);
        var visitas = Visitas(conexion);

        var seccionNueva = new Dictionary<string, string>();
        var carpetaNueva = new Dictionary<string, string>();
        List<JsonObject> viejas = Lista(carpetas);
        int pasados = 0;
        int perdidos = 0;

        using SqliteTransaction transaccion = conexion.BeginTransaction();

        foreach (JsonObject vieja in Lista(secciones))
        {
            string id = Texto(vieja, "Id");
            string nombre = Texto(vieja, "NombreLimpio");
            int especial = (int)Numero(vieja, "IdEspecial");
            var deSiempre = SeccionesDeSiempre.FirstOrDefault(s => s.Id == especial);

            if (deSiempre.Id > 0)
            {
                seccionNueva[id] = "s" + especial;

                if (nombre.Length > 0 && !string.Equals(nombre, deSiempre.Nombre, StringComparison.CurrentCultureIgnoreCase))
                {
                    PonerSiFalta(conexion, ClaveSeccion + "s" + especial, new JsonObject { ["nombre"] = nombre });
                }
            }
            else if (id.Length > 0)
            {
                seccionNueva[id] = "s-" + id;
                PonerSiFalta(conexion, ClaveSeccion + "s-" + id, new JsonObject { ["nombre"] = nombre, ["orden"] = DateTime.UtcNow.Ticks });
            }
        }

        // La carpeta nueva de una vieja (primero, la que la contiene).
        string? Carpeta(string id, int nivel = 0)
        {
            if (carpetaNueva.TryGetValue(id, out string? hecha))
            {
                return hecha;
            }

            JsonObject? vieja = viejas.FirstOrDefault(c => Texto(c, "Id") == id);

            if (vieja is null || nivel > 50 || !seccionNueva.TryGetValue(Texto(vieja, "SeccionId"), out string? seccion))
            {
                return null;
            }

            string nombre = Texto(vieja, "Nombre").Trim();
            string? padre = Texto(vieja, "ParentId") is { Length: > 0 } p ? Carpeta(p, nivel + 1) : null;
            string? nueva = null;

            // Las que se creaban solas en «S-303 y S-2» son ahora las del calendario.
            if (seccion == SeccionS303 && padre is null)
            {
                nueva = codigos.TryGetValue(nombre, out string? codigo) ? "c" + codigo : null;
            }
            else if (seccion == SeccionS303 && Regex.Match(padre!, @"^c([^|]+)$") is { Success: true } congregacion)
            {
                string codigo = congregacion.Groups[1].Value;
                string suNombre = codigos.FirstOrDefault(c => c.Value == codigo).Key ?? "";
                Match numero = Regex.Match(nombre, @"^Visita (\d+)$", RegexOptions.IgnoreCase);

                if (string.Equals(nombre, "Entre visitas", StringComparison.CurrentCultureIgnoreCase))
                {
                    nueva = CarpetaEntreVisitas(codigo);
                }
                else if (numero.Success
                         && visitas.TryGetValue(suNombre, out var suyas)
                         && int.Parse(numero.Groups[1].Value, CultureInfo.InvariantCulture) is int n and > 0
                         && n <= suyas.Count)
                {
                    nueva = CarpetaVisita(codigo, suyas[n - 1].Mes);
                }
                else if (numero.Success && !TieneAlgo(id))
                {
                    // Una visita que aún no está en el calendario, vacía.
                    return null;
                }
            }

            if (nueva is null)
            {
                nueva = "f-" + id;
                PonerSiFalta(conexion, ClaveCarpeta + nueva, new JsonObject { ["seccion"] = seccion, ["padre"] = padre ?? "", ["nombre"] = nombre });
            }

            return carpetaNueva[id] = nueva;
        }

        List<JsonObject> sueltos = Lista(archivos);

        bool TieneAlgo(string id) =>
            sueltos.Any(a => Texto(a, "CarpetaId") == id) || viejas.Any(c => Texto(c, "ParentId") == id);

        foreach (JsonObject vieja in viejas)
        {
            Carpeta(Texto(vieja, "Id"));
        }

        foreach (JsonObject viejo in sueltos)
        {
            string nombre = Texto(viejo, "NombreOriginal");
            string? destino = Texto(viejo, "CarpetaId") is { Length: > 0 } c ? Carpeta(c) : null;
            destino ??= seccionNueva.GetValueOrDefault(Texto(viejo, "SeccionId"));
            byte[]? contenido = leer(Texto(viejo, "NombreFisico"));

            if (destino is null || contenido is null || contenido.Length == 0 || contenido.Length > MaxBytes)
            {
                perdidos++;
            }
            else if (!YaEsta(conexion, destino, nombre, contenido)
                     && !(EsS303DeVisita(destino, nombre) && HayS303(conexion, destino)))
            {
                GuardarArchivo(conexion, destino, nombre, contenido);
                pasados++;
            }
        }

        foreach (JsonObject fila in Lista(potencial).Where(f => Texto(f, "Id").Length > 0 && LeerClave(conexion, ClavePotencial + Texto(f, "Id")) is null))
        {
            GuardarPotencial(conexion, new FilaPotencial(Texto(fila, "Id"), (int)Numero(fila, "PersonaId"), Texto(fila, "Descripcion")));
        }

        foreach (JsonObject fila in Lista(problemas).Where(f => Texto(f, "Id").Length > 0 && LeerClave(conexion, ClaveProblema + Texto(f, "Id")) is null))
        {
            GuardarProblema(conexion, new FilaProblema(Texto(fila, "Id"), Texto(fila, "Congregacion"), Texto(fila, "Descripcion")));
        }

        transaccion.Commit();
        return (pasados, perdidos);
    }

    private static bool YaEsta(SqliteConnection conexion, string destino, string nombre, byte[] contenido)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM Documentos WHERE Categoria = $categoria AND NombreArchivo = $nombre AND ContenidoArchivo = $contenido LIMIT 1;";
        cmd.Parameters.AddWithValue("$categoria", PrefijoCategoria + destino);
        cmd.Parameters.AddWithValue("$nombre", nombre);
        cmd.Parameters.AddWithValue("$contenido", contenido);

        return cmd.ExecuteScalar() is not null;
    }

    private static List<JsonObject> Lista(string? json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json)
                ? new List<JsonObject>()
                : (JsonNode.Parse(json) as JsonArray)?.OfType<JsonObject>().ToList() ?? new List<JsonObject>();
        }
        catch (System.Text.Json.JsonException)
        {
            return new List<JsonObject>();
        }
    }


    // =========================================================
    // LAS CLAVES DE CONFIGURACION
    // =========================================================

    private static List<(string Id, JsonObject Datos)> LeerClaves(SqliteConnection conexion, string prefijo)
    {
        var lista = new List<(string Id, JsonObject Datos)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT Clave, Valor FROM Configuracion WHERE substr(Clave, 1, length($prefijo)) = $prefijo;";
        cmd.Parameters.AddWithValue("$prefijo", prefijo);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            if (Objeto(lector.IsDBNull(1) ? "" : lector.GetString(1)) is { } datos)
            {
                lista.Add((lector.GetString(0)[prefijo.Length..], datos));
            }
        }

        return lista;
    }

    internal static JsonObject? LeerClave(SqliteConnection conexion, string clave) => Objeto(LeerTexto(conexion, clave));

    internal static string LeerTexto(SqliteConnection conexion, string clave)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT Valor FROM Configuracion WHERE Clave = $clave;";
        cmd.Parameters.AddWithValue("$clave", clave);

        return cmd.ExecuteScalar() as string ?? "";
    }

    private static JsonObject? Objeto(string json)
    {
        try
        {
            return json.Length == 0 ? null : JsonNode.Parse(json) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // Solo escribe si cambia: lo mismo no viaja a los demás dispositivos.
    internal static void Poner(SqliteConnection conexion, string clave, JsonObject datos) =>
        Ejecutar(conexion,
            "INSERT INTO Configuracion (Clave, Valor) VALUES ($clave, $valor) ON CONFLICT(Clave) DO UPDATE SET Valor = excluded.Valor WHERE Valor IS NOT excluded.Valor;",
            ("$clave", clave), ("$valor", datos.ToJsonString()));

    private static void PonerSiFalta(SqliteConnection conexion, string clave, JsonObject datos)
    {
        if (LeerClave(conexion, clave) is null)
        {
            Poner(conexion, clave, datos);
        }
    }

    private static void Quitar(SqliteConnection conexion, string clave) =>
        Ejecutar(conexion, "DELETE FROM Configuracion WHERE Clave = $clave;", ("$clave", clave));

    private static void Ejecutar(SqliteConnection conexion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = sql;

        foreach ((string nombre, object valor) in parametros)
        {
            cmd.Parameters.AddWithValue(nombre, valor);
        }

        cmd.ExecuteNonQuery();
    }

    internal static string Texto(JsonObject datos, string campo) =>
        datos[campo] is JsonValue valor
            ? valor.TryGetValue(out string? texto) ? texto ?? "" : valor.ToString()
            : "";

    private static long Numero(JsonObject datos, string campo) =>
        long.TryParse(Texto(datos, campo), NumberStyles.Integer, CultureInfo.InvariantCulture, out long numero) ? numero : 0;
}
