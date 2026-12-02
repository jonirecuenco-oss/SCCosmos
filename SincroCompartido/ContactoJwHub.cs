using System;
using System.Collections.Generic;
using System.Globalization;

using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LOS DATOS DE CONTACTO FRENTE A JW HUB
//
// El teléfono, el email y la dirección de SCCosmos pueden ser distintos
// a propósito de los de JW Hub: las listas de contacto de las
// congregaciones suelen estar más al día. Por eso, de esos tres, solo se
// avisa cuando JW Hub cambia: se anota lo que dijo la última vez y se
// compara con eso.
//
// Se anota en una tabla aparte (JwHubUltimo, una fila por persona, que
// se sincroniza como las demás), no en la ficha: la sincronización
// resuelve por fila y una anotación de madrugada en el móvil podría
// pisar un cambio del PC que aún no le hubiera llegado.
// =============================================================

public static class ContactoJwHub
{
    public const string Tabla = "JwHubUltimo";

    /// <summary>Lo último que dijo JW Hub de cada persona (por su Id); un campo NULL, nunca anotado.</summary>
    public const string CrearTabla =
        "CREATE TABLE IF NOT EXISTS JwHubUltimo ( PersonaId INTEGER PRIMARY KEY, Telefono TEXT, Email TEXT, Direccion TEXT, Fecha TEXT )";


    /// <summary>
    /// ¿Avisar de este dato? <paramref name="hub"/>, lo que dice JW Hub ahora; <paramref name="db"/>,
    /// lo de SCCosmos; <paramref name="ultimo"/>, lo que dijo JW Hub la última vez (null: nunca se
    /// anotó). Sin nada en JW Hub, o igual, no; sin nada en SCCosmos, sí (lo trae JW Hub); distinto,
    /// solo si JW Hub ha cambiado desde lo anotado (la primera vez, no: se anota).
    /// </summary>
    public static bool Avisar(string? hub, string? db, string? ultimo)
    {
        string enHub = Normalizar(hub);
        string aqui = Normalizar(db);

        if (enHub.Length == 0 || aqui == enHub)
        {
            return false;
        }

        if (aqui.Length == 0)
        {
            return true;
        }

        return ultimo is not null && Normalizar(ultimo) != enHub;
    }

    /// <summary>Si JW Hub trae algo y es distinto de lo de SCCosmos (sin mirar si ya se avisó).</summary>
    public static bool Distinto(string? hub, string? db)
    {
        string enHub = Normalizar(hub);
        return enHub.Length > 0 && Normalizar(db) != enHub;
    }

    // Como en la sincronización con JW Hub: sin los espacios de los lados y con los huecos de uno.
    private static string Normalizar(string? texto) =>
        string.Join(" ", (texto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));


    /// <summary>
    /// Lo que se anota tras comparar: de lo que no avisa, lo que dice JW Hub; de lo que avisa,
    /// null (se anota al resolverlo o al descartarlo, para que no se pierda si no se revisa).
    /// </summary>
    public static (string? Telefono, string? Email, string? Direccion) Anotacion(
        (string? Telefono, string? Email, string? Direccion) hub,
        (string? Telefono, string? Email, string? Direccion) db,
        (string? Telefono, string? Email, string? Direccion)? ultimo)
    {
        string? Uno(string? enHub, string? aqui, string? anotado) =>
            Avisar(enHub, aqui, anotado) ? null : (enHub ?? "").Trim();

        return (
            Uno(hub.Telefono, db.Telefono, ultimo?.Telefono),
            Uno(hub.Email, db.Email, ultimo?.Email),
            Uno(hub.Direccion, db.Direccion, ultimo?.Direccion));
    }


    /// <summary>Lo anotado de cada persona, por su Id.</summary>
    public static Dictionary<long, (string? Telefono, string? Email, string? Direccion)> Leer(SqliteConnection conexion)
    {
        var anotado = new Dictionary<long, (string? Telefono, string? Email, string? Direccion)>();

        try
        {
            using var cmd = conexion.CreateCommand();
            cmd.CommandText = $"SELECT PersonaId, Telefono, Email, Direccion FROM {Tabla};";

            using var lector = cmd.ExecuteReader();

            while (lector.Read())
            {
                anotado[lector.GetInt64(0)] = (
                    lector.IsDBNull(1) ? null : lector.GetString(1),
                    lector.IsDBNull(2) ? null : lector.GetString(2),
                    lector.IsDBNull(3) ? null : lector.GetString(3));
            }
        }
        catch (SqliteException)
        {
            // Una base que aún no ha arrancado con esta versión no tiene la tabla: nada anotado.
        }

        return anotado;
    }


    /// <summary>
    /// Anota lo que dice JW Hub (un campo null se deja como estaba). Solo escribe si cambia algo,
    /// para no mandar a sincronizar lo mismo cada noche.
    /// </summary>
    public static void Anotar(
        SqliteConnection conexion,
        SqliteTransaction? transaccion,
        long personaId,
        string? telefono,
        string? email,
        string? direccion)
    {
        if (telefono is null && email is null && direccion is null)
        {
            return;
        }

        using var cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = $"""
            INSERT INTO {Tabla} (PersonaId, Telefono, Email, Direccion, Fecha)
            VALUES ($id, $telefono, $email, $direccion, $fecha)
            ON CONFLICT(PersonaId) DO UPDATE SET
                Telefono = COALESCE(excluded.Telefono, Telefono),
                Email = COALESCE(excluded.Email, Email),
                Direccion = COALESCE(excluded.Direccion, Direccion),
                Fecha = excluded.Fecha
            WHERE COALESCE(excluded.Telefono, Telefono) IS NOT Telefono
               OR COALESCE(excluded.Email, Email) IS NOT Email
               OR COALESCE(excluded.Direccion, Direccion) IS NOT Direccion;
            """;
        cmd.Parameters.AddWithValue("$id", personaId);
        cmd.Parameters.AddWithValue("$telefono", (object?)telefono?.Trim() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$email", (object?)email?.Trim() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$direccion", (object?)direccion?.Trim() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$fecha", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }
}
