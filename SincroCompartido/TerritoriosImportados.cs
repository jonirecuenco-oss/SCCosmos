using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// IMPORTACIÓN DE TERRITORIOS (S-13)
//
// La misma regla en Windows y en Android. Cada registro es una
// asignación de un territorio a una persona, así que un territorio
// tiene varios registros.
//
// Los registros que ya hay se reutilizan en orden: el i-ésimo de la
// importación ocupa el i-ésimo existente, así la lista, que se muestra
// por Id, conserva el orden importado. Solo se escribe lo que cambia,
// para que lo que no ha cambiado no viaje a los demás dispositivos.
//
// El S-13 no trae el vínculo con la persona del S-21: se conserva el
// de la misma asignación y, si es nueva, el de esa persona si no hay
// duda (el mismo nombre puede corresponder a varias personas). Lo demás
// queda en blanco, salvo las campañas («CAMPAÑA» en vez de un nombre), que
// no son de nadie: «Sin asignar». No se conserva por nombre de territorio:
// cada asignación de un territorio puede ser de una persona distinta.
//
// Cada visita tiene su registro. En TerritoriosVisitaV3 está el de la última
// visita importada (cuál es, en Configuracion: «Visita_Territorios_{código}»);
// al importar el de una visita posterior, el que había se guarda entero en
// Documentos, con su visita, y ya no cambia.
// =============================================================

public sealed class TerritorioImportado
{
    public string? Nombre { get; set; }

    public string? UltimaFechaCompletado { get; set; }

    public string? AsignadoA { get; set; }

    public string? FechaAsignado { get; set; }

    public string? FechaCompletado { get; set; }
}


/// <summary>Una asignación del registro de una visita.</summary>
public sealed class RegistroTerritorio
{
    /// <summary>Su fila de TerritoriosVisitaV3; negativo (y en su orden) si es de una visita anterior: no se puede cambiar.</summary>
    public int Id { get; set; }

    public string Nombre { get; set; } = "";

    public string UltimaFechaCompletado { get; set; } = "";

    public string AsignadoA { get; set; } = "";

    public string FechaAsignado { get; set; } = "";

    public string FechaCompletado { get; set; } = "";

    public string NombreVinculado { get; set; } = "";

    public string FechaCreacion { get; set; } = "";

    public string FechaEliminacion { get; set; } = "";
}


public static class TerritoriosImportados
{
    private const string PrefijoCategoria = "Territorios de la visita|";
    private const string PrefijoVisita = "Visita_Territorios_";

    private const string Columnas =
        "Id, Nombre, UltimaFechaCompletado, AsignadoA, FechaAsignado, FechaCompletado, NombreVinculado, FechaCreacion, FechaEliminacion";


    // =========================================================
    // DE QUÉ VISITA ES CADA REGISTRO
    // =========================================================

