using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos
{
    // =========================================================
    // DESIGNACIONES DE JW HUB (Personas.Designaciones)
    //
    // Las escribe solo la sincronización con JW Hub, directamente en la
    // ficha actual de cada persona (no pasan por la revisión: no se
    // editan a mano). Lo común: SincroCompartido/DesignacionesPersona.cs.
    // =========================================================

    public static partial class DatabaseHelper
    {
        /// <summary>Las de las personas leídas en JW Hub (por su nombre de JW Hub). Devuelve cuántas fichas cambian.</summary>
        public static int GuardarDesignacionesJwHub(IEnumerable<Persona> leidas)
        {
            using var conexion = new SqliteConnection(ConnectionString);
            conexion.Open();

            return DesignacionesPersona.Guardar(
                conexion,
                leidas.Where(p => p != null).Select(p => ((string)p.NombreJWHub, (string)p.Designaciones)).ToList());
        }


        /// <summary>Las de una persona recién dada de alta desde JW Hub (null: no se leyeron).</summary>
        public static void GuardarDesignacionesPersona(int personaId, string designaciones)
        {
            if (personaId <= 0 || designaciones == null)
            {
                return;
            }

            using var conexion = new SqliteConnection(ConnectionString);
            conexion.Open();
            DesignacionesPersona.GuardarEnFicha(conexion, personaId, designaciones);
        }
    }
}
