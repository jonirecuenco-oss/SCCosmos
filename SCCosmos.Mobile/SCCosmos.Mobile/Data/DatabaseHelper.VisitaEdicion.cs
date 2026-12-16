using System.Globalization;
using System.IO;

using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Data;


// ============================================================================
// EDICIÓN DE LA VISITA EN ANDROID
// ============================================================================

public static partial class DatabaseHelper
{
    // ========================================================================
    // PROGRAMA
    // ========================================================================

    public static List<VistaProgramaVisitaMobile>
        ObtenerProgramaVisitaEditableMobile(
            string codigo,
            string mesReferencia)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return CargarProgramaVistaMobile(
            connection,
            codigo,
            mesReferencia);
    }


    public static void GuardarActividadProgramaVisitaMobile(
        string codigo,
        string mesReferencia,
        VistaProgramaVisitaMobile actividad)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        AsegurarColumnasProgramaVisitaUbicacionMobile(
            connection);

        AnotarActividadMobile(
            "Visitas",
            (actividad.Id > 0 ? "Editó" : "Añadió") +
            " una actividad al programa de la visita");

        bool responsableUnico =
            actividad.Responsable is
                "Comida" or "Cenar" or "Dormir";

        if (responsableUnico)
        {
            using SqliteCommand comprobar =
                connection.CreateCommand();

            comprobar.CommandText =
                """
                SELECT COUNT(*)
                FROM ProgramaVisitaV2
                WHERE CongreCodigo = $codigo
                  AND MesReferencia = $mes
                  AND DiaSemana = $dia
                  AND Turno = $turno
                  AND Responsable = $responsable
                  AND Id <> $id;
                """;

            comprobar.Parameters.AddWithValue("$codigo", codigo);
            comprobar.Parameters.AddWithValue("$mes", mesReferencia);
            comprobar.Parameters.AddWithValue("$dia", actividad.Dia ?? "");
            comprobar.Parameters.AddWithValue("$turno", actividad.Turno ?? "");
            comprobar.Parameters.AddWithValue("$responsable", actividad.Responsable ?? "");
            comprobar.Parameters.AddWithValue("$id", actividad.Id);

            long existentes =
                Convert.ToInt64(
                    comprobar.ExecuteScalar() ?? 0);

            if (existentes > 0)
            {
                throw new InvalidOperationException(
                    $"Ya existe una asignación para {actividad.Responsable} " +
                    $"el {actividad.Dia} en {actividad.Turno}.");
            }
        }

        using SqliteCommand cmd =
            connection.CreateCommand();

        if (actividad.Id > 0)
        {
            cmd.CommandText =
                """
                UPDATE ProgramaVisitaV2
                SET DiaSemana = $dia,
                    Turno = $turno,
                    Responsable = $responsable,
                    TipoActividad = $tipo,
                    Hora = $hora,
                    NotasLibro = $notas,
                    CompaneroId = $companero,
                    Direccion = $direccion,
                    Latitud = $latitud,
                    Longitud = $longitud
                WHERE Id = $id;
                """;

            cmd.Parameters.AddWithValue(
                "$id",
                actividad.Id);
        }
        else
        {
            cmd.CommandText =
                """
                INSERT INTO ProgramaVisitaV2
                (
                    CongreCodigo,
                    MesReferencia,
                    DiaSemana,
                    Turno,
                    Responsable,
                    TipoActividad,
                    Hora,
                    NotasLibro,
                    CompaneroId,
                    Direccion,
                    Latitud,
                    Longitud
                )
                VALUES
                (
                    $codigo,
                    $mes,
                    $dia,
                    $turno,
                    $responsable,
                    $tipo,
                    $hora,
                    $notas,
                    $companero,
                    $direccion,
                    $latitud,
                    $longitud
                );
                """;
        }

        cmd.Parameters.AddWithValue("$codigo", codigo);
        cmd.Parameters.AddWithValue("$mes", mesReferencia);
        cmd.Parameters.AddWithValue("$dia", actividad.Dia ?? "");
        cmd.Parameters.AddWithValue("$turno", actividad.Turno ?? "");
        cmd.Parameters.AddWithValue("$responsable", actividad.Responsable ?? "");
        cmd.Parameters.AddWithValue("$tipo", actividad.TipoActividad ?? "");
        cmd.Parameters.AddWithValue("$hora", actividad.Hora ?? "");
        cmd.Parameters.AddWithValue("$notas", actividad.Notas ?? "");
        cmd.Parameters.AddWithValue("$companero", actividad.CompaneroId);
        cmd.Parameters.AddWithValue("$direccion", actividad.Ubicacion ?? "");
        cmd.Parameters.AddWithValue("$latitud", actividad.Latitud);
        cmd.Parameters.AddWithValue("$longitud", actividad.Longitud);

        cmd.ExecuteNonQuery();
    }


    public static void EliminarActividadProgramaVisitaMobile(
        int id)
    {
        if (id <= 0)
        {
            return;
        }

        AnotarActividadMobile(
            "Visitas",
            "Eliminó una actividad del programa de la visita");

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            "DELETE FROM ProgramaVisitaV2 WHERE Id = $id;";

        cmd.Parameters.AddWithValue(
            "$id",
            id);

        cmd.ExecuteNonQuery();
    }


    private static void AsegurarColumnasProgramaVisitaUbicacionMobile(
        SqliteConnection connection)
    {
        using (SqliteCommand crear =
               connection.CreateCommand())
        {
            crear.CommandText =
                """
                CREATE TABLE IF NOT EXISTS ProgramaVisitaV2
                (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    CongreCodigo TEXT NOT NULL,
                    MesReferencia TEXT NOT NULL,
                    DiaSemana TEXT NOT NULL,
                    Turno TEXT NOT NULL,
                    Responsable TEXT NOT NULL,
                    TipoActividad TEXT,
                    Hora TEXT,
                    NotasLibro TEXT,
                    CompaneroId INTEGER,
                    Direccion TEXT,
                    Latitud REAL DEFAULT 0,
                    Longitud REAL DEFAULT 0
                );
                """;

            crear.ExecuteNonQuery();
        }

        var columnas =
            new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

        using (SqliteCommand pragma =
               connection.CreateCommand())
        {
            pragma.CommandText =
                "PRAGMA table_info(ProgramaVisitaV2);";

            using SqliteDataReader reader =
                pragma.ExecuteReader();

            while (reader.Read())
            {
                if (!reader.IsDBNull(1))
                {
                    columnas.Add(
                        reader.GetString(1));
                }
            }
        }

        // Compatibilidad WPF: la columna real que WPF lee/escribe es
        // ProgramaVisitaV2.Direccion. Se crea si falta para poder escribir
        // ubicaciones que WPF pueda ver. "Ubicacion" se conserva como
        // columna heredada de versiones anteriores de la app móvil y solo
        // se usa como respaldo de lectura (no se elimina ni se renombra).
        if (!columnas.Contains("Direccion"))
        {
            using SqliteCommand cmd =
                connection.CreateCommand();

            cmd.CommandText =
                "ALTER TABLE ProgramaVisitaV2 ADD COLUMN Direccion TEXT;";

            cmd.ExecuteNonQuery();
        }

        if (!columnas.Contains("Ubicacion"))
        {
            using SqliteCommand cmd =
                connection.CreateCommand();

            cmd.CommandText =
                "ALTER TABLE ProgramaVisitaV2 ADD COLUMN Ubicacion TEXT;";

            cmd.ExecuteNonQuery();
        }

        if (!columnas.Contains("Latitud"))
        {
            using SqliteCommand cmd =
                connection.CreateCommand();

            cmd.CommandText =
                "ALTER TABLE ProgramaVisitaV2 ADD COLUMN Latitud REAL DEFAULT 0;";

            cmd.ExecuteNonQuery();
        }

        if (!columnas.Contains("Longitud"))
        {
            using SqliteCommand cmd =
                connection.CreateCommand();

            cmd.CommandText =
                "ALTER TABLE ProgramaVisitaV2 ADD COLUMN Longitud REAL DEFAULT 0;";

            cmd.ExecuteNonQuery();
        }
    }


    // ========================================================================
    // NOTAS PERSONALES
    // ========================================================================

    // SincroCompartido/NotasDeVisita: hasta que se escribe algo, las
    // preguntas en blanco, sin guardarlas.

    public static List<VistaNotaVisitaMobile>
        ObtenerNotasVisitaMobile(
            int semanaId) =>
        EnArchivo(c =>
            CargarNotasVistaMobile(
                c,
                semanaId));


    public static void ActualizarNotaVisitaMobile(
        VistaNotaVisitaMobile nota)
    {
        long? id =
            EnArchivo(c =>
                NotasDeVisita.Guardar(
                    c,
                    nota.SemanaId,
                    new NotaDeVisita(
                        nota.Id,
                        nota.Cabecera,
                        nota.Pregunta,
                        nota.Respuesta ?? "",
                        nota.EsAlerta)));

        // Sin cambios, nada que anotar.
        if (id is null)
        {
            return;
        }

        nota.Id =
            (int)id.Value;

        AnotarActividadMobile(
            "Visitas",
            "Editó una nota de la visita");
    }

    // ========================================================================
    // CONTABILIDAD
    // ========================================================================

    public static List<VistaContabilidadMobile>
        ObtenerContabilidadVisitaEditableMobile(
            string codigo,
            DateTime mesFinal)
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        return CargarContabilidadVistaMobile(
                connection,
                codigo,
                mesFinal)
            .OrderByDescending(x => x.Mes)
            .ToList();
    }


    public static void GuardarContabilidadVisitaMobile(
        string codigo,
        VistaContabilidadMobile fila)
    {
        AnotarActividadMobile(
            "Visitas",
            "Guardó la contabilidad de " + codigo);

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using SqliteCommand cmd =
            connection.CreateCommand();

        string mes =
            fila.Mes.ToString(
                "yyyy-MM",
                CultureInfo.InvariantCulture);

        cmd.CommandText =
            """
            INSERT INTO ContabilidadMes
            (
                CongreCodigo,
                MesReferencia,
                Gastos,
                Mantenimiento,
                ObraMundial,
                ObraResolucion,
                Saldo
            )
            VALUES
            (
                $codigo,
                $mes,
                $gastos,
                $mantenimiento,
                $obraMundial,
                $obraResolucion,
                $saldo
            )
            ON CONFLICT(CongreCodigo, MesReferencia)
            DO UPDATE SET
                Gastos = excluded.Gastos,
                Mantenimiento = excluded.Mantenimiento,
                ObraMundial = excluded.ObraMundial,
                ObraResolucion = excluded.ObraResolucion,
                Saldo = excluded.Saldo;
            """;

        cmd.Parameters.AddWithValue("$codigo", codigo);
        cmd.Parameters.AddWithValue("$mes", mes);
        cmd.Parameters.AddWithValue("$gastos", fila.Gastos);
        cmd.Parameters.AddWithValue("$mantenimiento", fila.Mantenimiento);
        cmd.Parameters.AddWithValue("$obraMundial", fila.ObraMundial);
        cmd.Parameters.AddWithValue("$obraResolucion", fila.ObraResolucion);
        cmd.Parameters.AddWithValue("$saldo", fila.Saldo);
        cmd.ExecuteNonQuery();
    }


    // ========================================================================
    // S-303 / DOCUMENTOS
    // ========================================================================

    public static DocumentoVisitaMobile?
        ObtenerS303VisitaMobile(
            string codigo,
            string mesReferencia)
    {
        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        string identificador =
            $"S-303_{codigo}_{mesReferencia}";

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            """
            SELECT
                Id,
                Categoria,
                NombreArchivo,
                RutaLocal,
                ContenidoArchivo
            FROM Documentos
            WHERE Categoria = 'S-303'
              AND NombreArchivo LIKE $identificador
            ORDER BY Id DESC
            LIMIT 1;
            """;

        cmd.Parameters.AddWithValue(
            "$identificador",
            "%" + identificador + "%");

        using SqliteDataReader reader =
            cmd.ExecuteReader();

        return reader.Read()
            ? LeerDocumentoVisitaMobile(reader)
            : null;
    }


    public static DocumentoVisitaMobile?
        ObtenerPlantillaS303VisitaMobile()
    {
        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            """
            SELECT
                Id,
                Categoria,
                NombreArchivo,
                RutaLocal,
                ContenidoArchivo
            FROM Documentos
            WHERE Categoria IN ('Envío de S-303|S-303', 'Envío de S-303')
              AND lower(NombreArchivo) LIKE '%.pdf'
            ORDER BY
                CASE WHEN Categoria = 'Envío de S-303|S-303' THEN 0 ELSE 1 END,
                Id DESC
            LIMIT 1;
            """;

        using SqliteDataReader reader =
            cmd.ExecuteReader();

        return reader.Read()
            ? LeerDocumentoVisitaMobile(reader)
            : null;
    }


    public static void GuardarPlantillaS303VisitaMobile(
        string nombreArchivo,
        string rutaLocal,
        byte[] contenido)
    {
        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        InsertarDocumentoVisitaMobile(
            connection,
            "Envío de S-303",
            nombreArchivo,
            rutaLocal,
            contenido);
    }


    public static void GuardarS303VisitaMobile(
        string codigo,
        string mesReferencia,
        string rutaLocal,
        byte[] contenido)
    {
        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        string identificador =
            $"S-303_{codigo}_{mesReferencia}";

        using (SqliteCommand eliminar =
               connection.CreateCommand())
        {
            eliminar.CommandText =
                """
                DELETE FROM Documentos
                WHERE Categoria = 'S-303'
                  AND NombreArchivo LIKE $identificador;
                """;

            eliminar.Parameters.AddWithValue(
                "$identificador",
                "%" + identificador + "%");

            eliminar.ExecuteNonQuery();
        }

        InsertarDocumentoVisitaMobile(
            connection,
            "S-303",
            identificador + ".pdf",
            rutaLocal,
            contenido);
    }


    public static void EliminarS303VisitaMobile(
        int id)
    {
        if (id <= 0)
        {
            return;
        }

        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            "DELETE FROM Documentos WHERE Id = $id;";

        cmd.Parameters.AddWithValue(
            "$id",
            id);

        cmd.ExecuteNonQuery();
    }


    private static SqliteConnection
        AbrirConexionDocumentosVisitaMobile()
    {
        var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using (SqliteCommand crear =
               connection.CreateCommand())
        {
            crear.CommandText =
                """
                CREATE TABLE IF NOT EXISTS Documentos
                (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Categoria TEXT,
                    NombreArchivo TEXT,
                    RutaLocal TEXT,
                    ContenidoArchivo BLOB
                );
                """;

            crear.ExecuteNonQuery();
        }

        bool tieneBlob = false;

        using (SqliteCommand info =
               connection.CreateCommand())
        {
            info.CommandText =
                "PRAGMA table_info(Documentos);";

            using SqliteDataReader reader =
                info.ExecuteReader();

            while (reader.Read())
            {
                if (string.Equals(
                        reader.GetString(1),
                        "ContenidoArchivo",
                        StringComparison.OrdinalIgnoreCase))
                {
                    tieneBlob = true;
                    break;
                }
            }
        }

        if (!tieneBlob)
        {
            using SqliteCommand alter =
                connection.CreateCommand();

            alter.CommandText =
                "ALTER TABLE Documentos ADD COLUMN ContenidoArchivo BLOB;";

            alter.ExecuteNonQuery();
        }

        return connection;
    }


    private static DocumentoVisitaMobile
        LeerDocumentoVisitaMobile(
            SqliteDataReader reader)
    {
        byte[] contenido =
            Array.Empty<byte>();

        if (!reader.IsDBNull(4))
        {
            contenido =
                (byte[])reader.GetValue(4);
        }

        string ruta =
            reader.IsDBNull(3)
                ? ""
                : reader.GetString(3);

        if (contenido.Length == 0
            &&
            !string.IsNullOrWhiteSpace(ruta)
            &&
            File.Exists(ruta))
        {
            try
            {
                contenido =
                    File.ReadAllBytes(ruta);
            }
            catch
            {
                contenido =
                    Array.Empty<byte>();
            }
        }

        return new DocumentoVisitaMobile
        {
            Id = reader.GetInt32(0),
            Categoria = reader.IsDBNull(1) ? "" : reader.GetString(1),
            NombreArchivo = reader.IsDBNull(2) ? "" : reader.GetString(2),
            RutaLocal = ruta,
            Contenido = contenido
        };
    }


    private static void InsertarDocumentoVisitaMobile(
        SqliteConnection connection,
        string categoria,
        string nombreArchivo,
        string rutaLocal,
        byte[] contenido)
    {
        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            """
            INSERT INTO Documentos
            (
                Categoria,
                NombreArchivo,
                RutaLocal,
                ContenidoArchivo
            )
            VALUES
            (
                $categoria,
                $nombre,
                $ruta,
                $contenido
            );
            """;

        cmd.Parameters.AddWithValue("$categoria", categoria);
        cmd.Parameters.AddWithValue("$nombre", nombreArchivo);
        cmd.Parameters.AddWithValue("$ruta", rutaLocal ?? "");
        cmd.Parameters.AddWithValue("$contenido", contenido);
        cmd.ExecuteNonQuery();
    }


    // ========================================================================
    // S-2 / CONFIGURACIÓN
    // ========================================================================

    public static List<RecomendacionS2Mobile>
        ObtenerRecomendacionesS2VisitaMobile(
            string congregacionNombre,
            string congregacionCodigo = "")
    {
        var resultado =
            new List<RecomendacionS2Mobile>();

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        if (!ExisteTabla(
                connection,
                "RecomendacionesNombramientos"))
        {
            return resultado;
        }

        using SqliteCommand cmd =
            connection.CreateCommand();

        // No filtramos en SQL: Hub puede devolver la congregación con
        // el código entre paréntesis ("Nombre (1234)"). Filtramos en
        // memoria con la misma tolerancia que WPF.
        cmd.CommandText =
            """
            SELECT
                Id,
                Hermano,
                Tipo,
                RecomendadoComo,
                Congregacion,
                UrlDetalle,
                Fecha
            FROM RecomendacionesNombramientos
            ORDER BY Tipo, Hermano;
            """;

        using SqliteDataReader reader =
            cmd.ExecuteReader();

        while (reader.Read())
        {
            string congregacionHub =
                LeerTexto(reader, 4);

            if (!EsRecomendacionDeCongregacionMobile(
                    congregacionHub,
                    congregacionNombre,
                    congregacionCodigo))
            {
                continue;
            }

            resultado.Add(
                new RecomendacionS2Mobile
                {
                    Id = reader.IsDBNull(0)
                        ? 0
                        : reader.GetInt32(0),
                    Hermano = LeerTexto(reader, 1),
                    Tipo = LeerTexto(reader, 2),
                    RecomendadoComo = LeerTexto(reader, 3),
                    UrlDetalle = LeerTexto(reader, 5),
                    Fecha = LeerTexto(reader, 6)
                });
        }

        return resultado;
    }


    /// <summary>
    /// Compara la congregación de una recomendación con la actual,
    /// tolerando el sufijo "(código)" que añade JW Hub. Réplica de la
    /// lógica de VisitasPage de WPF.
    /// </summary>
    public static bool EsRecomendacionDeCongregacionMobile(
        string congregacionHub,
        string congregacionNombre,
        string congregacionCodigo)
    {
        string recibido =
            NormalizarTextoCongregacionMobile(
                congregacionHub);

        string actual =
            NormalizarTextoCongregacionMobile(
                congregacionNombre);

        if (string.IsNullOrEmpty(recibido)
            ||
            string.IsNullOrEmpty(actual))
        {
            return false;
        }

        if (recibido == actual)
        {
            return true;
        }

        string codigo =
            (congregacionCodigo ?? "").Trim();

        if (!string.IsNullOrEmpty(codigo))
        {
            string patron =
                @"\s*\(" +
                System.Text.RegularExpressions.Regex.Escape(
                    codigo) +
                @"\)\s*$";

            string sinCodigo =
                System.Text.RegularExpressions.Regex.Replace(
                    congregacionHub ?? "",
                    patron,
                    "",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (NormalizarTextoCongregacionMobile(
                    sinCodigo) == actual)
            {
                return true;
            }
        }

        return false;
    }


    private static string NormalizarTextoCongregacionMobile(
        string valor)
    {
        string descompuesto =
            (valor ?? "")
                .Trim()
                .Normalize(
                    System.Text.NormalizationForm.FormD);

        var sb =
            new System.Text.StringBuilder();

        foreach (char c in descompuesto)
        {
            if (System.Globalization.CharUnicodeInfo
                    .GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                sb.Append(
                    char.ToLowerInvariant(c));
            }
        }

        return System.Text.RegularExpressions.Regex
            .Replace(
                sb.ToString(),
                @"\s+",
                " ")
            .Trim();
    }


    /// <summary>
    /// Lista completa de recomendaciones de nombramientos (tabla
    /// compartida con WPF). Solo lectura: la aprobación/cancelación
    /// real requiere la automatización de JW Hub del escritorio.
    /// </summary>
    public static List<RecomendacionNombramientoMobile>
        ObtenerRecomendacionesNombramientosMobile()
    {
        var resultado =
            new List<RecomendacionNombramientoMobile>();

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        if (!ExisteTabla(
                connection,
                "RecomendacionesNombramientos"))
        {
            return resultado;
        }

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            """
            SELECT
                Id,
                Hermano,
                Tipo,
                Congregacion,
                Fecha,
                RecomendadoComo,
                COALESCE(UrlDetalle, '')
            FROM RecomendacionesNombramientos
            ORDER BY Congregacion, Tipo, Hermano;
            """;

        using SqliteDataReader reader =
            cmd.ExecuteReader();

        while (reader.Read())
        {
            resultado.Add(
                new RecomendacionNombramientoMobile
                {
                    Id =
                        reader.IsDBNull(0)
                            ? 0
                            : reader.GetInt32(0),

                    Hermano =
                        LeerTexto(reader, 1),

                    Tipo =
                        LeerTexto(reader, 2),

                    Congregacion =
                        LeerTexto(reader, 3),

                    Fecha =
                        LeerTexto(reader, 4),

                    RecomendadoComo =
                        LeerTexto(reader, 5),

                    UrlDetalle =
                        LeerTexto(reader, 6)
                });
        }

        return resultado;
    }


    /// <summary>
    /// Borra una recomendación ya procesada (por Id). Espejo de
    /// EliminarRecomendacionProcesada de WPF.
    /// </summary>
    public static void EliminarRecomendacionNombramientoMobile(
        int id)
    {
        if (id <= 0)
        {
            return;
        }

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            "DELETE FROM RecomendacionesNombramientos WHERE Id = $id;";

        cmd.Parameters.AddWithValue(
            "$id",
            id);

        cmd.ExecuteNonQuery();
    }


    /// <summary>
    /// Reemplaza la bandeja local de recomendaciones por lo que JW Hub
    /// tenga ahora mismo. Espejo de GuardarRecomendaciones de WPF.
    /// </summary>
    public static void GuardarRecomendacionesNombramientosMobile(
        List<RecomendacionHubMobile> recomendaciones)
    {
        recomendaciones ??=
            new List<RecomendacionHubMobile>();

        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        using (SqliteCommand crear =
               connection.CreateCommand())
        {
            crear.CommandText =
                """
                CREATE TABLE IF NOT EXISTS RecomendacionesNombramientos (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Hermano TEXT,
                    Tipo TEXT,
                    Congregacion TEXT,
                    Fecha TEXT,
                    FechaDescarga TEXT,
                    UrlDetalle TEXT,
                    RecomendadoComo TEXT
                );
                """;

            crear.ExecuteNonQuery();
        }

        try
        {
            using SqliteCommand alter =
                connection.CreateCommand();

            alter.CommandText =
                "ALTER TABLE RecomendacionesNombramientos ADD COLUMN UrlDetalle TEXT;";

            alter.ExecuteNonQuery();
        }
        catch
        {
        }

        try
        {
            using SqliteCommand alter =
                connection.CreateCommand();

            alter.CommandText =
                "ALTER TABLE RecomendacionesNombramientos ADD COLUMN RecomendadoComo TEXT;";

            alter.ExecuteNonQuery();
        }
        catch
        {
        }

        using var transaction =
            connection.BeginTransaction();

        using (SqliteCommand borrar =
               connection.CreateCommand())
        {
            borrar.Transaction =
                transaction;

            borrar.CommandText =
                "DELETE FROM RecomendacionesNombramientos;";

            borrar.ExecuteNonQuery();
        }

        foreach (RecomendacionHubMobile rec in recomendaciones)
        {
            using SqliteCommand insertar =
                connection.CreateCommand();

            insertar.Transaction =
                transaction;

            insertar.CommandText =
                """
                INSERT INTO RecomendacionesNombramientos
                    (Hermano, Tipo, Congregacion, Fecha, FechaDescarga, UrlDetalle, RecomendadoComo)
                VALUES
                    ($h, $t, $c, $f, $fd, $url, $rc);
                """;

            insertar.Parameters.AddWithValue(
                "$h",
                rec.Hermano ?? "");

            insertar.Parameters.AddWithValue(
                "$t",
                rec.Tipo ?? "");

            insertar.Parameters.AddWithValue(
                "$c",
                rec.Congregacion ?? "");

            insertar.Parameters.AddWithValue(
                "$f",
                rec.Fecha ?? "");

            insertar.Parameters.AddWithValue(
                "$fd",
                DateTime.Now.ToString(
                    "dd/MM/yyyy HH:mm"));

            insertar.Parameters.AddWithValue(
                "$url",
                rec.UrlDetalle ?? "");

            insertar.Parameters.AddWithValue(
                "$rc",
                rec.RecomendadoComo ?? "");

            insertar.ExecuteNonQuery();
        }

        transaction.Commit();
    }


    /// <summary>
    /// Recomendación extraída de JW Hub por la app móvil (espejo de
    /// RecomendacionHub de WPF).
    /// </summary>
    // (La clase RecomendacionHubMobile está declarada más abajo, fuera
    //  de DatabaseHelper, junto a los demás modelos.)


    public static string ObtenerConfiguracionVisitaMobile(
        string clave,
        string valorPorDefecto = "")
    {
        using var connection =
            new SqliteConnection(
                ConnectionString);

        connection.Open();

        if (!ExisteTabla(
                connection,
                "Configuracion"))
        {
            return valorPorDefecto;
        }

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            "SELECT Valor FROM Configuracion WHERE Clave = $clave LIMIT 1;";

        cmd.Parameters.AddWithValue(
            "$clave",
            clave);

        object? valor =
            cmd.ExecuteScalar();

        return valor is null
               ||
               valor == DBNull.Value
            ? valorPorDefecto
            : valor.ToString() ?? valorPorDefecto;
    }


    // ========================================================================
    // DOCUMENTOS POR CATEGORÍA (Correspondencia / plantillas)
    // ========================================================================

    /// <summary>
    /// Devuelve los documentos almacenados en la tabla compartida
    /// <c>Documentos</c> para una categoría concreta (por ejemplo
    /// "Aviso de la visita"). Reutiliza la misma tabla que WPF.
    /// </summary>
    public static List<DocumentoVisitaMobile>
        ObtenerDocumentosVisitaMobile(
            string categoria)
    {
        var resultado =
            new List<DocumentoVisitaMobile>();

        if (string.IsNullOrWhiteSpace(categoria))
        {
            return resultado;
        }

        using var connection =
            AbrirConexionDocumentosVisitaMobile();

        using SqliteCommand cmd =
            connection.CreateCommand();

        cmd.CommandText =
            """
            SELECT
                Id,
                Categoria,
                NombreArchivo,
                RutaLocal,
                ContenidoArchivo
            FROM Documentos
            WHERE Categoria = $categoria
            ORDER BY Id DESC;
            """;

        cmd.Parameters.AddWithValue(
            "$categoria",
            categoria);

        using SqliteDataReader reader =
            cmd.ExecuteReader();

        while (reader.Read())
        {
            resultado.Add(
                LeerDocumentoVisitaMobile(
                    reader));
        }

        return resultado;
    }
}


