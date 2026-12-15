using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OpenQA.Selenium;
using OpenQA.Selenium.Firefox;

namespace SCCosmos
{
    // Clase para guardar las preferencias locales en el AppData (no en la BBDD)
    public class ConfiguracionLocalSettings
    {
        public bool AutoDescargarMartes { get; set; } = false;
        public bool AutoSincronizarLunes { get; set; } = false;
        public string RutaDescargas { get; set; } = "";
    }

    public partial class ConfiguracionPage : Page
    {
        private string _rutaAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos");
        private string _rutaArchivoLocalSettings;

        public ConfiguracionPage()
        {
            InitializeComponent();

            _rutaArchivoLocalSettings = Path.Combine(_rutaAppData, "local_settings.json");

            HookAutoguardado();

            // Versión y actualizaciones.
            TxtVersionInstalada.Text =
                "Versión instalada: "
                + ActualizacionPc.VersionInstalada;

            ToggleActualizarAuto.IsChecked =
                ActualizacionPc.AutoActiva;

            ToggleActualizarAuto.Checked += (s, e) =>
                ActualizacionPc.AutoActiva = true;

            ToggleActualizarAuto.Unchecked += (s, e) =>
                ActualizacionPc.AutoActiva = false;

            this.Loaded += ConfiguracionPage_Loaded;
            this.Unloaded += ConfiguracionPage_Unloaded;

            // La esposa del SC no ve el JW Hub ni los datos del
            // superintendente y del circuito: solo su propio nombre.
            if (!PerfilAcceso.AccesoCompleto)
            {
                CardJwHub.Visibility = Visibility.Collapsed;
                CardArchivoCircuito.Visibility = Visibility.Collapsed;

                // La sincronización entre dispositivos la puede ajustar
                // también la esposa (su equipo necesita sus direcciones,
                // clave y dispositivos).

                LblNumCircuito.Visibility = Visibility.Collapsed;
                TxtNumCircuito.Visibility = Visibility.Collapsed;
                LblNombreSC.Visibility = Visibility.Collapsed;
                TxtNombre.Visibility = Visibility.Collapsed;
                LblApellidoSC.Visibility = Visibility.Collapsed;
                TxtApellido.Visibility = Visibility.Collapsed;
            }
        }

        private async void ConfiguracionPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Dejar que la página se pinte antes de cargar los datos.
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            CargarNavegadores();
            ComprobarEstadoVinculacion();
            CargarConfiguracion();
            CargarPerfilUsuario();
            CargarSincronizacion();
        }

        // =========================================================================
        // VERSIÓN Y ACTUALIZACIONES
        // =========================================================================

        private async void BtnBuscarActualizacion_Click(
            object sender,
            RoutedEventArgs e)
        {
            BtnBuscarActualizacion.IsEnabled = false;
            TxtEstadoActualizacion.Text = "Buscando…";

            try
            {
                var resultado =
                    await ActualizacionPc.ComprobarAsync();

                if (!resultado.Correcto)
                {
                    TxtEstadoActualizacion.Text =
                        "No se pudo comprobar: "
                        + resultado.Error;

                    return;
                }

                if (resultado.Version == null)
                {
                    TxtEstadoActualizacion.Text =
                        "Todavía no hay ninguna versión publicada.";

                    return;
                }

                if (!ActualizacionPc.HayNueva(resultado))
                {
                    TxtEstadoActualizacion.Text =
                        "Estás al día (v"
                        + ActualizacionPc.VersionInstalada
                        + ").";

                    return;
                }

                var version =
                    resultado.Version;

                var respuesta = MessageBox.Show(
                    "Hay una versión nueva de SCCosmos (v"
                    + version.Numero + ").\n\n"
                    + RecortarNotas(version.Notas)
                    + "\n¿Actualizar ahora? La aplicación se cerrará "
                    + "y se volverá a abrir ya actualizada.",
                    "Actualización disponible",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (respuesta != MessageBoxResult.Yes)
                {
                    TxtEstadoActualizacion.Text =
                        "Actualización aplazada (v"
                        + version.Numero + ").";

                    return;
                }

                TxtEstadoActualizacion.Text =
                    "Descargando la versión nueva…";

                bool preparada =
                    await ActualizacionPc.PrepararAsync(
                        version,
                        progreso =>
                            Dispatcher.Invoke(() =>
                                TxtEstadoActualizacion.Text =
                                    "Descargando la versión nueva… "
                                    + progreso.ToString("P0")));

                if (!preparada)
                {
                    TxtEstadoActualizacion.Text =
                        "No se pudo preparar la actualización.";

                    return;
                }

                TxtEstadoActualizacion.Text =
                    "Aplicando la actualización…";

                if (ActualizacionPc.AplicarAhora())
                {
                    Application.Current.Shutdown();
                }
                else
                {
                    TxtEstadoActualizacion.Text =
                        "No se pudo aplicar la actualización.";
                }
            }
            catch (Exception ex)
            {
                TxtEstadoActualizacion.Text =
                    "No se pudo comprobar: " + ex.Message;
            }
            finally
            {
                BtnBuscarActualizacion.IsEnabled = true;
            }
        }


        private static string RecortarNotas(
            string notas)
        {
            string texto =
                (notas ?? "").Trim();

            if (texto.Length > 400)
            {
                texto =
                    texto.Substring(0, 400) + "…";
            }

            return texto.Length == 0
                ? ""
                : texto + "\n\n";
        }

        // =========================================================================
        // PERFIL DE USUARIO
        // =========================================================================

        private void CargarPerfilUsuario()
        {
            var datos = PerfilAcceso.Cargar();

            CmbPerfilUsuario.SelectedIndex =
                string.Equals(
                    datos.Rol,
                    PerfilAcceso.PerfilEsposa,
                    StringComparison.OrdinalIgnoreCase)
                    ? 1
                    : 0;

            TxtCodigoPerfil.Password =
                datos.CodigoOk
                    ? PerfilAcceso.MarcadorCodigo
                    : "";

            ActualizarPanelCodigoPerfil();
            ActualizarEstadoPerfil();
        }

        /// <summary>
        /// El código de acceso es solo para el superintendente: el campo se
        /// oculta mientras el perfil seleccionado no sea «Hombre».
        /// </summary>
        private void ActualizarPanelCodigoPerfil()
        {
            // Al cargar el XAML, el ComboBox puede disparar SelectionChanged
            // antes de que existan los demás controles de la página.
            if (PanelCodigoPerfil == null
                || TxtCodigoPerfil == null)
            {
                return;
            }

            string rol =
                (CmbPerfilUsuario.SelectedItem as ComboBoxItem)
                    ?.Content?.ToString()
                ?? PerfilAcceso.PerfilHombre;

            bool esHombre =
                string.Equals(
                    rol,
                    PerfilAcceso.PerfilHombre,
                    StringComparison.OrdinalIgnoreCase);

            PanelCodigoPerfil.Visibility =
                esHombre
                    ? Visibility.Visible
                    : Visibility.Collapsed;

            if (!esHombre)
            {
                TxtCodigoPerfil.Password = "";
            }
        }

        private void CmbPerfilUsuario_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            ActualizarPanelCodigoPerfil();
        }

