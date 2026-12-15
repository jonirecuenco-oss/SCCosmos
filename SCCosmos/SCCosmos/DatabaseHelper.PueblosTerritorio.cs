using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos
{
    // =========================================================
    // PUEBLOS DEL TERRITORIO DE CADA CONGREGACIÓN
    //
    // Además del pueblo del salón: su tiempo en Circuito y los
    // avisos rojos del móvil. Van en Configuracion, que se
    // sincroniza con el móvil (SincroCompartido/PueblosTerritorio.cs).
    // =========================================================

    public static partial class DatabaseHelper
    {
        public static List<PuebloTerritorio> ObtenerPueblosTerritorio(string codigoCongregacion) =>
            PueblosTerritorio.Leer(
                ObtenerConfiguracion(PueblosTerritorio.Clave(codigoCongregacion), ""));


        public static void GuardarPueblosTerritorio(
            string codigoCongregacion,
            IEnumerable<PuebloTerritorio> pueblos) =>
            GuardarConfiguracion(
                PueblosTerritorio.Clave(codigoCongregacion),
                PueblosTerritorio.Escribir(pueblos));


        /// <summary>
        /// Los pueblos del territorio: los suyos y donde viven sus publicadores, sin el del salón
        /// (PueblosTerritorio.DelTerritorio). Sin salón situado, sin límite de distancia.
        /// </summary>
        public static List<PuebloTerritorio> ObtenerPueblosDelTerritorio(string codigoCongregacion, LugarTiempo salon) =>
            PueblosTerritorio.DelTerritorio(
                ObtenerPueblosTerritorio(codigoCongregacion),
                ObtenerDomiciliosCongregacion(codigoCongregacion),
                salon?.Ine ?? "",
                salon?.Latitud ?? 0,
                salon?.Longitud ?? 0);


        /// <summary>La dirección y las coordenadas de cada publicador activo de la congregación (su ficha actual).</summary>
        public static List<(string Direccion, double Latitud, double Longitud)> ObtenerDomiciliosCongregacion(string codigoCongregacion)
        {
            var lista = new List<(string Direccion, double Latitud, double Longitud)>();

            using var connection = new SqliteConnection(ConnectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
                SELECT Direccion, COALESCE(Latitud, 0), COALESCE(Longitud, 0)
                FROM Personas
                WHERE CongregacionCodigo = $codigo
                  AND MesHistorico IS NULL
                  AND (FechaEliminacion IS NULL OR trim(FechaEliminacion) = '')
                  AND trim(COALESCE(Direccion, '')) <> '';";
            cmd.Parameters.AddWithValue("$codigo", codigoCongregacion ?? "");

            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                lista.Add((reader.GetString(0), reader.GetDouble(1), reader.GetDouble(2)));
            }

            return lista;
        }


        /// <summary>Una dirección por publicador de la congregación (para sugerir sus pueblos).</summary>
        public static List<string> ObtenerDireccionesCongregacion(string codigoCongregacion)
        {
            var lista = new List<string>();

            using (var connection = new SqliteConnection(ConnectionString))
            {
                connection.Open();

                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT MAX(Direccion)
                        FROM Personas
                        WHERE CongregacionCodigo = $codigo
                          AND COALESCE(Direccion, '') <> ''
                        GROUP BY COALESCE(NULLIF(PersonaRaizId, 0), Id);";

                    cmd.Parameters.AddWithValue("$codigo", codigoCongregacion ?? "");

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            lista.Add(reader.GetString(0));
                        }
                    }
                }
            }

            return lista;
        }
    }
}