public sealed class DocumentoVisitaMobile
{
    public int Id { get; set; }
    public string Categoria { get; set; } = "";
    public string NombreArchivo { get; set; } = "";
    public string RutaLocal { get; set; } = "";
    public byte[] Contenido { get; set; } = Array.Empty<byte>();
}


public sealed class RecomendacionS2Mobile
{
    public int Id { get; set; }

    public string Hermano { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string RecomendadoComo { get; set; } = "";
    public string UrlDetalle { get; set; } = "";

    /// <summary>La de su visita («22 de diciembre de 2026»).</summary>
    public string Fecha { get; set; } = "";
}


/// <summary>
/// Recomendación extraída de JW Hub por la app móvil (espejo de
/// RecomendacionHub de WPF).
/// </summary>
public sealed class RecomendacionHubMobile
{
    public string Hermano { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string Congregacion { get; set; } = "";
    public string Fecha { get; set; } = "";
    public string UrlDetalle { get; set; } = "";
    public string RecomendadoComo { get; set; } = "";
}


public sealed class RecomendacionNombramientoMobile
{
    public int Id { get; set; }
    public string Hermano { get; set; } = "";
    public string Tipo { get; set; } = "";
    public string Congregacion { get; set; } = "";
    public string Fecha { get; set; } = "";
    public string RecomendadoComo { get; set; } = "";
    public string UrlDetalle { get; set; } = "";

    // Solo las recomendaciones de tipo «Entre visitas» pueden procesarse.
    public bool EsProcesable =>
        string.Equals(
            (Tipo ?? "").Trim(),
            "Entre visitas",
            StringComparison.OrdinalIgnoreCase);

    public string Resumen
    {
        get
        {
            var partes =
                new List<string>();

            if (!string.IsNullOrWhiteSpace(Congregacion))
            {
                partes.Add(Congregacion);
            }

            if (!string.IsNullOrWhiteSpace(Tipo))
            {
                partes.Add(Tipo);
            }

            if (!string.IsNullOrWhiteSpace(RecomendadoComo))
            {
                partes.Add("→ " + RecomendadoComo);
            }

            if (!string.IsNullOrWhiteSpace(Fecha))
            {
                partes.Add(Fecha);
            }

            return string.Join(
                " · ",
                partes);
        }
    }
}
