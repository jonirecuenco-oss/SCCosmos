using System;
using System.IO;
using System.Text.Json;

using SCCosmos.Sincro;

namespace SCCosmos
{
    // =====================================================================
    // PERFIL DE USUARIO Y NIVEL DE ACCESO (Windows)
    //
    // Igual que en Android: solo con perfil "Hombre" y el código correcto
    // se accede a todas las funciones. En caso contrario, solo Inicio,
    // Calendario, Personas y Configuración.
    //
    // Se guarda por equipo (no en la base de datos compartida) para que
    // el perfil del SC y el de su esposa no se mezclen al sincronizar.
    // =====================================================================

    public static class PerfilAcceso
    {
        // Los códigos de acceso no se guardan en claro: solo su
        // verificación (PBKDF2-SHA256 con sal aleatoria). Así no aparecen
        // en el código publicado en GitHub.
        private const string SalCompleto =
            "9I02tLJEMceNsOEBrGjH4A==";

        private const string ClaveCompleto =
            "iFarzSpfFX4MVfyEKpLLh6IYB+JS0g8GE+1x4bQDeQs=";

        private const string SalDescargas =
            "faU8Wp8KD8g1TE+DS1B7dw==";

        private const string ClaveDescargas =
            "WlvHNJAcrEgW5iYqyDBXWnIBGCN5FgJU9tbaaurpjYE=";

        /// <summary>
        /// Texto que se muestra en el campo del código cuando ya está
        /// validado (el código real ya no se puede volver a mostrar).
        /// </summary>
        public const string MarcadorCodigo =
            "\u2022\u2022\u2022\u2022\u2022\u2022\u2022\u2022";

        /// <summary>¿El código es el de acceso completo?</summary>
        public static bool CodigoEsCompleto(string codigo) =>
            CodigoAcceso.Verificar(
                codigo,
                SalCompleto,
                ClaveCompleto);

        /// <summary>
        /// ¿El código es el especial, que además activa la página de
        /// Descargas para siempre?
        /// </summary>
        public static bool CodigoEsDescargas(string codigo) =>
            CodigoAcceso.Verificar(
                codigo,
                SalDescargas,
                ClaveDescargas);

        public const string PerfilHombre = "Hombre";
        public const string PerfilEsposa = "Esposa";

        public class DatosPerfil
        {
            public string Rol { get; set; } = "";
            public bool CodigoOk { get; set; }
            public bool DescargasActivadas { get; set; }
        }

        private static string RutaArchivo
        {
            get
            {
                string carpeta = Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "SCCosmos");

                return Path.Combine(carpeta, "perfil_usuario.json");
            }
        }

        public static DatosPerfil Cargar()
        {
            try
            {
                string ruta = RutaArchivo;

                if (File.Exists(ruta))
                {
                    DatosPerfil? datos =
                        JsonSerializer.Deserialize<DatosPerfil>(
                            File.ReadAllText(ruta));

                    if (datos != null)
                    {
                        return datos;
                    }
                }
            }
            catch
            {
            }

            return new DatosPerfil();
        }

        public static void Guardar(DatosPerfil datos)
        {
            try
            {
                string ruta = RutaArchivo;

                string? carpeta = Path.GetDirectoryName(ruta);

                if (!string.IsNullOrWhiteSpace(carpeta))
                {
                    Directory.CreateDirectory(carpeta);
                }

                File.WriteAllText(
                    ruta,
                    JsonSerializer.Serialize(datos));
            }
            catch
            {
            }
        }

        public static bool Configurado =>
            !string.IsNullOrWhiteSpace(Cargar().Rol);

        public static bool EsHombre =>
            string.Equals(
                Cargar().Rol,
                PerfilHombre,
                StringComparison.OrdinalIgnoreCase);

        public static bool CodigoValidado =>
            Cargar().CodigoOk;

        /// <summary>
        /// La página de Descargas se activa para siempre al usar el
        /// código especial en el perfil.
        /// </summary>
        public static bool DescargasActivadas =>
            Cargar().DescargasActivadas;

        /// <summary>
        /// Acceso a todas las funciones. Si aún no hay perfil, se concede
        /// (se preguntará al arrancar la primera vez).
        /// </summary>
        public static bool AccesoCompleto =>
            !Configurado
            || (EsHombre && CodigoValidado);

        /// <summary>
        /// De quién es este dispositivo, para la sincronización: lo reservado del Archivo del circuito
        /// solo va a los del superintendente (con su código).
        /// </summary>
        public static SCCosmos.Sincro.PerfilSincro ParaSincro()
        {
            DatosPerfil datos = Cargar();

            return string.Equals(datos.Rol, PerfilEsposa, StringComparison.OrdinalIgnoreCase)
                ? SCCosmos.Sincro.PerfilSincro.Esposa
                : string.Equals(datos.Rol, PerfilHombre, StringComparison.OrdinalIgnoreCase) && datos.CodigoOk
                    ? SCCosmos.Sincro.PerfilSincro.Superintendente
                    : SCCosmos.Sincro.PerfilSincro.SinPerfil;
        }

        public static void EstablecerRol(string rol)
        {
            DatosPerfil datos = Cargar();

            bool esHombre =
                string.Equals(
                    rol,
                    PerfilHombre,
                    StringComparison.OrdinalIgnoreCase);

            datos.Rol =
                esHombre ? PerfilHombre : PerfilEsposa;

            if (!esHombre)
            {
                datos.CodigoOk = false;
            }

            Guardar(datos);
        }

        public static bool ValidarCodigo(string codigo)
        {
            DatosPerfil datos = Cargar();

            string limpio =
                (codigo ?? "").Trim();

            bool esDescargas =
                CodigoEsDescargas(limpio);

            datos.CodigoOk =
                esDescargas
                || CodigoEsCompleto(limpio);

            // El código especial activa la página de Descargas para siempre.
            if (esDescargas)
            {
                datos.DescargasActivadas =
                    true;
            }

            Guardar(datos);

            return datos.CodigoOk;
        }
    }
}