    /// <summary>
    /// De qué visita («yyyy-MM») es el registro de TerritoriosVisitaV3 de cada congregación que tiene. Sin
    /// anotar (importado antes de la v2.1.147), el de la última visita importada; «» si no se sabe.
    /// </summary>
    public static Dictionary<string, string> VisitasActuales(
        SqliteConnection conexion,
        SqliteTransaction? transaccion = null,
        string? congregacion = null)
    {
        var visitas = new Dictionary<string, string>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            SELECT t.Codigo,
                   COALESCE((SELECT c.Valor FROM Configuracion c WHERE c.Clave = '{PrefijoVisita}' || t.Codigo),
                            (SELECT MAX(p.MesHistorico) FROM Personas p WHERE p.CongregacionCodigo = t.Codigo),
                            '')
            FROM (SELECT DISTINCT CongregacionCodigo AS Codigo FROM TerritoriosVisitaV3
                  WHERE CongregacionCodigo IS NOT NULL AND ($codigo IS NULL OR CongregacionCodigo = $codigo)) t;
            """;
        cmd.Parameters.AddWithValue("$codigo", (object?)congregacion ?? DBNull.Value);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            visitas[lector.GetString(0)] = lector.GetString(1);
        }

        return visitas;
    }

    /// <summary>
    /// Deja anotado de qué visita es el registro que hay, si aún no lo está: antes de importar las personas de
    /// otra visita, que pasaría a ser la última (InstantaneasVisita.CongelarAnterior).
    /// </summary>
    public static void AnotarVisita(SqliteConnection conexion, SqliteTransaction? transaccion, string congregacion)
    {
        if (VisitasActuales(conexion, transaccion, congregacion).GetValueOrDefault(congregacion, "") is { Length: > 0 } mes)
        {
            PonerVisita(conexion, transaccion, congregacion, mes);
        }
    }

    private static void PonerVisita(SqliteConnection conexion, SqliteTransaction? transaccion, string congregacion, string mes)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = "INSERT INTO Configuracion (Clave, Valor) VALUES ($clave, $valor) ON CONFLICT(Clave) DO UPDATE SET Valor = excluded.Valor WHERE Valor IS NOT excluded.Valor;";
        cmd.Parameters.AddWithValue("$clave", ClaveVisita(congregacion));
        cmd.Parameters.AddWithValue("$valor", mes);
        cmd.ExecuteNonQuery();
    }

    public static string ClaveVisita(string congregacion) => PrefijoVisita + congregacion;

    /// <summary>
    /// El registro de territorios de una visita: el que se guardó al importar el de otra posterior (de solo
    /// lectura) o el que hay ahora, si es el suyo. En una visita que no ha pasado y aún sin el suyo, el que
    /// hay. Vacío si de esa visita no hay ninguno.
    /// </summary>
    public static (List<RegistroTerritorio> Registros, bool SoloLectura) DeLaVisita(
        SqliteConnection conexion,
        string congregacion,
        string mes,
        bool pasada)
    {
        using (SqliteCommand cmd = conexion.CreateCommand())
        {
            cmd.CommandText = "SELECT ContenidoArchivo FROM Documentos WHERE Categoria = $categoria AND length(ContenidoArchivo) > 0 ORDER BY Id DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("$categoria", Categoria(congregacion, mes));

            if (cmd.ExecuteScalar() is byte[] guardado)
            {
                return (DeJson(guardado), true);
            }
        }

        bool suyo = VisitasActuales(conexion, null, congregacion).TryGetValue(congregacion, out string? actual)
            && (pasada ? actual == mes : string.CompareOrdinal(actual, mes) <= 0);

        return suyo ? (LeerActual(conexion, null, congregacion), false) : (new List<RegistroTerritorio>(), true);
    }

    private static string Categoria(string congregacion, string mes) => PrefijoCategoria + congregacion + "|" + mes;

    private static List<RegistroTerritorio> LeerActual(SqliteConnection conexion, SqliteTransaction? transaccion, string congregacion)
    {
        var registros = new List<RegistroTerritorio>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"SELECT {Columnas} FROM TerritoriosVisitaV3 WHERE CongregacionCodigo = $codigo ORDER BY Id;";
        cmd.Parameters.AddWithValue("$codigo", congregacion);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            registros.Add(new RegistroTerritorio
            {
                Id = lector.GetInt32(0),
                Nombre = Texto(lector, 1),
                UltimaFechaCompletado = Texto(lector, 2),
                AsignadoA = Texto(lector, 3),
                FechaAsignado = Texto(lector, 4),
                FechaCompletado = Texto(lector, 5),
                NombreVinculado = Texto(lector, 6),
                FechaCreacion = Texto(lector, 7),
                FechaEliminacion = Texto(lector, 8)
            });
        }

        return registros;
    }

    // El registro de una visita anterior, entero, en Documentos (uno por visita).
    private static void GuardarDeVisita(
        SqliteConnection conexion,
        SqliteTransaction? transaccion,
        string congregacion,
        string mes,
        List<RegistroTerritorio> registros)
    {
        byte[] contenido = AJson(registros);

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            UPDATE Documentos SET ContenidoArchivo = $contenido WHERE Categoria = $categoria AND ContenidoArchivo IS NOT $contenido;
            INSERT INTO Documentos (Categoria, NombreArchivo, RutaLocal, ContenidoArchivo)
            SELECT $categoria, $nombre, '', $contenido WHERE NOT EXISTS (SELECT 1 FROM Documentos WHERE Categoria = $categoria);
            """;
        cmd.Parameters.AddWithValue("$categoria", Categoria(congregacion, mes));
        cmd.Parameters.AddWithValue("$nombre", $"Territorios_{congregacion}_{mes}.json");
        cmd.Parameters.AddWithValue("$contenido", contenido);
        cmd.ExecuteNonQuery();
    }

    private static byte[] AJson(List<RegistroTerritorio> registros) =>
        Encoding.UTF8.GetBytes(new JsonArray(registros.Select(r => (JsonNode)new JsonObject
        {
            ["Nombre"] = r.Nombre,
            ["UltimaFechaCompletado"] = r.UltimaFechaCompletado,
            ["AsignadoA"] = r.AsignadoA,
            ["FechaAsignado"] = r.FechaAsignado,
            ["FechaCompletado"] = r.FechaCompletado,
            ["NombreVinculado"] = r.NombreVinculado,
            ["FechaCreacion"] = r.FechaCreacion,
            ["FechaEliminacion"] = r.FechaEliminacion
        }).ToArray()).ToJsonString());

