using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Text.Json;
using System.Net.NetworkInformation;
using Wpf.Ui.Controls;
using Microsoft.Data.Sqlite;

namespace SCCosmos
{
    public partial class MainWindow : FluentWindow
    {
        private DispatcherTimer _timerTareasFondo;
        private DispatcherTimer _timerAlertas;

        /// <summary>
        /// Número de alertas del último cálculo ya avisado. Sirve para no
        /// abrir el aviso al arrancar y sí hacerlo cuando aparece una alerta
        /// nueva mientras la aplicación está abierta.
        /// </summary>
        private int _alertasAvisadas = -1;

        /// <summary>
        /// Evita repetir el vaciado final de sincronización al cerrar.
        /// </summary>
        private bool _sincroFinalRealizada;

        /// <summary>
        /// Antes de cerrar se envía lo que quede pendiente (dispositivos
        /// vinculados y carpeta compartida) para no perder los últimos
        /// cambios. Si hay una actualización preparada, se aplica ahora:
        /// el actualizador espera a que la app termine, copia los archivos
        /// y la vuelve a abrir.
        /// </summary>
        private async void MainWindow_Closing(
            object sender,
            System.ComponentModel.CancelEventArgs e)
        {
            if (_sincroFinalRealizada)
            {
                return;
            }

            // Lo último escrito en un S-303 o una carta abiertos, antes de enviar los cambios.
            DocumentosAbiertos.GuardarCambios(ya: true);

            var servicio =
                SincronizacionRed.Servicio;

            bool haySincro =
                servicio is not null
                && servicio.Activo;

            bool hayActualizacion =
                ActualizacionPc.HayPreparada;

            if (!haySincro
                && !hayActualizacion)
            {
                return;
            }

            e.Cancel = true;

            _sincroFinalRealizada = true;

            // El resto, cuando WPF haya terminado de procesar este cierre
            // cancelado: llamar a Close() o a Shutdown() dentro del propio
            // evento Closing lanza InvalidOperationException (pasaba cuando
            // el vaciado terminaba al instante, sin nada que enviar).
            await Task.Yield();

            if (haySincro)
            {
                try
                {
                    await SincronizacionRed
                        .VaciarPendientesAsync(
                            TimeSpan.FromSeconds(4));
                }
                catch
                {
                }
            }

            if (hayActualizacion
                && ActualizacionPc.AplicarAhora())
            {
                Application.Current.Shutdown();

                return;
            }

            Close();
        }

        // Visita de referencia del recorrido de medición: siempre la misma, para poder comparar entre
        // sesiones. En SCCOSMOS_PERF_VISITA, «código:yyyy-MM»; sin ella, la primera congregación y este mes.
        private static (string Codigo, string Nombre, string Mes) VisitaDeMedicion()
        {
            string[] indicada = (Environment.GetEnvironmentVariable("SCCOSMOS_PERF_VISITA") ?? "").Split(':');
            var congregaciones = DatabaseHelper.ObtenerCongregaciones();
            Congregacion congregacion = congregaciones.FirstOrDefault(c => c.Codigo == indicada[0]) ?? congregaciones.FirstOrDefault();

            return (congregacion?.Codigo ?? "", congregacion?.Nombre ?? "", indicada.Length > 1 ? indicada[1] : DateTime.Today.ToString("yyyy-MM"));
        }

        /// <summary>
        /// Recorrido de medición (solo con la variable de entorno
        /// SCCOSMOS_PERF=1): abre cada página dos veces (la primera incluye
        /// la compilación JIT) y la visita de referencia, y anota lo que
        /// tarda cada una en pintarse. Con SCCOSMOS_PERF_SALIR=1 cierra la
        /// aplicación al terminar.
        /// </summary>
        private async Task RecorridoMedicionAsync()
        {
            Type[] paginas =
            {
                typeof(DocumentacionPage),
                typeof(CircuitoPage),
                typeof(CalendarioPage),
                typeof(PersonasPage),
                typeof(EscuelasPage),
                typeof(RscPage),
                typeof(AsambleasPage),
                typeof(ArchivoCircuitoPage),
                typeof(DonacionesPage),
                typeof(TareasPage),
                typeof(ActividadPage),
                typeof(DescargasPage),
                typeof(ConfiguracionPage),
                typeof(InicioPage)
            };

            // Se deja terminar el arranque (sincronización, alertas...).
            await Task.Delay(4000);

            for (int vuelta = 1; vuelta <= 2; vuelta++)
            {
                foreach (Type pagina in paginas)
                {
                    await MedirNavegacionAsync(
                        $"Nav{vuelta}.{pagina.Name}",
                        pagina,
                        2000);
                }

                (VisitasPage.CodigoPendiente, VisitasPage.NombrePendiente, VisitasPage.MesPendiente) = VisitaDeMedicion();

                await MedirNavegacionAsync(
                    $"Nav{vuelta}.VisitasPage",
                    typeof(VisitasPage),
                    5000);
            }

            if (Environment.GetEnvironmentVariable("SCCOSMOS_PERF_SALIR") == "1")
            {
                Application.Current.Shutdown();
            }
        }

        private async Task MedirNavegacionAsync(
            string nombre,
            Type pagina,
            int esperaMs)
        {
            var reloj =
                System.Diagnostics.Stopwatch.StartNew();

            MenuPrincipal.Navigate(pagina);

            // ContextIdle: la página ya está maquetada y pintada.
            await Dispatcher.InvokeAsync(
                () => { },
                DispatcherPriority.ContextIdle);

            Perf.Registrar(
                nombre,
                reloj.ElapsedMilliseconds);

            await Task.Delay(esperaMs);
        }

        private Type? _paginaConCambios;

