using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Chromium;
using OpenQA.Selenium.Edge;
using OpenQA.Selenium.Firefox;

namespace SCCosmos
{
    // =========================================================
    // EL NAVEGADOR CON EL QUE SCCOSMOS TRABAJA EN JW.ORG
    //
    // La sincronización con JW Hub, el correo de jw.org (S-302,
    // documentación, avisos…), las recomendaciones S-303 y las
    // descargas de JW Stream abren un navegador y lo manejan (Selenium).
    // Antes, siempre Firefox. Ahora el que haya instalado: los de la
    // familia de Firefox (Firefox, LibreWolf, Waterfox…), Edge y los
    // basados en Chromium (Chrome, Brave, Vivaldi, Opera…). Se elige en
    // Configuración para cada equipo («Automático»: Firefox si está, para
    // no perder la sesión de siempre; si no, Edge, Chrome…).
    //
    // Cada navegador tiene su propio perfil en %APPDATA%\SCCosmos, donde
    // se inicia la sesión de jw.org una vez (Configuración › Vincular).
    // El de Firefox es el de siempre (PerfilFirefoxCorreo). Los drivers:
    // geckodriver va con la app; los de Edge y Chrome los descarga
    // Selenium Manager la primera vez.
    // =========================================================

    public enum FamiliaNavegador
    {
        Firefox,
        Edge,
        Chromium
    }

    public sealed record NavegadorInstalado(string Nombre, string Ruta, FamiliaNavegador Familia);

    /// <summary>Cómo se abre el navegador para una tarea.</summary>
    public sealed class OpcionesNavegador
    {
        /// <summary>La carpeta del perfil (una copia: ClonarPerfil); null, el del navegador.</summary>
        public string Perfil { get; init; }

        /// <summary>Sin ventana (las tareas que no necesitan que se vea nada).</summary>
        public bool Oculto { get; init; }

        public bool Maximizada { get; init; }

        public bool SinSonido { get; init; }

        /// <summary>Dónde se guarda lo que se descarga, sin preguntar; null, donde diga el navegador.</summary>
        public string CarpetaDescargas { get; init; }

        /// <summary>En Firefox, los tipos (MIME) que se guardan sin preguntar.</summary>
        public string TiposDescarga { get; init; } = "";

        /// <summary>Los PDF se descargan en vez de abrirse en el navegador.</summary>
        public bool PdfComoDescarga { get; init; }
    }

    public static class NavegadorAutomatico
    {
        private static readonly string CarpetaSccosmos =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCCosmos");

        /// <summary>La elección de este equipo (la ruta del programa; vacía, automático). Cada equipo, la suya.</summary>
        public static string ClaveConfiguracion => "Navegador_" + Environment.MachineName;


        // ---------------------------------------------------------
        // QUÉ NAVEGADORES HAY
        // ---------------------------------------------------------