    private static List<RegistroTerritorio> DeJson(byte[] contenido)
    {
        List<JsonObject> filas = (JsonNode.Parse(Encoding.UTF8.GetString(contenido)) as JsonArray ?? new JsonArray()).OfType<JsonObject>().ToList();

        static string Texto(JsonObject fila, string campo) => ArchivoCircuitoDatos.Texto(fila, campo);

        return filas
            .Select((f, i) => new RegistroTerritorio
            {
                Id = i - filas.Count,
                Nombre = Texto(f, "Nombre"),
                UltimaFechaCompletado = Texto(f, "UltimaFechaCompletado"),
                AsignadoA = Texto(f, "AsignadoA"),
                FechaAsignado = Texto(f, "FechaAsignado"),
                FechaCompletado = Texto(f, "FechaCompletado"),
                NombreVinculado = Texto(f, "NombreVinculado"),
                FechaCreacion = Texto(f, "FechaCreacion"),
                FechaEliminacion = Texto(f, "FechaEliminacion")
            })
            .ToList();
    }


    // =========================================================
    // IMPORTAR
    // =========================================================

    /// <summary>
    /// Guarda el S-13 de una visita («yyyy-MM»). Si es posterior a la del registro que hay, ese se conserva
    /// como el de la suya; si es anterior, se guarda como el de esa visita y el que hay no cambia.
    /// </summary>
    public static void Guardar(
        SqliteConnection conexion,
        SqliteTransaction transaccion,
        string congregacion,
        IEnumerable<TerritorioImportado> territorios,
        string mesVisita)
    {
        List<RegistroTerritorio> antes =
            LeerActual(conexion, transaccion, congregacion);

        string visitaDeAntes =
            VisitasActuales(conexion, transaccion, congregacion)
                .GetValueOrDefault(congregacion, "");

        bool esDeUnaAnterior =
            visitaDeAntes.Length > 0
            && string.CompareOrdinal(mesVisita, visitaDeAntes) < 0;

        if (visitaDeAntes.Length > 0
            && string.CompareOrdinal(visitaDeAntes, mesVisita) < 0)
        {
            GuardarDeVisita(conexion, transaccion, congregacion, visitaDeAntes, antes);
        }

        var registros =
            new List<long>();

        var creacion =
            new Dictionary<string, string>();

        var vinculosAsignacion =
            new Dictionary<string, string>(
                StringComparer.OrdinalIgnoreCase);

        var vinculosPersona =
            new Dictionary<string, HashSet<string>>(
                StringComparer.OrdinalIgnoreCase);

        foreach (RegistroTerritorio registro in antes)
        {
            registros.Add(
                registro.Id);

            if (!string.IsNullOrWhiteSpace(registro.Nombre)
                && registro.FechaCreacion.Length > 0)
            {
                creacion[registro.Nombre] =
                    registro.FechaCreacion;
            }

            string vinculo =
                registro.NombreVinculado.Trim();

            string asignado =
                registro.AsignadoA.Trim();

            if (vinculo.Length == 0
                || asignado.Length == 0)
            {
                continue;
            }

            vinculosAsignacion[
                ClaveAsignacion(
                    registro.Nombre,
                    asignado,
                    registro.FechaAsignado)] =
                vinculo;

            if (!vinculosPersona.TryGetValue(
                    asignado,
                    out HashSet<string>? deEsaPersona))
            {
                deEsaPersona =
                    new HashSet<string>(
                        StringComparer.OrdinalIgnoreCase);

                vinculosPersona[asignado] =
                    deEsaPersona;
            }

            deEsaPersona.Add(
                vinculo);
        }

        if (esDeUnaAnterior)
        {
            GuardarDeVisita(
                conexion,
                transaccion,
                congregacion,
                mesVisita,
                territorios
                    .Select(t => new RegistroTerritorio
                    {
                        Nombre = t.Nombre ?? "",
                        UltimaFechaCompletado = t.UltimaFechaCompletado ?? "",
                        AsignadoA = t.AsignadoA ?? "",
                        FechaAsignado = t.FechaAsignado ?? "",
                        FechaCompletado = t.FechaCompletado ?? "",
                        NombreVinculado = VinculoDe(t, vinculosAsignacion, vinculosPersona)
                    })
                    .ToList());

            return;
        }

        PonerVisita(conexion, transaccion, congregacion, mesVisita);

        // Si de esa visita había uno guardado (se borraron los de la posterior), el suyo vuelve a ser este.
        using (SqliteCommand quitar = conexion.CreateCommand())
        {
            quitar.Transaction = transaccion;
            quitar.CommandText = "DELETE FROM Documentos WHERE Categoria = $categoria;";
            quitar.Parameters.AddWithValue("$categoria", Categoria(congregacion, mesVisita));
            quitar.ExecuteNonQuery();
        }

        const string actualizar =
            """
            UPDATE TerritoriosVisitaV3
            SET Nombre = $nombre, UltimaFechaCompletado = $ultima, AsignadoA = $asignado,
                FechaAsignado = $fechaAsig, FechaCompletado = $fechaComp,
                NombreVinculado = $vinculo, FechaCreacion = $creacion, FechaEliminacion = NULL
            WHERE Id = $id
              AND (Nombre IS NOT $nombre OR UltimaFechaCompletado IS NOT $ultima
                   OR AsignadoA IS NOT $asignado OR FechaAsignado IS NOT $fechaAsig
                   OR FechaCompletado IS NOT $fechaComp OR NombreVinculado IS NOT $vinculo
                   OR FechaCreacion IS NOT $creacion OR FechaEliminacion IS NOT NULL);
            """;

        const string insertar =
            """
            INSERT INTO TerritoriosVisitaV3
            (CongregacionCodigo, Nombre, UltimaFechaCompletado, AsignadoA, FechaAsignado,
             FechaCompletado, NombreVinculado, FechaCreacion)
            VALUES
            ($codigo, $nombre, $ultima, $asignado, $fechaAsig, $fechaComp, $vinculo, $creacion);
            """;

        int usados =
            0;

        foreach (TerritorioImportado territorio in territorios)
        {
            string nombre =
                territorio.Nombre ?? "";

            string fechaCreacion =
                creacion.TryGetValue(
                    nombre,
                    out string? anterior)
                && !string.IsNullOrWhiteSpace(anterior)
                    ? anterior
                    : DateTime.Today.ToString(
                        "dd/MM/yyyy",
                        CultureInfo.InvariantCulture);

            using var cmd =
                conexion.CreateCommand();

            cmd.Transaction =
                transaccion;

            cmd.CommandText =
                usados < registros.Count
                    ? actualizar
                    : insertar;

            cmd.Parameters.AddWithValue("$nombre", nombre);
            cmd.Parameters.AddWithValue("$ultima", territorio.UltimaFechaCompletado ?? "");
            cmd.Parameters.AddWithValue("$asignado", territorio.AsignadoA ?? "");
            cmd.Parameters.AddWithValue("$fechaAsig", territorio.FechaAsignado ?? "");
            cmd.Parameters.AddWithValue("$fechaComp", territorio.FechaCompletado ?? "");
            cmd.Parameters.AddWithValue("$creacion", fechaCreacion);

            cmd.Parameters.AddWithValue(
                "$vinculo",
                VinculoDe(
                    territorio,
                    vinculosAsignacion,
                    vinculosPersona));

            if (usados < registros.Count)
            {
                cmd.Parameters.AddWithValue(
                    "$id",
                    registros[usados]);
            }
            else
            {
                cmd.Parameters.AddWithValue(
                    "$codigo",
                    congregacion);
            }

            usados++;

            cmd.ExecuteNonQuery();
        }

        // Los registros que sobran (la importación trae menos).
        for (int i = usados; i < registros.Count; i++)
        {
            using var cmd =
                conexion.CreateCommand();

            cmd.Transaction =
                transaccion;

            cmd.CommandText =
                "DELETE FROM TerritoriosVisitaV3 WHERE Id = $id;";

            cmd.Parameters.AddWithValue(
                "$id",
                registros[i]);

            cmd.ExecuteNonQuery();
        }
    }