        /// <summary>
        /// Llegaron cambios de otro dispositivo mientras se ve una página que
        /// no sabe refrescarse sola: en lugar de recargarla por sorpresa se
        /// ofrece actualizarla (aviso abajo, en el centro).
        /// </summary>
        public void MostrarAvisoCambios(
            Type tipoPagina)
        {
            _paginaConCambios = tipoPagina;
            AvisoCambios.Visibility = Visibility.Visible;
        }

        private void BtnActualizarCambios_Click(
            object sender,
            RoutedEventArgs e)
        {
            Type? tipo = _paginaConCambios;

            AvisoCambios.Visibility = Visibility.Collapsed;
            _paginaConCambios = null;

            if (tipo != null)
            {
                MenuPrincipal.Navigate(tipo);
            }
        }

        public MainWindow()
        {
            var relojArranque =
                System.Diagnostics.Stopwatch.StartNew();

            // Vigilante de bloqueos de la interfaz (solo mide).
            Perf.IniciarVigilanteUI(Dispatcher);

            InitializeComponent();

            MenuPrincipal.Navigated += (s, e) =>
            {
                Perf.Contexto = e.Page?.GetType().Name ?? "";

                // Al abrir una página sus datos ya son los últimos: el
                // aviso de cambios deja de tener sentido.
                AvisoCambios.Visibility = Visibility.Collapsed;
                _paginaConCambios = null;
            };

            if (Environment.GetEnvironmentVariable("SCCOSMOS_PERF") == "1")
            {
                ContentRendered += async (s, e) =>
                    await RecorridoMedicionAsync();
            }

            // Prueba del registro de errores (solo con SCCOSMOS_PRUEBA_ERROR=1).
            if (Environment.GetEnvironmentVariable("SCCOSMOS_PRUEBA_ERROR") == "1")
            {
                ContentRendered += (s, e) =>
                    Dispatcher.BeginInvoke(new Action(() =>
                        throw new InvalidOperationException("Prueba del registro de errores")));
            }
            DatabaseHelper.InicializarDatabase();
            DatabaseHelper.AsegurarAlertasLeidas();
            DatabaseHelper.AsegurarHorasMes();

            Perf.Registrar("Arranque.Base", relojArranque.ElapsedMilliseconds);

            // Motor de sincronización entre dispositivos.
            SincronizacionRed.Iniciar();

            Perf.Registrar("Arranque.Sync", relojArranque.ElapsedMilliseconds);

            // Formulario web del programa de la visita (solo en este equipo;
            // Tailscale Funnel lo publica).
            ProgramaWebPc.Iniciar();

            // Tailscale (si está instalado): que esté conectado; si se
            // desconecta, se vuelve a conectar solo.
            TailscalePc.Iniciar();

            // Refresco automático de la página abierta cuando llegan
            // cambios de otro dispositivo.
            SincronizacionPaginas.Iniciar(this);

            Perf.Registrar("Arranque.Ventana", relojArranque.ElapsedMilliseconds);

            this.Closed += (s, e) =>
            {
                SincronizacionRed.Detener();

                TailscalePc.Detener();

                AvisosWindows.Cerrar();
            };
            this.Closing += MainWindow_Closing;

            PopupAlertas.PlacementTarget = BtnAlertas;

            this.Loaded += (s, e) =>
            {
                if (SystemParameters.PrimaryScreenWidth < 1600)
                {
                    MenuPrincipal.IsPaneOpen = false;
                }

                this.MenuPrincipal.Navigate(typeof(InicioPage));

                // Perfil de usuario y nivel de acceso. La primera vez se pregunta con la ventana ya
                // pintada: abierta desde aquí mismo, la dejaba en blanco hasta contestar.
                AplicarPerfilAcceso();

                if (!PerfilAcceso.Configurado)
                {
                    Dispatcher.BeginInvoke(
                        new Action(() =>
                        {
                            PreguntarPerfilSiProcede();
                            AplicarPerfilAcceso();
                        }),
                        DispatcherPriority.ContextIdle);
                }

                // El pueblo de cada casa (para el tiempo), ya calculado cuando se pida.
                _ = System.Threading.Tasks.Task.Run(TiempoPc.CalcularPueblosDeLasCasas);

                // =========================================================
                // INICIAR RELOJ PARA TAREAS AUTOMÁTICAS
                // =========================================================
                _timerTareasFondo = new DispatcherTimer();
                _timerTareasFondo.Interval = TimeSpan.FromHours(1);
                _timerTareasFondo.Tick += (sender, args) =>
                {
                    RevisarDescargasMartes();
                    RevisarSincronizacionLunes();
                };
                _timerTareasFondo.Start();

                // Aviso de alertas: comprobación ligera cada minuto, para
                // que los avisos de las tareas lleguen a su hora.
                _timerAlertas = new DispatcherTimer();
                _timerAlertas.Interval = TimeSpan.FromMinutes(1);
                _timerAlertas.Tick += (sender, args) => VerificarAlertas();
                _timerAlertas.Start();

                NetworkChange.NetworkAvailabilityChanged += (senderNet, argsNet) =>
                {
                    if (argsNet.IsAvailable)
                    {
                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            RevisarDescargasMartes();
                            RevisarSincronizacionLunes();
                        });
                    }
                };

                RevisarDescargasMartes();
                RevisarSincronizacionLunes();

                // Comprobación de versión nueva (en segundo plano).
                _ = ComprobarActualizacionAlArrancarAsync();

                // Con la app abierta varios días se vuelve a mirar cada 6 horas
                // (solo el botón de arriba, sin preguntar).
                _relojActualizacion.Tick += (s2, e2) => _ = ComprobarActualizacionDeNuevoAsync();
                _relojActualizacion.Start();
            };