        /// <summary>
        /// Los navegadores instalados que se pueden manejar: los que Windows tiene registrados (los
        /// de «Aplicaciones predeterminadas») y, por si no lo están, los de las rutas de siempre.
        /// </summary>
        public static List<NavegadorInstalado> Instalados()
        {
            var lista = new List<NavegadorInstalado>();

            void Anadir(string nombre, string ruta)
            {
                if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
                {
                    return;
                }

                string exe = Path.GetFileNameWithoutExtension(ruta).ToLowerInvariant();

                // Internet Explorer ya no se puede manejar.
                if (exe == "iexplore" || lista.Any(n => string.Equals(n.Ruta, ruta, StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                lista.Add(new NavegadorInstalado(string.IsNullOrWhiteSpace(nombre) ? Path.GetFileNameWithoutExtension(ruta) : nombre.Trim(), ruta, FamiliaDe(ruta)));
            }

            foreach (RegistryKey raiz in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                foreach (string ruta in new[] { @"SOFTWARE\Clients\StartMenuInternet", @"SOFTWARE\WOW6432Node\Clients\StartMenuInternet" })
                {
                    try
                    {
                        using RegistryKey clave = raiz.OpenSubKey(ruta);

                        foreach (string nombre in clave?.GetSubKeyNames() ?? Array.Empty<string>())
                        {
                            using RegistryKey navegador = clave.OpenSubKey(nombre);
                            using RegistryKey comando = navegador?.OpenSubKey(@"shell\open\command");
                            Anadir(navegador?.GetValue("") as string ?? nombre, RutaDeComando(comando?.GetValue("") as string));
                        }
                    }
                    catch
                    {
                        // Sin permiso para leerlo: quedan las rutas de siempre.
                    }
                }
            }

            string programas = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string programas86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            Anadir("Mozilla Firefox", Path.Combine(programas, "Mozilla Firefox", "firefox.exe"));
            Anadir("Mozilla Firefox", Path.Combine(programas86, "Mozilla Firefox", "firefox.exe"));
            Anadir("Microsoft Edge", Path.Combine(programas86, "Microsoft", "Edge", "Application", "msedge.exe"));
            Anadir("Microsoft Edge", Path.Combine(programas, "Microsoft", "Edge", "Application", "msedge.exe"));
            Anadir("Google Chrome", Path.Combine(programas, "Google", "Chrome", "Application", "chrome.exe"));
            Anadir("Google Chrome", Path.Combine(programas86, "Google", "Chrome", "Application", "chrome.exe"));
            Anadir("Google Chrome", Path.Combine(local, "Google", "Chrome", "Application", "chrome.exe"));
            Anadir("Brave", Path.Combine(programas, "BraveSoftware", "Brave-Browser", "Application", "brave.exe"));
            Anadir("Brave", Path.Combine(local, "BraveSoftware", "Brave-Browser", "Application", "brave.exe"));
            Anadir("Vivaldi", Path.Combine(local, "Vivaldi", "Application", "vivaldi.exe"));
            Anadir("Opera", Path.Combine(local, "Programs", "Opera", "opera.exe"));

            return lista;
        }


        // «"C:\...\chrome.exe" --flag» o «C:\...\firefox.exe -osint -url "%1"» → la ruta del programa.
        private static string RutaDeComando(string comando)
        {
            if (string.IsNullOrWhiteSpace(comando))
            {
                return null;
            }

            Match m = Regex.Match(comando.Trim(), "^\"([^\"]+)\"|^(\\S+\\.exe)", RegexOptions.IgnoreCase);
            return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
        }


        /// <summary>Con qué se maneja: geckodriver los de Firefox, msedgedriver Edge, chromedriver los demás.</summary>
        public static FamiliaNavegador FamiliaDe(string ruta)
        {
            string exe = Path.GetFileNameWithoutExtension(ruta ?? "").ToLowerInvariant();

            return exe switch
            {
                "msedge" => FamiliaNavegador.Edge,
                "firefox" or "librewolf" or "waterfox" or "floorp" or "zen" or "mullvadbrowser" => FamiliaNavegador.Firefox,
                _ => FamiliaNavegador.Chromium
            };
        }


        // ---------------------------------------------------------
        // CUÁL SE USA
        // ---------------------------------------------------------

        /// <summary>El elegido en Configuración, si sigue instalado; null, automático.</summary>
        public static NavegadorInstalado Elegido
        {
            get
            {
                string ruta = DatabaseHelper.ObtenerConfiguracion(ClaveConfiguracion, "");
                return string.IsNullOrWhiteSpace(ruta)
                    ? null
                    : Instalados().FirstOrDefault(n => string.Equals(n.Ruta, ruta, StringComparison.OrdinalIgnoreCase))
                      ?? (File.Exists(ruta) ? new NavegadorInstalado(Path.GetFileNameWithoutExtension(ruta), ruta, FamiliaDe(ruta)) : null);
            }
        }

        /// <summary>El que se elegiría en automático: Firefox (la sesión de siempre), Edge, Chrome y luego los demás.</summary>
        public static NavegadorInstalado Automatico
        {
            get
            {
                List<NavegadorInstalado> instalados = Instalados();

                return instalados.FirstOrDefault(n => Path.GetFileName(n.Ruta).Equals("firefox.exe", StringComparison.OrdinalIgnoreCase))
                       ?? instalados.FirstOrDefault(n => n.Familia == FamiliaNavegador.Edge)
                       ?? instalados.FirstOrDefault(n => Path.GetFileName(n.Ruta).Equals("chrome.exe", StringComparison.OrdinalIgnoreCase))
                       ?? instalados.FirstOrDefault();
            }
        }

        /// <summary>El que se usa: el elegido o, si no, el automático. Null si no hay ninguno.</summary>
        public static NavegadorInstalado Actual => Elegido ?? Automatico;

        /// <summary>Guarda la elección de este equipo (null o vacío: automático).</summary>
        public static void Elegir(string ruta) =>
            DatabaseHelper.GuardarConfiguracion(ClaveConfiguracion, ruta ?? "");


        // ---------------------------------------------------------
        // SU PERFIL
        // ---------------------------------------------------------

        /// <summary>
        /// La carpeta del perfil de ese navegador (por defecto, el actual), donde está la sesión de
        /// jw.org. La de Firefox es la de siempre.
        /// </summary>
        public static string CarpetaPerfil(NavegadorInstalado navegador = null)
        {
            navegador ??= Actual;

            if (navegador == null
                || Path.GetFileName(navegador.Ruta).Equals("firefox.exe", StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(CarpetaSccosmos, "PerfilFirefoxCorreo");
            }

            string nombre = Regex.Replace(Path.GetFileNameWithoutExtension(navegador.Ruta), @"[^\w-]", "");
            return Path.Combine(CarpetaSccosmos, "PerfilNavegador_" + nombre);
        }

        /// <summary>Si ya se inició sesión con ese navegador (su perfil existe).</summary>
        public static bool Vinculado(NavegadorInstalado navegador = null) =>
            Directory.Exists(CarpetaPerfil(navegador));


        // Lo que no hace falta copiar (cachés) y lo que no se puede (el bloqueo del navegador abierto).
        private static readonly HashSet<string> CarpetasSinCopiar = new(StringComparer.OrdinalIgnoreCase)
        {
            "cache2", "startupCache", "Cache", "Code Cache", "GPUCache", "GrShaderCache", "ShaderCache",
            "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "Crashpad", "CacheStorage",
            "component_crx_cache", "optimization_guide_model_store", "Safe Browsing"
        };

        private static readonly HashSet<string> ArchivosSinCopiar = new(StringComparer.OrdinalIgnoreCase)
        {
            "parent.lock", "lock", ".parentlock", "SingletonLock", "SingletonCookie", "SingletonSocket", "lockfile"
        };


        /// <summary>
        /// Una copia del perfil para una tarea (así puede ir a la vez que otra o que la ventana de
        /// vincular), sin cachés. La borra quien la usa (BorrarCopia).
        /// </summary>
        public static string ClonarPerfil(string rutaOriginal, string sufijo)
        {
            string rutaClon = rutaOriginal.TrimEnd('\\', '/') + sufijo;
            BorrarCopia(rutaClon);
            Directory.CreateDirectory(rutaClon);

            if (Directory.Exists(rutaOriginal))
            {
                Copiar(new DirectoryInfo(rutaOriginal), rutaClon);
            }

            return rutaClon;

            static void Copiar(DirectoryInfo origen, string destino)
            {
                foreach (FileInfo archivo in origen.EnumerateFiles())
                {
                    if (!ArchivosSinCopiar.Contains(archivo.Name))
                    {
                        try { archivo.CopyTo(Path.Combine(destino, archivo.Name), true); } catch { /* en uso */ }
                    }
                }

                foreach (DirectoryInfo carpeta in origen.EnumerateDirectories())
                {
                    if (!CarpetasSinCopiar.Contains(carpeta.Name))
                    {
                        string sub = Path.Combine(destino, carpeta.Name);
                        try { Directory.CreateDirectory(sub); Copiar(carpeta, sub); } catch { }
                    }
                }
            }
        }

        public static void BorrarCopia(string rutaClon)
        {
            try
            {
                if (!string.IsNullOrEmpty(rutaClon) && Directory.Exists(rutaClon))
                {
                    Directory.Delete(rutaClon, true);
                }
            }
            catch
            {
            }
        }


        // ---------------------------------------------------------
        // ABRIRLO
        // ---------------------------------------------------------

        /// <summary>Abre el navegador actual con su perfil (o la copia de Opciones.Perfil) y esas opciones.</summary>
        public static IWebDriver Abrir(OpcionesNavegador opciones, NavegadorInstalado navegador = null)
        {
            opciones ??= new OpcionesNavegador();
            navegador ??= Actual
                ?? throw new InvalidOperationException(
                    "No hay ningún navegador instalado con el que SCCosmos pueda trabajar (Firefox, Edge, Chrome, Brave…). Instala uno y elígelo en Configuración.");

            string perfil = opciones.Perfil ?? CarpetaPerfil(navegador);
            Directory.CreateDirectory(perfil);

            try
            {
                return navegador.Familia switch
                {
                    FamiliaNavegador.Firefox => AbrirFirefox(navegador, perfil, opciones),
                    FamiliaNavegador.Edge => AbrirEdge(navegador, perfil, opciones, null),
                    _ => AbrirChromium(navegador, perfil, opciones, null)
                };
            }
            catch (WebDriverException ex) when (navegador.Familia != FamiliaNavegador.Firefox && VersionChromium(ex.Message) is string version)
            {
                // Un navegador basado en Chromium que numera sus versiones a su manera (Vivaldi, Opera):
                // el driver de la versión de Chromium que lleva dentro, que dice el error.
                return navegador.Familia == FamiliaNavegador.Edge
                    ? AbrirEdge(navegador, perfil, opciones, version)
                    : AbrirChromium(navegador, perfil, opciones, version);
            }
        }

        private static string VersionChromium(string mensaje)
        {
            Match m = Regex.Match(mensaje ?? "", @"[Cc]urrent browser version is (\d+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        private static IWebDriver AbrirFirefox(NavegadorInstalado navegador, string perfil, OpcionesNavegador opciones)
        {
            var servicio = FirefoxDriverService.CreateDefaultService();
            servicio.HideCommandPromptWindow = true;

            var o = new FirefoxOptions { BinaryLocation = navegador.Ruta };
            o.AddArgument("-profile");
            o.AddArgument(perfil);

            // Como siempre: oculto y «a pantalla completa virtual», o con ventana y aparte de otro Firefox abierto.
            if (opciones.Oculto)
            {
                o.AddArgument("-headless");
                o.AddArgument("--window-size=1920,1080");

                if (opciones.Maximizada)
                {
                    o.AddArgument("--start-maximized");
                }
            }
            else
            {
                o.AddArgument("-no-remote");
            }

            if (opciones.SinSonido)
            {
                // «--mute-audio» es de Chromium: Firefox no lo conoce y el vídeo sonaba. El suyo es el
                // volumen de todo lo que reproduce, a cero (el vídeo sigue en marcha, que hace falta).
                o.SetPreference("media.volume_scale", "0.0");
            }

            if (opciones.CarpetaDescargas != null)
            {
                o.SetPreference("browser.download.folderList", 2);
                o.SetPreference("browser.download.dir", opciones.CarpetaDescargas);
                o.SetPreference("browser.helperApps.neverAsk.saveToDisk", opciones.TiposDescarga ?? "");
            }

            if (opciones.PdfComoDescarga)
            {
                o.SetPreference("pdfjs.disabled", true);
            }

            return new FirefoxDriver(servicio, o);
        }

        // Lo común de Edge, Chrome y los basados en Chromium.
        private static void OpcionesChromium(ChromiumOptions o, NavegadorInstalado navegador, string perfil, OpcionesNavegador opciones, string version)
        {
            o.BinaryLocation = navegador.Ruta;

            if (version != null)
            {
                o.BrowserVersion = version;
            }

            o.AddArgument("--user-data-dir=" + perfil);
            o.AddArgument("--no-first-run");
            o.AddArgument("--no-default-browser-check");
            o.AddArgument("--disable-search-engine-choice-screen");

            if (opciones.Oculto)
            {
                o.AddArgument("--headless=new");
                o.AddArgument("--window-size=1920,1080");
            }
            else if (opciones.Maximizada)
            {
                o.AddArgument("--start-maximized");
            }

            if (opciones.SinSonido)
            {
                o.AddArgument("--mute-audio");
            }

            if (opciones.CarpetaDescargas != null)
            {
                o.AddUserProfilePreference("download.default_directory", opciones.CarpetaDescargas);
                o.AddUserProfilePreference("download.prompt_for_download", false);
                o.AddUserProfilePreference("download.directory_upgrade", true);
                o.AddUserProfilePreference("safebrowsing.enabled", true);
            }

            if (opciones.PdfComoDescarga)
            {
                o.AddUserProfilePreference("plugins.always_open_pdf_externally", true);
            }
        }

        private static IWebDriver AbrirEdge(NavegadorInstalado navegador, string perfil, OpcionesNavegador opciones, string version)
        {
            var servicio = EdgeDriverService.CreateDefaultService();
            servicio.HideCommandPromptWindow = true;

            var o = new EdgeOptions();
            OpcionesChromium(o, navegador, perfil, opciones, version);
            return new EdgeDriver(servicio, o);
        }

        private static IWebDriver AbrirChromium(NavegadorInstalado navegador, string perfil, OpcionesNavegador opciones, string version)
        {
            var servicio = ChromeDriverService.CreateDefaultService();
            servicio.HideCommandPromptWindow = true;

            var o = new ChromeOptions();
            OpcionesChromium(o, navegador, perfil, opciones, version);
            return new ChromeDriver(servicio, o);
        }
    }
}