    private static string VinculoDe(
        TerritorioImportado territorio,
        Dictionary<string, string> vinculosAsignacion,
        Dictionary<string, HashSet<string>> vinculosPersona)
    {
        string asignado =
            (territorio.AsignadoA ?? "").Trim();

        if (asignado.Length == 0)
        {
            return "";
        }

        if (vinculosAsignacion.TryGetValue(
                ClaveAsignacion(
                    territorio.Nombre,
                    asignado,
                    territorio.FechaAsignado),
                out string? vinculo))
        {
            return vinculo;
        }

        return vinculosPersona.TryGetValue(
                   asignado,
                   out HashSet<string>? deEsaPersona)
               && deEsaPersona.Count == 1
            ? deEsaPersona.First()
            : VinculoTerritorio.EsCampana(asignado)
                ? VinculoTerritorio.SinAsignar
                : "";
    }


    private static string ClaveAsignacion(
        string? territorio,
        string asignado,
        string? fechaAsignado)
    {
        return (territorio ?? "").Trim()
               + "\u0001"
               + asignado
               + "\u0001"
               + (fechaAsignado ?? "").Trim();
    }


    private static string Texto(
        SqliteDataReader lector,
        int columna)
    {
        return lector.IsDBNull(columna)
            ? ""
            : lector.GetString(columna);
    }
}