            this.Activated += (s, e) => VerificarAlertas();
            this.PreviewMouseWheel += MainWindow_PreviewMouseWheel;
        }

        // =========================================================
        // ACTUALIZACIÓN DE LA APP
        // =========================================================

        /// <summary>
        /// Comprueba en segundo plano si hay una versión nueva. Si la
        /// actualización automática está activada, la deja preparada y se
        /// aplicará al cerrar la app; si no, se pregunta al usuario.
        /// </summary>
        private async Task ComprobarActualizacionAlArrancarAsync()
        {
            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(15));

                var resultado =
                    await ActualizacionPc
                        .ComprobarAsync();

                if (!ActualizacionPc.HayNueva(
                        resultado))
                {
                    return;
                }

                var version =
                    resultado.Version;

                // Arriba, junto a las alertas, el botón para actualizar ya.
                MostrarBotonActualizar(version);

                if (ActualizacionPc.AutoActiva)
                {
                    // Se descarga en silencio y se aplica al cerrar (o al pulsar el botón).
                    await PrepararEnSilencioAsync(version);

                    return;
                }

                string notas =
                    (version.Notas ?? "").Trim();

                if (notas.Length > 400)
                {
                    notas =
                        notas.Substring(0, 400) + "…";
                }

                var respuesta = System.Windows.MessageBox.Show(
                    "Hay una versión nueva de SCCosmos (v"
                    + version.Numero + ").\n\n"
                    + (notas.Length == 0
                        ? ""
                        : notas + "\n\n")
                    + "¿Actualizar ahora? La aplicación se cerrará "
                    + "y se volverá a abrir ya actualizada.",
                    "Actualización disponible",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Question);

                if (respuesta != System.Windows.MessageBoxResult.Yes)
                {
                    return;
                }

                bool preparada =
                    await ActualizacionPc
                        .PrepararAsync(
                            version);

                if (preparada
                    && ActualizacionPc.AplicarAhora())
                {
                    Application.Current.Shutdown();
                }
            }
            catch
            {
            }
        }


        private readonly DispatcherTimer _relojActualizacion =
            new DispatcherTimer { Interval = TimeSpan.FromHours(6) };

        // La versión nueva que ofrece el botón de arriba, y la ya descargada.
        private SCCosmos.Sincro.VersionPublicada _versionNueva;

        private string _versionPreparada = "";


        private async Task ComprobarActualizacionDeNuevoAsync()
        {
            try
            {
                var resultado =
                    await ActualizacionPc.ComprobarAsync();

                if (!ActualizacionPc.HayNueva(resultado))
                {
                    return;
                }

                MostrarBotonActualizar(resultado.Version);

                if (ActualizacionPc.AutoActiva)
                {
                    await PrepararEnSilencioAsync(resultado.Version);
                }
            }
            catch
            {
            }
        }


        private async Task PrepararEnSilencioAsync(SCCosmos.Sincro.VersionPublicada version)
        {
            if (_versionPreparada == version.Numero
                && ActualizacionPc.HayPreparada)
            {
                return;
            }

            if (await ActualizacionPc.PrepararAsync(version))
            {
                _versionPreparada = version.Numero;
            }
        }


        private void MostrarBotonActualizar(SCCosmos.Sincro.VersionPublicada version)
        {
            _versionNueva = version;

            BtnActualizar.Content = "Actualizar a v" + version.Numero;
            BtnActualizar.ToolTip =
                "Hay una versión nueva de SCCosmos. Al pulsar se envía lo pendiente, "
                + "la app se cierra, se instala y se vuelve a abrir.";
            BtnActualizar.Visibility = Visibility.Visible;
        }


        // Descarga la versión nueva (si no lo está ya) y cierra: al cerrar se envía
        // lo pendiente de sincronizar, se copia la versión nueva y se vuelve a abrir.
        private async void BtnActualizar_Click(object sender, RoutedEventArgs e)
        {
            var version = _versionNueva;

            if (version == null)
            {
                return;
            }

            BtnActualizar.IsEnabled = false;

            try
            {
                if (!(_versionPreparada == version.Numero && ActualizacionPc.HayPreparada))
                {
                    BtnActualizar.Content = "Descargando…";

                    bool preparada =
                        await ActualizacionPc.PrepararAsync(
                            version,
                            progreso =>
                                Dispatcher.Invoke(() =>
                                    BtnActualizar.Content = "Descargando… " + progreso.ToString("P0")));

                    if (!preparada)
                    {
                        System.Windows.MessageBox.Show(
                            "No se pudo preparar la actualización.",
                            "Actualizar SCCosmos");

                        MostrarBotonActualizar(version);
                        return;
                    }

                    _versionPreparada = version.Numero;
                }

                BtnActualizar.Content = "Actualizando…";

                Close();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    "No se pudo actualizar: " + ex.Message,
                    "Actualizar SCCosmos");

                MostrarBotonActualizar(version);
            }
            finally
            {
                BtnActualizar.IsEnabled = true;
            }
        }


        // =========================================================
        // PERFIL DE USUARIO Y NIVEL DE ACCESO
        // =========================================================
        public void AplicarPerfilAcceso()
        {
            Visibility visibilidad =
                PerfilAcceso.AccesoCompleto
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            ItemCorrespondencia.Visibility = visibilidad;
            ItemCircuito.Visibility = visibilidad;
            ItemEscuelas.Visibility = visibilidad;
            ItemAsambleas.Visibility = visibilidad;
            ItemActividad.Visibility = visibilidad;
            ItemArchivo.Visibility = visibilidad;

            // La RSC la ve también la esposa (el SC la va rellenando en
            // directo y ella lo sigue desde su dispositivo).
            ItemRsc.Visibility = Visibility.Visible;

            // Descargas está oculta: solo aparece tras activarla con el
            // código especial del perfil (y luego ya se queda siempre).
            ItemDescargas.Visibility =
                PerfilAcceso.AccesoCompleto
                && PerfilAcceso.DescargasActivadas
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            // Donaciones la ven tanto el SC como su esposa.
            ItemDonaciones.Visibility = Visibility.Visible;

            // La esposa del SC no ve las notificaciones.
            BtnAlertas.Visibility = visibilidad;
        }

        private void PreguntarPerfilSiProcede()
        {
            if (PerfilAcceso.Configurado)
            {
                return;
            }

            try
            {
                var ventana = new PerfilInicialWindow();
                ventana.Owner = this;
                ventana.ShowDialog();

                // Los demás dispositivos tienen que saber de quién es este (SincroReservado).
                SincronizacionRed.Reiniciar();
            }
            catch
            {
            }
        }

        // =========================================================
        // UTILIDAD: PING PARA ASEGURAR CONEXIÓN REAL
        // =========================================================
        private async Task<bool> HayConexionReal()
        {
            try
            {
                using (var ping = new Ping())
                {
                    var reply = await ping.SendPingAsync("8.8.8.8", 2000);
                    return reply.Status == IPStatus.Success;
                }
            }
            catch { return false; }
        }

        // =========================================================
        // TAREAS AUTOMÁTICAS EN SEGUNDO PLANO
        // =========================================================

        private async void RevisarDescargasMartes()
        {
            if (DateTime.Today.DayOfWeek == DayOfWeek.Tuesday)
            {
                if (!await HayConexionReal()) return;

                string rutaAppData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");
                string rutaLocalSettings = System.IO.Path.Combine(rutaAppData, "local_settings.json");
                bool autoDescargarEnEstePC = false;

                if (System.IO.File.Exists(rutaLocalSettings))
                {
                    try
                    {
                        using (JsonDocument doc = JsonDocument.Parse(System.IO.File.ReadAllText(rutaLocalSettings)))
                        {
                            if (doc.RootElement.TryGetProperty("AutoDescargarMartes", out JsonElement prop))
                                autoDescargarEnEstePC = prop.GetBoolean();
                        }
                    }
                    catch { }
                }

                if (!autoDescargarEnEstePC) return;

                string ultimaDescarga = DatabaseHelper.ObtenerConfiguracion("UltimaDescargaMartes", "");
                string hoyString = DateTime.Today.ToString("yyyy-MM-dd");

                if (ultimaDescarga != hoyString)
                {
                    DatabaseHelper.GuardarConfiguracion("UltimaDescargaMartes", hoyString);

                    string rutaDestinoArchivos = ObtenerRutaDescargas();
                    OpcionesDescarga misOpciones = new OpcionesDescarga
                    {
                        Betel_AdoracionMatutina = true,
                        Teocraticos_DiscursosPublicos = true,
                        Teocraticos_AsambleaCircuitoSucursal = true,
                        Teocraticos_AsambleaCircuitoSuperintendente = true,
                        Teocraticos_AsambleaRegional = true,
                        JwOrg_AdoracionMatutina = true,
                        JwOrg_DiscursosBroadcasting = true,
                        JwOrg_GraduacionGalaad = true,
                        JwOrg_ReunionAnual = true
                    };

                    await Task.Run(() =>
                    {
                        string perfil = NavegadorAutomatico.CarpetaPerfil();
                        int nuevosArchivos = DescargadorStreamJW.DescargarUltimoDiscurso(perfil, rutaDestinoArchivos, misOpciones);

                        if (nuevosArchivos > 0)
                        {
                            Application.Current.Dispatcher.Invoke(() =>
                            {
                                DatabaseHelper.GuardarConfiguracion("AlertaNuevasDescargas", nuevosArchivos.ToString());
                                VerificarAlertas();
                            });
                        }
                    });
                }
            }
        }

        private string ObtenerRutaDescargas()
        {
            string ruta = "";
            try
            {
                string rutaAppData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");
                string rutaArchivo = System.IO.Path.Combine(rutaAppData, "local_settings.json");

                if (File.Exists(rutaArchivo))
                {
                    string json = File.ReadAllText(rutaArchivo);
                    var localSettings = JsonSerializer.Deserialize<ConfiguracionLocalSettings>(json);

                    if (localSettings != null && !string.IsNullOrWhiteSpace(localSettings.RutaDescargas))
                    {
                        ruta = localSettings.RutaDescargas;
                    }
                }
            }
            catch { }

            if (string.IsNullOrWhiteSpace(ruta) || !Directory.Exists(ruta))
            {
                ruta = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DescargasStream");
                if (!Directory.Exists(ruta)) Directory.CreateDirectory(ruta);
            }

            return ruta;
        }

        private async void RevisarSincronizacionLunes()
        {
            if (DateTime.Today.DayOfWeek == DayOfWeek.Monday)
            {
                if (!await HayConexionReal()) return;

                string rutaAppData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");
                string rutaLocalSettings = System.IO.Path.Combine(rutaAppData, "local_settings.json");
                bool autoSincronizarEnEstePC = false;

                if (System.IO.File.Exists(rutaLocalSettings))
                {
                    try
                    {
                        using (JsonDocument doc = JsonDocument.Parse(System.IO.File.ReadAllText(rutaLocalSettings)))
                        {
                            if (doc.RootElement.TryGetProperty("AutoSincronizarLunes", out JsonElement prop))
                                autoSincronizarEnEstePC = prop.GetBoolean();
                        }
                    }
                    catch { }
                }

                if (!autoSincronizarEnEstePC) return;

                string ultimaSincronizacion = DatabaseHelper.ObtenerConfiguracion("UltimaSincronizacionLunes", "");
                string hoyString = DateTime.Today.ToString("yyyy-MM-dd");

                if (ultimaSincronizacion != hoyString)
                {
                    DatabaseHelper.GuardarConfiguracion("UltimaSincronizacionLunes", hoyString);

                    await Task.Run(() =>
                    {
                        string perfil = NavegadorAutomatico.CarpetaPerfil();

                        var personasExtraidas = SincronizadorJWHub.SincronizarGlobal(perfil, modoSilencioso: true);

                        if (personasExtraidas != null && personasExtraidas.Count > 0)
                        {
                            var listaCongresBD = DatabaseHelper.ObtenerCongregaciones();
                            var personasParaBD = personasExtraidas.Select(pe =>
                            {
                                string congreHub = pe.Congregacion ?? "";
                                string codigoDetectado = "";
                                string nombreLimpiado = congreHub;

                                int start = congreHub.LastIndexOf('(');
                                int end = congreHub.LastIndexOf(')');
                                if (start >= 0 && end > start)
                                {
                                    codigoDetectado = congreHub.Substring(start + 1, end - start - 1).Trim();
                                    nombreLimpiado = congreHub.Substring(0, start).Trim();
                                }

                                var congreMatch = listaCongresBD.FirstOrDefault(c =>
                                    (!string.IsNullOrEmpty(codigoDetectado) && c.Codigo == codigoDetectado) ||
                                    (c.Nombre != null && c.Nombre.Equals(nombreLimpiado, StringComparison.OrdinalIgnoreCase)) ||
                                    (c.Nombre != null && congreHub.Contains(c.Nombre)));

                                if (congreMatch != null)
                                {
                                    codigoDetectado = congreMatch.Codigo;
                                    nombreLimpiado = congreMatch.Nombre;
                                }

                                return new Persona
                                {
                                    Nombre = pe.NombreCompleto,
                                    NombreJWHub = pe.NombreCompleto,
                                    NombreComun = pe.NombreComun,
                                    Sexo = "",
                                    Esperanza = pe.Esperanza,
                                    FechaNacimiento = pe.FechaNacimiento,
                                    FechaBautismo = pe.FechaBautismo,
                                    FechaInicioPrec = pe.FechaInicioPrec,
                                    FechaUltimaEscuela = pe.FechaUltimaEscuela,
                                    Solicitudes = pe.Solicitudes,
                                    Nombramiento = pe.Nombramiento,
                                    Servicio = pe.Servicio,
                                    Privilegios = pe.Privilegios,
                                    Designaciones = pe.Designaciones,
                                    CongregacionNombre = nombreLimpiado,
                                    CongregacionCodigo = codigoDetectado,
                                    Telefono = pe.Telefono,
                                    Email = pe.Email,
                                    EmailJW = pe.EmailJW,
                                    Direccion = pe.Direccion,
                                    Foto = pe.Foto
                                };
                            }).ToList();

                            // Las designaciones van directas a cada ficha (no se revisan), por su nombre de JW Hub.
                            DatabaseHelper.GuardarDesignacionesJwHub(personasExtraidas.Select(pe => new Persona
                            {
                                NombreJWHub = !string.IsNullOrWhiteSpace(pe.NombreJWHub) ? pe.NombreJWHub : pe.NombreCompleto,
                                Designaciones = pe.Designaciones
                            }));

                            if (HayCambiosEnSincronizacion(personasParaBD))
                            {
                                string tempFile = System.IO.Path.Combine(rutaAppData, "HubSync_Pendiente.json");
                                System.IO.File.WriteAllText(tempFile, JsonSerializer.Serialize(personasParaBD));

                                Application.Current.Dispatcher.Invoke(() =>
                                {
                                    VerificarAlertas();
                                });
                            }
                        }
                    });
                }
            }
        }

        private bool HayCambiosEnSincronizacion(List<Persona> extraidas)
        {
            var db = DatabaseHelper.ObtenerPersonas().Where(p => string.IsNullOrEmpty(p.FechaEliminacion)).ToList();

            var nombresExtraidos = extraidas.Select(e => e.NombreJWHub).ToHashSet();
            if (db.Any(p => !string.IsNullOrEmpty(p.NombreJWHub) && !nombresExtraidos.Contains(p.NombreJWHub))) return true;

            foreach (var ext in extraidas)
            {
                var match = db.FirstOrDefault(p => p.NombreJWHub == ext.NombreJWHub || p.Nombre == ext.Nombre);

                if (match == null) return true;

                if (match.CongregacionCodigo != ext.CongregacionCodigo) return true;
                if (match.Nombramiento != ext.Nombramiento) return true;
                if (match.Servicio != ext.Servicio) return true;
                if (match.Privilegios != ext.Privilegios) return true;
            }

            return false;
        }

        // =========================================================
        // EL SOLUCIONADOR GLOBAL DE SCROLL DE WPF.UI
        // =========================================================
        private void MainWindow_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            DependencyObject obj = e.OriginalSource as DependencyObject;
            ScrollViewer scrollViewerDestino = null;

            while (obj != null)
            {
                if (obj is System.Windows.Controls.ComboBox cb && cb.IsDropDownOpen) return;
                if (obj is System.Windows.Controls.TextBox txt && txt.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled && txt.ExtentHeight > txt.ViewportHeight) return;

                if (obj is ScrollViewer sv)
                {
                    if (sv.ExtentHeight > sv.ViewportHeight)
                    {
                        scrollViewerDestino = sv;
                        break;
                    }
                }

                if (obj is Visual || obj is System.Windows.Media.Media3D.Visual3D)
                    obj = VisualTreeHelper.GetParent(obj);
                else
                    obj = LogicalTreeHelper.GetParent(obj);
            }

            if (scrollViewerDestino != null)
            {
                scrollViewerDestino.ScrollToVerticalOffset(scrollViewerDestino.VerticalOffset - e.Delta);
                e.Handled = true;
            }
        }

        // =========================================================
        // LÓGICA DE ALERTAS INTELIGENTES
        // =========================================================

        public class AlertaItem
        {
            public string Titulo { get; set; }
            public string Descripcion { get; set; }
            public string Identidad { get; set; } = "";
            public string ColorBorde { get; set; }
            public int Dias { get; set; }
            public string TipoAlerta { get; set; }
        }

        private List<AlertaItem> _alertasActuales = new List<AlertaItem>();
        private int _cantidadAlertasVistas = 0;

        private void BtnAlertas_Click(object sender, RoutedEventArgs e)
        {
            PopupAlertas.IsOpen = true;
            ApagarCampana();
        }

        private void BtnAlertas_MouseEnter(object sender, MouseEventArgs e)
        {
            PopupAlertas.IsOpen = true;
            ApagarCampana();
        }

        private void ApagarCampana()
        {
            BtnAlertas.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#AAAAAA"));
            _cantidadAlertasVistas = _alertasActuales.Count;

            if (DatabaseHelper.ObtenerConfiguracion("AlertaNuevasDescargas", "0") != "0")
            {
                DatabaseHelper.GuardarConfiguracion("AlertaNuevasDescargas", "0");
                VerificarAlertas(soloSilencioso: true);
            }
        }

        // =========================================================
        // ACCIONES AL HACER CLIC EN UNA NOTIFICACIÓN DE LA CAMPANA
        // =========================================================
        private void AlertaItem_Click(object sender, MouseButtonEventArgs e)
        {
            var border = sender as Border;
            if (border == null) return;

            string tipoAlerta = border.Tag?.ToString() ?? "";

            if (tipoAlerta == "SincronizacionJWHub")
            {
                string rutaAppData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");
                string tempFile = System.IO.Path.Combine(rutaAppData, "HubSync_Pendiente.json");

                if (System.IO.File.Exists(tempFile))
                {
                    try
                    {
                        string json = System.IO.File.ReadAllText(tempFile);
                        var personasPendientes = JsonSerializer.Deserialize<List<Persona>>(json);

                        PopupAlertas.IsOpen = false;

                        var ventana = new SyncHubWindow(personasPendientes);
                        ventana.Owner = this;
                        ventana.ShowDialog();
                        System.IO.File.Delete(tempFile);
                        VerificarAlertas();
                    }
                    catch { }
                }
            }
            else if (tipoAlerta == "S303Pendiente")
            {
                PopupAlertas.IsOpen = false;
                MenuPrincipal.Navigate(typeof(VisitasPage));
            }
            // NUEVA ACCIÓN: Navegar a la Ruta si pinchas en la alerta del Rep. Betel
            else if (tipoAlerta == "RepBetel")
            {
                PopupAlertas.IsOpen = false;
                MenuPrincipal.Navigate(typeof(CalendarioPage));
            }
            else if (tipoAlerta == "Tarea")
            {
                PopupAlertas.IsOpen = false;
                MenuPrincipal.Navigate(typeof(TareasPage));
            }
            else if (tipoAlerta == "Tailscale")
            {
                PopupAlertas.IsOpen = false;
                TailscalePc.AbrirAplicacion();
            }
        }

        private void VerificarAlertas(bool soloSilencioso = false)
        {
            // La esposa del SC no ve ni recibe notificaciones de ningún
            // tipo.
            if (!PerfilAcceso.AccesoCompleto)
            {
                _alertasActuales.Clear();
                PopupAlertas.IsOpen = false;
                return;
            }

            _alertasActuales.Clear();
            DateTime hoy = DateTime.Today;

            string rutaAppData = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");

            // 1. Alerta por sincronización de JW Hub (Lunes)
            if (System.IO.File.Exists(System.IO.Path.Combine(rutaAppData, "HubSync_Pendiente.json")))
            {
                _alertasActuales.Add(new AlertaItem
                {
                    Titulo = "Revisión de JW Hub",
                    Descripcion = "Haz clic aquí para revisar las altas, bajas y modificaciones detectadas por la sincronización automática.",
                    ColorBorde = "#9C27B0", // Morado
                    Dias = -2,
                    Identidad = "JWHub",
                    TipoAlerta = "SincronizacionJWHub"
                });
            }

            // 2. Alerta por Descargas (Martes)
            string nuevasDescargas = DatabaseHelper.ObtenerConfiguracion("AlertaNuevasDescargas", "0");
            if (nuevasDescargas != "0")
            {
                _alertasActuales.Add(new AlertaItem
                {
                    Titulo = "¡Nuevas descargas listas!",
                    Descripcion = $"El sistema ha descargado {nuevasDescargas} audios nuevos automáticamente.",
                    ColorBorde = "#107C10", // Verde vibrante
                    Dias = -1,
                    Identidad = "Descargas",
                    TipoAlerta = "DescargaJW"
                });
            }

            // 2a. Tailscale: lo que no se arregla solo (si solo estaba desconectado, ya se ha reconectado).
            if (TailscalePc.Problema.Length > 0)
            {
                _alertasActuales.Add(new AlertaItem
                {
                    Titulo = "Tailscale no está conectado",
                    Descripcion = TailscalePc.Problema + " Haz clic aquí para abrirlo.",
                    ColorBorde = "#E3A008", // Ámbar
                    Dias = -3,
                    Identidad = "Tailscale",
                    TipoAlerta = "Tailscale"
                });
            }

            // 2b. Tareas y eventos con el aviso vencido y sin completar.
            try
            {
                DateTime ahoraTareas = DateTime.Now;

                foreach (Tarea tarea in DatabaseHelper.ObtenerTareas())
                {
                    if (tarea.Completada || tarea.AvisoMinutos < 0)
                    {
                        continue;
                    }

                    DateTime? cita = TareasAviso.OcurrenciaAvisoVencida(tarea, ahoraTareas);

                    if (cita == null)
                    {
                        continue;
                    }

                    string cuandoTarea = cita.Value.Date == hoy
                        ? $"Hoy {cita.Value:HH:mm}"
                        : cita.Value.Date == hoy.AddDays(1)
                            ? $"Mañana {cita.Value:HH:mm}"
                            : cita.Value.ToString("dd MMM HH:mm");

                    _alertasActuales.Add(new AlertaItem
                    {
                        Titulo = "⏰ " + (string.IsNullOrWhiteSpace(tarea.Titulo) ? "Tarea" : tarea.Titulo),
                        Descripcion = cuandoTarea + (string.IsNullOrWhiteSpace(tarea.Descripcion) ? "" : " · " + tarea.Descripcion),
                        ColorBorde = "#E8A33D",
                        Dias = 0,
                        Identidad = $"Tarea|{tarea.Id}|{cita.Value:yyyyMMdd}",
                        TipoAlerta = "Tarea"
                    });
                }
            }
            catch
            {
            }

            string connectionString = $"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True";

            try
            {
                using (var connection = new SqliteConnection(connectionString))
                {
                    connection.Open();
                    var cmd = connection.CreateCommand();

                    // Qué alertas están activas y con qué plazo (página Avisos del móvil;
                    // se sincroniza). Sin nada guardado, los de siempre.
                    var ajustes =
                        SCCosmos.Sincro.AjustesAvisos.Leer(
                            clave => DatabaseHelper.ObtenerConfiguracion(clave, ""));

                    // CORRECCIÓN: Añadidas TipoAsamblea y RepBetelMensajeEnviado a la consulta SQL
                    cmd.CommandText = "SELECT FechaMartes, Actividad, Congregacion, SeccionAsamblea, S302Enviado, DocEnviada, RecordatorioEnviado, Tipo, Id, TipoAsamblea, RepBetelMensajeEnviado FROM Semanas WHERE date(FechaMartes) >= date('now', '-14 days')";

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            DateTime fechaMartes = reader.GetDateTime(0);
                            string actividad = reader.IsDBNull(1) ? "" : reader.GetString(1);
                            string congregacion = reader.IsDBNull(2) ? "" : reader.GetString(2);
                            string seccion = reader.IsDBNull(3) ? "" : reader.GetString(3);

                            bool s302 = !reader.IsDBNull(4) && reader.GetInt32(4) == 1;
                            bool doc = !reader.IsDBNull(5) && reader.GetInt32(5) == 1;
                            bool rec = !reader.IsDBNull(6) && reader.GetInt32(6) == 1;

                            string tipoActividad = reader.IsDBNull(7) ? "" : reader.GetString(7);
                            string idSemana = reader.GetInt32(8).ToString();

                            // NUEVOS CAMPOS LEÍDOS
                            string tipoAsamblea = reader.IsDBNull(9) ? "" : reader.GetString(9);
                            bool repBetelEnviado = !reader.IsDBNull(10) && reader.GetInt32(10) == 1;

                            int diasFaltantes = (fechaMartes - hoy).Days;
                            string nombreCon = string.IsNullOrEmpty(congregacion) ? "una congregación sin asignar" : congregacion;

                            // Comprobamos si las alertas futuras siguen en pie (solo si es fecha futura)
                            if (diasFaltantes >= 0)
                            {
                                if (actividad == "Visita")
                                {
                                    string codigoAlerta =
                                        DatabaseHelper.ObtenerCodigoCongregacion(
                                            congregacion);

                                    string mesAlerta =
                                        fechaMartes.ToString("yyyy-MM");

                                    if (ajustes.AlertaActiva("S302") && !s302 && diasFaltantes <= ajustes.DiasAlerta("S302"))
                                    {
                                        _alertasActuales.Add(new AlertaItem
                                        {
                                            Titulo = "S-302 pendiente",
                                            Descripcion = $"Quedan {diasFaltantes} días para la visita a {nombreCon}.",
                                            ColorBorde = "#FFA500", // Naranja
                                            Dias = diasFaltantes,
                                            Identidad = $"S302|{codigoAlerta}|{mesAlerta}",
                                            TipoAlerta = "S302"
                                        });
                                    }

                                    if (ajustes.AlertaActiva("Documentacion") && !doc && diasFaltantes <= ajustes.DiasAlerta("Documentacion"))
                                    {
                                        _alertasActuales.Add(new AlertaItem
                                        {
                                            Titulo = "Documentación de visita",
                                            Descripcion = $"Quedan {diasFaltantes} días para la visita a {nombreCon}.",
                                            ColorBorde = "#D13438", // Rojo
                                            Dias = diasFaltantes,
                                            Identidad = $"Documentacion|{codigoAlerta}|{mesAlerta}",
                                            TipoAlerta = "Documentacion"
                                        });
                                    }
                                }
                                else if (actividad == "Asamblea de circuito")
                                {
                                    // Alerta genérica del recordatorio a la sección
                                    if (ajustes.AlertaActiva("Recordatorio") && !rec && diasFaltantes <= ajustes.DiasAlerta("Recordatorio"))
                                    {
                                        _alertasActuales.Add(new AlertaItem
                                        {
                                            Titulo = "Recordatorio de asamblea",
                                            Descripcion = $"Quedan {diasFaltantes} días para la asamblea de la Sección {seccion}.",
                                            ColorBorde = "#0078D4", // Azul
                                            Dias = diasFaltantes,
                                            Identidad = $"Recordatorio|{seccion}|{fechaMartes:yyyy-MM-dd}",
                                            TipoAlerta = "Recordatorio"
                                        });
                                    }

                                    // NUEVA ALERTA: Mensaje al representante de Betel
                                    // 30 días = aproximadamente 1 mes
                                    if (ajustes.AlertaActiva("RepBetel") && tipoAsamblea == "AC-BR" && !repBetelEnviado && diasFaltantes <= ajustes.DiasAlerta("RepBetel"))
                                    {
                                        _alertasActuales.Add(new AlertaItem
                                        {
                                            Titulo = "Mensaje a Rep. de Betel",
                                            Descripcion = $"Quedan {diasFaltantes} días para la asamblea AC-BR (Sec. {seccion}). Aún no has enviado el email al representante.",
                                            ColorBorde = "#8A2BE2", // Púrpura elegante
                                            Dias = diasFaltantes,
                                            Identidad = $"RepBetel|{seccion}|{fechaMartes:yyyy-MM-dd}",
                                            TipoAlerta = "RepBetel"
                                        });
                                    }
                                }
                            }

                            // El S-303 ya no es alerta: lo recuerda el aviso del domingo
                            // de la página Avisos del móvil.
                        }
                    }
                }
            }
            catch { }

            // Ocultar las alertas marcadas como leídas.
            var leidas = CargarAlertasLeidas();

            _alertasActuales = _alertasActuales
                .Where(a => !leidas.Contains(FirmaAlerta(a)))
                .ToList();

            if (_alertasActuales.Count > 0)
            {
                if (!soloSilencioso && _alertasActuales.Count > _cantidadAlertasVistas)
                {
                    BtnAlertas.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FFD700")); // Dorado

                    // Notificación automática: si han aparecido alertas
                    // nuevas desde el último cálculo, el aviso se muestra
                    // solo (también con la comprobación de cada 15 minutos).
                    if (_alertasAvisadas >= 0
                        && _alertasActuales.Count > _alertasAvisadas
                        && IsActive
                        && !PopupAlertas.IsOpen)
                    {
                        PopupAlertas.IsOpen = true;
                        ApagarCampana();
                    }
                }

                if (!soloSilencioso)
                {
                    _alertasAvisadas = _alertasActuales.Count;
                }

                ListaAlertas.ItemsSource = _alertasActuales.OrderBy(a => a.Dias).ToList();
                ListaAlertas.Visibility = Visibility.Visible;
                TituloPopup.Visibility = Visibility.Visible;
                TxtSinAlertas.Visibility = Visibility.Collapsed;
                BtnMarcarAlertasLeidas.Visibility = Visibility.Visible;
            }
            else
            {
                BtnAlertas.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#AAAAAA")); // Campana normal
                _cantidadAlertasVistas = 0;

                ListaAlertas.ItemsSource = null;
                ListaAlertas.Visibility = Visibility.Collapsed;
                TituloPopup.Visibility = Visibility.Collapsed;
                TxtSinAlertas.Visibility = Visibility.Visible;
                BtnMarcarAlertasLeidas.Visibility = Visibility.Collapsed;
            }

            // Notificaciones del sistema (globos), como en Android:
            // avisos de tareas a su hora y alertas nuevas.
            AvisosWindows.Procesar(
                _alertasActuales
                    .Where(a => !string.Equals(
                        a.TipoAlerta,
                        "Tarea",
                        StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.Titulo)
                    .ToList());
        }

        // =========================================================
        // ALERTAS LEÍDAS (por equipo)
        // =========================================================

        private static string RutaAlertasLeidas =>
            System.IO.Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "SCCosmos",
                "alertas_leidas.json");

        private static string FirmaAlerta(AlertaItem a) =>
            !string.IsNullOrWhiteSpace(a.Identidad)
                ? a.Identidad
                : (a.Titulo ?? "") + "|" + (a.Descripcion ?? "");

        private static HashSet<string> CargarAlertasLeidas()
        {
            var firmas =
                new HashSet<string>(
                    StringComparer.Ordinal);

            try
            {
                foreach (string firma
                         in DatabaseHelper.ObtenerAlertasLeidas())
                {
                    firmas.Add(firma);
                }
            }
            catch
            {
            }

            // Migración única: las leídas que estuvieran solo en el
            // JSON local pasan a la base (y así se sincronizan).
            try
            {
                string ruta = RutaAlertasLeidas;

                if (System.IO.File.Exists(ruta))
                {
                    var lineas =
                        System.IO.File.ReadAllLines(ruta);

                    var nuevas =
                        lineas
                            .Where(x => !string.IsNullOrWhiteSpace(x))
                            .Where(x => !firmas.Contains(x))
                            .ToList();

                    if (nuevas.Count > 0)
                    {
                        DatabaseHelper.GuardarAlertasLeidas(nuevas);
                    }

                    foreach (string firma in lineas)
                    {
                        if (!string.IsNullOrWhiteSpace(firma))
                        {
                            firmas.Add(firma);
                        }
                    }

                    System.IO.File.Delete(ruta);
                }
            }
            catch
            {
            }

            return firmas;
        }

        private static void GuardarAlertasLeidas(HashSet<string> firmas)
        {
            try
            {
                DatabaseHelper.GuardarAlertasLeidas(
                    firmas);
            }
            catch
            {
            }
        }

        private void BtnMarcarAlertasLeidas_Click(
            object sender,
            RoutedEventArgs e)
        {
            var firmas = CargarAlertasLeidas();

            foreach (var alerta in _alertasActuales)
            {
                firmas.Add(FirmaAlerta(alerta));
            }

            GuardarAlertasLeidas(firmas);

            _cantidadAlertasVistas = 0;

            VerificarAlertas();

            PopupAlertas.IsOpen = false;
        }

        /// <summary>
        /// Marca como leída una sola alerta (desde su botón ✓). El popup
        /// se queda abierto para poder marcar varias seguidas.
        /// </summary>
        private void BtnAlertaLeida_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if ((sender as System.Windows.FrameworkElement)
                        ?.DataContext is not AlertaItem alerta)
                {
                    return;
                }

                var firmas =
                    CargarAlertasLeidas();

                firmas.Add(
                    FirmaAlerta(alerta));

                GuardarAlertasLeidas(firmas);

                _cantidadAlertasVistas = 0;

                VerificarAlertas();
            }
            catch
            {
            }
        }


        private void MenuSplitter_DragDelta(object sender, DragDeltaEventArgs e)
        {
            double nuevoAncho = MenuPrincipal.OpenPaneLength + e.HorizontalChange;

            if (nuevoAncho >= 150 && nuevoAncho <= 500)
            {
                MenuPrincipal.OpenPaneLength = nuevoAncho;
            }
        }
    }
}