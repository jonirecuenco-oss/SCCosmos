using System;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos
{
    // =========================================================
    // BAJAS DESDE JW HUB (SyncHubWindow): lo común en
    // SincroCompartido/BajasJwHub.cs.
    // =========================================================

    public static partial class DatabaseHelper
    {
        /// <summary>
        /// Da de baja a quien ya no aparece en JW Hub: la fecha de hoy solo en su ficha actual (no
        /// en sus instantáneas de cada visita, que siguen como eran).
        /// </summary>
        public static void ConfirmarBajaJwHub(int personaId)
        {
            AnotarActividad("Personas", "Dio de baja a «" + NombrePersonaPorId(personaId) + "» (ya no aparece en JW Hub)");

            using var conexion = new SqliteConnection(ConnectionString);
            conexion.Open();
            BajasJwHub.Confirmar(conexion, personaId, DateTime.Today);
        }
    }
}