        private void ActualizarEstadoPerfil()
        {
            if (TxtEstadoPerfil == null)
            {
                return;
            }

            bool completo =
                PerfilAcceso.AccesoCompleto;

            TxtEstadoPerfil.Text =
                completo
                    ? "Acceso completo a todas las funciones."
                    : "Acceso limitado: Inicio, Calendario, Personas y Configuración.";

            TxtEstadoPerfil.Foreground =
                new System.Windows.Media.SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString(
                        completo ? "#4CAF50" : "#EAC18B"));
        }

        private void BtnGuardarPerfil_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                string rol =
                    (CmbPerfilUsuario.SelectedItem as ComboBoxItem)
                        ?.Content?.ToString()
                    ?? PerfilAcceso.PerfilHombre;

                PerfilAcceso.EstablecerRol(rol);

                if (PerfilAcceso.EsHombre)
                {
                    string escrito =
                        (TxtCodigoPerfil.Password ?? "")
                            .Trim();

                    // El marcador significa "ya validado": no se vuelve
                    // a comprobar (el código real ya no se muestra).
                    if (!string.Equals(
                            escrito,
                            PerfilAcceso.MarcadorCodigo,
                            StringComparison.Ordinal))
                    {
                        PerfilAcceso.ValidarCodigo(
                            escrito);
                    }
                }

                ActualizarEstadoPerfil();

                (Window.GetWindow(this) as MainWindow)
                    ?.AplicarPerfilAcceso();

                bool codigoEspecial =
                    PerfilAcceso.CodigoEsDescargas(
                        TxtCodigoPerfil.Password);

                MessageBox.Show(
                    PerfilAcceso.AccesoCompleto
                        ? codigoEspecial
                            ? "Guardado. Acceso completo a todas las funciones y página de Descargas activada para siempre."
                            : "Guardado. Acceso completo a todas las funciones."
                        : "Guardado. Acceso limitado a Inicio, Calendario, Personas y Configuración.",
                    "Perfil de usuario",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo guardar el perfil: " + ex.Message,
                    "Perfil de usuario",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // Los datos que se guardan solos y se sincronizan: solo los que se cambian a mano.
        private readonly SCCosmos.Sincro.CamposConfiguracion _campos =
            new(clave => DatabaseHelper.ObtenerConfiguracion(clave, ""), DatabaseHelper.GuardarConfiguracion);

        private void CargarConfiguracion()
        {
            _autoguardando = true;

            // 1. CARGAR DATOS GLOBALES (BBDD)
            TxtNombre.Text = _campos.Leer("NombreSC");
            TxtApellido.Text = _campos.Leer("ApellidoSC");
            TxtNombreEsposa.Text = _campos.Leer("NombreEsposaSC");
            TxtApellidoEsposa.Text = _campos.Leer("ApellidoEsposaSC");
            FechaNacimientoEsposa.SelectedDate =
                SCCosmos.Sincro.RequisitoHoras.LeerNacimiento(
                    _campos.Leer(SCCosmos.Sincro.RequisitoHoras.ClaveNacimientoEsposa));
            ComboMedioDiaLibre.ItemsSource ??= SCCosmos.Sincro.ProgramaWeb.OpcionesMedioDiaLibre;
            ComboMedioDiaLibre.SelectedItem = ProgramaWebPc.MedioDiaLibre();
            PintarDiasComida(ProgramaWebPc.DiasComida());
            PintarMaximosFacetas();
            PintarPermisoTareas();
            PintarServidorFormulario(ProgramaWebPc.ServidorElegido());
            TxtClaveGoogle.Password = ProgramaWebPc.ClaveGoogle();
            TxtClaveTomTom.Password = ProgramaWebPc.ClaveTomTom();
            PintarEstadoGoogle();
            TxtNumCircuito.Text = _campos.Leer("NumeroCircuito");
            TxtRutaArchivoCircuito.Text = _campos.Leer("RutaArchivoCircuito");

            // 2. CARGAR DATOS LOCALES (Este PC)

            if (File.Exists(_rutaArchivoLocalSettings))
            {
                try
                {
                    string json = File.ReadAllText(_rutaArchivoLocalSettings);
                    var localSettings = JsonSerializer.Deserialize<ConfiguracionLocalSettings>(json);

                    ToggleDescargas.IsChecked = localSettings.AutoDescargarMartes;
                    ToggleSincronizacion.IsChecked = localSettings.AutoSincronizarLunes;
                    TxtRutaDescargas.Text = localSettings.RutaDescargas;
                }
                catch { }
            }

            if (string.IsNullOrEmpty(TxtRutaDescargas.Text))
            {
                TxtRutaDescargas.Text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DescargasStream");
            }

            _autoguardando = false;
        }

        /// <summary>
        /// Guarda toda la configuración (sin botones: se llama sola).
        /// </summary>
        private void GuardarTodo()
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                // 1. GUARDAR DATOS GLOBALES (solo los que se han cambiado a mano)
                _campos.Guardar("NombreSC", TxtNombre.Text);
                _campos.Guardar("ApellidoSC", TxtApellido.Text);
                _campos.Guardar("NombreEsposaSC", TxtNombreEsposa.Text);
                _campos.Guardar("ApellidoEsposaSC", TxtApellidoEsposa.Text);
                _campos.Guardar(
                    SCCosmos.Sincro.RequisitoHoras.ClaveNacimientoEsposa,
                    SCCosmos.Sincro.RequisitoHoras.EscribirNacimiento(FechaNacimientoEsposa.SelectedDate));
                _campos.Guardar("NumeroCircuito", TxtNumCircuito.Text);
                _campos.Guardar("RutaArchivoCircuito", TxtRutaArchivoCircuito.Text);

                // 2. GUARDAR DATOS LOCALES
                if (!Directory.Exists(_rutaAppData)) Directory.CreateDirectory(_rutaAppData);

                var localSettings = new ConfiguracionLocalSettings
                {
                    AutoDescargarMartes = ToggleDescargas.IsChecked ?? false,
                    AutoSincronizarLunes = ToggleSincronizacion.IsChecked ?? false,
                    RutaDescargas = TxtRutaDescargas.Text.Trim()
                };
                File.WriteAllText(_rutaArchivoLocalSettings, JsonSerializer.Serialize(localSettings));
            }
            catch
            {
            }
        }


        // =========================================================================
        // AUTOGUARDADO (SIN BOTONES)
        // =========================================================================

        private bool _autoguardando;

        private void Autoguardar()
        {
            try
            {
                GuardarTodo();
            }
            catch
            {
            }
        }


        private void HookAutoguardado()
        {
            foreach (System.Windows.Controls.TextBox campo in
                     new System.Windows.Controls.TextBox[]
                     {
                         TxtNombre,
                         TxtApellido,
                         TxtNombreEsposa,
                         TxtApellidoEsposa,
                         TxtNumCircuito,
                         TxtRutaArchivoCircuito,
                         TxtRutaDescargas
                     })
            {
                campo.LostFocus += (s, e) => Autoguardar();
            }

            FechaNacimientoEsposa.SelectedDateChanged += (s, e) => Autoguardar();

            // El medio día libre solo se guarda al elegirlo: sin elegir vale el
            // de por defecto y no viaja nada que pise el del otro dispositivo.
            ComboMedioDiaLibre.SelectionChanged += (s, e) =>
            {
                if (!_autoguardando && ComboMedioDiaLibre.SelectedItem is string medioDia)
                {
                    DatabaseHelper.GuardarConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveMedioDiaLibre, medioDia);
                }
            };

            ToggleDescargas.Checked += (s, e) => Autoguardar();
            ToggleDescargas.Unchecked += (s, e) => Autoguardar();
            ToggleSincronizacion.Checked += (s, e) => Autoguardar();
            ToggleSincronizacion.Unchecked += (s, e) => Autoguardar();

            TxtNombreSincro.LostFocus += (s, e) => GuardarNombreSincro();
            TxtDireccionesSincro.LostFocus += (s, e) => GuardarDireccionesSincro();
            TxtClaveSincro.LostFocus += (s, e) => GuardarClaveSincro();
            ToggleSincroActivo.Checked += (s, e) => AplicarSincroAutomatico();
            ToggleSincroActivo.Unchecked += (s, e) => AplicarSincroAutomatico();
        }

        // =========================================================================
        // DÍAS QUE COMÉIS CON LA CONGREGACIÓN (☑ activado, ☐ no)
        // Solo se guarda al pulsar un día: sin tocarlos valen todos y no viaja
        // nada que pise lo del otro dispositivo.
        // =========================================================================

        private readonly System.Collections.Generic.HashSet<string> _diasComida = new();

        private void PintarDiasComida(System.Collections.Generic.IEnumerable<string> activos)
        {
            _diasComida.Clear();
            _diasComida.UnionWith(activos);

            if (PanelDiasComida.Children.Count == 0)
            {
                foreach (string dia in SCCosmos.Sincro.ProgramaWeb.DiasComidaPosibles)
                {
                    var boton = new Wpf.Ui.Controls.Button
                    {
                        Tag = dia,
                        Width = 125,
                        Margin = new System.Windows.Thickness(0, 0, 8, 0),
                        Cursor = System.Windows.Input.Cursors.Hand
                    };

                    boton.Click += BtnDiaComida_Click;
                    PanelDiasComida.Children.Add(boton);
                }
            }

            foreach (Wpf.Ui.Controls.Button boton in PanelDiasComida.Children)
            {
                bool activo = _diasComida.Contains((string)boton.Tag);

                boton.Content = (activo ? "☑ " : "☐ ") + boton.Tag;
                boton.Appearance = activo
                    ? Wpf.Ui.Controls.ControlAppearance.Primary
                    : Wpf.Ui.Controls.ControlAppearance.Secondary;
            }
        }

        private void BtnDiaComida_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Wpf.Ui.Controls.Button { Tag: string dia })
            {
                return;
            }

            if (!_diasComida.Remove(dia))
            {
                _diasComida.Add(dia);
            }

            var activos = new System.Collections.Generic.List<string>(_diasComida);

            PintarDiasComida(activos);

            DatabaseHelper.GuardarConfiguracion(
                SCCosmos.Sincro.ProgramaWeb.ClaveDiasComida,
                SCCosmos.Sincro.ProgramaWeb.TextoDiasComida(activos));
        }

        // =========================================================================
        // MÁXIMO DE SALIDAS CON CADA ACTIVIDAD (Territorio, Curso bíblico…): en el
        // formulario de los ancianos. Solo se guarda al elegir, como los días.
        // =========================================================================

        private void PintarMaximosFacetas()
        {
            if (PanelMaximosFacetas.Children.Count == 0)
            {
                foreach (string faceta in SCCosmos.Sincro.ProgramaWeb.Facetas)
                {
                    var combo = new System.Windows.Controls.ComboBox { Tag = faceta, Width = 150 };
                    combo.Items.Add("Sin límite");

                    for (int n = 1; n <= SCCosmos.Sincro.ProgramaWeb.MaxSalidasFaceta; n++)
                    {
                        combo.Items.Add(n == 1 ? "1 salida" : $"{n} salidas");
                    }

                    combo.SelectionChanged += ComboMaximoFaceta_SelectionChanged;

                    var celda = new StackPanel { Margin = new System.Windows.Thickness(0, 0, 12, 0) };
                    celda.Children.Add(new TextBlock { Text = faceta, FontSize = 12, Margin = new System.Windows.Thickness(0, 0, 0, 4) });
                    celda.Children.Add(combo);
                    PanelMaximosFacetas.Children.Add(celda);
                }
            }

            foreach (StackPanel celda in PanelMaximosFacetas.Children)
            {
                var combo = (System.Windows.Controls.ComboBox)celda.Children[1];
                combo.SelectedIndex = SCCosmos.Sincro.ProgramaWeb.MaximoFaceta(
                    DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveMaximoFaceta((string)combo.Tag), ""));
            }
        }

        private void ComboMaximoFaceta_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_autoguardando && sender is System.Windows.Controls.ComboBox { Tag: string faceta, SelectedIndex: >= 0 } combo)
            {
                // «0»: sin límite.
                DatabaseHelper.GuardarConfiguracion(
                    SCCosmos.Sincro.ProgramaWeb.ClaveMaximoFaceta(faceta),
                    combo.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        // =========================================================================
        // TAREAS: si el cónyuge puede ver mis tareas no compartidas. Se guarda al
        // pulsar y se sincroniza, para que su app sepa si puede enseñarlas; lo
        // suyo lo decide en su móvil.
        // =========================================================================

        private void PintarPermisoTareas()
        {
            bool permite =
                SCCosmos.Sincro.TareasConyuge.Permite(
                    DatabaseHelper.ObtenerConfiguracion(
                        SCCosmos.Sincro.TareasConyuge.ClavePermiso(DatabaseHelper.UsuarioTareas()),
                        ""));

            string nombre = DatabaseHelper.NombreConyugeTareas();

            BtnPermitirTareas.Content = (permite ? "☑ " : "☐ ") + "Permitir que " + nombre + " vea mis tareas";
            BtnPermitirTareas.Appearance = permite
                ? Wpf.Ui.Controls.ControlAppearance.Primary
                : Wpf.Ui.Controls.ControlAppearance.Secondary;

            TxtPermitirTareas.Text = permite
                ? "Puede ver todas tus tareas desde su app."
                : "Solo ve las compartidas.";
        }

        private void BtnPermitirTareas_Click(object sender, RoutedEventArgs e)
        {
            string clave = SCCosmos.Sincro.TareasConyuge.ClavePermiso(DatabaseHelper.UsuarioTareas());

            bool permite = SCCosmos.Sincro.TareasConyuge.Permite(DatabaseHelper.ObtenerConfiguracion(clave, ""));

            DatabaseHelper.GuardarConfiguracion(clave, SCCosmos.Sincro.TareasConyuge.ValorPermiso(!permite));

            PintarPermisoTareas();
        }

        // =========================================================================
        // SERVIDOR DEL FORMULARIO DE LOS ANCIANOS
        // Se guarda solo al pulsar «Guardar» o «Usar este PC»: cambia los enlaces
        // de todos los dispositivos, así que no se guarda al salir del campo.
        // =========================================================================

        private void PintarServidorFormulario(string elegido)
        {
            TxtServidorFormulario.Text = elegido;

            if (elegido.Length == 0)
            {
                string ultimo = SCCosmos.Sincro.ProgramaWeb.NormalizarDireccion(
                    DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDireccion, ""));

                TxtEstadoServidor.Text =
                    "Sin elegir: cada PC pone su dirección de Tailscale al crear un enlace"
                    + (ultimo.Length > 0 ? $" (ahora, {ultimo})." : ".")
                    + " Elige uno para que los enlaces, se creen donde se creen, vayan siempre a él.";
                return;
            }

            string texto =
                "Los enlaces, se creen en este PC o en el móvil, llevan a esta dirección."
                + " Ese equipo tiene que tener SCCosmos abierto y estar publicado en Internet (por ejemplo, con Tailscale Funnel).";

            TxtEstadoServidor.Text = texto;

            // Si es este PC se dice, sin esperar a Tailscale (arranca un proceso).
            System.Threading.Tasks.Task.Run(ProgramaWebPc.DireccionTailscale).ContinueWith(
                propia =>
                {
                    if (propia.Result == elegido && TxtEstadoServidor.Text == texto)
                    {
                        TxtEstadoServidor.Text = texto + " Es este PC.";
                    }
                },
                System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void BtnServidorEstePc_Click(object sender, RoutedEventArgs e)
        {
            string propia = ProgramaWebPc.DireccionTailscale();

            if (propia.Length == 0)
            {
                MessageBox.Show(
                    "No se encuentra Tailscale en este PC (o no está conectado).\n\n"
                    + "Escribe la dirección con la que lo publicas en Internet (por ejemplo, la de Cloudflare Tunnel o tu dominio) y pulsa «Guardar».",
                    "Servidor del formulario", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            CambiarServidor(propia);
        }

        // Guarda el servidor y, si cambia la dirección de los enlaces, avisa de los que ya se enviaron.
        private void CambiarServidor(string direccion)
        {
            string antes = DireccionEnlacesActual();

            PintarServidorFormulario(ProgramaWebPc.ElegirServidor(direccion));

            // Si ahora es este PC, lo que los ancianos ya habían subido al anterior.
            _ = System.Threading.Tasks.Task.Run(ProgramaWebPc.TraerArchivosDelServidorAnteriorAsync);

            string ahora = DireccionEnlacesActual();

            if (antes.Length > 0 && ahora.Length > 0 && !string.Equals(antes, ahora, StringComparison.OrdinalIgnoreCase))
            {
                AvisarEnlacesActivos(antes, ahora);
            }
        }

        private static string DireccionEnlacesActual() =>
            SCCosmos.Sincro.ProgramaWeb.DireccionEnlaces(clave => DatabaseHelper.ObtenerConfiguracion(clave, ""));

        // Los enlaces enviados llevan la dirección anterior: ese equipo los manda al
        // servidor nuevo mientras tenga SCCosmos abierto. Por si se va a apagar,
        // se ofrecen los enlaces nuevos para reenviarlos.
        private static void AvisarEnlacesActivos(string antes, string ahora)
        {
            var activos = ProgramaWebPc.EnlacesActivos();

            if (activos.Count == 0)
            {
                return;
            }

            var nombres = DatabaseHelper.ObtenerCongregaciones()
                .GroupBy(c => c.Codigo ?? "")
                .ToDictionary(g => g.Key, g => g.First().Nombre ?? g.Key);

            var es = System.Globalization.CultureInfo.GetCultureInfo("es-ES");

            string Visita(string congregacion, string mes)
            {
                string nombre = nombres.TryGetValue(congregacion, out string? n) && !string.IsNullOrWhiteSpace(n) ? n.Trim() : congregacion;

                return DateTime.TryParseExact(mes + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                           System.Globalization.DateTimeStyles.None, out DateTime primero)
                    ? $"{nombre} ({primero.ToString("MMMM 'de' yyyy", es)})"
                    : $"{nombre} ({mes})";
            }

            string lista = string.Join("\n", activos.Select(a => "• " + Visita(a.Congregacion, a.Mes)));

            string mensaje =
                (activos.Count == 1 ? "Hay 1 enlace del formulario que todavía vale:" : $"Hay {activos.Count} enlaces del formulario que todavía valen:")
                + "\n\n" + lista + "\n\n"
                + $"Los que ya enviaste llevan a {antes}. Seguirán funcionando mientras ese equipo tenga SCCosmos abierto: "
                + $"los manda solos a {ahora}. Si ese equipo se va a apagar, envía a los ancianos los enlaces nuevos.\n\n"
                + "La contraseña de cada uno es la misma, pero se la pedirá otra vez.\n\n"
                + "¿Copiar los enlaces nuevos, con su contraseña, al portapapeles?";

            if (MessageBox.Show(mensaje, "Servidor del formulario", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                Clipboard.SetText(string.Join(
                    Environment.NewLine + Environment.NewLine,
                    activos.Select(a => Visita(a.Congregacion, a.Mes) + Environment.NewLine
                        + SCCosmos.Sincro.ProgramaWebCambios.EnlaceTexto(a.Enlace, ProgramaWebPc.Contrasena(a.Congregacion, a.Mes)))));
                MessageBox.Show("Enlaces copiados en el portapapeles");
            }
            catch (Exception ex)
            {
                RegistroErrores.AnotarSilencioso(ex, "ProgramaWeb.CopiarEnlaces");
            }
        }

        private void BtnGuardarServidor_Click(object sender, RoutedEventArgs e)
        {
            string escrito = TxtServidorFormulario.Text.Trim();

            if (escrito.Length > 0 && SCCosmos.Sincro.ProgramaWeb.NormalizarDireccion(escrito).Length == 0)
            {
                MessageBox.Show(
                    "Escribe solo la dirección del servidor, sin rutas. Por ejemplo: https://mi-pc.tailxxxx.ts.net",
                    "Servidor del formulario", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            CambiarServidor(escrito);
        }

        // =========================================================================
        // BUSCADOR DE DIRECCIONES DEL FORMULARIO (ProgramaWebPc, LugaresGoogle,
        // LugaresTomTom): Google Maps si hay su clave; si no, TomTom; si no,
        // OpenStreetMap. Cada clave se prueba antes de guardarla.
        // =========================================================================

        private void PintarEstadoGoogle()
        {
            TxtEstadoGoogle.Text = ProgramaWebPc.Buscador() switch
            {
                "google" =>
                    "El formulario busca las direcciones en Google Maps, a través del PC servidor (las claves no salen en la página). "
                    + $"Como mucho {ProgramaWebPc.MaxSugerenciasGoogleDia} búsquedas y {ProgramaWebPc.MaxLugaresGoogleDia} direcciones elegidas al día, muy por debajo de lo gratuito; "
                    + "si se llega o falla, sigue con TomTom (si tiene clave) y si no con OpenStreetMap.",
                "tomtom" =>
                    "El formulario busca las direcciones con TomTom, a través del PC servidor (la clave no sale en la página). "
                    + $"Como mucho {ProgramaWebPc.MaxSugerenciasTomTomDia} búsquedas al día de las 2.500 gratuitas (el móvil usa otras para los tiempos de viaje); "
                    + "si se llega o falla, sigue con OpenStreetMap. Con clave de Google Maps, se usaría Google.",
                _ =>
                    "Sin clave: el formulario busca las direcciones con OpenStreetMap. Con la clave de TomTom (gratis, sin tarjeta; la misma de los tiempos de viaje del móvil) "
                    + "o la de Google Maps (Places API (New)), son más precisas."
            };
        }

        private async void BtnGuardarClaveTomTom_Click(object sender, RoutedEventArgs e)
        {
            string clave = TxtClaveTomTom.Password.Trim();

            if (clave.Length == 0)
            {
                DatabaseHelper.GuardarConfiguracion(SCCosmos.Sincro.LugaresTomTom.ClaveApi, "");
                PintarEstadoGoogle();
                return;
            }

            TxtEstadoGoogle.Text = "Probando la clave con TomTom…";

            int? sugerencias = await ProgramaWebPc.ProbarClaveTomTomAsync(clave);

            if (sugerencias is null)
            {
                TxtEstadoGoogle.Text = "✗ TomTom no acepta la clave y no se ha guardado. Comprueba que esté bien copiada.";
                return;
            }

            // La misma clave que usa el móvil para los tiempos de viaje: le llega por sincronización.
            DatabaseHelper.GuardarConfiguracion(SCCosmos.Sincro.LugaresTomTom.ClaveApi, clave);
            PintarEstadoGoogle();
            TxtEstadoGoogle.Text = $"✓ TomTom funciona ({sugerencias} sugerencias para «Calle Mayor»). " + TxtEstadoGoogle.Text;
        }

        private async void BtnGuardarClaveGoogle_Click(object sender, RoutedEventArgs e)
        {
            string clave = TxtClaveGoogle.Password.Trim();

            if (clave.Length == 0)
            {
                DatabaseHelper.GuardarConfiguracion(SCCosmos.Sincro.LugaresGoogle.ClaveApi, "");
                PintarEstadoGoogle();
                return;
            }

            TxtEstadoGoogle.Text = "Probando la clave con Google…";

            int? sugerencias = await ProgramaWebPc.ProbarClaveGoogleAsync(clave);

            if (sugerencias is null)
            {
                TxtEstadoGoogle.Text =
                    "✗ Google no acepta la clave y no se ha guardado. Comprueba que esté bien copiada y que en tu proyecto de Google Cloud "
                    + "esté activada «Places API (New)».";
                return;
            }

            DatabaseHelper.GuardarConfiguracion(SCCosmos.Sincro.LugaresGoogle.ClaveApi, clave);
            PintarEstadoGoogle();
            TxtEstadoGoogle.Text = $"✓ Google Maps funciona ({sugerencias} sugerencias para «Calle Mayor»). " + TxtEstadoGoogle.Text;
        }

        // =========================================================================
        // SINCRONIZACIÓN ENTRE DISPOSITIVOS
        // =========================================================================

        private System.Windows.Threading.DispatcherTimer? _timerSincro;

        private void CargarSincronizacion()
        {
            try
            {
                var config = SincronizacionRed.Config;

                if (config is null)
                {
                    return;
                }

                _autoguardando = true;

                ToggleSincroActivo.IsChecked = config.Activo;
                TxtNombreSincro.Text = config.NombreDispositivo;
                TxtClaveSincro.Text = config.Clave;
                TxtDireccionesSincro.Text = string.Join(
                    Environment.NewLine,
                    config.Direcciones);

                _autoguardando = false;

                if (_timerSincro is null)
                {
                    _timerSincro = new System.Windows.Threading.DispatcherTimer();
                    _timerSincro.Interval = TimeSpan.FromSeconds(2);
                    _timerSincro.Tick += (s, e) => RefrescarEstadoSincro();
                }

                _timerSincro.Start();

                RefrescarEstadoSincro();
            }
            catch
            {
            }
        }

        private void ConfiguracionPage_Unloaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _timerSincro?.Stop();
            }
            catch
            {
            }
        }

        private void RefrescarEstadoSincro()
        {
            try
            {
                var servicio = SincronizacionRed.Servicio;

                if (servicio is null)
                {
                    LblEstadoSincro.Text = "Sincronización no iniciada.";
                    ListaDispositivosSincro.ItemsSource = null;
                    return;
                }

                var partes = new List<string>();

                if (!string.IsNullOrWhiteSpace(servicio.UltimoEstado))
                {
                    partes.Add(servicio.UltimoEstado);
                }

                if (servicio.UltimaActividad is not null)
                {
                    partes.Add("Última actividad: " + servicio.UltimaActividad.Value.ToString("HH:mm:ss"));
                }

                partes.Add($"Enviados: {servicio.CambiosEnviados} · Recibidos: {servicio.CambiosRecibidos}");

                LblEstadoSincro.Text = string.Join("  ·  ", partes);

                ListaDispositivosSincro.ItemsSource =
                    SincronizacionRed.ObtenerDispositivosVista();
            }
            catch
            {
            }
        }

        private void BtnCopiarClaveSincro_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(TxtClaveSincro.Text ?? "");
                LblEstadoSincro.Text = "Clave copiada al portapapeles.";
            }
            catch
            {
            }
        }

        /// <summary>
        /// Aplica los ajustes de sincronización (sin botón: se llama sola
        /// al cambiar el interruptor o el nombre).
        /// </summary>
        private void AplicarSincroAutomatico()
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                var config = SincronizacionRed.Config;

                if (config is null)
                {
                    return;
                }

                bool activoAntes = config.Activo;

                config.Activo = ToggleSincroActivo.IsChecked == true;
                config.NombreDispositivo = TxtNombreSincro.Text?.Trim() ?? "";

                // Primero se guarda y después se reinicia, para que el
                // motor arranque ya con los valores nuevos.
                SincronizacionRed.Guardar();
                SincronizacionRed.Reiniciar();

                if (activoAntes != config.Activo)
                {
                    DatabaseHelper.AnotarActividad(
                        "Configuración",
                        config.Activo
                            ? "Activó la sincronización entre dispositivos"
                            : "Desactivó la sincronización entre dispositivos");
                }

                RefrescarEstadoSincro();
            }
            catch
            {
            }
        }


        /// <summary>
        /// Guarda las direcciones manuales (Tailscale, IP:puerto...) que se
        /// usan cuando la red local no basta.
        /// </summary>
        private void GuardarDireccionesSincro()
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                var config = SincronizacionRed.Config;

                if (config is null)
                {
                    return;
                }

                var direcciones = (TxtDireccionesSincro.Text ?? "")
                    .Split(
                        new[] { '\r', '\n', ',', ';' },
                        StringSplitOptions.RemoveEmptyEntries)
                    .Select(x => x.Trim())
                    .Where(x => x.Length > 0)
                    .ToList();

                bool iguales =
                    direcciones.Count == config.Direcciones.Count
                    && !direcciones
                        .Where((d, i) => !string.Equals(
                            d,
                            config.Direcciones[i],
                            StringComparison.OrdinalIgnoreCase))
                        .Any();

                if (!iguales)
                {
                    config.Direcciones = direcciones;
                    SincronizacionRed.Guardar();
                    SincronizacionRed.Reiniciar();
                }
            }
            catch
            {
            }
        }


        /// <summary>
        /// Guarda solo el nombre del dispositivo de sincronización.
        /// </summary>
        private void GuardarNombreSincro()
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                var config = SincronizacionRed.Config;

                if (config is null)
                {
                    return;
                }

                string nombre = TxtNombreSincro.Text?.Trim() ?? "";

                if (!string.Equals(
                        config.NombreDispositivo,
                        nombre,
                        StringComparison.Ordinal))
                {
                    config.NombreDispositivo = nombre;
                    SincronizacionRed.Guardar();
                }
            }
            catch
            {
            }
        }


        /// <summary>
        /// Guarda la clave de sincronización (igual en todos los
        /// dispositivos) y reinicia el motor para aplicarla.
        /// </summary>
        private void GuardarClaveSincro()
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                var config = SincronizacionRed.Config;

                if (config is null)
                {
                    return;
                }

                string clave =
                    TxtClaveSincro.Text?.Trim() ?? "";

                if (clave.Length == 0
                    || string.Equals(
                        config.Clave,
                        clave,
                        StringComparison.Ordinal))
                {
                    // Si se queda vacía se restaura la que estaba.
                    TxtClaveSincro.Text =
                        config.Clave;

                    return;
                }

                config.Clave = clave;

                SincronizacionRed.Guardar();
                SincronizacionRed.Reiniciar();

                DatabaseHelper.AnotarActividad(
                    "Configuración",
                    "Cambió la clave de sincronización entre dispositivos");

                RefrescarEstadoSincro();
            }
            catch
            {
            }
        }


        /// <summary>
        /// Desmarca o marca un dispositivo para no sincronizar con él.
        /// </summary>
        private void ChkDispositivo_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_autoguardando)
                {
                    return;
                }

                if (sender is CheckBox chk
                    && chk.Tag is string id
                    && id.Length > 0)
                {
                    SincronizacionRed.EstablecerHabilitado(
                        id,
                        (chk.DataContext as DispositivoSyncPc)?.Nombre ?? "",
                        chk.IsChecked == true);
                }
            }
            catch
            {
            }
        }

        // =========================================================================
        // MÉTODOS DE EXAMINAR CARPETAS
        // =========================================================================

        private void BtnRutaArchivoCircuito_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Selecciona la carpeta raíz del Archivo del Circuito",
                InitialDirectory = string.IsNullOrEmpty(TxtRutaArchivoCircuito.Text) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : TxtRutaArchivoCircuito.Text
            };
            if (dialog.ShowDialog() == true)
            {
                TxtRutaArchivoCircuito.Text = dialog.FolderName;
                GuardarTodo();
            }
        }

        private void BtnRutaDescargas_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Selecciona la carpeta para los discursos descargados",
                InitialDirectory = string.IsNullOrEmpty(TxtRutaDescargas.Text) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : TxtRutaDescargas.Text
            };
            if (dialog.ShowDialog() == true)
            {
                TxtRutaDescargas.Text = dialog.FolderName;
                GuardarTodo();
            }
        }

        // =========================================================================
        // MÉTODOS DE VINCULACIÓN JW HUB
        // =========================================================================

        // Mientras se rellena la lista, elegir no guarda nada.
        private bool _cargandoNavegadores;

        // Los navegadores instalados (NavegadorAutomatico): «Automático» y cada uno. El Tag, su ruta
        // («»: automático).
        private void CargarNavegadores()
        {
            _cargandoNavegadores = true;
            CmbNavegador.Items.Clear();

            NavegadorInstalado automatico = NavegadorAutomatico.Automatico;
            CmbNavegador.Items.Add(new ComboBoxItem
            {
                Content = automatico == null ? "Automático (no hay ningún navegador)" : $"Automático ({automatico.Nombre})",
                Tag = ""
            });

            string elegido = DatabaseHelper.ObtenerConfiguracion(NavegadorAutomatico.ClaveConfiguracion, "");
            CmbNavegador.SelectedIndex = 0;

            foreach (NavegadorInstalado navegador in NavegadorAutomatico.Instalados())
            {
                var item = new ComboBoxItem { Content = navegador.Nombre, Tag = navegador.Ruta, ToolTip = navegador.Ruta };
                CmbNavegador.Items.Add(item);

                if (string.Equals(navegador.Ruta, elegido, StringComparison.OrdinalIgnoreCase))
                {
                    CmbNavegador.SelectedItem = item;
                }
            }

            _cargandoNavegadores = false;
        }

        private void CmbNavegador_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_cargandoNavegadores || CmbNavegador.SelectedItem is not ComboBoxItem item)
            {
                return;
            }

            NavegadorAutomatico.Elegir(item.Tag as string);
            ComprobarEstadoVinculacion();
        }

        private void ComprobarEstadoVinculacion()
        {
            NavegadorInstalado navegador = NavegadorAutomatico.Actual;
            string nombre = navegador?.Nombre ?? "el navegador";

            if (navegador == null)
            {
                TxtTituloJW.Text = "Cuenta de JW (No vinculada)";
                TxtTituloJW.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#809C80"));
                IconoEstado.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#809C80"));
                TxtDescripcion.Text = "No hay ningún navegador instalado con el que SCCosmos pueda trabajar (Firefox, Edge, Chrome, Brave…). Instala uno para sincronizar con JW Hub, enviar correos y descargar discursos.";
                BtnVincularCorreo.Content = "Vincular";
                BtnVincularCorreo.IsEnabled = false;
                return;
            }

            BtnVincularCorreo.IsEnabled = true;

            if (NavegadorAutomatico.Vinculado(navegador))
            {
                TxtTituloJW.Text = "Cuenta de JW (Vinculada)";
                TxtTituloJW.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));
                IconoEstado.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4CAF50"));

                TxtDescripcion.Text = $"Tu perfil exclusivo de {nombre} ya está creado y se ha guardado tu sesión.";
                BtnVincularCorreo.Content = "Actualizar sesión";
            }
            else
            {
                TxtTituloJW.Text = "Cuenta de JW (No vinculada)";
                TxtTituloJW.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#809C80"));
                IconoEstado.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#809C80"));
                TxtDescripcion.Text = $"Crea un perfil dedicado de {nombre} para interactuar con las funciones de JW Hub (sincronizar publicadores, descargar discursos...).";
                BtnVincularCorreo.Content = "Vincular";
            }
        }

        private void BtnVincularCorreo_Click(object sender, RoutedEventArgs e)
        {
            string nombre = NavegadorAutomatico.Actual?.Nombre ?? "el navegador";

            try
            {
                MessageBox.Show(
                    $"Se va a abrir una ventana de {nombre} limpia.\n\n" +
                    "PASOS A SEGUIR:\n" +
                    "1. Inicia sesión en tu correo jwpub.org o tu cuenta de jw.org.\n" +
                    "2. Marca la casilla 'Mantener la sesión iniciada'.\n" +
                    $"3. Cuando veas que la sesión se ha iniciado, cierra {nombre} manualmente.\n\n" +
                    "Esto solo lo tendrás que hacer una vez.",
                    "Configuración de perfil",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                // El navegador elegido (NavegadorAutomatico), con su perfil y con ventana.
                IWebDriver driver = NavegadorAutomatico.Abrir(new OpcionesNavegador());
                driver.Navigate().GoToUrl("https://hub.jw.org/");

                ComprobarEstadoVinculacion();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error al configurar el perfil de {nombre}: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}