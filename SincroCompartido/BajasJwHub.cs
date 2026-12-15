#nullable enable

using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// ============================================================
// BAJAS DESDE JW HUB
//
// Quien estuvo en JW Hub y ya no aparece en sus registros (ha fallecido,
// se ha ido del circuito…) sale como posible baja en la revisión de la
// sincronización (PC y móvil); nunca se da de baja solo. Al confirmarla
// se marca la fecha de baja solo en su ficha actual: sus instantáneas de
// cada visita (MesHistorico) no se tocan, y las visitas la siguen
// mostrando como era (comparan la fecha de baja con su mes).
// ============================================================

public static class BajasJwHub
{
    /// <summary>
    /// Si una ficha estuvo en JW Hub y puede salir como posible baja: por su origen o por su
    /// nombre de JW Hub (solo lo pone la sincronización con JW Hub). El nombre cuenta también:
    /// el móvil no anotaba el origen al terminar la revisión, y las fichas de antes de que hubiera
    /// orígenes no lo tienen.
    /// </summary>
    public static bool EstuvoEnJwHub(string? origenRegistro, string? nombreJwHub) =>
        (origenRegistro ?? "").Contains("JWHub", StringComparison.OrdinalIgnoreCase)
        || !string.IsNullOrWhiteSpace(nombreJwHub);

    /// <summary>
    /// Confirma la baja: la fecha (dd/MM/aaaa) solo en la ficha actual de esa persona, nunca en sus
    /// instantáneas ni en el resto de sus datos. Devuelve si estaba activa y ha quedado de baja.
    /// </summary>
    public static bool Confirmar(SqliteConnection conexion, long personaId, DateTime fecha)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = """
            UPDATE Personas SET FechaEliminacion = $fecha
            WHERE Id = $id
              AND MesHistorico IS NULL
              AND (FechaEliminacion IS NULL OR trim(FechaEliminacion) = '');
            """;
        cmd.Parameters.AddWithValue("$fecha", fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", personaId);
        return cmd.ExecuteNonQuery() > 0;
    }
}
