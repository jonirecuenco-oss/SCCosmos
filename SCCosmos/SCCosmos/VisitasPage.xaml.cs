using iText.Forms;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Annot;
using OpenQA.Selenium;
using OpenQA.Selenium.Firefox;
using OpenQA.Selenium.Support.UI;
using SCCosmos.Sincro;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SCCosmos
{
    public partial class VisitasPage : Page
    {
        private string _congreCodigo;
        private string _congreNombre;
        private int _totalPublicadoresActivos = 0;

        public static string CodigoPendiente = "";
        public static string NombrePendiente = "";
        public static string MesPendiente = "";

        private bool _cargandoDatos = false;
        // Territorios se carga de forma independiente de Ministerio y del resto
        // de módulos. Usar la bandera global aquí hacía que no se cargase al abrir
        // la página si Ministerio seguía procesando datos en segundo plano.
        private bool _cargandoTerritorios = false;

        private List<FilaVisitaPublisher> _filasVisitasGlobal = new List<FilaVisitaPublisher>();
        private string _busquedaMinisterio = "";

        // La búsqueda espera a que se deje de escribir (como en Personas).
        private DispatcherTimer _timerBusquedaMinisterio;

        // Personas sin actividad informada en los últimos 6 meses (por su
        // id raíz). Se excluyen de los contadores y de las estadísticas.
        private HashSet<int> _idsInactivos = new HashSet<int>();

        /// <summary>Grupo de predicación con su número de personas.</summary>
        public sealed class GrupoVisitaUI
        {
            public string Nombre { get; set; } = "";
            public int Cantidad { get; set; }

            // Bloque final con los publicadores inactivos.
            public bool EsInactivos { get; set; }

            public override string ToString() =>
                Cantidad > 0 ? $"{Nombre} ({Cantidad})" : Nombre;
        }
        private List<FilaTablaTerritorio> _territoriosGlobal = new List<FilaTablaTerritorio>();
        private int _paginaActual = 1;
        private const int _itemsPorPagina = 20;

        // Filtro de las tarjetas-resumen de Territorios. Solo puede haber
        // uno activo a la vez. Al desactivarlo recuperamos la página anterior.
        private string _filtroTerritoriosActivo = "";
        private int _paginaAntesFiltroTerritorios = 1;

        // Variables de estado independientes para cada módulo
        private DateTime _mesMinisterio;
        private DateTime _mesPrograma;
        private DateTime _mesNotas;
        private DateTime _mesTerritorios;
        private DateTime _mesContabilidad;
        private DateTime _mesReuniones;
        private DateTime _mesS303;

        private bool _mapaCargado = false;
        private string _htmlMapaCache = "";

        // Carta generada para esta congregación/mes y selección de aprobaciones.
        // Se abre una COPIA editable: nunca se modifica la plantilla de Correspondencia.
        private string _cartaNombramientosEditable;
        private string _firmaCartaNombramientos;

        public List<CategoriaNotas> MisNotasAgrupadas { get; set; }

        public VisitasPage()
        {
            InitializeComponent();
            AplicarPerfilAccesoVisita();

            _timerBusquedaMinisterio = new DispatcherTimer();
            _timerBusquedaMinisterio.Interval = TimeSpan.FromMilliseconds(400);
            _timerBusquedaMinisterio.Tick += TimerBusquedaMinisterio_Tick;

            this.Loaded += Page_Loaded;

            // Lo anotado sin haber salido del cuadro, al irse de la página.
            this.Unloaded += (_, _) => GuardarAnotaciones();

            // Lo que envían los ancianos desde el formulario web, al momento.
            this.Loaded += (_, _) => ProgramaWebPc.EnvioRecibido += AlRecibirProgramaWeb;
            this.Unloaded += (_, _) => ProgramaWebPc.EnvioRecibido -= AlRecibirProgramaWeb;
            this.Loaded += (_, _) => ProgramaWebPc.ArchivosRecibidos += AlRecibirArchivosWeb;
            this.Unloaded += (_, _) => ProgramaWebPc.ArchivosRecibidos -= AlRecibirArchivosWeb;
            this.Loaded += (_, _) => ProgramaWebPc.ProgramaPasado += AlPasarProgramaWeb;
            this.Unloaded += (_, _) => ProgramaWebPc.ProgramaPasado -= AlPasarProgramaWeb;
        }

        private async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(CodigoPendiente)) return;

            if (PanelCargando != null) PanelCargando.Visibility = Visibility.Visible;
            await Task.Delay(50);

            _congreCodigo = CodigoPendiente;
            _congreNombre = NombrePendiente;
            TxtTitulo.Text = _congreNombre;

            PasarAgendasAntiguas();
            CargarVisita();
            AjustarVisibilidadColumnas(this.ActualWidth);

            if (PanelCargando != null) PanelCargando.Visibility = Visibility.Collapsed;
        }

        // Todo lo de la visita de MesPendiente.
        private void CargarVisita()
        {
            _visitas = DatabaseHelper.ObtenerVisitasGuardadas().GetValueOrDefault((_congreNombre ?? "").Trim()) ?? new();
            _visita = _visitas.FirstOrDefault(v => v.Mes == MesPendiente);
            _enviarOtraVez = false;

            // Otra visita, otras personas en el mapa.
            _mapaCargado = false;

            BotonesVisitas.ItemsSource = VisitasGuardadas.Botones(_visitas, MesPendiente, DateTime.Today);
            PintarPestanas();
            InicializarMeses();
            CargarS303yS2();
            CargarAnotaciones(_mesMinisterio);
        }

        // --- LAS VISITAS DE LA CONGREGACIÓN ---
        // Qué hay guardado de cada una y desde cuándo es «pasada»: SincroCompartido/VisitasGuardadas.
        private List<VisitaGuardada> _visitas = new();

        // La que se está viendo; null si no está en el Calendario.
        private VisitaGuardada _visita;

        private bool EsPasada => _visita?.Pasada(DateTime.Today) == true;

        // El día al que se refieren sus datos (las edades, los territorios caducados…): hoy o, en una pasada, su domingo.
        private DateTime DiaReferencia => _visita?.Referencia(DateTime.Today) ?? DateTime.Today;

        private bool SeVe(PartesVisita parte) => _visita?.SeVe(parte, DateTime.Today) != false;

        // «yyyy-MM»: el mes de la visita.
        private string MesVisita => _mesMinisterio.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        /// <summary>
        /// Abre la página en una visita de esa congregación (la de ese martes) o, sin martes, en la última
        /// hecha de la que haya algo guardado.
        /// </summary>
        public static void Abrir(string codigo, string nombre, DateTime? martes)
        {
            string mes = martes?.ToString("yyyy-MM", CultureInfo.InvariantCulture)
                ?? VisitasGuardadas.Ultima(DatabaseHelper.ObtenerVisitasGuardadas().GetValueOrDefault((nombre ?? "").Trim()) ?? new(), DateTime.Today)?.Mes;

            if (string.IsNullOrEmpty(codigo) || mes is null) return;

            CodigoPendiente = codigo;
            NombrePendiente = nombre;
            MesPendiente = mes;

            (Application.Current.MainWindow as MainWindow)?.MenuPrincipal.Navigate(typeof(VisitasPage));
        }

        // En una visita pasada, en gris las pestañas de lo que no hay nada de entonces.
        private void PintarPestanas()
        {
            var partes = new (TabItem Pestana, PartesVisita Parte, string Que)[]
            {
                (TabMinisterio, PartesVisita.Publicadores, "publicadores"),
                (TabPrograma, PartesVisita.Programa, "programa"),
                (TabTerritorios, PartesVisita.Territorios, "territorios"),
                (TabContabilidad, PartesVisita.Cuentas, "cuentas"),
                (TabReuniones, PartesVisita.Reuniones, "asistencia"),
                (TabAgenda, PartesVisita.Agenda, "agenda"),
                (TabNotas, PartesVisita.Notas, "notas"),
                (TabAnotaciones, PartesVisita.Anotaciones, "anotaciones"),
                (TabS303, PartesVisita.S303, "S-303"),
                (TabMapa, PartesVisita.Publicadores, "publicadores"),
                (TabInformacion, PartesVisita.Publicadores, "publicadores")
            };

            foreach (var (pestana, parte, que) in partes)
            {
                pestana.IsEnabled = SeVe(parte);
                pestana.ToolTip = pestana.IsEnabled ? null : $"De esta visita no hay {que}";
            }

            if (TabsVisita.SelectedItem is TabItem { IsEnabled: true }) return;

            // Si de lo que se estaba viendo no hay nada en esta visita, la primera pestaña que tenga algo.
            var visibles = partes.Where(p => p.Pestana.Visibility == Visibility.Visible && p.Pestana.IsEnabled).ToList();
            TabsVisita.SelectedItem = (visibles.FirstOrDefault(p => (_visita.Partes & p.Parte) != 0).Pestana ?? visibles[0].Pestana);
        }

        // A otra visita, sin salir de la pestaña en la que se está (si de ella hay algo).
        private void BtnVisita_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: BotonVisita { Elegida: false, ConDatos: true } boton }) return;

            GuardarAnotaciones();

            MesPendiente = boton.Visita.Mes;
            _mesesAtrasMinisterio = 0;
            _paginaActual = 1;
            _paginaAntesFiltroTerritorios = 1;

            CargarVisita();

            if (ReferenceEquals(TabsVisita.SelectedItem, TabMapa)) TabMapa_Selected(TabMapa, new RoutedEventArgs());
        }

        // --- ANOTACIONES ---
        // Un texto libre de la visita (AnotacionesSemana, por el Id de su semana en el Calendario):
        // lo mismo que se ve en esa semana del Calendario y en el móvil.
        private DateTime? _semanaAnotaciones;

        private long _idSemanaAnotaciones;

        // Lo que había al leerlas: solo se guardan si se han cambiado aquí (si no, se pisaría lo escrito
        // mientras tanto en otro dispositivo).
        private string _anotacionesLeidas = "";

        private void CargarAnotaciones(DateTime mesVisita)
        {
            _semanaAnotaciones = null;
            _idSemanaAnotaciones = 0;
            string texto = "";

            try
            {
                using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
                conn.Open();

                var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Id, FechaMartes FROM Semanas WHERE Congregacion = @c AND Actividad = 'Visita' AND FechaMartes LIKE @m || '%' ORDER BY Id LIMIT 1";
                cmd.Parameters.AddWithValue("@c", _congreNombre);
                cmd.Parameters.AddWithValue("@m", mesVisita.ToString("yyyy-MM", CultureInfo.InvariantCulture));

                using var lector = cmd.ExecuteReader();

                if (lector.Read() && DateTime.TryParse(lector.GetValue(1)?.ToString(), out DateTime martes))
                {
                    _semanaAnotaciones = martes.Date;
                    _idSemanaAnotaciones = lector.GetInt64(0);
                    texto = AnotacionesSemana.Leer(conn, _idSemanaAnotaciones, AnotacionesSemana.PerfilSC);
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException)
            {
            }

            var es = CultureInfo.GetCultureInfo("es-ES");
            TxtAnotaciones.Text = texto;
            _anotacionesLeidas = TxtAnotaciones.Text;
            TxtAnotaciones.IsEnabled = _semanaAnotaciones is not null;
            TxtSemanaAnotaciones.Text = _semanaAnotaciones is DateTime semana
                ? $"Semana del {semana.ToString("d 'de' MMMM", es)} al {semana.AddDays(5).ToString("d 'de' MMMM 'de' yyyy", es)}"
                : "Esta visita no tiene su semana en el Calendario: añádela allí para poder anotar.";
        }

        private void GuardarAnotaciones()
        {
            if (_idSemanaAnotaciones <= 0 || TxtAnotaciones.Text == _anotacionesLeidas)
            {
                return;
            }

            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conn.Open();
            AnotacionesSemana.Guardar(conn, _idSemanaAnotaciones, AnotacionesSemana.PerfilSC, TxtAnotaciones.Text);
            _anotacionesLeidas = TxtAnotaciones.Text;
        }

        private void TxtAnotaciones_LostFocus(object sender, RoutedEventArgs e) => GuardarAnotaciones();

        private void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AjustarVisibilidadColumnas(e.NewSize.Width);
            AjustarAltoTablaTerritorios();

            if (TabsVisita != null && ReferenceEquals(TabsVisita.SelectedItem, TabMapa))
            {
                AjustarAlturaMapaSegura(e.NewSize.Height);
            }
        }

        private void AjustarVisibilidadColumnas(double anchoPantalla)
        {
            if (TablaVisitas == null || TablaVisitas.Columns.Count == 0) return;

            bool perfilLimitado = !PerfilAcceso.AccesoCompleto;

            foreach (var col in TablaVisitas.Columns)
            {
                string header = col.Header?.ToString();
                if (string.IsNullOrEmpty(header)) continue;

                // La esposa del SC no ve los cuadros de las horas ni los
                // territorios trabajados.
                if (perfilLimitado && EsColumnaDeHoras(header)) { col.Visibility = Visibility.Collapsed; continue; }
                if (perfilLimitado && header == "Terrs.") { col.Visibility = Visibility.Collapsed; continue; }

                if (header == "Nombre JW Hub") col.Visibility = anchoPantalla < 1250 ? Visibility.Collapsed : Visibility.Visible;
                else if (header == "Sexo" || header == "Edad" || header == "Baut.") col.Visibility = anchoPantalla < 1100 ? Visibility.Collapsed : Visibility.Visible;
                else if (header == "Terrs." || header == "CBs") col.Visibility = anchoPantalla < 950 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        /// <summary>
        /// Las columnas de los 6 meses se titulan "May 26", "Jun 26"...
        /// </summary>
        private static bool EsColumnaDeHoras(string header)
        {
            return header.Length == 6
                && header[3] == ' '
                && header.Substring(4).All(char.IsDigit);
        }

        /// <summary>
        /// La esposa del SC solo ve la información de la congregación, el
        /// programa, los grupos y el ministerio sin los cuadros de las horas.
        /// </summary>
        private void AplicarPerfilAccesoVisita()
        {
            if (PerfilAcceso.AccesoCompleto)
            {
                return;
            }

            TabMapa.Visibility = Visibility.Collapsed;
            TabNotas.Visibility = Visibility.Collapsed;
            TabTerritorios.Visibility = Visibility.Collapsed;
            TabContabilidad.Visibility = Visibility.Collapsed;
            TabAgenda.Visibility = Visibility.Collapsed;
            TabS303.Visibility = Visibility.Collapsed;

            // Tampoco mueve los meses del Ministerio (el arrastre lo comprueba).
        }

        private void UIElement_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!e.Handled)
            {
                e.Handled = true;
                var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = sender };
                if (MainScrollViewer != null) MainScrollViewer.RaiseEvent(eventArg);
            }
        }

        // La rueda mueve la tabla de Territorios y, al llegar a su final (o si cabe entera), la página.
        // Nunca cambia la persona del desplegable que tiene el foco.
        private void TablaTerritorios_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            // Con una lista de personas abierta, la rueda es suya.
            for (DependencyObject d = Keyboard.FocusedElement as DependencyObject; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            {
                if (d is ComboBox { IsDropDownOpen: true }) return;
            }

            ScrollViewer tabla = ScrollDe(TablaTerritorios);

            if (tabla != null && tabla.ScrollableHeight > 0
                && (e.Delta > 0 ? tabla.VerticalOffset > 0 : tabla.VerticalOffset < tabla.ScrollableHeight - 0.5))
            {
                tabla.ScrollToVerticalOffset(tabla.VerticalOffset - e.Delta);
                e.Handled = true;
                return;
            }

            UIElement_PreviewMouseWheel(sender, e);
        }

        private static ScrollViewer ScrollDe(DependencyObject raiz)
        {
            for (int i = 0; raiz != null && i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(raiz, i);

                if ((hijo as ScrollViewer ?? ScrollDe(hijo)) is ScrollViewer encontrado) return encontrado;
            }

            return null;
        }

        // La tabla de Territorios ocupa todo lo que queda de la pantalla, sin pasarse: se ven a la vez sus
        // títulos, las páginas de debajo y las tarjetas de encima. Cuando ya está todo colocado.
        private void AjustarAltoTablaTerritorios()
        {
            if (TabsVisita == null || !ReferenceEquals(TabsVisita.SelectedItem, TabTerritorios)) return;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!TablaTerritorios.IsVisible || MainScrollViewer.ViewportHeight <= 0) return;

                double encima = TablaTerritorios.TranslatePoint(new Point(0, 0), MainScrollViewer).Y + MainScrollViewer.VerticalOffset;
                double debajo = Math.Max(0, MainScrollViewer.ExtentHeight - encima - TablaTerritorios.ActualHeight);
                double alto = Math.Floor(Math.Max(AltoMinimoTablaTerritorios, MainScrollViewer.ViewportHeight - encima - debajo));

                if (double.IsNaN(TablaTerritorios.Height) || Math.Abs(TablaTerritorios.Height - alto) > 1)
                {
                    TablaTerritorios.Height = alto;
                }
            }), DispatcherPriority.Loaded);
        }

        // En una ventana muy baja, lo justo para unas filas (y la página se desplaza).
        private const double AltoMinimoTablaTerritorios = 180;

        /// <summary>
        /// Último mes que se considera «informado» por la congregación.
        ///
        /// No basta con que UNA persona tenga actividad: un mes solo cuenta
        /// si lo informó una parte significativa de los publicadores (al
        /// menos el 10 %, con un mínimo de 2). Así una fila suelta o mal
        /// importada no hace aparecer un mes vacío al final de la tabla.
        /// </summary>
        private DateTime CalcularMaximoMesActividad()
        {
            var conteo = DatabaseHelper.ObtenerConteoActividadPorMes(_congreCodigo);

            if (conteo.Count == 0)
            {
                return DateTime.MinValue;
            }

            int activos = DatabaseHelper.ObtenerNumeroPublicadoresActivos(_congreCodigo);
            int minimo = Math.Max(2, (int)Math.Ceiling(activos * 0.10));

            DateTime maximo = DateTime.MinValue;
            bool algunoValido = false;

            foreach (var par in conteo)
            {
                if (par.Value < minimo)
                {
                    continue;
                }

                algunoValido = true;

                if (par.Key > maximo)
                {
                    maximo = par.Key;
                }
            }

            // Si ningún mes llega al umbral (congregaciones muy pequeñas o
            // datos incompletos), se usa el último mes con cualquier dato.
            if (!algunoValido)
            {
                foreach (var par in conteo)
                {
                    if (par.Key > maximo)
                    {
                        maximo = par.Key;
                    }
                }
            }

            return maximo;
        }

        // ==========================================
        // CINTAS DE MESES INDEPENDIENTES (RIBBONS)
        // ==========================================

        private void InicializarMeses()
        {
            DateTime mesBase = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

            if (!string.IsNullOrEmpty(MesPendiente) && DateTime.TryParseExact(MesPendiente, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedMes))
            {
                mesBase = parsedMes;
            }

            _mesMinisterio = mesBase;
            _mesPrograma = mesBase;
            _mesNotas = mesBase;
            _mesTerritorios = mesBase;

            // En una visita pasada, el último año de servicio con datos hasta entonces (en septiembre aún no hay del nuevo).
            DateTime Ultimo(string mes) => EsPasada && mes is not null ? DateTime.ParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture) : mesBase;
            _mesContabilidad = Ultimo(_visita?.UltimasCuentas);
            _mesReuniones = Ultimo(_visita?.UltimaAsistencia);
            _mesS303 = mesBase;

            ActualizarUI_MesMinisterio();
            ActualizarUI_MesPrograma();
            ActualizarUI_MesNotas();
            ActualizarUI_MesTerritorios();
            ActualizarUI_MesContabilidad();
            ActualizarUI_MesReuniones();
        }

        // Los datos que van por meses (cuentas, asistencia, territorios), en una visita pasada, hasta su mes.
        private bool EsPosteriorALaVisita(DateTime mes) => EsPasada && mes > _mesMinisterio;

        private bool HayAnioSiguiente(DateTime mes) => !EsPasada || ObtenerAnioServicio(mes) < ObtenerAnioServicio(_mesMinisterio);

        private string FormatearMes(DateTime d)
        {
            string nombreMes = d.ToString("MMMM yyyy", new CultureInfo("es-ES"));
            return char.ToUpper(nombreMes[0]) + nombreMes.Substring(1);
        }

        // --- MINISTERIO ---
        // Sin «mes de referencia»: las personas son las del mes de la visita y, al
        // arrastrar sobre los meses, solo se mueven las 6 columnas de actividad
        // (meses que se han ido atrás).
        private int _mesesAtrasMinisterio;
        private bool _recargarMinisterio;

        private async void ActualizarUI_MesMinisterio()
        {
            if (!SeVe(PartesVisita.Publicadores)) return;

            // Si ya se está cargando (al arrastrar llegan pasos seguidos), se
            // vuelve a cargar al terminar, con los últimos meses.
            if (_cargandoDatos) { _recargarMinisterio = true; return; }
            _cargandoDatos = true;
            try
            {
                DateTime maxMesAct = CalcularMaximoMesActividad();
                DateTime mesFinGrid = ((maxMesAct != DateTime.MinValue && _mesMinisterio > maxMesAct) ? maxMesAct : _mesMinisterio).AddMonths(-_mesesAtrasMinisterio);

                DateTime[] mesesARenderizar = new DateTime[6];
                for (int i = 0; i < 6; i++) mesesARenderizar[5 - i] = mesFinGrid.AddMonths(-i);

                var listadoHermanosHistorico = DatabaseHelper.ObtenerPersonasHistoricasPorMes(_congreCodigo, _mesMinisterio.ToString("yyyy-MM"));

                var relojMinisterio = System.Diagnostics.Stopwatch.StartNew();

                await ProcesarColumnasYDatosDinamicos(mesesARenderizar, listadoHermanosHistorico);

                Perf.Registrar("Visitas.Ministerio", relojMinisterio.ElapsedMilliseconds);

                CargarGruposPredicacion(listadoHermanosHistorico);
            }
            finally
            {
                _cargandoDatos = false;

                if (_recargarMinisterio)
                {
                    _recargarMinisterio = false;
                    ActualizarUI_MesMinisterio();
                }
            }
        }

        // Arrastrar con el ratón sobre los meses de la actividad: hacia la
        // derecha, meses anteriores; hacia la izquierda, más recientes (un mes
        // por cada ancho de columna). Al soltar no se abre la ficha.
        private Point? _inicioArrastreMeses;
        private bool _arrastrandoMeses;
        private int _mesesAtrasAlEmpezar;

        private void TablaVisitas_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            _inicioArrastreMeses = null;
            _arrastrandoMeses = false;

            // Como antes la cinta de meses: solo con acceso completo.
            if (!PerfilAcceso.AccesoCompleto) return;

            for (DependencyObject d = e.OriginalSource as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
            {
                if (d is Button) return;

                if (d is DataGridCell celda)
                {
                    // Solo desde una columna de mes (las 6 que siguen al nombre).
                    int columna = TablaVisitas.Columns.IndexOf(celda.Column);

                    if (columna >= 1 && columna <= 6)
                    {
                        _inicioArrastreMeses = e.GetPosition(TablaVisitas);
                        _mesesAtrasAlEmpezar = _mesesAtrasMinisterio;
                    }

                    return;
                }
            }
        }

        private void TablaVisitas_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_inicioArrastreMeses is not Point inicio || e.LeftButton != MouseButtonState.Pressed) return;

            double dx = e.GetPosition(TablaVisitas).X - inicio.X;

            if (!_arrastrandoMeses)
            {
                if (Math.Abs(dx) < 12) return;

                _arrastrandoMeses = true;
                TablaVisitas.CaptureMouse();
                Mouse.OverrideCursor = Cursors.SizeWE;
            }

            e.Handled = true;

            double ancho = TablaVisitas.Columns.Count > 1 ? Math.Max(40, TablaVisitas.Columns[1].ActualWidth) : 80;
            int atras = Math.Max(0, Math.Min(120, _mesesAtrasAlEmpezar + (int)Math.Round(dx / ancho)));

            if (atras != _mesesAtrasMinisterio)
            {
                _mesesAtrasMinisterio = atras;
                ActualizarUI_MesMinisterio();
            }
        }

        private void TablaVisitas_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            bool arrastraba = _arrastrandoMeses;

            _inicioArrastreMeses = null;
            _arrastrandoMeses = false;

            if (!arrastraba) return;

            TablaVisitas.ReleaseMouseCapture();
            Mouse.OverrideCursor = null;

            // Era un arrastre, no un clic: que no se abra la ficha de la persona.
            e.Handled = true;
        }

        // --- PROGRAMA ---
        private void ActualizarUI_MesPrograma()
        {
            // Programa es un módulo independiente. No debe quedar bloqueado
            // mientras otro módulo (por ejemplo Ministerio) está cargando.
            CargarPrograma(_mesPrograma);
        }

        // --- NOTAS ---
        private void ActualizarUI_MesNotas()
        {
            // Notas es un módulo independiente. No debe quedar bloqueado
            // por la bandera global usada durante otras cargas asíncronas.
            CargarNotas(_mesNotas);
        }

        // --- TERRITORIOS / AÑO DE SERVICIO ---
        // Territorios es la carga más pesada de la visita (~300-380 ms en el
        // hilo de la interfaz): solo se hace con su pestaña abierta; si no,
        // queda pendiente para cuando se abra.
        private bool _territoriosPendientes;

        private async void ActualizarUI_MesTerritorios()
        {
            if (TabsVisita != null
                && !ReferenceEquals(TabsVisita.SelectedItem, TabTerritorios))
            {
                _territoriosPendientes = true;
                return;
            }

            _territoriosPendientes = false;

            // Territorios no debe depender de la carga de Ministerio.
            // Solo evitamos que se lancen dos cargas de Territorios a la vez.
            // (al terminar, se repite con la visita o el año que se haya elegido mientras tanto).
            if (_cargandoTerritorios) { _territoriosPendientes = true; return; }

            _cargandoTerritorios = true;


            var relojTerritorios = System.Diagnostics.Stopwatch.StartNew();

            try
            {
                int anioServicio =
                    ObtenerAnioServicio(
                        _mesTerritorios);

                DateTime inicioAnioServicio =
                    new DateTime(
                        anioServicio - 1,
                        9,
                        1);

                DateTime finAnioServicio =
                    new DateTime(
                        anioServicio,
                        8,
                        31);

                if (TxtMesTerritorios != null)
                {
                    TxtMesTerritorios.Text =
                        $"Año de servicio {anioServicio}";
                    BtnAnioSigTerritorios.IsEnabled = HayAnioSiguiente(_mesTerritorios);
                }

                // El selector de Territorios debe partir del MISMO conjunto
                // de personas que "MINISTERIO Y PUBLICADORES".
                // Los nombres visibles se hidratan después desde la ficha raíz actual.
                var listadoHermanosReferencia =
                    DatabaseHelper
                        .ObtenerPersonasHistoricasPorMes(
                            _congreCodigo,
                            _mesMinisterio.ToString(
                                "yyyy-MM"));

                await CargarTerritorios(
                    anioServicio,
                    inicioAnioServicio,
                    finAnioServicio,
                    listadoHermanosReferencia);
            }
            finally
            {
                Perf.Registrar("Visitas.Territorios", relojTerritorios.ElapsedMilliseconds);
                _cargandoTerritorios = false;

                if (_territoriosPendientes) ActualizarUI_MesTerritorios();
            }
        }

        private static int ObtenerAnioServicio(
            DateTime fecha)
        {
            // El año de servicio termina en agosto del año indicado.
            // Ejemplo: año de servicio 2026 = 01/09/2025 a 31/08/2026.
            return
                fecha.Month >= 9
                    ? fecha.Year + 1
                    : fecha.Year;
        }

        private static int ObtenerNumeroTerritorio(string nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre)) return int.MaxValue;

            // Orden natural: 1, 2, 3, ... 10, 11... aunque el nombre
            // contenga texto (por ejemplo "Territorio 10").
            var match = System.Text.RegularExpressions.Regex.Match(nombre, @"\d+");
            if (match.Success && int.TryParse(match.Value, out int numero))
            {
                return numero;
            }

            // Los nombres sin número se muestran después de los numerados.
            return int.MaxValue;
        }

        private void BtnMesAntTerritorios_Click(
            object sender,
            RoutedEventArgs e)
        {
            _mesTerritorios =
                _mesTerritorios.AddYears(-1);

            ActualizarUI_MesTerritorios();
        }

        private void BtnMesSigTerritorios_Click(
            object sender,
            RoutedEventArgs e)
        {
            _mesTerritorios =
                _mesTerritorios.AddYears(1);

            ActualizarUI_MesTerritorios();
        }

        private void BtnImportarTerritoriosJson_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                MessageBox.Show(
                    "No se ha podido identificar la congregación.",
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Archivos JSON (*.json)|*.json",
                Title = "Seleccionar S-13 (territorios)"
            };

            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            try
            {
                string contenido =
                    System.IO.File
                        .ReadAllText(dialogo.FileName)
                        .Trim();

                if (!contenido.StartsWith("["))
                {
                    contenido = "[" + contenido + "]";
                }

                var opciones = new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                };

                var lista = JsonSerializer
                    .Deserialize<List<TerritorioJSON>>(
                        contenido,
                        opciones);

                if (lista == null || lista.Count == 0)
                {
                    MessageBox.Show(
                        "El archivo no contiene territorios.",
                        "Territorios",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                ImportarTerritoriosDesdeLista(lista);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo importar el JSON:\n\n" +
                    ex.Message,
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }


        /// <summary>
        /// Importa el registro de territorios directamente desde el PDF,
        /// el Excel o el Word del S-13 (sin pasar por el JSON).
        /// </summary>
        private async void BtnImportarTerritoriosPdf_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                MessageBox.Show(
                    "No se ha podido identificar la congregación.",
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Registro de territorios (*.pdf;*.xlsx;*.docx)|*.pdf;*.xlsx;*.docx|Todos los archivos (*.*)|*.*",
                Title = "Seleccionar el registro de territorios (S-13)"
            };

            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            List<SCCosmos.Sincro.TerritorioS13> convertidos = null;
            string error = null;

            await Task.Run(() =>
            {
                try
                {
                    convertidos = SCCosmos.Sincro.ConvertidorS13
                        .ConvertirArchivo(dialogo.FileName);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            });

            if (error != null)
            {
                MessageBox.Show(
                    "No se pudo leer el archivo:\n\n" + error,
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);

                return;
            }

            if (convertidos == null || convertidos.Count == 0)
            {
                MessageBox.Show(
                    "No se reconocieron territorios en ese archivo.",
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);

                return;
            }

            // Se guarda el JSON junto al archivo (útil para revisarlo).
            try
            {
                string carpeta = System.IO.Path.GetDirectoryName(dialogo.FileName);
                SCCosmos.Sincro.ConvertidorS13.GuardarJson(convertidos, carpeta);
            }
            catch
            {
            }

            var lista = convertidos
                .Select(t => new TerritorioJSON
                {
                    Nombre = t.Nombre,
                    UltimaFechaCompletado = t.UltimaFechaCompletado,
                    AsignadoA = t.AsignadoA,
                    FechaAsignado = t.FechaAsignado,
                    FechaCompletado = t.FechaCompletado
                })
                .ToList();

            ImportarTerritoriosDesdeLista(lista);
        }


        // Cuántos son: de cada uno puede haber varios registros (uno por asignación).
        private static int TerritoriosDe(List<TerritorioJSON> lista) =>
            lista.Select(t => t.Nombre).Distinct(StringComparer.OrdinalIgnoreCase).Count();

        private void ImportarTerritoriosDesdeLista(List<TerritorioJSON> lista)
        {
            try
            {
                // Los de esta visita: si los que hay son de una anterior, se conservan con ella.
                int existentes = DatabaseHelper
                    .ObtenerTerritoriosDeVisita(
                        _congreCodigo,
                        MesVisita,
                        pasada: true)
                    .Registros
                    .GroupBy(t => t.Nombre)
                    .Count();

                if (existentes > 0)
                {
                    var respuesta = MessageBox.Show(
                        "Esta visita ya tiene " + existentes +
                        " territorios. Se sustituirán por los " +
                        TerritoriosDe(lista) + " del archivo.\n\n¿Continuar?",
                        "Importar S-13",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (respuesta != MessageBoxResult.Yes)
                    {
                        return;
                    }
                }

                DatabaseHelper.GuardarTerritoriosImportados(
                    _congreCodigo,
                    lista,
                    MesVisita);

                ActualizarUI_MesTerritorios();

                MessageBox.Show(
                    "Se importaron " + TerritoriosDe(lista) +
                    " territorios del S-13" +
                    (lista.Count > TerritoriosDe(lista) ? $", con {lista.Count} registros." : "."),
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo importar el JSON:\n\n" +
                    ex.Message,
                    "Territorios",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        // --- CONTABILIDAD ---
        private void ActualizarUI_MesContabilidad()
        {
            int anioServicio = ObtenerAnioServicio(_mesContabilidad);

            if (TxtMesContabilidad != null)
            {
                TxtMesContabilidad.Text = $"Año de servicio {anioServicio}";
                BtnAnioSigContabilidad.IsEnabled = HayAnioSiguiente(_mesContabilidad);
            }

            // Contabilidad es independiente de la carga asíncrona de Ministerio.
            // Antes se bloqueaba con _cargandoDatos y, al abrir VISITAS, el título
            // del año se actualizaba pero la tabla quedaba vacía hasta cambiar de año.
            CargarContabilidadList(_mesContabilidad);
        }

        private void BtnMesAntContabilidad_Click(object sender, RoutedEventArgs e)
        {
            _mesContabilidad = _mesContabilidad.AddYears(-1);
            ActualizarUI_MesContabilidad();
        }

        private void BtnMesSigContabilidad_Click(object sender, RoutedEventArgs e)
        {
            _mesContabilidad = _mesContabilidad.AddYears(1);
            ActualizarUI_MesContabilidad();
        }

        // --- REUNIONES (asistencia, S-88) ---
        private void ActualizarUI_MesReuniones()
        {
            if (TxtAnioReuniones != null)
            {
                TxtAnioReuniones.Text = $"Año de servicio {ObtenerAnioServicio(_mesReuniones)}";
                BtnAnioSigReuniones.IsEnabled = HayAnioSiguiente(_mesReuniones);
            }

            CargarReunionesList(_mesReuniones);
        }

        private void BtnAnioAntReuniones_Click(object sender, RoutedEventArgs e)
        {
            _mesReuniones = _mesReuniones.AddYears(-1);
            ActualizarUI_MesReuniones();
        }

        private void BtnAnioSigReuniones_Click(object sender, RoutedEventArgs e)
        {
            _mesReuniones = _mesReuniones.AddYears(1);
            ActualizarUI_MesReuniones();
        }

        // --- S-303 ---
        private void ActualizarUI_MesS303()
        {
            if (!_cargandoDatos) CargarS303yS2();
        }

        // ==========================================
        // CREADORES DE MÓDULOS (PROGRAMA Y NOTAS)
        // ==========================================
        /// <summary>Abre el evento del programa en Google Maps.</summary>
        private void BtnMapaActividad_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                var activo =
                    (sender as System.Windows.FrameworkElement)?.Tag
                    as BotonActividadUI;

                if (activo == null)
                {
                    return;
                }

                string consulta =
                    (activo.ActividadDB?.Direccion ?? "").Trim();

                if (string.IsNullOrWhiteSpace(consulta))
                {
                    string ubicacion =
                        (activo.Ubicacion ?? "").Trim();

                    if (ubicacion.Equals(
                            "Sin ubicación",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        // Sin dirección propia: la del salón del circuito.
                        try
                        {
                            consulta =
                                DatabaseHelper
                                    .ObtenerCongregaciones()
                                    .FirstOrDefault(c => string.Equals(
                                        c.Codigo,
                                        _congreCodigo,
                                        StringComparison.OrdinalIgnoreCase))
                                    ?.DireccionSR
                                    ?.Trim()
                                ?? "";
                        }
                        catch
                        {
                            consulta = "";
                        }
                    }
                    else
                    {
                        // Quita el icono del pin si lo lleva delante.
                        int espacio =
                            ubicacion.IndexOf(' ');

                        consulta =
                            espacio >= 0
                                ? ubicacion.Substring(espacio + 1).Trim()
                                : ubicacion;
                    }
                }

                if (string.IsNullOrWhiteSpace(consulta))
                {
                    return;
                }

                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(
                        "https://www.google.com/maps/search/?api=1&query="
                        + Uri.EscapeDataString(consulta))
                    {
                        UseShellExecute = true
                    });
            }
            catch
            {
            }
        }


        /// <summary>Nombre de pila para la insignia (vacío si es común).</summary>
        private static string NombreCortoResponsable(string responsable)
        {
            string valor =
                (responsable ?? "").Trim();

            if (string.Equals(valor, "SC", StringComparison.OrdinalIgnoreCase))
            {
                return DatabaseHelper
                    .ObtenerConfiguracion("NombreSC", "")
                    .Trim();
            }

            if (string.Equals(valor, "Esposa", StringComparison.OrdinalIgnoreCase))
            {
                return DatabaseHelper
                    .ObtenerConfiguracion("NombreEsposaSC", "")
                    .Trim();
            }

            return "";
        }


        /// <summary>
        /// Importa el programa de la visita desde el PDF rellenable
        /// («Programa para la visita del SC») y sustituye el programa del
        /// mes por los eventos leídos.
        /// </summary>
        // =========================================================
        // FORMULARIO WEB DEL PROGRAMA (LO RELLENAN LOS ANCIANOS)
        // =========================================================

        private void BtnEnlaceProgramaWeb_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string mesEnlace = _mesPrograma.ToString("yyyy-MM");
                ProgramaWebPc.CopiarEnlace(ProgramaWebPc.Enlace(_congreCodigo, mesEnlace), ProgramaWebPc.Contrasena(_congreCodigo, mesEnlace));
                PintarBotonEnlace();
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo preparar el enlace:\n" + ex.Message, "Enlace para los ancianos", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Con el enlace ya creado, en verde, como «Enviar documentación» y «Enviar S-302» del Calendario.
        private static readonly System.Windows.Media.SolidColorBrush VerdeHecho = CrearVerdeHecho();

        private static System.Windows.Media.SolidColorBrush CrearVerdeHecho()
        {
            var verde = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0x89, 0x3E));
            verde.Freeze();
            return verde;
        }

        private void PintarBotonEnlace()
        {
            try
            {
                bool generado = ProgramaWebPc.TieneEnlace(_congreCodigo, _mesPrograma.ToString("yyyy-MM"));

                BtnEnlaceProgramaWeb.Appearance = generado
                    ? Wpf.Ui.Controls.ControlAppearance.Secondary
                    : Wpf.Ui.Controls.ControlAppearance.Primary;

                if (generado)
                {
                    BtnEnlaceProgramaWeb.Background = VerdeHecho;
                }
                else
                {
                    BtnEnlaceProgramaWeb.ClearValue(System.Windows.Controls.Control.BackgroundProperty);
                }
            }
            catch (Exception ex)
            {
                RegistroErrores.AnotarSilencioso(ex, "ProgramaWeb.BotonEnlace");
            }
        }

        // Llega desde el hilo del servidor: si es de esta visita, se pinta el aviso.
        private void AlRecibirProgramaWeb(string congregacion, string mes)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (congregacion == _congreCodigo && mes == _mesPrograma.ToString("yyyy-MM"))
                {
                    PintarProgramaRecibido();
                }
            }));
        }

        // Llega desde el hilo del servidor: lo enviado ya está en el programa; si es de esta visita, se recarga.
        private void AlPasarProgramaWeb(string congregacion, string mes)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (congregacion == _congreCodigo && mes == _mesPrograma.ToString("yyyy-MM"))
                {
                    try
                    {
                        CargarPrograma(_mesPrograma);
                    }
                    catch (Exception ex)
                    {
                        RegistroErrores.AnotarSilencioso(ex, "ProgramaWeb.Recargar");
                    }
                }
            }));
        }

        private void PintarProgramaRecibido()
        {
            // Lo que llevarán en papel va con los archivos recibidos.
            PintarArchivosRecibidos();

            try
            {
                string mes = _mesPrograma.ToString("yyyy-MM");

                if (ProgramaWebPc.Recibido(_congreCodigo, mes) is not { } recibido)
                {
                    PanelProgramaRecibido.Visibility = Visibility.Collapsed;
                    PintarAgenda(null, null, false);
                    return;
                }

                // Los puntos a tratar van en la pestaña Agenda.
                PintarAgenda(recibido.Json, recibido.Cuando, recibido.Completo);

                DateTime? aplicado = ProgramaWebPc.Aplicado(_congreCodigo, mes);
                bool yaPasado = aplicado.HasValue && aplicado.Value >= recibido.Cuando;

                // Borrador: lo están rellenando. Enviado: se pasa solo, salvo que
                // el programa del mes tuviera cambios hechos a mano.
                TxtProgramaRecibido.Text = !recibido.Completo
                    ? $"Los ancianos están rellenando el programa (lo último, el {recibido.Cuando:dd/MM} a las {recibido.Cuando:HH:mm}); aún no lo han enviado."
                      + (aplicado.HasValue ? " En el programa está lo que enviaron antes." : "")
                    : $"Los ancianos enviaron el programa el {recibido.Cuando:dd/MM} a las {recibido.Cuando:HH:mm}."
                      + (yaPasado
                          ? " Ya está en el programa."
                          : " No se ha pasado solo porque el programa de este mes tiene cambios: revísalo y pásalo.");

                PanelProgramaRecibido.Visibility = Visibility.Visible;
            }
            catch
            {
                PanelProgramaRecibido.Visibility = Visibility.Collapsed;
            }
        }

        // ---- Agenda ----
        // Los puntos a tratar, en campos de texto: los que escriben los ancianos en el
        // formulario o, si se cambian aquí, los cambiados (se guardan por visita).

        private List<string> _puntosDeLosAncianos = new List<string>();
        private DateTime? _puntosRecibidosEl;
        private bool _puntosEnviados;

        // Al repintar, el campo que tenía el foco lo pierde al quitarlo: no se guarda nada.
        private bool _pintandoAgenda;

        private void PintarAgenda(string json, DateTime? cuando, bool completo)
        {
            PintarDatosAgenda();

            _puntosDeLosAncianos = json is null ? new List<string>() : ProgramaWeb.AEventos(json).Asuntos;
            _puntosRecibidosEl = cuando;
            _puntosEnviados = completo;

            List<string> cambiados = LeerPuntosAgendaCambiados();

            PintarPuntosAgenda(cambiados ?? _puntosDeLosAncianos);
            PintarOrigenPuntosAgenda(cambiados != null);
        }

        private void PintarPuntosAgenda(List<string> puntos)
        {
            _pintandoAgenda = true;

            try
            {
                ListaAgenda.Children.Clear();

                foreach (string punto in puntos)
                {
                    AnadirPuntoAgenda(punto);
                }
            }
            finally
            {
                _pintandoAgenda = false;
            }
        }

        private void PintarOrigenPuntosAgenda(bool cambiados)
        {
            BtnRecuperarPuntosAgenda.Visibility = cambiados ? Visibility.Visible : Visibility.Collapsed;

            TxtAgendaOrigen.Text = cambiados
                ? "Los has cambiado aquí" + (_puntosRecibidosEl is { } e ? $"; los ancianos los enviaron el {e:dd/MM} a las {e:HH:mm}." : ".")
                : _puntosRecibidosEl is not { } c
                    ? "Aquí saldrán los puntos que los ancianos escriban en el formulario. También puedes añadirlos tú."
                    : !_puntosEnviados
                        ? $"Lo que llevan escrito los ancianos (el {c:dd/MM} a las {c:HH:mm}); aún no han enviado el formulario."
                        : _puntosDeLosAncianos.Count == 0
                            ? $"Los ancianos enviaron el formulario el {c:dd/MM} a las {c:HH:mm}, sin puntos a tratar."
                            : $"Los que enviaron los ancianos en el formulario el {c:dd/MM} a las {c:HH:mm}. Puedes cambiarlos.";
        }

        private List<string> LeerPuntosAgendaCambiados()
        {
            string guardado = DatabaseHelper.ObtenerConfiguracion(
                ProgramaWeb.ClaveAgendaPuntos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")), "");

            if (string.IsNullOrWhiteSpace(guardado))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<List<string>>(guardado);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private TextBox AnadirPuntoAgenda(string texto)
        {
            var fila = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fila.ColumnDefinitions.Add(new ColumnDefinition());
            fila.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var numero = new TextBlock { FontWeight = FontWeights.SemiBold, MinWidth = 22, Margin = new Thickness(0, 7, 6, 0) };
            var campo = new TextBox { Text = texto ?? "", TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 34 };
            var quitar = new Button { Content = "Quitar", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Hand };

            campo.LostFocus += (_, _) => GuardarPuntosAgenda();
            quitar.Click += (_, _) =>
            {
                ListaAgenda.Children.Remove(fila);
                GuardarPuntosAgenda();
            };

            Grid.SetColumn(campo, 1);
            Grid.SetColumn(quitar, 2);
            fila.Children.Add(numero);
            fila.Children.Add(campo);
            fila.Children.Add(quitar);
            ListaAgenda.Children.Add(fila);

            NumerarPuntosAgenda();

            return campo;
        }

        private void NumerarPuntosAgenda()
        {
            int n = 0;

            foreach (Grid fila in ListaAgenda.Children.OfType<Grid>())
            {
                fila.Children.OfType<TextBlock>().First().Text = ++n + ".";
            }
        }

        // Si quedan como los de los ancianos, no se guardan (y siguen llegando los suyos).
        private void GuardarPuntosAgenda()
        {
            if (_pintandoAgenda)
            {
                return;
            }

            NumerarPuntosAgenda();

            var puntos = ListaAgenda.Children.OfType<Grid>()
                .Select(f => f.Children.OfType<TextBox>().First().Text.Trim())
                .Where(t => t.Length > 0)
                .ToList();

            bool cambiados = !puntos.SequenceEqual(_puntosDeLosAncianos);

            DatabaseHelper.GuardarConfiguracion(
                ProgramaWeb.ClaveAgendaPuntos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")),
                cambiados ? JsonSerializer.Serialize(puntos) : "");

            PintarOrigenPuntosAgenda(cambiados);
        }

        private void BtnAnadirPuntoAgenda_Click(object sender, RoutedEventArgs e)
        {
            AnadirPuntoAgenda("").Focus();
        }

        private void BtnRecuperarPuntosAgenda_Click(object sender, RoutedEventArgs e)
        {
            DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveAgendaPuntos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")), "");

            PintarPuntosAgenda(_puntosDeLosAncianos);
            PintarOrigenPuntosAgenda(false);
        }

        // Las recomendaciones de la visita: las pendientes y las que ya se han tramitado (las mismas de S-303).
        private void PintarRecomendacionesAgenda(List<RecomendacionS2UI> pendientes)
        {
            static string Linea(string hermano, string tipo, string como) =>
                $"• {hermano}: {tipo}" + (string.IsNullOrWhiteSpace(como) ? "" : $" ({como.Trim()})");

            List<string> lineas = pendientes.Select(r => Linea(r.Hermano, r.Tipo, r.RecomendadoComo))
                .Concat((_envio?.Decisiones ?? new()).Select(d => Linea(d.Hermano, d.Tipo, d.RecomendadoComo) + " — " + d.Resultado.ToLowerInvariant()))
                .ToList();

            ListaAgendaRecomendaciones.Children.Clear();
            TxtAgendaSinRecomendaciones.Visibility = lineas.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtAgendaSinRecomendaciones.Text = EsPasada
                ? "De esta visita no consta ninguna recomendación."
                : "No hay recomendaciones ni bajas pendientes en JW Hub para esta visita.";

            foreach (string linea in lineas)
            {
                ListaAgendaRecomendaciones.Children.Add(new TextBlock { Text = linea, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 2) });
            }
        }

        // La agenda (Word) de Correspondencia → Visitas a congregaciones → Agenda, con las variables de
        // esta visita. La de cada visita se guarda en la base (AgendasVisita) y lo que se cambie en Word,
        // también (DocumentosAbiertos).
        private const string CategoriaAgenda = "Agenda";

        private static ArchivoDocumento ObtenerPlantillaAgenda() =>
            DatabaseHelper.ObtenerDocumentos(CategoriaAgenda)
                .Where(d => string.Equals(Path.GetExtension(d.NombreArchivo ?? ""), ".docx", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.Id)
                .FirstOrDefault();

        // La reunión con los ancianos y siervos ministeriales de esta visita: del programa
        // o, si aún no está, de lo que enviaron los ancianos (sin nada, el viernes).
        private (DateTime? Fecha, string Hora, string Direccion) ReunionConLosAncianos()
        {
            string mes = _mesPrograma.ToString("yyyy-MM");
            const string tipo = "Reunión de A/SM";

            var enPrograma = DatabaseHelper.ObtenerActividadesProgramaMes(_congreCodigo, mes)
                .FirstOrDefault(a => a.TipoActividad == tipo);

            string dia = enPrograma?.DiaSemana ?? "";
            string hora = enPrograma?.Hora ?? "";
            string direccion = enPrograma?.Direccion ?? "";

            if (enPrograma == null
                && ProgramaWebPc.Recibido(_congreCodigo, mes) is { } recibido
                && ProgramaWebPc.EventosRecibidos(_congreCodigo, recibido.Json).FirstOrDefault(ev => ev.TipoActividad == tipo) is { } enviada)
            {
                dia = enviada.DiaSemana ?? "";
                hora = enviada.Hora ?? "";
                direccion = enviada.Ubicacion ?? "";
            }

            int indice = Array.IndexOf(ProgramaWeb.Dias, dia.Length > 0 ? dia : "Viernes");

            DateTime? fecha = DatabaseHelper.ObtenerVisitaProgramaWeb(_congreCodigo, mes) is { } visita && indice >= 0
                ? visita.Martes.AddDays(indice)
                : null;

            return (fecha, hora.Trim(), direccion.Trim());
        }

        private Dictionary<string, string> VariablesAgenda()
        {
            var (fecha, hora, direccion) = ReunionConLosAncianos();

            return new Dictionary<string, string>
            {
                ["$_CONGREGACION"] = (_congreNombre ?? "").Trim(),
                ["$_CODIGO"] = (_congreCodigo ?? "").Trim(),
                ["$_FECHA"] = fecha?.ToString("dddd d 'de' MMMM 'de' yyyy", new CultureInfo("es-ES")) ?? "",
                ["$_HORA"] = hora,
                ["$_DIRECCION"] = direccion
            };
        }

        private string NombreAgenda() =>
            "Agenda - " + string.Concat(
                ((_congreNombre ?? _congreCodigo ?? "") + " - " + _mesPrograma.ToString("MMMM yyyy", new CultureInfo("es-ES")))
                    .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".docx";

        private (int Id, string Nombre)? AgendaDeLaVisita()
        {
            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conn.Open();
            return AgendasVisita.Buscar(conn, _congreCodigo, _mesPrograma.ToString("yyyy-MM"));
        }

        // Hace la agenda de la visita desde la plantilla y la guarda en la base.
        private (int Id, string Nombre) HacerAgenda()
        {
            ArchivoDocumento plantilla = ObtenerPlantillaAgenda()
                ?? throw new FileNotFoundException("No hay ninguna agenda en Word (.docx) en Correspondencia → Visitas a congregaciones → Agenda.");

            string origen = DatabaseHelper.ExtraerDocumentoDesdeBD(plantilla.Id, plantilla.NombreArchivo);

            if (string.IsNullOrWhiteSpace(origen) || !File.Exists(origen))
            {
                throw new IOException("La agenda no tiene contenido accesible en la base de datos.");
            }

            using var memoria = new MemoryStream();

            try
            {
                using var documento = Xceed.Words.NET.DocX.Load(origen);

                foreach (var kv in VariablesAgenda().OrderByDescending(kv => kv.Key.Length))
                {
                    documento.ReplaceText(kv.Key, kv.Value ?? "");
                }

                documento.SaveAs(memoria);
            }
            catch (Exception ex) when (ex is not IOException)
            {
                throw new InvalidDataException("No se ha podido leer la agenda subida en Correspondencia (¿es un Word .docx?): " + ex.Message, ex);
            }

            // La que hubiera, si está abierta en Word: lo que se guarde allí ya no es de esta.
            if (AgendaDeLaVisita() is { } anterior) DocumentosAbiertos.Olvidar(anterior.Id);

            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True"))
            {
                conn.Open();
                AgendasVisita.Guardar(conn, _congreCodigo, _mesPrograma.ToString("yyyy-MM"), NombreAgenda(), memoria.ToArray());
            }

            return AgendaDeLaVisita().Value;
        }

        private void PintarDatosAgenda()
        {
            try
            {
                bool hecha = AgendaDeLaVisita() is not null;

                // De una visita pasada se ve la que se hizo; ya no se hace otra.
                BtnAbrirAgenda.Visibility = hecha || !EsPasada ? Visibility.Visible : Visibility.Collapsed;
                BtnRegenerarAgenda.Visibility = EsPasada ? Visibility.Collapsed : Visibility.Visible;

                if (EsPasada)
                {
                    TxtAgendaDatos.Text = hecha ? "La que se hizo para esta visita." : "De esta visita no hay agenda en Word.";
                    TxtEstadoAgenda.Text = "";
                    return;
                }

                var (fecha, hora, direccion) = ReunionConLosAncianos();

                string reunion = fecha is { } f
                    ? f.ToString("dddd d 'de' MMMM", new CultureInfo("es-ES"))
                      + (hora.Length > 0 ? " a las " + hora : "")
                      + (direccion.Length > 0 ? ", en " + direccion : "")
                    : "sin fecha todavía";

                TxtAgendaDatos.Text = ObtenerPlantillaAgenda() is null
                    ? "Sube la agenda (Word) en Correspondencia → Visitas a congregaciones → Agenda."
                    : $"Con los datos de esta visita: {_congreNombre} ({_congreCodigo}); reunión con los ancianos y siervos ministeriales el {reunion}.";

                TxtEstadoAgenda.Text = hecha
                    ? "Esta visita ya tiene su agenda: al abrirla, salen tus cambios."
                    : "";
            }
            catch (Exception ex)
            {
                RegistroErrores.AnotarSilencioso(ex, "Visitas.Agenda");
            }
        }

        private void BtnAbrirAgenda_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var hecha = AgendaDeLaVisita();
                var (id, nombre) = hecha ?? HacerAgenda();

                DocumentosAbiertos.Abrir(id, nombre);

                TxtEstadoAgenda.Text = hecha is not null
                    ? "Abierta la agenda de esta visita, con tus cambios. Guárdala en Word al terminar, con SCCosmos abierto."
                    : "Agenda preparada con los datos de esta visita. Edítala y guárdala en Word, con SCCosmos abierto: los cambios se quedan.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Agenda", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnRegenerarAgenda_Click(object sender, RoutedEventArgs e)
        {
            if (AgendaDeLaVisita() is not null
                && MessageBox.Show("Se vuelve a hacer desde la plantilla y se pierden los cambios hechos en la agenda de esta visita. ¿Seguir?",
                       "Agenda", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                var (id, nombre) = HacerAgenda();

                DocumentosAbiertos.Abrir(id, nombre);

                TxtEstadoAgenda.Text = "Agenda rehecha desde la plantilla, con los datos de esta visita.";
            }
            catch (IOException ex) when (ex is not FileNotFoundException)
            {
                MessageBox.Show("No se puede abrir la nueva: cierra la agenda en Word y vuelve a abrirla desde aquí.\n\n" + ex.Message, "Agenda", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Agenda", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private static void PasarAgendasAntiguas()
        {
            if (DatabaseHelper.RutaParaPruebas != null) return;

            try
            {
                PasarAgendasAntiguas(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos", "Agendas"));
            }
            catch (Exception ex)
            {
                RegistroErrores.Anotar(ex, "Agendas antiguas");
            }
        }

        /// <summary>
        /// Hasta la v2.1.146 la agenda de cada visita era un archivo de este PC («Agenda - {congregación} - {mes año}.docx»):
        /// pasa a la base, si la visita aún no tiene ahí la suya. El archivo se conserva, con «.pasado». Devuelve cuántas pasan.
        /// </summary>
        public static int PasarAgendasAntiguas(string carpeta)
        {
            if (!Directory.Exists(carpeta)) return 0;

            using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conn.Open();
            var congregaciones = DatabaseHelper.ObtenerCongregaciones();
            int pasadas = 0;

            foreach (string archivo in Directory.GetFiles(carpeta, "Agenda - *.docx"))
            {
                var partes = System.Text.RegularExpressions.Regex.Match(Path.GetFileNameWithoutExtension(archivo), @"^Agenda - (.+) - (\p{L}+ \d{4})$");

                if (!partes.Success
                    || !DateTime.TryParseExact(partes.Groups[2].Value, "MMMM yyyy", new CultureInfo("es-ES"), DateTimeStyles.None, out DateTime mes)
                    || congregaciones.FirstOrDefault(c => string.Equals(c.Nombre?.Trim(), partes.Groups[1].Value, StringComparison.CurrentCultureIgnoreCase))?.Codigo is not { Length: > 0 } codigo)
                {
                    continue;
                }

                if (AgendasVisita.Buscar(conn, codigo, mes.ToString("yyyy-MM")) is null)
                {
                    AgendasVisita.Guardar(conn, codigo, mes.ToString("yyyy-MM"), Path.GetFileName(archivo), File.ReadAllBytes(archivo));
                    pasadas++;
                }

                File.Move(archivo, archivo + ".pasado", true);
            }

            return pasadas;
        }
        // Llega desde el hilo del servidor: si es de esta visita, se repinta el resumen.
        private void AlRecibirArchivosWeb(string congregacion, string mes)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (congregacion == _congreCodigo && mes == _mesPrograma.ToString("yyyy-MM"))
                {
                    PintarArchivosRecibidos();
                }
            }));
        }

        private void PintarArchivosRecibidos()
        {
            try
            {
                string mes = _mesPrograma.ToString("yyyy-MM");
                string carpeta = ProgramaWebPc.CarpetaArchivos(_congreCodigo, mes);

                var subidos = System.IO.Directory.Exists(carpeta)
                    ? SCCosmos.Sincro.ArchivosProgramaWeb.Subidos(carpeta)
                    : new System.Collections.Generic.List<(string Tipo, string Nombre, long Tamano)>();

                // Lo que marcaron en el formulario para traerlo en papel.
                string enFisico = ProgramaWebPc.Recibido(_congreCodigo, mes) is { } recibido
                    ? ProgramaWeb.TextoEnFisico(recibido.Json)
                    : "";

                TxtArchivosRecibidos.Text = string.Join("\n", new[]
                    {
                        subidos.Count > 0 ? SCCosmos.Sincro.ArchivosProgramaWeb.Resumen(subidos) : "",
                        enFisico
                    }.Where(t => t.Length > 0));
                PanelArchivosRecibidos.Tag = carpeta;
                PanelArchivosRecibidos.Visibility = subidos.Count > 0 || enFisico.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch
            {
                PanelArchivosRecibidos.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnAbrirArchivosRecibidos_Click(object sender, RoutedEventArgs e)
        {
            if (PanelArchivosRecibidos.Tag is string carpeta && System.IO.Directory.Exists(carpeta))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + carpeta + "\"") { UseShellExecute = true });
            }
        }

        private void BtnPasarProgramaRecibido_Click(object sender, RoutedEventArgs e)
        {
            string mes = _mesPrograma.ToString("yyyy-MM");

            if (ProgramaWebPc.Recibido(_congreCodigo, mes) is not { } recibido)
            {
                return;
            }

            // Las mismas reglas que cuando se pasa solo (medio día libre, días de
            // comida y el salón donde no hay lugar).
            var eventos = ProgramaWebPc.EventosRecibidos(_congreCodigo, recibido.Json);

            if (eventos.Count == 0)
            {
                MessageBox.Show("Lo que han enviado no trae ninguna actividad con día y hora.", "Programa de los ancianos", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string resumen = string.Join(
                Environment.NewLine,
                eventos.Take(14).Select(v =>
                    "· " + v.DiaSemana + " " + v.Hora + " — " + v.TipoActividad
                    + (NombreCortoResponsable(v.Responsable) is { Length: > 0 } quien ? " (" + quien + ")" : "")));

            if (eventos.Count > 14)
            {
                resumen += Environment.NewLine + $"… y {eventos.Count - 14} más.";
            }

            if (MessageBox.Show(
                    (recibido.Completo
                        ? $"Han enviado {eventos.Count} actividades:"
                        : $"Aún no lo han enviado (está a medias). De momento hay {eventos.Count} actividades:")
                    + Environment.NewLine + Environment.NewLine
                    + resumen + Environment.NewLine + Environment.NewLine
                    + "Se sustituirá el programa de este mes por estas actividades. ¿Continuar?",
                    "Programa de los ancianos",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            int creados = ProgramaWebPc.PasarAlPrograma(_congreCodigo, mes, eventos);

            MessageBox.Show($"Pasadas al programa: {creados} actividades.", "Programa de los ancianos", MessageBoxButton.OK, MessageBoxImage.Information);

            try
            {
                CargarPrograma(_mesPrograma);
            }
            catch
            {
            }
        }

        private void BtnImportarProgramaPdf_Click(
            object sender,
            RoutedEventArgs e)
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importar programa de la visita (PDF)",
                Filter = "Archivos PDF (*.pdf)|*.pdf",
                Multiselect = false
            };

            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            try
            {
                var eventos =
                    SCCosmos.Sincro.ImportadorProgramaVisita
                        .LeerPdf(dialogo.FileName);

                // Las reuniones y las salidas de predicación son en el salón
                // del Reino: se les pone su dirección como ubicación.
                try
                {
                    string direccionSalon =
                        DatabaseHelper
                            .ObtenerCongregaciones()
                            .FirstOrDefault(c =>
                                string.Equals(
                                    c.Codigo,
                                    _congreCodigo,
                                    StringComparison.OrdinalIgnoreCase))
                            ?.DireccionSR
                            ?.Trim()
                        ?? "";

                    if (!string.IsNullOrWhiteSpace(direccionSalon))
                    {
                        foreach (var evento in eventos)
                        {
                            bool esReunion =
                                (evento.TipoActividad ?? "")
                                    .StartsWith(
                                        "Reunión",
                                        StringComparison.OrdinalIgnoreCase);

                            bool esViernes =
                                string.Equals(
                                    evento.DiaSemana,
                                    "Viernes",
                                    StringComparison.OrdinalIgnoreCase)
                                && string.Equals(
                                    evento.Turno,
                                    "General",
                                    StringComparison.OrdinalIgnoreCase);

                            bool esPredicacion =
                                string.Equals(
                                    evento.TipoActividad,
                                    "Predicación",
                                    StringComparison.OrdinalIgnoreCase);

                            if (esReunion || esViernes || esPredicacion)
                            {
                                evento.Ubicacion =
                                    direccionSalon;
                            }
                        }
                    }
                }
                catch
                {
                }

                if (eventos.Count == 0)
                {
                    MessageBox.Show(
                        "No se han encontrado eventos en el PDF. Comprueba que es el formulario «Programa para la visita del SC» ya rellenado.",
                        "Importar programa",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);

                    return;
                }

                string resumen =
                    string.Join(
                        Environment.NewLine,
                        eventos
                            .Take(12)
                            .Select(v =>
                                "· " + v.DiaSemana + " " + v.Hora
                                + " — " + v.TipoActividad
                                + (string.IsNullOrWhiteSpace(v.Responsable)
                                    ? ""
                                    : " (" + v.Responsable + ")")));

                if (eventos.Count > 12)
                {
                    resumen +=
                        Environment.NewLine
                        + $"… y {eventos.Count - 12} más.";
                }

                var respuesta =
                    MessageBox.Show(
                        $"Se han leído {eventos.Count} eventos del programa:"
                        + Environment.NewLine + Environment.NewLine
                        + resumen
                        + Environment.NewLine + Environment.NewLine
                        + "Se sustituirá el programa de este mes por estos eventos. ¿Continuar?",
                        "Importar programa de la visita",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                if (respuesta != MessageBoxResult.Yes)
                {
                    return;
                }

                int creados =
                    DatabaseHelper.ReemplazarProgramaMesVisita(
                        _congreCodigo,
                        _mesPrograma.ToString("yyyy-MM"),
                        eventos);

                MessageBox.Show(
                    $"Importado: {creados} eventos en el programa de la visita.",
                    "Importar programa",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);

                try
                {
                    CargarPrograma(
                        _mesPrograma);
                }
                catch
                {
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo importar el programa:\n" + ex.Message,
                    "Importar programa",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }


        private void CargarPrograma(DateTime mesReferencia)
        {
            string mesRefStr = mesReferencia.ToString("yyyy-MM");

            // Lo enviado por los ancianos desde el formulario web, si lo hay.
            PintarProgramaRecibido();
            PintarArchivosRecibidos();
            PintarBotonEnlace();

            var actividadesDB =
                DatabaseHelper.ObtenerActividadesProgramaMes(
                    _congreCodigo,
                    mesRefStr);

            string[] dias =
            {
                "Martes",
                "Miércoles",
                "Jueves",
                "Viernes",
                "Sábado",
                "Domingo"
            };

            var diasPrograma = new List<DiaProgramaUI>();

            foreach (string dia in dias)
            {
                var actividadesDia =
                    actividadesDB
                        .Where(a =>
                            string.Equals(
                                a.DiaSemana?.Trim(),
                                dia,
                                StringComparison.OrdinalIgnoreCase))
                        .OrderBy(a => ObtenerOrdenHoraPrograma(a.Hora))
                        .ThenBy(a => a.Id)
                        .Select(a =>
                        {
                            string tipo =
                                a.TipoActividad?.Trim() ?? "";

                            // Compatibilidad con el programa antiguo:
                            // Comida/Cenar/Dormir estaban guardados como "Responsable".
                            if (string.IsNullOrWhiteSpace(tipo)
                                &&
                                (
                                    string.Equals(a.Responsable, "Comida", StringComparison.OrdinalIgnoreCase)
                                    ||
                                    string.Equals(a.Responsable, "Cenar", StringComparison.OrdinalIgnoreCase)
                                    ||
                                    string.Equals(a.Responsable, "Dormir", StringComparison.OrdinalIgnoreCase)
                                ))
                            {
                                tipo = a.Responsable;
                            }

                            if (string.IsNullOrWhiteSpace(tipo))
                            {
                                tipo = "Actividad";
                            }

                            string responsable =
                                NombreCortoResponsable(
                                    NormalizarResponsablePrograma(
                                        a.Responsable));

                            return new BotonActividadUI
                            {
                                Hora =
                                    string.IsNullOrWhiteSpace(a.Hora)
                                        ? "--:--"
                                        : a.Hora.Trim(),

                                TipoActividad = tipo,

                                Ubicacion =
                                    string.IsNullOrWhiteSpace(a.Direccion)
                                        ? "Sin ubicación"
                                        : "📍 " + a.Direccion.Trim(),

                                Notas =
                                    a.NotasLibro?.Trim() ?? "",

                                Dia = dia,
                                Turno = "General",
                                Responsable = responsable,
                                ActividadDB = a
                            };
                        })
                        .ToList();

                diasPrograma.Add(
                    new DiaProgramaUI
                    {
                        Dia = dia,
                        Actividades = actividadesDia
                    });
            }

            ListaProgramaDias.ItemsSource = diasPrograma;

        }

        private static string NormalizarResponsablePrograma(string responsable)
        {
            string valor =
                responsable?.Trim() ?? "";

            if (string.Equals(
                    valor,
                    "Ambos",
                    StringComparison.OrdinalIgnoreCase))
            {
                return "Ambos";
            }

            if (string.Equals(
                    valor,
                    "Rebe",
                    StringComparison.OrdinalIgnoreCase)
                ||
                string.Equals(
                    valor,
                    "Esposa",
                    StringComparison.OrdinalIgnoreCase))
            {
                return "Esposa";
            }

            // En el programa anterior había registros de Comida/Cenar/Dormir
            // cuyo campo Responsable no representaba realmente a una persona.
            // Al mostrarlos en el nuevo programa se asignan al SC y su antiguo
            // valor se conserva como descripción de la actividad.
            return "SC";
        }

        private static int ObtenerOrdenHoraPrograma(string hora)
        {
            if (string.IsNullOrWhiteSpace(hora))
            {
                return int.MaxValue;
            }

            string valor = hora.Trim();

            string[] formatos =
            {
                @"h\:mm",
                @"hh\:mm",
                @"h\.mm",
                @"hh\.mm"
            };

            if (TimeSpan.TryParseExact(
                    valor,
                    formatos,
                    CultureInfo.InvariantCulture,
                    out TimeSpan ts))
            {
                return (int)ts.TotalMinutes;
            }

            if (DateTime.TryParse(
                    valor,
                    CultureInfo.GetCultureInfo("es-ES"),
                    DateTimeStyles.NoCurrentDateDefault,
                    out DateTime dt))
            {
                return dt.Hour * 60 + dt.Minute;
            }

            return int.MaxValue - 1;
        }


        private void CargarNotas(DateTime mesReferencia)
        {
            // Van por la semana de la visita en el Calendario: sin ella no hay dónde guardarlas.
            int idVisita = DatabaseHelper.ObtenerIdSemanaVisita(_congreNombre, mesReferencia.ToString("yyyy-MM"));

            var notasPlanas = DatabaseHelper.ObtenerNotasVisita(idVisita)
                .Where(n =>
                {
                    string pregunta = n.Pregunta?.Trim() ?? "";
                    return !pregunta.Equals(
                               "¿Tienen los nombres de publicadores la structure correcta?",
                               StringComparison.OrdinalIgnoreCase)
                           && !pregunta.Equals(
                               "¿Tienen los nombres de publicadores la estructura correcta?",
                               StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            MisNotasAgrupadas = notasPlanas.GroupBy(n => n.Cabecera)
                .Select(g => new CategoriaNotas { Cabecera = g.Key, Preguntas = g.ToList() }).ToList();

            // La página no notifica cambios de MisNotasAgrupadas.
            // Forzamos que el binding se reevalúe también al cambiar de visita/mes.
            PanelNotas.DataContext = null;
            PanelNotas.DataContext = this;
        }

        private void TxtNotaRespuesta_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox txt && txt.DataContext is NotaVisita nota) DatabaseHelper.ActualizarNotaVisitaUnica(nota);
        }

        private void BtnAlertaNota_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is NotaVisita nota)
            {
                nota.EsAlerta = !nota.EsAlerta;
                DatabaseHelper.ActualizarNotaVisitaUnica(nota);
            }
        }

        private FilaPrograma CrearFilaPrograma(string mesRefStr, string turno, string persona)
        {
            string turnoLimpio = turno.Substring(3);
            return new FilaPrograma
            {
                Turno = turno,
                Persona = persona,
                Miercoles = GenerarCelda(mesRefStr, "Miércoles", turnoLimpio, persona),
                Jueves = GenerarCelda(mesRefStr, "Jueves", turnoLimpio, persona),
                Viernes = GenerarCelda(mesRefStr, "Viernes", turnoLimpio, persona),
                Sabado = GenerarCelda(mesRefStr, "Sábado", turnoLimpio, persona),
                Domingo = GenerarCelda(mesRefStr, "Domingo", turnoLimpio, persona)
            };
        }

        private CeldaPrograma GenerarCelda(string mesRefStr, string dia, string turnoLimpio, string responsable)
        {
            var celda = new CeldaPrograma
            {
                Dia = dia,
                Turno = turnoLimpio,
                Responsable = responsable,
                ListaActividades = new List<BotonActividadUI>()
            };

            var actividadesDB = DatabaseHelper.ObtenerActividadesPrograma(_congreCodigo, mesRefStr, dia, turnoLimpio, responsable);

            foreach (var act in actividadesDB)
            {
                var comp = DatabaseHelper.ObtenerPersonaPorId(act.CompaneroId);
                string nombreComp = comp != null ? comp.Nombre.Split(' ')[0] : "Alguien";

                string texto =
                    responsable == "Comida"
                    || responsable == "Cenar"
                    || responsable == "Dormir"
                        ? $"{act.Hora} - {nombreComp}"
                        : $"{act.Hora} - {act.TipoActividad} ({nombreComp})";

                if (!string.IsNullOrWhiteSpace(
                        act.Direccion))
                {
                    texto +=
                        $"\n📍 {act.Direccion}";
                }

                celda.ListaActividades.Add(
                    new BotonActividadUI
                    {
                        Texto = texto,
                        Dia = dia,
                        Turno = turnoLimpio,
                        Responsable = responsable,
                        ActividadDB = act
                    });
            }

            if ((responsable == "Comida" || responsable == "Cenar" || responsable == "Dormir") && celda.ListaActividades.Count > 0) celda.VerBotonAnadir = Visibility.Collapsed;
            else celda.VerBotonAnadir = Visibility.Visible;

            return celda;
        }

        private void BtnProgramarActividad_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn
                &&
                btn.Tag is string dia
                &&
                !string.IsNullOrWhiteSpace(dia))
            {
                var ventana =
                    new ProgramarActividadWindow(
                        "SC",
                        "General",
                        dia,
                        _congreCodigo,
                        _mesPrograma.ToString("yyyy-MM"));

                ventana.Owner =
                    Window.GetWindow(this);

                if (ventana.ShowDialog() == true)
                {
                    ActualizarUI_MesPrograma();
                }
            }
        }


        private void BtnImportarProgramaJson_Click(
            object sender,
            RoutedEventArgs e)
        {
            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Importar programa de la visita",
                Filter = "Archivos JSON (*.json)|*.json|Todos los archivos (*.*)|*.*",
                Multiselect = false
            };

            if (dialogo.ShowDialog() != true)
            {
                return;
            }

            try
            {
                string contenido = File.ReadAllText(dialogo.FileName);

                using (JsonDocument documento = JsonDocument.Parse(contenido))
                {
                    JsonElement raiz = documento.RootElement;
                    JsonElement listaJson;

                    if (raiz.ValueKind == JsonValueKind.Array)
                    {
                        listaJson = raiz;
                    }
                    else if (raiz.ValueKind == JsonValueKind.Object
                             && TryObtenerPropiedadJson(
                                 raiz,
                                 out JsonElement actividadesElement,
                                 "actividades",
                                 "programa",
                                 "eventos"))
                    {
                        listaJson = actividadesElement;
                    }
                    else
                    {
                        throw new InvalidDataException(
                            "El JSON debe ser un array de actividades o un objeto con una propiedad 'actividades'.");
                    }

                    if (listaJson.ValueKind != JsonValueKind.Array)
                    {
                        throw new InvalidDataException(
                            "La propiedad de actividades del JSON debe contener una lista.");
                    }

                    var importadas =
                        new List<DatabaseHelper.ActividadPrograma>();

                    var avisos =
                        new List<string>();

                    int numeroRegistro = 0;

                    foreach (JsonElement item in listaJson.EnumerateArray())
                    {
                        numeroRegistro++;

                        if (item.ValueKind != JsonValueKind.Object)
                        {
                            avisos.Add(
                                $"Registro {numeroRegistro}: no es un objeto y se ha omitido.");
                            continue;
                        }

                        string dia =
                            NormalizarDiaProgramaJson(
                                LeerTextoJson(
                                    item,
                                    "dia",
                                    "día",
                                    "diaSemana",
                                    "díaSemana"));

                        string hora =
                            LeerTextoJson(
                                item,
                                "hora");

                        if (string.IsNullOrWhiteSpace(dia))
                        {
                            avisos.Add(
                                $"Registro {numeroRegistro}: día no válido. Solo se admiten miércoles, jueves, viernes, sábado y domingo.");
                            continue;
                        }

                        if (string.IsNullOrWhiteSpace(hora))
                        {
                            avisos.Add(
                                $"Registro {numeroRegistro} ({dia}): falta la hora y se ha omitido.");
                            continue;
                        }

                        string tipo =
                            NormalizarTipoProgramaJson(
                                LeerTextoJson(
                                    item,
                                    "tipoActividad",
                                    "tipo",
                                    "actividad"));

                        if (string.IsNullOrWhiteSpace(tipo))
                        {
                            tipo = "Otra";
                        }

                        string responsableRaw =
                            LeerTextoJson(
                                item,
                                "responsable");

                        string responsable =
                            NormalizarResponsablePrograma(
                                string.IsNullOrWhiteSpace(responsableRaw)
                                    ? "SC"
                                    : responsableRaw);

                        // El acompañante ya no se guarda en el programa (si el JSON lo trae, se ignora).
                        importadas.Add(
                            new DatabaseHelper.ActividadPrograma
                            {
                                DiaSemana = dia,
                                Turno = "General",
                                Responsable = responsable,
                                TipoActividad = tipo,
                                Hora = hora.Trim(),
                                NotasLibro =
                                    LeerTextoJson(
                                        item,
                                        "notas",
                                        "nota"),
                                CompaneroId = 0,
                                Direccion =
                                    LeerTextoJson(
                                        item,
                                        "direccion",
                                        "dirección",
                                        "ubicacion",
                                        "ubicación"),
                                Latitud =
                                    LeerNumeroJson(
                                        item,
                                        "latitud",
                                        "lat"),
                                Longitud =
                                    LeerNumeroJson(
                                        item,
                                        "longitud",
                                        "lon",
                                        "lng")
                            });
                    }

                    if (importadas.Count == 0)
                    {
                        MessageBox.Show(
                            "No se ha encontrado ninguna actividad válida para importar.",
                            "Importar programa",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }

                    string mesReferencia =
                        _mesPrograma.ToString("yyyy-MM");

                    var existentes =
                        DatabaseHelper.ObtenerActividadesProgramaMes(
                            _congreCodigo,
                            mesReferencia);

                    bool reemplazar = false;

                    if (existentes.Count > 0)
                    {
                        MessageBoxResult decision =
                            MessageBox.Show(
                                "Ya existe actividad en el programa de esta visita.\n\n"
                                + "Sí = reemplazar todo el programa de la semana.\n"
                                + "No = añadir las actividades del JSON al programa actual.\n"
                                + "Cancelar = no importar.",
                                "Importar programa JSON",
                                MessageBoxButton.YesNoCancel,
                                MessageBoxImage.Question);

                        if (decision == MessageBoxResult.Cancel)
                        {
                            return;
                        }

                        reemplazar =
                            decision == MessageBoxResult.Yes;

                        if (!reemplazar)
                        {
                            importadas =
                                importadas
                                    .Where(nueva =>
                                        !existentes.Any(actual =>
                                            SonActividadesProgramaIguales(
                                                actual,
                                                nueva)))
                                    .ToList();

                            if (importadas.Count == 0)
                            {
                                MessageBox.Show(
                                    "Todas las actividades del JSON ya existen en el programa.",
                                    "Importar programa",
                                    MessageBoxButton.OK,
                                    MessageBoxImage.Information);
                                return;
                            }
                        }
                    }

                    DatabaseHelper.ImportarProgramaVisita(
                        _congreCodigo,
                        mesReferencia,
                        importadas,
                        reemplazar);

                    ActualizarUI_MesPrograma();

                    string resumen =
                        $"Se han importado {importadas.Count} actividades.";

                    if (avisos.Count > 0)
                    {
                        resumen +=
                            "\n\nAvisos:\n• "
                            + string.Join(
                                "\n• ",
                                avisos.Take(8));

                        if (avisos.Count > 8)
                        {
                            resumen +=
                                $"\n• … y {avisos.Count - 8} aviso(s) más.";
                        }
                    }

                    MessageBox.Show(
                        resumen,
                        "Programa importado",
                        MessageBoxButton.OK,
                        avisos.Count == 0
                            ? MessageBoxImage.Information
                            : MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo importar el programa JSON.\n\n"
                    + ex.Message,
                    "Importar programa",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private static bool TryObtenerPropiedadJson(
            JsonElement elemento,
            out JsonElement valor,
            params string[] nombres)
        {
            if (elemento.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty propiedad in elemento.EnumerateObject())
                {
                    if (nombres.Any(n =>
                        string.Equals(
                            propiedad.Name,
                            n,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        valor = propiedad.Value;
                        return true;
                    }
                }
            }

            valor = default(JsonElement);
            return false;
        }

        private static string LeerTextoJson(
            JsonElement elemento,
            params string[] nombres)
        {
            if (!TryObtenerPropiedadJson(
                    elemento,
                    out JsonElement valor,
                    nombres))
            {
                return "";
            }

            if (valor.ValueKind == JsonValueKind.String)
            {
                return valor.GetString()?.Trim() ?? "";
            }

            if (valor.ValueKind == JsonValueKind.Null
                || valor.ValueKind == JsonValueKind.Undefined)
            {
                return "";
            }

            return valor.ToString().Trim();
        }

        private static double LeerNumeroJson(
            JsonElement elemento,
            params string[] nombres)
        {
            if (!TryObtenerPropiedadJson(
                    elemento,
                    out JsonElement valor,
                    nombres))
            {
                return 0;
            }

            if (valor.ValueKind == JsonValueKind.Number
                && valor.TryGetDouble(out double numero))
            {
                return numero;
            }

            string texto =
                valor.ValueKind == JsonValueKind.String
                    ? valor.GetString()
                    : valor.ToString();

            if (double.TryParse(
                    (texto ?? "").Replace(",", "."),
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out double resultado))
            {
                return resultado;
            }

            return 0;
        }

        private static string NormalizarDiaProgramaJson(
            string dia)
        {
            string valor =
                (dia ?? "")
                    .Trim()
                    .ToLowerInvariant();

            switch (valor)
            {
                case "miércoles":
                case "miercoles":
                    return "Miércoles";

                case "jueves":
                    return "Jueves";

                case "viernes":
                    return "Viernes";

                case "sábado":
                case "sabado":
                    return "Sábado";

                case "domingo":
                    return "Domingo";

                default:
                    return "";
            }
        }

        private static string NormalizarTipoProgramaJson(
            string tipo)
        {
            string valor =
                (tipo ?? "").Trim();

            if (string.IsNullOrWhiteSpace(valor))
            {
                return "";
            }

            string minusculas =
                valor.ToLowerInvariant();

            if (minusculas == "rsc")
                return "RSC";

            if (minusculas == "predicación"
                || minusculas == "predicacion")
                return "Predicación";

            if (minusculas == "visita de pastoreo"
                || minusculas == "pastoreo")
                return "Visita de pastoreo";

            if (minusculas == "comida")
                return "Comida";

            if (minusculas == "alojamiento")
                return "Alojamiento";

            if (minusculas == "otra"
                || minusculas == "otro")
                return "Otra";

            // Se permiten también descripciones personalizadas.
            return valor;
        }

        private static bool SonActividadesProgramaIguales(
            DatabaseHelper.ActividadPrograma a,
            DatabaseHelper.ActividadPrograma b)
        {
            if (a == null || b == null)
            {
                return false;
            }

            return
                string.Equals(
                    a.DiaSemana?.Trim(),
                    b.DiaSemana?.Trim(),
                    StringComparison.OrdinalIgnoreCase)
                &&
                string.Equals(
                    NormalizarResponsablePrograma(a.Responsable),
                    NormalizarResponsablePrograma(b.Responsable),
                    StringComparison.OrdinalIgnoreCase)
                &&
                string.Equals(
                    a.TipoActividad?.Trim() ?? "",
                    b.TipoActividad?.Trim() ?? "",
                    StringComparison.OrdinalIgnoreCase)
                &&
                string.Equals(
                    a.Hora?.Trim() ?? "",
                    b.Hora?.Trim() ?? "",
                    StringComparison.OrdinalIgnoreCase)
                &&
                a.CompaneroId == b.CompaneroId
                &&
                string.Equals(
                    a.Direccion?.Trim() ?? "",
                    b.Direccion?.Trim() ?? "",
                    StringComparison.OrdinalIgnoreCase);
        }


        private void BtnEliminarActividad_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is Button btn
                &&
                btn.Tag is BotonActividadUI ui
                &&
                ui.ActividadDB != null)
            {
                string descripcion =
                    string.IsNullOrWhiteSpace(ui.TipoActividad)
                        ? "esta actividad"
                        : $"'{ui.TipoActividad}'";

                if (MessageBox.Show(
                        $"¿Eliminar {descripcion} del {ui.Dia} a las {ui.Hora}?",
                        "Confirmar eliminación",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning)
                    != MessageBoxResult.Yes)
                {
                    return;
                }

                if (ui.ActividadDB.Id > 0)
                {
                    DatabaseHelper.EliminarActividadPrograma(
                        ui.ActividadDB.Id);
                }

                ActualizarUI_MesPrograma();
            }
        }


        private void BtnEditarActividad_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is Button btn
                &&
                btn.Tag is BotonActividadUI ui
                &&
                ui.ActividadDB != null)
            {
                var ventana =
                    new ProgramarActividadWindow(
                        ui.Responsable,
                        "General",
                        ui.Dia,
                        _congreCodigo,
                        _mesPrograma.ToString("yyyy-MM"),
                        ui.ActividadDB);

                ventana.Owner =
                    Window.GetWindow(this);

                if (ventana.ShowDialog() == true)
                {
                    ActualizarUI_MesPrograma();
                }
            }
        }


        // ==========================================
        // CREADORES DE MÓDULOS (MINISTERIO Y TERRITORIOS)
        // ==========================================
        private async Task ProcesarColumnasYDatosDinamicos(DateTime[] meses, List<Persona> listadoHermanos)
        {
            while (TablaVisitas.Columns.Count > 1)
            {
                TablaVisitas.Columns.RemoveAt(1);
            }

            var estiloIzquierda = new Style(typeof(TextBlock));
            estiloIzquierda.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            estiloIzquierda.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Left));
            estiloIzquierda.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left));

            string[] shortMonths = { "Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic" };

            var baseCellStyle = new Style(typeof(DataGridCell));
            baseCellStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            baseCellStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            baseCellStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 0, 0, 0)));

            for (int i = 0; i < 6; i++)
            {
                var estiloCeldaConTooltip = new Style(typeof(DataGridCell), baseCellStyle);
                var bindingNotas = new Binding($"NotasM{i + 1}");

                estiloCeldaConTooltip.Setters.Add(new Setter(ToolTipService.ToolTipProperty, bindingNotas));
                estiloCeldaConTooltip.Setters.Add(new Setter(ToolTipService.ShowDurationProperty, 15000));

                var triggerNull = new DataTrigger { Binding = bindingNotas, Value = null };
                triggerNull.Setters.Add(new Setter(ToolTipService.IsEnabledProperty, false));
                var triggerVacio = new DataTrigger { Binding = bindingNotas, Value = "" };
                triggerVacio.Setters.Add(new Setter(ToolTipService.IsEnabledProperty, false));

                estiloCeldaConTooltip.Triggers.Add(triggerNull);
                estiloCeldaConTooltip.Triggers.Add(triggerVacio);

                // Cada celda: horas del mes y, debajo, la diferencia con
                // el ritmo (azul si va adelantado, rojo si atrasado).
                string plantillaXaml =
                    "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\">" +
                        "<StackPanel VerticalAlignment=\"Center\">" +
                            "<TextBlock Text=\"{Binding ActividadM" + (i + 1) + "}\" Foreground=\"{Binding ColorM" + (i + 1) + "}\" VerticalAlignment=\"Center\" />" +
                            "<TextBlock Text=\"{Binding DiferenciaM" + (i + 1) + "}\" Foreground=\"{Binding ColorDiferenciaM" + (i + 1) + "}\" FontSize=\"9.5\" Margin=\"0,-2,0,0\">" +
                                "<TextBlock.Style>" +
                                    "<Style TargetType=\"TextBlock\">" +
                                        "<Setter Property=\"Visibility\" Value=\"Visible\" />" +
                                        "<Style.Triggers>" +
                                            "<DataTrigger Binding=\"{Binding DiferenciaM" + (i + 1) + "}\" Value=\"\">" +
                                                "<Setter Property=\"Visibility\" Value=\"Collapsed\" />" +
                                            "</DataTrigger>" +
                                        "</Style.Triggers>" +
                                    "</Style>" +
                                "</TextBlock.Style>" +
                            "</TextBlock>" +
                        "</StackPanel>" +
                    "</DataTemplate>";

                var plantillaMes =
                    (DataTemplate)System.Windows.Markup.XamlReader.Parse(plantillaXaml);

                TablaVisitas.Columns.Add(new DataGridTemplateColumn
                {
                    Header = $"{shortMonths[meses[i].Month - 1]} {meses[i].ToString("yy")}",
                    CellTemplate = plantillaMes,
                    Width = new DataGridLength(7, DataGridLengthUnitType.Star),
                    CellStyle = estiloCeldaConTooltip
                });
            }

            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "CBs", Binding = new Binding("CursosUltimoMes"), Width = new DataGridLength(5, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "A/SM", Binding = new Binding("Nombramiento"), Width = new DataGridLength(7, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "Prec", Binding = new Binding("Servicio"), Width = new DataGridLength(7, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "Edad", Binding = new Binding("Edad"), Width = new DataGridLength(5, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "Baut.", Binding = new Binding("AniosBautizado"), Width = new DataGridLength(6, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "Sexo", Binding = new Binding("Sexo"), Width = new DataGridLength(7, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });
            TablaVisitas.Columns.Add(new DataGridTextColumn { Header = "Terrs.", Binding = new Binding("TerritoriosTrabajados"), Width = new DataGridLength(6, DataGridLengthUnitType.Star), ElementStyle = estiloIzquierda });

            var colAcciones = new DataGridTemplateColumn
            {
                Header = "Acción",
                Width = new DataGridLength(7, DataGridLengthUnitType.Star),
                MinWidth = 92,
                CellTemplate = (DataTemplate)this.FindResource("BotonEditarTemplate")
            };
            TablaVisitas.Columns.Add(colAcciones);

            AjustarVisibilidadColumnas(this.ActualWidth);

            var territoriosBD = DatabaseHelper.ObtenerTerritoriosDeVisita(_congreCodigo, MesVisita, EsPasada).Registros;
            var filasGrid = new List<FilaVisitaPublisher>();

            _idsInactivos.Clear();

            DateTime mesInicioVisualizado = meses[0];
            DateTime mesReferenciaGrid = meses[5];
            DateTime mesFinVisualizado = mesReferenciaGrid.AddMonths(1).AddDays(-1);

            string anioServicioGrid = (mesReferenciaGrid.Month >= 9) ? (mesReferenciaGrid.Year + 1).ToString() : mesReferenciaGrid.Year.ToString();
            int mesesTranscurridos = (mesReferenciaGrid.Month >= 9) ? mesReferenciaGrid.Month - 8 : mesReferenciaGrid.Month + 4;

            string[] nombresMesesJson = { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

            int statPersonas = 0, statNoBautizados = 0, statAncianos = 0, statSiervos = 0;
            int statPrecReg = 0, statPrecEsp = 0, statAuxiliares = 0, statBautizados6m = 0;
            int statIrregulares = 0, statCursos = 0;
            int statHombres = 0, statMujeres = 0, statAuxiliaresMesActual = 0;
            List<double> statEdades = new List<double>();

            // Las instantáneas históricas conservan los datos ministeriales del mes,
            // pero los datos de identidad se muestran desde la ficha raíz actual.
            var personasActualesPorId =
                DatabaseHelper
                    .ObtenerPersonasPorCongregacion(_congreCodigo)
                    .ToDictionary(
                        p => p.Id,
                        p => p);

            // Toda la actividad de la congregación en una sola consulta
            // (antes se hacía una por persona: cientos por carga).
            var idsActividad =
                listadoHermanos
                    .Select(h => (int)(h.PersonaRaizId > 0 ? h.PersonaRaizId : h.Id))
                    .Distinct()
                    .ToList();

            var actividadesPorPersona =
                DatabaseHelper.ObtenerActividadesPorPersonas(idsActividad);

            var requisitosPersonales =
                DatabaseHelper.ObtenerRequisitosPersonales();

            var conInstantanea =
                DatabaseHelper.ObtenerRaicesConInstantanea(
                    _congreCodigo,
                    _mesMinisterio.ToString("yyyy-MM"));

            foreach (var h in listadoHermanos)
            {
                DateTime? fElim = ParsearFecha(h.FechaEliminacion);
                if (fElim.HasValue && new DateTime(fElim.Value.Year, fElim.Value.Month, 1) < mesReferenciaGrid) continue;

                DateTime? fCrea = ParsearFecha(h.FechaCreacion);

                // Las personas creadas manualmente en SCCosmos pueden no tener
                // cuenta de JW (NombreJWHub/EmailJW vacíos). En ese caso
                // FechaCreacion es la fecha de alta técnica en la aplicación, no
                // necesariamente la fecha en que empezaron a formar parte de la
                // congregación. No debemos ocultarlas de la página de visita.
                bool personaSinCuentaJW =
                    string.IsNullOrWhiteSpace(h.NombreJWHub)
                    && string.IsNullOrWhiteSpace(h.EmailJW);

                if (!personaSinCuentaJW
                    && !conInstantanea.Contains(h.PersonaRaizId > 0 ? h.PersonaRaizId : h.Id)
                    && fCrea.HasValue
                    && new DateTime(fCrea.Value.Year, fCrea.Value.Month, 1) > mesReferenciaGrid)
                {
                    continue;
                }

                int idRaizActual =
                    h.PersonaRaizId > 0
                        ? h.PersonaRaizId
                        : h.Id;

                personasActualesPorId.TryGetValue(
                    idRaizActual,
                    out Persona personaActual);

                string nombreLimpio =
                    !string.IsNullOrWhiteSpace(personaActual?.Nombre)
                        ? personaActual.Nombre.Trim()
                        : (!string.IsNullOrWhiteSpace(h.Nombre) ? h.Nombre.Trim() : "");

                string nombreComunLimpio =
                    !string.IsNullOrWhiteSpace(personaActual?.NombreComun)
                        ? personaActual.NombreComun.Trim()
                        : (!string.IsNullOrWhiteSpace(h.NombreComun)
                            ? h.NombreComun.Trim()
                            : nombreLimpio);

                string jwHubLimpio =
                    !string.IsNullOrWhiteSpace(personaActual?.NombreJWHub)
                        ? personaActual.NombreJWHub.Trim()
                        : (!string.IsNullOrWhiteSpace(h.NombreJWHub)
                            ? h.NombreJWHub.Trim()
                            : "");

                string nombramientoLimpio = !string.IsNullOrWhiteSpace(h.Nombramiento) ? h.Nombramiento.Trim() : "";
                string servicioLimpio = !string.IsNullOrWhiteSpace(h.Servicio) ? h.Servicio.Trim() : "";
                string sexoLimpio = !string.IsNullOrWhiteSpace(h.Sexo) ? h.Sexo.Trim() : "-";

                bool esPrec = !string.IsNullOrWhiteSpace(servicioLimpio) && (servicioLimpio.ToLower().Contains("precursor") || servicioLimpio.ToLower().Contains("misionero"));

                long idParaActividad = h.PersonaRaizId > 0 ? h.PersonaRaizId : h.Id;
                var informesHistoricos =
                    actividadesPorPersona.TryGetValue((int)idParaActividad, out var informesPersona)
                        ? informesPersona
                        : new List<ActividadMensual>();
                int conteoDevueltos = 0;

                foreach (var t in territoriosBD)
                {
                    // En el registro de una visita anterior, con el nombre que tenía entonces.
                    if ((string.Equals(t.NombreVinculado?.Trim(), nombreLimpio, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(t.NombreVinculado?.Trim(), h.Nombre?.Trim(), StringComparison.OrdinalIgnoreCase))
                        && !string.IsNullOrWhiteSpace(t.FechaCompletado))
                    {
                        DateTime? fechaComp = ParsearFecha(t.FechaCompletado);
                        if (fechaComp.HasValue && fechaComp.Value >= mesInicioVisualizado && fechaComp.Value <= mesFinVisualizado) conteoDevueltos++;
                    }
                }

                DateTime? fn = ParsearFecha(h.FechaNacimiento);
                DateTime? fb = ParsearFecha(h.FechaBautismo);
                double edadNumerica = fn.HasValue ? Math.Round((DiaReferencia - fn.Value).TotalDays / 365.2425, 1) : 0;
                double bautNumerica = fb.HasValue ? Math.Round((DiaReferencia - fb.Value).TotalDays / 365.2425, 1) : 0;

                // ── PUBLICADOR INACTIVO ────────────────────────────
                // Se considera inactivo quien lleva 6 meses seguidos sin
                // informar actividad (ni horas ni participación). No se
                // aplica a fichas creadas dentro de esos 6 meses.
                bool reportoActividad = false;

                for (int i = 0; i < 6; i++)
                {
                    string ms = nombresMesesJson[meses[i].Month - 1];
                    string ys = (meses[i].Month >= 9)
                        ? (meses[i].Year + 1).ToString()
                        : meses[i].Year.ToString();

                    var reg = informesHistoricos.FirstOrDefault(
                        x => x.Mes.ToLower() == ms && x.AnioServicio == ys);

                    if (reg == null)
                    {
                        continue;
                    }

                    string horasRaw = (reg.Horas ?? "").Replace(" ", "").Trim();
                    bool tieneHoras = !string.IsNullOrEmpty(horasRaw)
                        && horasRaw != "0" && horasRaw != "0.0" && horasRaw != "0,0";

                    if (tieneHoras || reg.Participacion)
                    {
                        reportoActividad = true;
                        break;
                    }
                }

                bool fichaReciente = fCrea.HasValue
                    && new DateTime(fCrea.Value.Year, fCrea.Value.Month, 1) > mesInicioVisualizado;

                // Sin ningún registro histórico no se puede saber si está
                // inactivo (p. ej. fichas que solo existen en JW Hub): se
                // deja como activo y solo se marca inactivo a quien tenía
                // actividad y lleva 6 meses sin informar nada.
                bool tieneHistorial = informesHistoricos.Count > 0;

                bool esInactivo = tieneHistorial && !reportoActividad && !fichaReciente;

                if (esInactivo)
                {
                    _idsInactivos.Add(idRaizActual);
                }

                // Los inactivos no cuentan en las estadísticas ni en el
                // número de publicadores activos.
                if (h.Grupo > 0 && !esInactivo)
                {
                    statPersonas++;
                    if (sexoLimpio.Equals("Hombre", StringComparison.OrdinalIgnoreCase)) statHombres++;
                    if (sexoLimpio.Equals("Mujer", StringComparison.OrdinalIgnoreCase)) statMujeres++;
                    if (!fb.HasValue) statNoBautizados++;
                    else if (fb.Value >= mesInicioVisualizado && fb.Value <= mesFinVisualizado) statBautizados6m++;

                    if (fn.HasValue && fn.Value.Year > 1900 && edadNumerica > 0 && edadNumerica <= 120) statEdades.Add(edadNumerica);

                    string nomb = nombramientoLimpio.ToLower();
                    if (nomb.Contains("anciano")) statAncianos++;
                    if (nomb.Contains("siervo") || nomb.Contains("ministerial")) statSiervos++;

                    string serv = servicioLimpio.ToLower();
                    if (serv.Contains("precursor regular")) statPrecReg++;
                    if (serv.Contains("especial") || serv.Contains("misionero")) statPrecEsp++;

                    bool esIrregular = false;
                    bool hizoAux = false;

                    for (int i = 0; i < 6; i++)
                    {
                        string ms = nombresMesesJson[meses[i].Month - 1];
                        string ys = (meses[i].Month >= 9) ? (meses[i].Year + 1).ToString() : meses[i].Year.ToString();
                        var regInfo = informesHistoricos.FirstOrDefault(x => x.Mes.ToLower() == ms && x.AnioServicio == ys);

                        if (regInfo == null) esIrregular = true;
                        else
                        {
                            string rawHoras = regInfo.Horas?.Replace(" ", "").Trim();
                            bool tieneHoras = !string.IsNullOrEmpty(rawHoras) && rawHoras != "0" && rawHoras != "0.0" && rawHoras != "0,0";
                            if (!tieneHoras && !regInfo.Participacion) esIrregular = true;
                            if (regInfo.PrecursorAuxiliar) hizoAux = true;
                        }
                    }
                    if (esIrregular) statIrregulares++;
                    if (hizoAux) statAuxiliares++;

                    string msUlt = nombresMesesJson[mesReferenciaGrid.Month - 1];
                    string ysUlt = (mesReferenciaGrid.Month >= 9) ? (mesReferenciaGrid.Year + 1).ToString() : mesReferenciaGrid.Year.ToString();
                    var regUlt = informesHistoricos.FirstOrDefault(x => x.Mes.ToLower() == msUlt && x.AnioServicio == ysUlt);
                    if (regUlt != null)
                    {
                        if (int.TryParse(regUlt.CursosBiblicos?.Replace(" ", "").Trim(), out int cbMesUlt)) statCursos += cbMesUlt;
                        if (regUlt.PrecursorAuxiliar) statAuxiliaresMesActual++;
                    }
                }

                bool esPrecursorRegular =
                    RequisitoPrecursor.EsPrecursorRegular(servicioLimpio);

                requisitosPersonales.TryGetValue(
                    (int)idParaActividad,
                    out var requisitoPersonal);

                int requisitoAnual =
                    RequisitoPrecursor.RequisitoAnual(
                        servicioLimpio,
                        sexoLimpio,
                        fn,
                        mesReferenciaGrid,
                        requisitoPersonal.RequisitoFijado,
                        requisitoPersonal.SaludDelicada);

                // Todos los nombres parten del mismo margen/alineación.
                // La condición de precursor se representa con negrita en XAML,
                // no añadiendo espacios al texto.
                string nombreMostrar = nombreComunLimpio;

                string tooltipAlerta = null;

                var act1 = LocalizarActividadMes(informesHistoricos, meses[0]);
                var act2 = LocalizarActividadMes(informesHistoricos, meses[1]);
                var act3 = LocalizarActividadMes(informesHistoricos, meses[2]);
                var act4 = LocalizarActividadMes(informesHistoricos, meses[3]);
                var act5 = LocalizarActividadMes(informesHistoricos, meses[4]);
                var act6 = LocalizarActividadMes(informesHistoricos, meses[5]);

                // Adelanto o atraso acumulado en el año de servicio hasta cada
                // mes (solo precursores y misioneros con requisito).
                DateTime? inicioPrecursor =
                    ParsearFecha(h.FechaInicioPrec);

                var acum1 = CrearDiferenciaMes(informesHistoricos, meses[0], requisitoAnual, esPrecursorRegular, inicioPrecursor);
                var acum2 = CrearDiferenciaMes(informesHistoricos, meses[1], requisitoAnual, esPrecursorRegular, inicioPrecursor);
                var acum3 = CrearDiferenciaMes(informesHistoricos, meses[2], requisitoAnual, esPrecursorRegular, inicioPrecursor);
                var acum4 = CrearDiferenciaMes(informesHistoricos, meses[3], requisitoAnual, esPrecursorRegular, inicioPrecursor);
                var acum5 = CrearDiferenciaMes(informesHistoricos, meses[4], requisitoAnual, esPrecursorRegular, inicioPrecursor);
                var acum6 = CrearDiferenciaMes(informesHistoricos, meses[5], requisitoAnual, esPrecursorRegular, inicioPrecursor);

                var nuevaFila = new FilaVisitaPublisher
                {
                    PersonaId = h.Id,
                    PersonaRaizId = h.PersonaRaizId,
                    Nombre = nombreLimpio,
                    NombreComun = nombreComunLimpio,
                    NombreVisual = nombreMostrar,
                    AlertaTooltip = tooltipAlerta,
                    NombreJWHub = jwHubLimpio,
                    Grupo = h.Grupo,
                    Nombramiento = nombramientoLimpio,
                    Servicio = servicioLimpio,
                    EsPrecursor = esPrec,
                    EsInactivo = esInactivo,
                    Edad = (fn.HasValue && fn.Value.Year > 1900 && edadNumerica > 0 && edadNumerica <= 120) ? edadNumerica.ToString("0.0") : "-",
                    AniosBautizado = (fb.HasValue && fb.Value.Year > 1900 && bautNumerica > 0 && bautNumerica <= 120) ? bautNumerica.ToString("0.0") : "-",
                    Sexo = sexoLimpio,
                    FechaNacimientoReal = fn ?? DateTime.MaxValue,
                    Foto = personaActual?.Foto ?? h.Foto,

                    ActividadM1 = act1.Valor,
                    NotasM1 = act1.Notas,
                    ColorM1 = act1.ColorValor,
                    ActividadM2 = act2.Valor,
                    NotasM2 = act2.Notas,
                    ColorM2 = act2.ColorValor,
                    ActividadM3 = act3.Valor,
                    NotasM3 = act3.Notas,
                    ColorM3 = act3.ColorValor,
                    ActividadM4 = act4.Valor,
                    NotasM4 = act4.Notas,
                    ColorM4 = act4.ColorValor,
                    ActividadM5 = act5.Valor,
                    NotasM5 = act5.Notas,
                    ColorM5 = act5.ColorValor,
                    ActividadM6 = act6.Valor,
                    NotasM6 = act6.Notas,
                    ColorM6 = act6.ColorValor,

                    DiferenciaM1 = acum1.Texto,
                    ColorDiferenciaM1 = acum1.Color,
                    DiferenciaM2 = acum2.Texto,
                    ColorDiferenciaM2 = acum2.Color,
                    DiferenciaM3 = acum3.Texto,
                    ColorDiferenciaM3 = acum3.Color,
                    DiferenciaM4 = acum4.Texto,
                    ColorDiferenciaM4 = acum4.Color,
                    DiferenciaM5 = acum5.Texto,
                    ColorDiferenciaM5 = acum5.Color,
                    DiferenciaM6 = acum6.Texto,
                    ColorDiferenciaM6 = acum6.Color,

                    CursosUltimoMes = string.IsNullOrWhiteSpace(act6.Cursos) || act6.Cursos.Trim() == "0" ? "-" : act6.Cursos.Trim(),
                    TerritoriosTrabajados = conteoDevueltos.ToString()
                };
                filasGrid.Add(nuevaFila);
            }

            _totalPublicadoresActivos = statPersonas;

            var estadisticasUI = new EstadisticasInformacion
            {
                TotalPersonas = statPersonas,
                TotalHombres = statHombres,
                TotalMujeres = statMujeres,
                NoBautizados = statNoBautizados,
                Ancianos = statAncianos,
                SiervosMinisteriales = statSiervos,
                PrecursoresRegulares = statPrecReg,
                PrecursoresEspeciales = statPrecEsp,
                AuxiliaresMesEscogido = statAuxiliaresMesActual,
                Auxiliares6Meses = statAuxiliares,
                BautizadosRecientes = statBautizados6m,
                Irregulares = statIrregulares,
                MediaEdad = statEdades.Any() ? statEdades.Average().ToString("F1") : "0.0",
                TotalCursos = statCursos,
                MediaCursos = statPersonas > 0 ? ((double)statCursos / statPersonas).ToString("0.00") : "0.00"
            };

            var panelVista = this.FindName("PanelEstadisticas") as FrameworkElement;
            if (panelVista != null) panelVista.DataContext = estadisticasUI;

            _filasVisitasGlobal = filasGrid.OrderBy(f => (f.NombreComun ?? "").Replace("(", "").Replace(")", "").Trim()).ThenBy(f => f.FechaNacimientoReal).ToList();

            // Cada grupo muestra cuántas personas ACTIVAS tiene (también
            // «SIN ASIGNAR»). Los inactivos van en un bloque aparte al
            // final y no suman en ningún grupo.
            var activos = _filasVisitasGlobal
                .Where(f => !f.EsInactivo)
                .ToList();

            var gruposUnicos = activos
                .GroupBy(f => f.GrupoPredicacion)
                .Select(g => new GrupoVisitaUI
                {
                    Nombre = g.Key,
                    Cantidad = g.Count()
                })
                .OrderBy(g => g.Nombre == "SIN ASIGNAR" ? 1 : 0)
                .ThenBy(g => g.Nombre)
                .ToList();

            // Los inactivos van dentro de su grupo (y de «SIN ASIGNAR»),
            // al final de la tabla y bajo su propio apartado.
            TabGrupos.SelectionChanged -= TabGrupos_SelectionChanged;

            // El grupo que estaba elegido, por su nombre: al cambiar la lista se
            // pierde la selección (y antes se volvía siempre al primero al cambiar
            // de mes o guardar a alguien).
            string grupoAnterior = (TabGrupos.SelectedItem as GrupoVisitaUI)?.Nombre;
            int indiceAnterior = TabGrupos.SelectedIndex;

            TabGrupos.ItemsSource = gruposUnicos;

            // El índice se fija con el manejador desconectado y se aplica el
            // filtro UNA sola vez (antes se hacía dos: una por el cambio de
            // índice y otra a mano, duplicando el trabajo de la tabla).
            if (gruposUnicos.Count > 0)
            {
                int idx = grupoAnterior is null ? -1 : gruposUnicos.FindIndex(g => g.Nombre == grupoAnterior);
                if (idx < 0) idx = indiceAnterior >= 0 && indiceAnterior < gruposUnicos.Count ? indiceAnterior : 0;

                TabGrupos.SelectedIndex = idx;
            }

            TabGrupos.SelectionChanged += TabGrupos_SelectionChanged;

            if (gruposUnicos.Count > 0)
            {
                AplicarFiltrosMinisterio();
            }
            else
            {
                TablaVisitas.ItemsSource = null;
            }
        }

        private void CargarGruposPredicacion(List<Persona> listadoHermanos)
        {
            var estadisticas = listadoHermanos
                .Where(p => p.Grupo > 0)
                // Los publicadores inactivos no cuentan en las
                // estadísticas de los grupos.
                .Where(p => !_idsInactivos.Contains(p.PersonaRaizId > 0 ? p.PersonaRaizId : p.Id))
                .GroupBy(p => p.Grupo)
                .Select(g => new EstadisticasGrupo
                {
                    NumeroGrupo = g.Key,
                    NumPublicadores = g.Count(),
                    NumPrecursores = g.Count(p => !string.IsNullOrWhiteSpace(p.Servicio) && (p.Servicio.ToLower().Contains("precursor") || p.Servicio.ToLower().Contains("misionero"))),
                    NumAncianos = g.Count(p => !string.IsNullOrWhiteSpace(p.Nombramiento) && p.Nombramiento.ToLower().Contains("anciano")),
                    NumSM = g.Count(p => !string.IsNullOrWhiteSpace(p.Nombramiento) && (p.Nombramiento.ToLower().Contains("siervo") || p.Nombramiento.ToLower().Contains("ministerial")))
                })
                .OrderBy(g => g.NumeroGrupo)
                .ToList();

            if (GraficoGrupos != null) GraficoGrupos.ItemsSource = estadisticas;
        }

        private void TabGrupos_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            AplicarFiltrosMinisterio();
        }

        private void TxtBuscarMinisterio_TextChanged(object sender, TextChangedEventArgs e)
        {
            // Igual que en la página Personas: se espera a que el usuario
            // deje de escribir antes de filtrar (escribir letra a letra
            // bloqueaba la página).
            if (_timerBusquedaMinisterio == null) return;

            _timerBusquedaMinisterio.Stop();
            _timerBusquedaMinisterio.Start();
        }

        private void TimerBusquedaMinisterio_Tick(object sender, EventArgs e)
        {
            _timerBusquedaMinisterio.Stop();

            _busquedaMinisterio = TxtBuscarMinisterio?.Text?.Trim() ?? "";
            AplicarFiltrosMinisterio();
        }

        private void AplicarFiltrosMinisterio()
        {
            if (TablaVisitas == null) return;

            IEnumerable<FilaVisitaPublisher> consulta = _filasVisitasGlobal;

            string busqueda = NormalizarTextoBusquedaMinisterio(_busquedaMinisterio);

            // Si hay búsqueda, se mira en TODOS los grupos (no solo en el
            // que esté seleccionado).
            if (!string.IsNullOrWhiteSpace(busqueda))
            {
                consulta = consulta.Where(f =>
                    ContieneBusquedaMinisterio(f.NombreComun, busqueda) ||
                    ContieneBusquedaMinisterio(f.Nombre, busqueda) ||
                    ContieneBusquedaMinisterio(f.NombreJWHub, busqueda));
            }
            else if (TabGrupos?.SelectedItem is GrupoVisitaUI grupoSeleccionado)
            {
                // Los inactivos del grupo se muestran también, pero en un
                // apartado aparte al final de la tabla.
                consulta = consulta.Where(f =>
                    string.Equals(
                        f.GrupoPredicacion,
                        grupoSeleccionado.Nombre,
                        StringComparison.OrdinalIgnoreCase));
            }

            // Activos primero y, debajo, los inactivos bajo su cabecera.
            var lista = consulta
                .OrderBy(f => f.EsInactivo)
                .ThenBy(f => f.NombreComun ?? "", StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(f => f.FechaNacimientoReal)
                .ToList();

            var vista = System.Windows.Data.CollectionViewSource
                .GetDefaultView(lista);

            vista.GroupDescriptions.Clear();

            if (lista.Any(f => f.EsInactivo)
                && string.IsNullOrWhiteSpace(busqueda))
            {
                vista.GroupDescriptions.Add(
                    new System.Windows.Data.PropertyGroupDescription("SeccionTabla"));
            }

            TablaVisitas.ItemsSource = vista;

            // Al cambiar las columnas y las filas hay que recalcular los
            // anchos (con estrellas) una vez la tabla ya está maquetada; si
            // no, las últimas columnas se salen por la derecha. Se hace una
            // sola vez (antes se lanzaba dos veces por el doble filtro).
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (TablaVisitas == null) return;

                TablaVisitas.UpdateLayout();

                foreach (var col in TablaVisitas.Columns)
                {
                    if (col.Width.UnitType != DataGridLengthUnitType.Star)
                    {
                        continue;
                    }

                    var anchoActual = col.Width;
                    col.Width = new DataGridLength(0);
                    col.Width = anchoActual;
                }
            }), DispatcherPriority.Loaded);
        }

        private static bool ContieneBusquedaMinisterio(string texto, string busquedaNormalizada)
        {
            if (string.IsNullOrWhiteSpace(texto) || string.IsNullOrWhiteSpace(busquedaNormalizada)) return false;
            return NormalizarTextoBusquedaMinisterio(texto).Contains(busquedaNormalizada);
        }

        private static string NormalizarTextoBusquedaMinisterio(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "";

            string normalizado = texto.Trim().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();

            foreach (char c in normalizado)
            {
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(c);
                if (cat != UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToUpperInvariant(c));
            }

            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private bool PersonaVisibleEnMesMinisterio(
            Persona persona,
            DateTime mesReferencia)
        {
            if (persona == null) return false;

            DateTime mesRef =
                new DateTime(
                    mesReferencia.Year,
                    mesReferencia.Month,
                    1);

            DateTime? fElim =
                ParsearFecha(
                    persona.FechaEliminacion);

            if (fElim.HasValue
                && new DateTime(
                    fElim.Value.Year,
                    fElim.Value.Month,
                    1) < mesRef)
            {
                return false;
            }

            DateTime? fCrea =
                ParsearFecha(
                    persona.FechaCreacion);

            bool personaSinCuentaJW =
                string.IsNullOrWhiteSpace(
                    persona.NombreJWHub)
                &&
                string.IsNullOrWhiteSpace(
                    persona.EmailJW);

            if (!personaSinCuentaJW
                && fCrea.HasValue
                && new DateTime(
                    fCrea.Value.Year,
                    fCrea.Value.Month,
                    1) > mesRef)
            {
                return false;
            }

            return true;
        }

        private async Task CargarTerritorios(
            int anioServicio,
            DateTime inicioAnioServicio,
            DateTime finAnioServicio,
            List<Persona> personasMes)
        {
            // Los de esta visita. De solo lectura si ya se ha importado el registro de otra posterior.
            var (listaPlana, soloLectura) =
                DatabaseHelper
                    .ObtenerTerritoriosDeVisita(
                        _congreCodigo,
                        MesVisita,
                        EsPasada);

            TxtTerritoriosGuardados.Visibility = soloLectura && listaPlana.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            ColumnaAccionesTerritorios.Visibility = soloLectura ? Visibility.Collapsed : Visibility.Visible;

            // Los territorios se muestran por orden de alta en la BBDD.
            // Como cada territorio puede tener varias asignaciones, usamos el
            // menor Id de sus registros como posición de creación del territorio.
            var grupos =
                listaPlana
                    .GroupBy(
                        t =>
                            t.Nombre)
                    .OrderBy(
                        g =>
                            g.Min(t => t.Id))
                    .ToList();

            // Mismo conjunto histórico que Ministerio, pero nombres actuales de la raíz.
            var personasActualesTerritorio =
                DatabaseHelper
                    .ObtenerPersonasPorCongregacion(_congreCodigo)
                    .ToDictionary(
                        p => p.Id,
                        p => p);

            DateTime mesReferenciaPersonas =
                new DateTime(
                    _mesMinisterio.Year,
                    _mesMinisterio.Month,
                    1);

            var personasS21Disponibles =
                personasMes
                    .Where(
                        p =>
                            PersonaVisibleEnMesMinisterio(
                                p,
                                mesReferenciaPersonas))
                    .Where(
                        p =>
                            p.Grupo > 0
                            ||
                            string.IsNullOrWhiteSpace(
                                p.NombreJWHub)
                            ||
                            p.Nombre !=
                                p.NombreJWHub)
                    .Select(
                        p =>
                        {
                            int idRaiz =
                                p.PersonaRaizId > 0
                                    ? p.PersonaRaizId
                                    : p.Id;

                            personasActualesTerritorio.TryGetValue(
                                idRaiz,
                                out Persona actual);

                            string nombreActual =
                                !string.IsNullOrWhiteSpace(actual?.Nombre)
                                    ? actual.Nombre.Trim()
                                    : (p.Nombre?.Trim() ?? "");

                            string nombreComunActual =
                                !string.IsNullOrWhiteSpace(actual?.NombreComun)
                                    ? actual.NombreComun.Trim()
                                    : (p.NombreComun?.Trim() ?? "");

                            string nombreJwActual =
                                !string.IsNullOrWhiteSpace(actual?.NombreJWHub)
                                    ? actual.NombreJWHub.Trim()
                                    : (p.NombreJWHub?.Trim() ?? "");

                            return new OpcionPersonaTerritorio
                            {
                                PersonaId = idRaiz,
                                NombreS21 = nombreActual,
                                NombreComun = nombreComunActual,
                                NombreJWHub = nombreJwActual
                            };
                        })
                    .Where(
                        p =>
                            !string.IsNullOrWhiteSpace(
                                p.NombreS21))
                    .GroupBy(
                        p =>
                            p.PersonaId > 0
                                ? $"ID:{p.PersonaId}"
                                : $"NOMBRE:{p.NombreS21}",
                        StringComparer.OrdinalIgnoreCase)
                    .Select(
                        g => g.First())
                    .OrderBy(
                        p => p.NombreVisible,
                        StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(
                        p =>
                            p.NombreS21,
                        StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

            personasS21Disponibles.Insert(
                0,
                new OpcionPersonaTerritorio
                {
                    NombreS21 = VinculoTerritorio.SinAsignar,
                    NombreComun = ""
                });

            var filasGrid =
                new List<FilaTablaTerritorio>();


            // Para un año pasado, las estadísticas se calculan
            // al 31 de agosto. Para el año de servicio actual,
            // se calculan hasta hoy (en una visita pasada, hasta ella).
            DateTime fechaCorte;

            if (DiaReferencia <
                inicioAnioServicio)
            {
                fechaCorte =
                    inicioAnioServicio;
            }
            else if (DiaReferencia >
                     finAnioServicio)
            {
                fechaCorte =
                    finAnioServicio;
            }
            else
            {
                fechaCorte =
                    DiaReferencia;
            }


            // "Últimos 6 meses" es una ventana móvil real respecto a la fecha
            // de corte. Puede atravesar el 1 de septiembre y, por tanto, incluir
            // devoluciones del año de servicio anterior si siguen estando dentro
            // de esos seis meses. Esta estadística es independiente de la tarjeta
            // "trabajados en el año de servicio", que sí se limita a septiembre-agosto.
            DateTime inicioUltimos6Meses =
                fechaCorte.AddMonths(-6).AddDays(1);

            // Mostramos de forma explícita la fecha a la que se refiere
            // "Trabajándose en...".
            if (TxtEtiquetaTerritoriosEnCurso != null)
            {
                string mesCorte = fechaCorte.ToString("MMM yyyy", new CultureInfo("es-ES"));
                if (!string.IsNullOrEmpty(mesCorte))
                {
                    mesCorte = char.ToUpper(mesCorte[0]) + mesCorte.Substring(1);
                }
                TxtEtiquetaTerritoriosEnCurso.Text = $"Trabajándose en {mesCorte}";
            }


            DateTime fecha4MesesAntes =
                fechaCorte.AddMonths(-4);


            int totalTerritorios =
                0;

            int trabajados6Meses =
                0;

            int trabajadosAnioServicio =
                0;

            int trabajandoseAhora =
                0;

            int caducados =
                0;

            int sinTrabajar1Ano =
                0;

            int sinTrabajar2Anos =
                0;


            var cacheFuzzy =
                new Dictionary<string, string>();

            foreach (var grupo
                     in grupos)
            {
                var asignaciones =
                    grupo
                        .ToList();


                DateTime? fechaCreacion =
                    asignaciones
                        .Select(
                            a =>
                                ParsearFecha(
                                    a.FechaCreacion))
                        .Where(
                            f =>
                                f.HasValue)
                        .Select(
                            f =>
                                f.Value)
                        .DefaultIfEmpty(
                            DateTime.MinValue)
                        .Min();

                if (fechaCreacion ==
                    DateTime.MinValue)
                {
                    fechaCreacion =
                        null;
                }


                DateTime? fechaEliminacion =
                    asignaciones
                        .Select(
                            a =>
                                ParsearFecha(
                                    a.FechaEliminacion))
                        .Where(
                            f =>
                                f.HasValue)
                        .Select(
                            f =>
                                f.Value)
                        .DefaultIfEmpty(
                            DateTime.MaxValue)
                        .Min();

                if (fechaEliminacion ==
                    DateTime.MaxValue)
                {
                    fechaEliminacion =
                        null;
                }


                // Primero obtenemos los registros que realmente pertenecen
                // al año de servicio seleccionado. El año de servicio 2026,
                // por ejemplo, abarca del 01/09/2025 al 31/08/2026.
                var asignacionesAnio =
                    asignaciones
                        .Where(
                            a =>
                                AsignacionIntersecaRango(
                                    a,
                                    inicioAnioServicio,
                                    finAnioServicio))
                        .OrderBy(
                            a =>
                                ParsearFecha(
                                    a.FechaAsignado)
                                ??
                                ParsearFecha(
                                    a.FechaCompletado)
                                ??
                                DateTime.MinValue)
                        .ToList();


                // Un territorio debe aparecer y computar aunque no tenga
                // ninguna asignación dentro del año de servicio seleccionado.
                // FechaCreacion puede ser solo la fecha de importación a SCCosmos,
                // por lo que nunca la usamos para ocultar años históricos.
                // Sí respetamos una eliminación explícita anterior al periodo.
                if (fechaEliminacion.HasValue
                    && fechaEliminacion.Value.Date < inicioAnioServicio.Date)
                {
                    continue;
                }


                totalTerritorios++;


                DateTime? ultimaVez =
                    asignaciones
                        .Select(
                            a =>
                                ParsearFecha(
                                    a.FechaCompletado))
                        .Where(
                            f =>
                                f.HasValue
                                &&
                                f.Value.Date <=
                                fechaCorte.Date)
                        .Select(
                            f =>
                                (DateTime?)f.Value)
                        .OrderByDescending(
                            f =>
                                f)
                        .FirstOrDefault();


                var fila =
                    new FilaTablaTerritorio
                    {
                        Nombre =
                            grupo.Key,

                        UltimaVez =
                            ultimaVez.HasValue
                                ? ultimaVez.Value
                                    .ToString(
                                        "dd/MM/yyyy")
                                : (
                                    asignaciones
                                        .FirstOrDefault()
                                        ?.UltimaFechaCompletado
                                    ??
                                    ""
                                  ),

                        RegistrosAnioServicio =
                            asignacionesAnio
                                .Select(
                                    a =>
                                        CrearCeldaVuelta(
                                            a,
                                            personasS21Disponibles,
                                            cacheFuzzy,
                                            soloLectura))
                                .ToList()
                    };


                filasGrid.Add(
                    fila);


                bool trabajadoEn6Meses =
                    false;

                bool trabajadoEnAnio =
                    false;

                bool enCurso =
                    false;

                bool caducado =
                    false;

                // UltimaFechaCompletado del JSON puede contener una devolución
                // anterior que no exista como registro independiente en la lista
                // importada. La incorporamos para que las estadísticas móviles
                // puedan mirar correctamente al año de servicio anterior.
                DateTime? ultimaDevolucionValida =
                    asignaciones
                        .Select(a => ParsearFecha(a.UltimaFechaCompletado))
                        .Where(f => f.HasValue && f.Value.Date <= fechaCorte.Date)
                        .Select(f => (DateTime?)f.Value)
                        .OrderByDescending(f => f)
                        .FirstOrDefault();


                foreach (var asig
                         in asignaciones)
                {
                    DateTime? fAsig =
                        ParsearFecha(
                            asig.FechaAsignado);

                    DateTime? fComp =
                        ParsearFecha(
                            asig.FechaCompletado);

                    DateTime? fUltimaCompJson =
                        ParsearFecha(
                            asig.UltimaFechaCompletado);


                    // Las dos estadísticas de "trabajados" deben usar las
                    // mismas fuentes de fecha. FechaCompletado es la devolución
                    // del registro actual y UltimaFechaCompletado puede contener
                    // una devolución anterior que el S-13 no trae como fila
                    // independiente.
                    bool completadoEnAnio =
                        (fComp.HasValue
                         && fComp.Value.Date >= inicioAnioServicio.Date
                         && fComp.Value.Date <= fechaCorte.Date)
                        ||
                        (fUltimaCompJson.HasValue
                         && fUltimaCompJson.Value.Date >= inicioAnioServicio.Date
                         && fUltimaCompJson.Value.Date <= fechaCorte.Date);

                    if (completadoEnAnio)
                    {
                        trabajadoEnAnio = true;
                    }

                    bool completadoEn6Meses =
                        (fComp.HasValue
                         && fComp.Value.Date >= inicioUltimos6Meses.Date
                         && fComp.Value.Date <= fechaCorte.Date)
                        ||
                        (fUltimaCompJson.HasValue
                         && fUltimaCompJson.Value.Date >= inicioUltimos6Meses.Date
                         && fUltimaCompJson.Value.Date <= fechaCorte.Date);

                    if (completadoEn6Meses)
                    {
                        trabajadoEn6Meses = true;
                    }


                    if (fAsig.HasValue
                        &&
                        fAsig.Value.Date <=
                        fechaCorte.Date
                        &&
                        (
                            !fComp.HasValue
                            ||
                            fComp.Value.Date >
                            fechaCorte.Date
                        ))
                    {
                        enCurso =
                            true;

                        if (fAsig.Value.Date <=
                            fecha4MesesAntes.Date)
                        {
                            caducado =
                                true;
                        }
                    }


                    if (fComp.HasValue
                        &&
                        fComp.Value.Date <=
                        fechaCorte.Date)
                    {
                        if (!ultimaDevolucionValida
                                .HasValue
                            ||
                            fComp.Value >
                            ultimaDevolucionValida
                                .Value)
                        {
                            ultimaDevolucionValida =
                                fComp.Value;
                        }
                    }
                }


                if (trabajadoEn6Meses)
                {
                    trabajados6Meses++;
                }

                if (trabajadoEnAnio)
                {
                    trabajadosAnioServicio++;
                }

                if (enCurso)
                {
                    trabajandoseAhora++;
                }

                if (caducado)
                {
                    caducados++;
                }


                // Para inactividad usamos la última devolución real conocida.
                // No usamos FechaCreacion porque puede ser únicamente la fecha
                // de importación en SCCosmos y falsearía los >1 / >2 años.
                DateTime fechaReferenciaParaInactividad =
                    ultimaDevolucionValida
                    ??
                    DateTime.MinValue;

                bool territorioSinTrabajar1Ano = false;
                bool territorioSinTrabajar2Anos = false;

                if (fechaReferenciaParaInactividad
                    !=
                    DateTime.MinValue)
                {
                    double diasInactivo =
                        (
                            fechaCorte
                            -
                            fechaReferenciaParaInactividad
                        )
                        .TotalDays;

                    if (diasInactivo >=
                        730)
                    {
                        territorioSinTrabajar2Anos = true;
                        sinTrabajar2Anos++;
                    }
                    else if (diasInactivo >=
                             365)
                    {
                        territorioSinTrabajar1Ano = true;
                        sinTrabajar1Ano++;
                    }
                }
                else
                {
                    territorioSinTrabajar2Anos = true;
                    sinTrabajar2Anos++;
                }

                // Guardamos en la propia fila las mismas condiciones que se
                // usan para los contadores. Así, al pulsar una tarjeta, el
                // filtro muestra exactamente los territorios que la componen.
                fila.TrabajadoUltimos6Meses = trabajadoEn6Meses;
                fila.TrabajadoAnioServicio = trabajadoEnAnio;
                fila.TrabajandoseEnFechaCorte = enCurso;
                fila.Caducado = caducado;
                fila.SinTrabajar1Ano = territorioSinTrabajar1Ano;
                fila.SinTrabajar2Anos = territorioSinTrabajar2Anos;
            }


            // filasGrid ya se ha construido siguiendo el primer Id de cada
            // territorio en TerritoriosVisitaV3. No aplicamos ningún orden
            // alfabético ni numérico adicional.
            _territoriosGlobal =
                filasGrid.ToList();

            ActualizarEstadoTarjetasFiltroTerritorios();

            // Conservamos la página actual al refrescar los territorios.
            // MostrarPaginaTerritorios ya limita automáticamente el número
            // si la página actual deja de existir.
            MostrarPaginaTerritorios(
                _paginaActual);


            if (TxtTotalTerritorios != null)
            {
                TxtTotalTerritorios.Text =
                    totalTerritorios.ToString();
            }

            if (TxtTerritoriosTrabajados != null)
            {
                TxtTerritoriosTrabajados.Text =
                    trabajados6Meses.ToString();
            }

            if (TxtTerritoriosTrabajadosAnio != null)
            {
                TxtTerritoriosTrabajadosAnio.Text =
                    trabajadosAnioServicio.ToString();
            }

            if (TxtTerritoriosEnCurso != null)
            {
                TxtTerritoriosEnCurso.Text =
                    trabajandoseAhora.ToString();
            }

            if (TxtTerritoriosCaducados != null)
            {
                TxtTerritoriosCaducados.Text =
                    caducados.ToString();
            }

            if (TxtTerritorios1Ano != null)
            {
                TxtTerritorios1Ano.Text =
                    sinTrabajar1Ano.ToString();
            }

            if (TxtTerritorios2Anos != null)
            {
                TxtTerritorios2Anos.Text =
                    sinTrabajar2Anos.ToString();
            }
        }


        private bool AsignacionIntersecaRango(
            TerritorioJSON asignacion,
            DateTime inicio,
            DateTime fin)
        {
            DateTime? fechaAsignado =
                ParsearFecha(
                    asignacion.FechaAsignado);

            DateTime? fechaCompletado =
                ParsearFecha(
                    asignacion.FechaCompletado);


            if (!fechaAsignado.HasValue
                &&
                !fechaCompletado.HasValue)
            {
                return false;
            }


            DateTime inicioRegistro =
                fechaAsignado
                ??
                fechaCompletado.Value;

            DateTime finRegistro =
                fechaCompletado
                ??
                fin;


            return
                inicioRegistro.Date <=
                fin.Date
                &&
                finRegistro.Date >=
                inicio.Date;
        }


        private List<FilaTablaTerritorio> ObtenerTerritoriosFiltrados()
        {
            IEnumerable<FilaTablaTerritorio> consulta =
                _territoriosGlobal ?? new List<FilaTablaTerritorio>();

            switch (_filtroTerritoriosActivo)
            {
                case "Ultimos6Meses":
                    consulta = consulta.Where(t => t.TrabajadoUltimos6Meses);
                    break;

                case "AnioServicio":
                    consulta = consulta.Where(t => t.TrabajadoAnioServicio);
                    break;

                case "EnCurso":
                    consulta = consulta.Where(t => t.TrabajandoseEnFechaCorte);
                    break;

                case "Caducados":
                    consulta = consulta.Where(t => t.Caducado);
                    break;

                case "SinTrabajar1Ano":
                    consulta = consulta.Where(t => t.SinTrabajar1Ano);
                    break;

                case "SinTrabajar2Anos":
                    consulta = consulta.Where(t => t.SinTrabajar2Anos);
                    break;
            }

            return consulta.ToList();
        }

        private void CardFiltroTerritorio_MouseLeftButtonUp(
            object sender,
            MouseButtonEventArgs e)
        {
            if (!(sender is Border card))
                return;

            string filtro = card.Tag?.ToString() ?? "";

            // La tarjeta Nº Territorios funciona también como "mostrar todos".
            if (string.Equals(filtro, "Todos", StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(_filtroTerritoriosActivo))
                {
                    _filtroTerritoriosActivo = "";
                    _paginaActual = Math.Max(1, _paginaAntesFiltroTerritorios);
                }
            }
            else if (string.Equals(
                         _filtroTerritoriosActivo,
                         filtro,
                         StringComparison.Ordinal))
            {
                // Segundo clic sobre la misma tarjeta: desmarcar.
                _filtroTerritoriosActivo = "";
                _paginaActual = Math.Max(1, _paginaAntesFiltroTerritorios);
            }
            else
            {
                // Al activar el primer filtro recordamos en qué página estaba
                // el listado completo. Cambiar de una tarjeta a otra no la pisa.
                if (string.IsNullOrEmpty(_filtroTerritoriosActivo))
                {
                    _paginaAntesFiltroTerritorios = _paginaActual;
                }

                _filtroTerritoriosActivo = filtro;
                _paginaActual = 1;
            }

            ActualizarEstadoTarjetasFiltroTerritorios();
            MostrarPaginaTerritorios(_paginaActual);
            e.Handled = true;
        }

        private void ActualizarEstadoTarjetasFiltroTerritorios()
        {
            ActualizarTarjetaFiltroTerritorio(
                CardTotalTerritorios,
                string.IsNullOrEmpty(_filtroTerritoriosActivo),
                "#B0B0B0");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritoriosTrabajados6M,
                _filtroTerritoriosActivo == "Ultimos6Meses",
                "#32CD32");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritoriosTrabajadosAnio,
                _filtroTerritoriosActivo == "AnioServicio",
                "#32CD32");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritoriosEnCurso,
                _filtroTerritoriosActivo == "EnCurso",
                "#1E90FF");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritoriosCaducados,
                _filtroTerritoriosActivo == "Caducados",
                "#FF8C00");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritorios1Ano,
                _filtroTerritoriosActivo == "SinTrabajar1Ano",
                "#FF4500");

            ActualizarTarjetaFiltroTerritorio(
                CardTerritorios2Anos,
                _filtroTerritoriosActivo == "SinTrabajar2Anos",
                "#E6192B");
        }

        private static void ActualizarTarjetaFiltroTerritorio(
            Border tarjeta,
            bool activa,
            string color)
        {
            if (tarjeta == null)
                return;

            if (activa)
            {
                tarjeta.BorderThickness = new Thickness(2);
                tarjeta.BorderBrush =
                    new SolidColorBrush(
                        (Color)ColorConverter.ConvertFromString(color));
            }
            else
            {
                tarjeta.BorderThickness = new Thickness(1);
                tarjeta.BorderBrush =
                    new SolidColorBrush(
                        Color.FromArgb(32, 255, 255, 255));
            }
        }

        private void MostrarPaginaTerritorios(int pagina)
        {
            var territoriosMostrar = ObtenerTerritoriosFiltrados();

            // Si el filtro activo no tiene coincidencias, limpiamos la tabla
            // pero mantenemos la tarjeta seleccionada para que quede claro qué
            // se está buscando.
            if (territoriosMostrar == null || !territoriosMostrar.Any())
            {
                _paginaActual = 1;
                if (TablaTerritorios != null) TablaTerritorios.ItemsSource = null;
                if (PanelPaginacion != null) PanelPaginacion.Children.Clear();
                AjustarAltoTablaTerritorios();
                return;
            }

            int totalPaginas =
                (int)Math.Ceiling(
                    territoriosMostrar.Count /
                    (double)_itemsPorPagina);

            if (pagina < 1) pagina = 1;
            if (pagina > totalPaginas) pagina = totalPaginas;

            _paginaActual = pagina;

            var datosPagina =
                territoriosMostrar
                    .Skip((pagina - 1) * _itemsPorPagina)
                    .Take(_itemsPorPagina)
                    .ToList();

            TablaTerritorios.ItemsSource = datosPagina;

            PanelPaginacion.Children.Clear();

            for (int i = 1; i <= totalPaginas; i++)
            {
                Button btn = new Button
                {
                    Content = i.ToString(),
                    Tag = i,
                    Style = (Style)this.FindResource("EstiloBotonPaginacion"),
                    Background = i == _paginaActual
                        ? (SolidColorBrush)new BrushConverter().ConvertFrom("#0078D4")
                        : (SolidColorBrush)new BrushConverter().ConvertFrom("#333333")
                };

                btn.Click += BtnPaginaTerritorio_Click;
                PanelPaginacion.Children.Add(btn);
            }

            AjustarAltoTablaTerritorios();
        }

        private void BtnPaginaTerritorio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is int paginaTarget) MostrarPaginaTerritorios(paginaTarget);
        }

        private void AjustarAlturaMapaSegura(double altoPagina = 0)
        {
            if (ContenedorMapa == null) return;

            // No forzamos UpdateLayout ni TransformToAncestor. WebBrowser es un HWND
            // nativo y recalcular el layout desde SizeChanged/selección puede provocar
            // un bucle de layout y dejar la interfaz bloqueada.
            double altoBase = 0;

            if (MainScrollViewer != null && MainScrollViewer.ViewportHeight > 0)
                altoBase = MainScrollViewer.ViewportHeight;

            if (altoBase <= 0 && altoPagina > 0)
                altoBase = altoPagina;

            if (altoBase <= 0)
                altoBase = ActualHeight;

            if (altoBase <= 0) return;

            // Lo que hay encima y debajo del mapa (márgenes de la página 32 + 32, título
            // 37 + 20, pestañas 37 y márgenes del mapa 15 + 10: unos 185) y, del resto,
            // el 90 %: cabe entero en lo visible, sin desplazar, y sin depender de
            // coordenadas del árbol visual.
            double altoMapa = Math.Max(320, (altoBase - 190) * 0.9);

            if (double.IsNaN(ContenedorMapa.Height) ||
                Math.Abs(ContenedorMapa.Height - altoMapa) > 1)
            {
                ContenedorMapa.Height = altoMapa;
            }
        }

        private void RestablecerScrollPestana()
        {
            if (MainScrollViewer == null) return;

            MainScrollViewer.ScrollToHome();

            // Algunos controles (especialmente TextBox) solicitan BringIntoView al
            // materializar una pestaña. Repetimos el ajuste después del layout y
            // cuando la cola visual queda en reposo.
            Dispatcher.BeginInvoke(
                new Action(() => MainScrollViewer?.ScrollToHome()),
                DispatcherPriority.Loaded);

            Dispatcher.BeginInvoke(
                new Action(() => MainScrollViewer?.ScrollToHome()),
                DispatcherPriority.ApplicationIdle);
        }

        private void TabNotas_RequestBringIntoView(
            object sender,
            RequestBringIntoViewEventArgs e)
        {
            // Evita que un TextBox de Notas desplace el ScrollViewer exterior al
            // recuperar foco o al crearse su contenedor visual. Las pestañas quedan
            // siempre visibles en la parte superior.
            if (TabsVisita != null && ReferenceEquals(TabsVisita.SelectedItem, TabNotas))
            {
                e.Handled = true;
            }
        }

        private void TabsVisita_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // SelectionChanged es un evento enrutado: los ListBox/ComboBox que viven
            // dentro de las pestañas también pueden hacerlo burbujear hasta aquí.
            // Solo reaccionamos cuando cambia realmente la pestaña principal.
            if (TabsVisita == null || !ReferenceEquals(e.OriginalSource, TabsVisita))
                return;

            // Territorios se carga al abrir su pestaña (ver ActualizarUI_MesTerritorios).
            if (_territoriosPendientes && ReferenceEquals(TabsVisita.SelectedItem, TabTerritorios))
            {
                ActualizarUI_MesTerritorios();
            }

            AjustarAltoTablaTerritorios();

            if (ReferenceEquals(TabsVisita.SelectedItem, TabNotas))
            {
                // No permitimos que un TextBox recuerde el foco y solicite
                // automáticamente desplazarse al hacerse visible la pestaña.
                Keyboard.ClearFocus();
            }

            RestablecerScrollPestana();

            if (ReferenceEquals(TabsVisita.SelectedItem, TabMapa))
            {
                TabMapa_Selected(TabMapa, new RoutedEventArgs());
            }
            else
            {
                TabMapa_Unselected(TabMapa, new RoutedEventArgs());
            }
        }

        private async void TabMapa_Selected(
            object sender,
            RoutedEventArgs e)
        {
            // WebBrowser es un HWND nativo. Lo mantenemos oculto hasta que la
            // pestaña esté materializada, pero evitamos forzar UpdateLayout porque
            // puede entrar en un ciclo de relayout y bloquear la ventana.
            MapaWebBrowser.Visibility = Visibility.Collapsed;
            AjustarAlturaMapaSegura();

            await Dispatcher.InvokeAsync(
                () => { },
                DispatcherPriority.Loaded);

            if (TabsVisita == null || TabsVisita.SelectedItem != TabMapa)
                return;

            AjustarAlturaMapaSegura();
            MapaWebBrowser.Visibility = Visibility.Visible;

            if (_mapaCargado
                &&
                !string.IsNullOrEmpty(
                    _htmlMapaCache))
            {
                MapaWebBrowser.NavigateToString(
                    _htmlMapaCache);

                return;
            }

            // En una visita pasada, las personas de entonces, donde vivían (sin buscar ubicaciones nuevas).
            var personasActivas = EsPasada
                ? DatabaseHelper.ObtenerPersonasHistoricasPorMes(_congreCodigo, MesVisita).Where(p => PersonaVisibleEnMesMinisterio(p, _mesMinisterio)).ToList()
                : DatabaseHelper.ObtenerPersonasPorCongregacion(_congreCodigo);
            // Si la latitud es 999, es que ya la buscamos y no existe, no la volvemos a buscar
            var pendientes = personasActivas.Where(p => !EsPasada && !string.IsNullOrWhiteSpace(p.Direccion) && p.Latitud == 0 && p.Longitud == 0).ToList();

            if (pendientes.Count > 0)
            {
                string htmlCarga = $@"
                <!DOCTYPE html>
                <html><head>
                    <meta charset='UTF-8'>
                    <style>body{{margin:0;padding:0;overflow:hidden;background:#252526;color:#4BA3E3;display:flex;flex-direction:column;justify-content:center;align-items:center;height:100vh;font-family:'Segoe UI',sans-serif;text-align:center;}}</style>
                </head><body>
                    <h2>Geolocalizando direcciones en el mapa...</h2>
                    <p>Convirtiendo textos a coordenadas ({pendientes.Count} pendientes).</p>
                </body></html>";

                MapaWebBrowser.NavigateToString(htmlCarga);

                // Google, TomTom y OpenStreetMap, por ese orden (DireccionesPersonas). Sin conexión
                // (nadie contesta) se para: no se da por no encontrada (999) lo que no se ha buscado.
                string claveGoogle = DatabaseHelper.ObtenerConfiguracion(LugaresGoogle.ClaveApi, "").Trim();
                string claveTomTom = DatabaseHelper.ObtenerConfiguracion(LugaresTomTom.ClaveApi, "").Trim();

                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    foreach (var p in pendientes)
                    {
                        try
                        {
                            var (ubicacion, contesto) = await DireccionesPersonas.SituarAsync(client, p.Direccion, claveGoogle, claveTomTom, System.Threading.CancellationToken.None);

                            if (!contesto)
                            {
                                break;
                            }

                            double lat = ubicacion?.Latitud ?? 999;
                            double lon = ubicacion?.Longitud ?? 999;

                            p.Latitud = lat;
                            p.Longitud = lon;

                            using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True"))
                            {
                                connection.Open();
                                var cmd = connection.CreateCommand();
                                cmd.CommandText = "UPDATE Personas SET Latitud=@lat, Longitud=@lon WHERE Id=@id OR PersonaRaizId=@id OR Id=(SELECT PersonaRaizId FROM Personas WHERE Id=@id)";
                                cmd.Parameters.AddWithValue("@lat", lat);
                                cmd.Parameters.AddWithValue("@lon", lon);
                                cmd.Parameters.AddWithValue("@id", p.Id);
                                cmd.ExecuteNonQuery();
                            }
                        }
                        catch { break; }
                    }
                }
            }

            DibujarMapa(personasActivas);
        }

        private void TabMapa_Unselected(object sender, RoutedEventArgs e)
        {
            MapaWebBrowser.Visibility = Visibility.Collapsed;
        }

        // El mapa de la visita. De esta congregación: sus publicadores (chincheta azul), su salón del
        // Reino (casita) y sus territorios (borde azul). En dos capas que se activan en el mapa
        // (desactivadas al abrirlo), las demás congregaciones, cada una con su color y su trazo
        // (continuo, discontinuo o de puntos): sus territorios y salones, y sus publicadores (la misma
        // chincheta, de su color). Nada depende solo del color: al pasar el ratón sale de qué
        // congregación es, y una leyenda las nombra. Cada publicador lleva «Editar» (abre su ficha).
        // El navegador es el de Internet Explorer: JavaScript sin sintaxis moderna.
        private void DibujarMapa(List<Persona> personas)
        {
            static string Num(double v) => v.ToString(CultureInfo.InvariantCulture);
            static bool ConCoordenadas(double lat, double lon) => lat != 0 && lat != 999 && lon != 0 && lon != 999;
            string Html(string? texto) => EscapeJsString(System.Net.WebUtility.HtmlEncode(texto ?? ""));
            string PopupTerritorio(string nombre, string descripcion) =>
                $"'<div style=\\'max-height:250px; overflow-y:auto; font-family:Segoe UI;\\'><h3 style=\\'margin-top:0px; margin-bottom:5px; color:#1e1e1e;\\'>{EscapeJsString(nombre)}</h3>{EscapeJsString((descripcion ?? "").Replace("\n", "<br>"))}</div>'";
            // Nombre, su congregación (si es de otra) y dirección, con el botón para abrir su ficha.
            string PopupPersona(Persona p, string? congregacion) =>
                $"'<b>{Html(p.Nombre)}</b><br>{(congregacion is null ? "" : Html(congregacion) + "<br>")}{Html(p.Direccion)}"
                + $"<br><button class=\"editar\" onclick=\"editar({(p.PersonaRaizId > 0 ? p.PersonaRaizId : p.Id)})\">Editar</button>'";

            // El botón «Editar» de cada publicador llama a SCCosmos (window.external).
            MapaWebBrowser.ObjectForScripting ??= new PuenteMapa(this);

            var sb = new System.Text.StringBuilder();

            foreach (var p in personas.Where(p => ConCoordenadas(p.Latitud, p.Longitud)))
            {
                sb.AppendLine($"publicadores.push(L.marker([{Num(p.Latitud)}, {Num(p.Longitud)}], {{ icon: chincheta(AZUL) }}).addTo(map).bindPopup({PopupPersona(p, null)}));");
            }

            var congregaciones = DatabaseHelper.ObtenerCongregaciones();
            var congre = congregaciones.FirstOrDefault(c => c.Codigo == _congreCodigo);

            if (congre != null && ConCoordenadas(congre.Latitud, congre.Longitud))
            {
                sb.AppendLine($"markers.push(salon({Num(congre.Latitud)}, {Num(congre.Longitud)}, AZUL_SALON, true, '<b>Salón del Reino</b><br><b>{Html(congre.Nombre)}</b><br>{Html(congre.DireccionSR)}').addTo(map));");
            }

            var poligonos = DatabaseHelper.ObtenerElementosMapa().Where(e => e.Tipo == "Polygon").ToList();
            var deEsta = poligonos.Where(e =>
                e.Nombre.IndexOf(_congreNombre, StringComparison.OrdinalIgnoreCase) >= 0 || _congreNombre.IndexOf(e.Nombre, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            foreach (var terr in deEsta)
            {
                sb.AppendLine($"polygons.push(L.polygon({terr.Coordenadas}, {{color: '#4BA3E3', weight: 2, fillOpacity: 0.15}}).addTo(map).bindPopup({PopupTerritorio(terr.Nombre, terr.Descripcion)}));");
            }

            // Las demás congregaciones, cada una con su color y su trazo (por orden alfabético, para
            // que no cambien de un día a otro): colores que se distinguen con daltonismo y, como no
            // basta, tres trazos y su nombre al pasar el ratón y en la leyenda.
            string[] colores = { "#CC6677", "#332288", "#117733", "#882255", "#44AA99", "#999933", "#AA4499", "#DDCC77" };
            string[] trazos = { "", "10 6", "3 6" };
            var otras = congregaciones
                .Where(c => c.Codigo != _congreCodigo)
                .OrderBy(c => c.Nombre, StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true))
                .ToList();
            var estilo = otras
                .Select((c, i) => (c.Codigo, Color: colores[i % colores.Length], Trazo: trazos[i / colores.Length % trazos.Length]))
                .ToDictionary(x => x.Codigo, x => (x.Color, x.Trazo));
            var enElMapa = new List<(string Nombre, string Color, string Trazo)>();
            var yaEnLeyenda = new HashSet<string>();

            void ALaLeyenda(string nombre, string color, string trazo)
            {
                if (yaEnLeyenda.Add(nombre)) enElMapa.Add((nombre, color, trazo));
            }

            // De qué congregación es un territorio, por el nombre (como los de esta): la que se llama
            // igual o, si no, la de nombre más largo contenido en el suyo (o que lo contiene).
            Congregacion DeQuien(string territorio) =>
                otras.FirstOrDefault(c => string.Equals(c.Nombre, territorio, StringComparison.OrdinalIgnoreCase))
                ?? otras
                    .Where(c => !string.IsNullOrWhiteSpace(c.Nombre)
                                && (territorio.IndexOf(c.Nombre, StringComparison.OrdinalIgnoreCase) >= 0
                                    || c.Nombre.IndexOf(territorio, StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderByDescending(c => c.Nombre.Length)
                    .FirstOrDefault();

            foreach (var terr in poligonos.Except(deEsta))
            {
                Congregacion deQuien = DeQuien(terr.Nombre ?? "");
                (string color, string trazo) = deQuien != null ? estilo[deQuien.Codigo] : ("#777777", "2 5");
                string nombreDeQuien = deQuien?.Nombre ?? "Sin congregación";
                ALaLeyenda(nombreDeQuien, color, trazo);
                sb.AppendLine($"L.polygon({terr.Coordenadas}, {{color: '{color}', weight: 3, dashArray: '{trazo}', fillColor: '{color}', fillOpacity: 0.12}}).bindTooltip('{Html(nombreDeQuien)}', {{sticky: true}}).bindPopup({PopupTerritorio(terr.Nombre, terr.Descripcion)}).addTo(otrasCongregaciones);");
            }

            int conUbicacion = 0;

            foreach (var otra in otras)
            {
                (string color, string trazo) = estilo[otra.Codigo];

                if (ConCoordenadas(otra.Latitud, otra.Longitud))
                {
                    ALaLeyenda(otra.Nombre, color, trazo);
                    sb.AppendLine($"salon({Num(otra.Latitud)}, {Num(otra.Longitud)}, '{color}', false, '<b>Salón del Reino</b><br><b>{Html(otra.Nombre)}</b><br>{Html(otra.DireccionSR)}').bindTooltip('{Html(otra.Nombre)}').addTo(otrasCongregaciones);");
                }

                // Los que siguen en esa congregación (sin bajas ni trasladados), con ubicación.
                foreach (var p in DatabaseHelper.ObtenerPersonasPorCongregacion(otra.Codigo)
                             .Where(p => string.IsNullOrWhiteSpace(p.FechaEliminacion) && p.TrasladoSiguienteId == 0 && ConCoordenadas(p.Latitud, p.Longitud)))
                {
                    conUbicacion++;
                    ALaLeyenda(otra.Nombre, color, trazo);
                    sb.AppendLine($"L.marker([{Num(p.Latitud)}, {Num(p.Longitud)}], {{ icon: chincheta('{color}') }}).bindTooltip('{Html(otra.Nombre)}').bindPopup({PopupPersona(p, otra.Nombre)}).addTo(otrosPublicadores);");
                }
            }

            // El callejero de OpenStreetMap (lo prefiere el usuario, 02/12/2026; las coordenadas, de Google).
            // Para volver al de Google: la dirección de DireccionesPersonas.CallejeroGoogleAsync en vez de null.
            string callejero = CallejeroMapa.Js(null);

            // La leyenda de las demás (las que están en el mapa, por orden alfabético).
            string leyendaOtras = string.Join(",", enElMapa
                .OrderBy(x => x.Nombre, StringComparer.Create(CultureInfo.GetCultureInfo("es-ES"), true))
                .Select(x => $"{{ n: '{Html(x.Nombre)}', c: '{x.Color}', d: '{x.Trazo}' }}"));

            string html = $@"
            <!DOCTYPE html>
            <html><head>
                <meta http-equiv='X-UA-Compatible' content='IE=edge' />
                <meta charset='UTF-8'>
                <link rel='stylesheet' href='https://unpkg.com/leaflet@1.7.1/dist/leaflet.css' />
                <script src='https://unpkg.com/leaflet@1.7.1/dist/leaflet.js'></script>
                <style>
                    body{{margin:0;padding:0;overflow:hidden;background:#252526;font-family:Segoe UI, sans-serif;}} #map{{height:100vh;width:100vw;background:#252526;}}
                    .pin, .casita{{background:none;border:none;}}
                    .editar{{margin-top:6px;padding:3px 12px;font:12px 'Segoe UI', sans-serif;cursor:pointer;}}
                    .leaflet-control-layers label{{font:13px 'Segoe UI', sans-serif;}}
                    .leyenda{{background:#fff;padding:6px 9px;border-radius:6px;font:12px 'Segoe UI', sans-serif;line-height:1.6;box-shadow:0 1px 4px rgba(0,0,0,.3);}}
                    .leyenda-otras{{max-height:45vh;overflow-y:auto;}}
                    .leyenda svg{{vertical-align:middle;}}
                </style>
            </head><body>
                <div id='map'></div>
                <script>
                    var map = L.map('map').setView([40.4168, -3.7038], 6);
                    {callejero}
                    
                    var publicadores = [];
                    var markers = [];
                    var polygons = [];
                    var otrasCongregaciones = L.layerGroup();
                    var otrosPublicadores = L.layerGroup();

                    var AZUL = '#2A81CB', AZUL_SALON = '#1E4A6E';

                    // Un publicador: la misma chincheta para todos, de su color.
                    function chincheta(color) {{
                        var svg = '<svg width=""25"" height=""41"" viewBox=""0 0 25 41"">'
                            + '<path d=""M12.5 1C6.2 1 1 6.2 1 12.5c0 8.6 11.5 27 11.5 27S24 21.1 24 12.5C24 6.2 18.8 1 12.5 1z"" fill=""' + color + '"" stroke=""#333333"" stroke-opacity=""0.6"" stroke-width=""1.5""/>'
                            + '<circle cx=""12.5"" cy=""12.5"" r=""4.5"" fill=""#ffffff""/></svg>';
                        return L.divIcon({{ className: 'pin', html: svg, iconSize: [25, 41], iconAnchor: [12, 40], popupAnchor: [1, -34], tooltipAnchor: [12, -24] }});
                    }}

                    // El salón del Reino: una casita (la de esta congregación, algo mayor).
                    function salon(lat, lon, color, propio, texto) {{
                        var t = propio ? 34 : 28;
                        var svg = '<svg width=""' + t + '"" height=""' + t + '"" viewBox=""0 0 30 30"">'
                            + '<path d=""M15 2.5 L28.5 14 L24.5 14 L24.5 27.5 L5.5 27.5 L5.5 14 L1.5 14 Z"" fill=""' + color + '"" stroke=""#ffffff"" stroke-width=""2"" stroke-linejoin=""round""/>'
                            + '<rect x=""12"" y=""18"" width=""6"" height=""9.5"" fill=""#ffffff""/></svg>';
                        var icono = L.divIcon({{ className: 'casita', html: svg, iconSize: [t, t], iconAnchor: [t / 2, t - 2], popupAnchor: [0, -t + 6], tooltipAnchor: [t / 2, -t / 2] }});
                        return L.marker([lat, lon], {{ icon: icono, zIndexOffset: 1000 }}).bindPopup(texto);
                    }}

                    // «Editar»: SCCosmos abre la ficha del publicador.
                    function editar(id) {{
                        map.closePopup();
                        try {{ window.external.EditarPersona(id); }} catch (e) {{ }}
                    }}
                    
                    {sb}

                    var capas = L.control.layers(null, {{
                        'Otras congregaciones: territorios y salones': otrasCongregaciones,
                        'Publicadores de otras congregaciones ({conUbicacion} con ubicación)': otrosPublicadores
                    }}, {{ collapsed: false }}).addTo(map);

                    var leyenda = L.control({{ position: 'bottomleft' }});
                    leyenda.onAdd = function () {{
                        var div = L.DomUtil.create('div', 'leyenda');
                        div.innerHTML = '<b>Esta congregación:</b> chincheta azul = publicador · casita = salón del Reino · borde azul = territorio<br>'
                            + '<b>Otras:</b> cada una con su color y su trazo (al pasar el ratón sale cuál es)';
                        return div;
                    }};
                    leyenda.addTo(map);

                    // Al activar las demás congregaciones: cuál es cada color y trazo.
                    var otras = [{leyendaOtras}];
                    var leyendaOtras = L.control({{ position: 'bottomright' }});
                    var leyendaOtrasPuesta = false;
                    leyendaOtras.onAdd = function () {{
                        var div = L.DomUtil.create('div', 'leyenda leyenda-otras');
                        var html = '<b>Otras congregaciones</b>';
                        for (var i = 0; i < otras.length; i++) {{
                            html += '<div><svg width=""36"" height=""10""><line x1=""1"" y1=""5"" x2=""35"" y2=""5"" stroke=""' + otras[i].c + '"" stroke-width=""4""'
                                + (otras[i].d ? ' stroke-dasharray=""' + otras[i].d + '""' : '') + '/></svg> ' + otras[i].n + '</div>';
                        }}
                        div.innerHTML = html;
                        L.DomEvent.disableScrollPropagation(div);
                        return div;
                    }};
                    function ponerLeyendaOtras() {{
                        var ver = map.hasLayer(otrasCongregaciones) || map.hasLayer(otrosPublicadores);
                        if (ver && !leyendaOtrasPuesta && otras.length) {{ leyendaOtras.addTo(map); leyendaOtrasPuesta = true; }}
                        else if (!ver && leyendaOtrasPuesta) {{ map.removeControl(leyendaOtras); leyendaOtrasPuesta = false; }}
                    }}
                    map.on('overlayadd', ponerLeyendaOtras);
                    map.on('overlayremove', ponerLeyendaOtras);
                    
                    // El encuadre: las chinchetas de los publicadores (sin ninguna, el salón y los
                    // territorios), sin que queden debajo del cuadro de capas (arriba) ni de la leyenda (abajo).
                    var bounds = L.latLngBounds();
                    publicadores.forEach(function(m) {{ bounds.extend(m.getLatLng()); }});
                    if (!bounds.isValid()) {{
                        markers.forEach(function(m) {{ bounds.extend(m.getLatLng()); }});
                        polygons.forEach(function(p) {{ bounds.extend(p.getBounds()); }});
                    }}
                    
                    function encuadrar() {{
                        if (!bounds.isValid()) {{ return; }}
                        var tam = map.getSize();
                        var arriba = capas.getContainer().offsetHeight + 20, abajo = leyenda.getContainer().offsetHeight + 20;
                        // Si el mapa todavía es pequeño (aún sin su tamaño), sin el hueco de los controles.
                        if (tam.y - arriba - abajo < 150) {{ arriba = 10; abajo = 10; }}
                        map.fitBounds(bounds, {{ paddingTopLeft: [30, arriba], paddingBottomRight: [30, abajo], maxZoom: 17 }});
                    }}
                    encuadrar();

                    // Si el mapa cambia de tamaño antes de que se toque, se vuelve a encuadrar.
                    var tocado = false;
                    L.DomEvent.on(map.getContainer(), 'mousedown wheel touchstart keydown', function () {{ tocado = true; }});
                    map.on('resize', function () {{ if (!tocado) {{ encuadrar(); }} }});
                </script>
            </body></html>";

            _htmlMapaCache = html;
            _mapaCargado = true;
            MapaWebBrowser.NavigateToString(html);
        }

        private string EscapeJsString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "").Replace("\n", "").Replace("\u2028", "").Replace("\u2029", "");
        }

        /// <summary>Lo que puede pedir el mapa (su JavaScript, con window.external): abrir la ficha de un publicador.</summary>
        [System.Runtime.InteropServices.ComVisible(true)]
        public class PuenteMapa
        {
            private readonly VisitasPage _pagina;

            public PuenteMapa(VisitasPage pagina) => _pagina = pagina;

            // Fuera de la llamada del mapa: la ficha es una ventana modal.
            public void EditarPersona(int id) =>
                _pagina.Dispatcher.BeginInvoke(new Action(() => _pagina.EditarPersonaDesdeMapa(id)));

            // Cada tesela del callejero de Google, al cupo gratis (CallejeroMapa).
            public bool Tesela() => CallejeroMapa.Tesela();
        }

        // «Editar» en el mapa: su ficha y, si se guardó, el mapa otra vez (con la dirección nueva).
        private void EditarPersonaDesdeMapa(int id)
        {
            if (id <= 0)
            {
                return;
            }

            AbrirFormularioPersona(id);

            if (!_mapaCargado && ReferenceEquals(TabsVisita.SelectedItem, TabMapa))
            {
                TabMapa_Selected(TabMapa, new RoutedEventArgs());
            }
        }

        // =====================================
        // INTEGRACIÓN AVANZADA DE FORMULARIO
        // =====================================

        private void TablaVisitas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (TablaVisitas == null) return;

            // Los botones de Editar/Eliminar siguen teniendo su propia acción.
            // Si el clic procede de uno de ellos no abrimos dos veces el formulario.
            DependencyObject origen = e.OriginalSource as DependencyObject;
            DependencyObject actual = origen;
            while (actual != null)
            {
                if (actual is Button) return;
                if (actual is DataGridRow filaVisual)
                {
                    if (filaVisual.Item is FilaVisitaPublisher fila)
                    {
                        int personaRaizId = fila.PersonaRaizId > 0
                            ? fila.PersonaRaizId
                            : fila.PersonaId;

                        AbrirFormularioPersona(personaRaizId);
                        e.Handled = true;
                    }
                    return;
                }

                actual = VisualTreeHelper.GetParent(actual);
            }
        }

        private void BtnEditarPersona_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn
                && btn.DataContext is FilaVisitaPublisher fila)
            {
                // VISITAS abre la ficha raíz para conservar actividad y vínculos.
                // Al guardar, ActualizarPersonaDesdeVisitas actualiza también
                // la instantánea correspondiente al mes de esta visita.
                int personaRaizId =
                    fila.PersonaRaizId > 0
                        ? fila.PersonaRaizId
                        : fila.PersonaId;

                AbrirFormularioPersona(
                    personaRaizId);
            }
        }

        private async void BtnGenerarTarjetasS21_Click(object sender, RoutedEventArgs e)
        {
            int? anioServicio = SolicitarAnioServicioS21();
            if (!anioServicio.HasValue) return;

            string rutaPlantilla = LocalizarPlantillaS21();
            if (string.IsNullOrWhiteSpace(rutaPlantilla)) return;

            var idsPersonas = _filasVisitasGlobal
                .OrderBy(f => f.NombreComun ?? f.Nombre ?? "", StringComparer.CurrentCultureIgnoreCase)
                .Select(f => f.PersonaRaizId > 0 ? f.PersonaRaizId : f.PersonaId)
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (idsPersonas.Count == 0)
            {
                MessageBox.Show("No hay publicadores en la tabla de Ministerio para generar tarjetas S-21.",
                    "S-21", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlgGuardar = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Guardar tarjetas S-21",
                Filter = "Documento PDF (*.pdf)|*.pdf",
                DefaultExt = ".pdf",
                AddExtension = true,
                FileName = $"S-21_{SanitizarNombreArchivo(_congreNombre)}_{anioServicio.Value}.pdf"
            };

            if (dlgGuardar.ShowDialog() != true) return;

            Button boton = sender as Button;
            if (boton != null) boton.IsEnabled = false;
            if (PanelCargando != null) PanelCargando.Visibility = Visibility.Visible;

            try
            {
                int total = await Task.Run(() =>
                    GenerarPdfS21Masivo(
                        rutaPlantilla,
                        dlgGuardar.FileName,
                        anioServicio.Value,
                        idsPersonas));

                MessageBox.Show(
                    $"Se han generado {total} tarjetas S-21 para el año de servicio {anioServicio.Value}.\n\n{dlgGuardar.FileName}",
                    "S-21 generado",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"No se pudieron generar las tarjetas S-21:\n{ex.Message}",
                    "Error S-21",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                if (PanelCargando != null) PanelCargando.Visibility = Visibility.Collapsed;
                if (boton != null) boton.IsEnabled = true;
            }
        }

        private int? SolicitarAnioServicioS21()
        {
            int sugerido = ObtenerAnioServicio(DateTime.Today);
            int? resultado = null;

            var dialogo = new Window
            {
                Title = "Generar tarjetas S-21",
                Owner = Window.GetWindow(this),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize,
                SizeToContent = SizeToContent.WidthAndHeight,
                Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)),
                Foreground = Brushes.White,
                ShowInTaskbar = false
            };

            var contenedor = new StackPanel { Margin = new Thickness(22), Width = 330 };
            contenedor.Children.Add(new TextBlock
            {
                Text = "Año de servicio a rellenar",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Margin = new Thickness(0, 0, 0, 5)
            });
            contenedor.Children.Add(new TextBlock
            {
                Text = "Ejemplo: 2027 corresponde de septiembre de 2026 a agosto de 2027.",
                Foreground = new SolidColorBrush(Color.FromRgb(170, 170, 170)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            });

            var txt = new TextBox
            {
                Text = sugerido.ToString(),
                FontSize = 16,
                Padding = new Thickness(10, 7, 10, 7),
                Background = new SolidColorBrush(Color.FromRgb(37, 37, 38)),
                Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(70, 70, 74))
            };
            contenedor.Children.Add(txt);

            var botones = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };

            var cancelar = new Button
            {
                Content = "Cancelar",
                MinWidth = 90,
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 0),
                IsCancel = true
            };

            var aceptar = new Button
            {
                Content = "Generar",
                MinWidth = 90,
                Padding = new Thickness(12, 6, 12, 6),
                IsDefault = true
            };

            aceptar.Click += (s, e) =>
            {
                if (!int.TryParse(txt.Text?.Trim(), out int anio) || anio < 1900 || anio > 2200)
                {
                    MessageBox.Show("Introduce un año de servicio válido.", "S-21", MessageBoxButton.OK, MessageBoxImage.Warning);
                    txt.Focus();
                    txt.SelectAll();
                    return;
                }

                resultado = anio;
                dialogo.DialogResult = true;
            };

            botones.Children.Add(cancelar);
            botones.Children.Add(aceptar);
            contenedor.Children.Add(botones);
            dialogo.Content = contenedor;
            dialogo.Loaded += (s, e) => { txt.Focus(); txt.SelectAll(); };
            dialogo.ShowDialog();

            return resultado;
        }

        private string LocalizarPlantillaS21()
        {
            string[] candidatas =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "S-21_S.pdf"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plantillas", "S-21_S.pdf"),
                Path.Combine(DatabaseHelper.RutaDirectorioDatos, "S-21_S.pdf"),
                Path.Combine(DatabaseHelper.RutaDirectorioDatos, "Plantillas", "S-21_S.pdf")
            };

            string encontrada = candidatas.FirstOrDefault(File.Exists);
            if (!string.IsNullOrWhiteSpace(encontrada)) return encontrada;

            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Selecciona la plantilla S-21-S",
                Filter = "Documento PDF (*.pdf)|*.pdf",
                Multiselect = false
            };

            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        private int GenerarPdfS21Masivo(
            string rutaPlantilla,
            string rutaSalida,
            int anioServicio,
            List<int> idsPersonas)
        {
            string plantillaPreparada = PrepararPlantillaS21(rutaPlantilla);
            var temporales = new List<string>();
            int generadas = 0;

            try
            {
                using (var pdfSalida = new PdfDocument(new PdfWriter(rutaSalida)))
                {
                    foreach (int idPersona in idsPersonas)
                    {
                        Persona persona = DatabaseHelper.ObtenerPersonaPorId(idPersona);
                        if (persona == null) continue;

                        var actividad = DatabaseHelper.ObtenerActividadPersona(idPersona)
                            .Where(a => string.Equals(a.AnioServicio?.Trim(), anioServicio.ToString(), StringComparison.OrdinalIgnoreCase))
                            .ToList();

                        string tempPersona = Path.Combine(
                            Path.GetTempPath(),
                            $"SCCosmos_S21_{Guid.NewGuid():N}.pdf");
                        temporales.Add(tempPersona);

                        using (var pdfPersona = new PdfDocument(
                            new PdfReader(plantillaPreparada),
                            new PdfWriter(tempPersona)))
                        {
                            PdfAcroForm form = PdfAcroForm.GetAcroForm(pdfPersona, true);
                            if (form == null || form.GetField("900_1_Text_SanSerif") == null)
                                throw new InvalidOperationException("La plantilla S-21 no contiene los campos esperados.");

                            RellenarTarjetaS21(form, persona, actividad, anioServicio);
                            form.FlattenFields();
                        }

                        using (var pdfPersonaLectura = new PdfDocument(new PdfReader(tempPersona)))
                        {
                            pdfPersonaLectura.CopyPagesTo(
                                1,
                                pdfPersonaLectura.GetNumberOfPages(),
                                pdfSalida);
                        }

                        generadas++;
                    }
                }
            }
            finally
            {
                foreach (string temp in temporales)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }

                try
                {
                    if (!string.Equals(plantillaPreparada, rutaPlantilla, StringComparison.OrdinalIgnoreCase)
                        && File.Exists(plantillaPreparada))
                    {
                        File.Delete(plantillaPreparada);
                    }
                }
                catch { }
            }

            return generadas;
        }

        private string PrepararPlantillaS21(string rutaPlantilla)
        {
            string temp = Path.Combine(
                Path.GetTempPath(),
                $"SCCosmos_S21_Plantilla_{Guid.NewGuid():N}.pdf");

            using (var pdf = new PdfDocument(
                new PdfReader(rutaPlantilla),
                new PdfWriter(temp)))
            {
                PdfAcroForm form = PdfAcroForm.GetAcroForm(pdf, true);
                if (form == null)
                    throw new InvalidOperationException("El PDF seleccionado no contiene un formulario S-21 válido.");

                // Algunas versiones oficiales del S-21 contienen widgets con nombre,
                // pero el array /Fields del AcroForm viene vacío. Registramos esos
                // widgets para que iText pueda tratarlos como campos normales.
                if (form.GetField("900_1_Text_SanSerif") == null)
                {
                    PdfArray fields = form.GetPdfObject().GetAsArray(PdfName.Fields);
                    if (fields == null)
                    {
                        fields = new PdfArray();
                        form.GetPdfObject().Put(PdfName.Fields, fields);
                    }

                    for (int pagina = 1; pagina <= pdf.GetNumberOfPages(); pagina++)
                    {
                        foreach (PdfAnnotation anotacion in pdf.GetPage(pagina).GetAnnotations())
                        {
                            PdfDictionary dic = anotacion.GetPdfObject();
                            bool esWidget = PdfName.Widget.Equals(dic.GetAsName(PdfName.Subtype));
                            bool tieneNombre = dic.GetAsString(PdfName.T) != null;
                            bool tieneTipo = dic.GetAsName(PdfName.FT) != null;

                            if (esWidget && tieneNombre && tieneTipo && dic.GetIndirectReference() != null)
                                fields.Add(dic.GetIndirectReference());
                        }
                    }
                }
            }

            return temp;
        }

        private void RellenarTarjetaS21(
            PdfAcroForm form,
            Persona persona,
            List<ActividadMensual> actividad,
            int anioServicio)
        {
            PonerTextoS21(form, "900_1_Text_SanSerif", persona.Nombre ?? "");
            PonerTextoS21(form, "900_2_Text_SanSerif", FormatearFechaS21(persona.FechaNacimiento));
            PonerTextoS21(form, "900_5_Text_SanSerif", FormatearFechaS21(persona.FechaBautismo));

            MarcarS21(form, "900_3_CheckBox", string.Equals(persona.Sexo, "Hombre", StringComparison.OrdinalIgnoreCase));
            MarcarS21(form, "900_4_CheckBox", string.Equals(persona.Sexo, "Mujer", StringComparison.OrdinalIgnoreCase));

            string nombramiento = persona.Nombramiento ?? "";
            string servicio = persona.Servicio ?? "";

            MarcarS21(form, "900_8_CheckBox", nombramiento.IndexOf("anciano", StringComparison.OrdinalIgnoreCase) >= 0);
            MarcarS21(form, "900_9_CheckBox", nombramiento.IndexOf("siervo", StringComparison.OrdinalIgnoreCase) >= 0 || nombramiento.IndexOf("ministerial", StringComparison.OrdinalIgnoreCase) >= 0);
            MarcarS21(form, "900_10_CheckBox", servicio.IndexOf("precursor regular", StringComparison.OrdinalIgnoreCase) >= 0);
            MarcarS21(form, "900_11_CheckBox", servicio.IndexOf("precursor especial", StringComparison.OrdinalIgnoreCase) >= 0);
            MarcarS21(form, "900_12_CheckBox", servicio.IndexOf("misionero", StringComparison.OrdinalIgnoreCase) >= 0);

            PonerTextoS21(form, "900_13_Text_C_SanSerif", anioServicio.ToString());

            string[] meses =
            {
                "septiembre", "octubre", "noviembre", "diciembre",
                "enero", "febrero", "marzo", "abril",
                "mayo", "junio", "julio", "agosto"
            };

            for (int i = 0; i < meses.Length; i++)
            {
                int numeroCampo = 20 + i;
                var registro = actividad.FirstOrDefault(a =>
                    string.Equals(a.Mes?.Trim(), meses[i], StringComparison.OrdinalIgnoreCase));

                bool participo = registro != null &&
                    (registro.Participacion || HorasS21MayoresQueCero(registro.Horas));

                MarcarS21(form, $"901_{numeroCampo}_CheckBox", participo);
                PonerTextoS21(form, $"902_{numeroCampo}_Text_C_SanSerif", registro?.CursosBiblicos ?? "");
                MarcarS21(form, $"903_{numeroCampo}_CheckBox", registro?.PrecursorAuxiliar == true);
                PonerTextoS21(form, $"904_{numeroCampo}_S21_Value", registro?.Horas ?? "");
                PonerTextoS21(form, $"905_{numeroCampo}_Text_SanSerif", registro?.Notas ?? "");
            }
        }

        private static bool HorasS21MayoresQueCero(string horas)
        {
            if (string.IsNullOrWhiteSpace(horas)) return false;

            return double.TryParse(
                       horas.Trim().Replace(",", "."),
                       NumberStyles.Any,
                       CultureInfo.InvariantCulture,
                       out double valor)
                   && valor > 0;
        }

        private string FormatearFechaS21(string fecha)
        {
            DateTime? valor = ParsearFecha(fecha);
            return valor.HasValue ? valor.Value.ToString("dd/MM/yyyy") : (fecha?.Trim() ?? "");
        }

        private static void PonerTextoS21(PdfAcroForm form, string nombreCampo, string valor)
        {
            var campo = form.GetField(nombreCampo);
            if (campo != null)
                campo.SetValue(valor ?? "");
        }

        private static void MarcarS21(PdfAcroForm form, string nombreCampo, bool marcado)
        {
            var campo = form.GetField(nombreCampo);
            if (campo != null)
                campo.SetValue(marcado ? "Yes" : "Off");
        }

        private static string SanitizarNombreArchivo(string texto)
        {
            string valor = string.IsNullOrWhiteSpace(texto) ? "Congregacion" : texto.Trim();
            foreach (char c in Path.GetInvalidFileNameChars())
                valor = valor.Replace(c, '_');
            return valor;
        }

        private void BtnNuevaPersona_Click(object sender, RoutedEventArgs e)
        {
            AbrirFormularioPersona(0);
        }

        // La lista de contactos de la congregación, en uno o varios archivos (se abre donde los dejaron
        // los ancianos para esta visita, si los subieron): se revisan y se guardan en «Datos de contacto».
        private void BtnDatosContacto_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                return;
            }

            string carpeta = Path.Combine(
                ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")),
                ArchivosProgramaWeb.Carpeta("contactos") ?? "Datos de contacto");

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Datos de contacto de la congregación (uno o varios archivos)",
                Filter = ContactosWindow.FiltroArchivos,
                Multiselect = true
            };

            if (Directory.Exists(carpeta))
            {
                dialogo.InitialDirectory = carpeta;
            }

            if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            var ventana = new ContactosWindow(_congreCodigo, _congreNombre, dialogo.FileNames, false)
            {
                Owner = Window.GetWindow(this)
            };

            if (ventana.ShowDialog() == true)
            {
                _mapaCargado = false;
                _htmlMapaCache = "";
                ActualizarUI_MesMinisterio();
                ActualizarUI_MesTerritorios();
            }
        }

        private void AbrirFormularioPersona(int personaId)
        {
            DateTime fechaActual = _mesMinisterio;

            Persona persona = null;
            if (personaId > 0)
            {
                persona = DatabaseHelper.ObtenerPersonaPorId(personaId);
            }
            else
            {
                persona = new Persona { CongregacionCodigo = _congreCodigo, Nombre = "Nuevo Publicador" };
                int nuevoId = DatabaseHelper.InsertarPersonaNueva(persona);
                persona.Id = nuevoId;
            }

            if (persona != null)
            {
                // Los candidatos de vinculación también deben ser fichas raíz,
                // nunca IDs de instantáneas históricas.
                var personasActuales =
                    DatabaseHelper
                        .ObtenerPersonasPorCongregacion(
                            _congreCodigo)
                        .ToDictionary(
                            p => p.Id,
                            p => p);

                var idsMes =
                    _filasVisitasGlobal
                        .Select(
                            f =>
                                f.PersonaRaizId > 0
                                    ? f.PersonaRaizId
                                    : f.PersonaId)
                        .Distinct()
                        .ToHashSet();

                var listaPersonasEsteMes =
                    personasActuales
                        .Where(
                            kv =>
                                idsMes.Contains(
                                    kv.Key))
                        .Select(
                            kv => kv.Value)
                        .ToList();

                var ventana = new FormularioPersonaWindow(persona, listaPersonasEsteMes);
                ventana.Owner = Window.GetWindow(this);

                if (ventana.ShowDialog() == true)
                {
                    if (!ventana.EsUnaFusion()) DatabaseHelper.ActualizarPersonaDesdeVisitas(ventana.PersonaActualizada);

                    // --- NUEVO: Vaciamos la caché del mapa para obligarlo a recargar y buscar la nueva dirección ---
                    _mapaCargado = false;
                    _htmlMapaCache = "";

                    ActualizarUI_MesMinisterio();

                    // Territorios muestra los mismos publicadores y nombres actuales.
                    ActualizarUI_MesTerritorios();
                }
                else if (personaId == 0)
                {
                    DatabaseHelper.EliminarPersona(persona.Id);
                }
            }
        }

        private void BtnEliminarPersona_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is FilaVisitaPublisher fila)
            {
                var resultado = MessageBox.Show($"¿Estás seguro de que deseas eliminar permanentemente a {fila.Nombre}?\nSe borrará también todo su historial de actividad.", "Confirmar Eliminación", MessageBoxButton.YesNo, MessageBoxImage.Error);

                if (resultado == MessageBoxResult.Yes)
                {
                    // En meses históricos la fila puede corresponder a una instantánea.
                    // Debemos borrar siempre la persona raíz para que se eliminen también
                    // sus copias históricas y su actividad.
                    int personaRaizId =
                        fila.PersonaRaizId > 0
                            ? fila.PersonaRaizId
                            : fila.PersonaId;

                    DatabaseHelper.EliminarPersona(personaRaizId);

                    // Quitamos también la fila de la caché visual inmediatamente.
                    _filasVisitasGlobal.RemoveAll(
                        f =>
                            f.PersonaId == personaRaizId
                            || f.PersonaRaizId == personaRaizId);

                    // Vaciamos la caché del mapa para que desaparezca la chincheta.
                    _mapaCargado = false;
                    _htmlMapaCache = "";

                    ActualizarUI_MesMinisterio();
                }
            }
        }

        // =====================================
        // RESTO DEL CÓDIGO (Territorios y Cursos)
        // =====================================

        private void CmbVinculacion_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            // Ignoramos los SelectionChanged que genera la propia carga de
            // Territorios, pero no los bloqueamos porque Ministerio esté cargando.
            if (_cargandoTerritorios) return;

            if (sender is ComboBox combo
                && combo.DataContext is CeldaVuelta celda)
            {
                if (!combo.IsLoaded) return;
                if (!combo.IsDropDownOpen
                    && !combo.IsKeyboardFocusWithin)
                {
                    return;
                }

                string nombreSeleccionado = "";

                if (e.AddedItems.Count > 0
                    && e.AddedItems[0] is OpcionPersonaTerritorio opcion)
                {
                    nombreSeleccionado = opcion.NombreS21;
                }
                else if (combo.SelectedValue is string valorSeleccionado)
                {
                    nombreSeleccionado = valorSeleccionado;
                }

                if (string.IsNullOrWhiteSpace(nombreSeleccionado))
                    return;

                // «Sin asignar» se guarda como tal: vacío, al recargar se volvería a poner sola la
                // persona que más se parece.
                string nombreGuardar = nombreSeleccionado;

                DatabaseHelper.ActualizarVinculacionTerritorio(
                    celda.RegistroId,
                    nombreGuardar);

                celda.NombreS21 = nombreGuardar;

                ActualizarUI_MesTerritorios();
                // El contador "Terrs." de Ministerio depende de esta vinculación.
                // Lo recalculamos inmediatamente para que ambas pestañas queden sincronizadas.
                ActualizarUI_MesMinisterio();
            }
        }

        private void CmbVinculacion_KeyUp(
            object sender,
            KeyEventArgs e)
        {
            if (_cargandoTerritorios) return;

            if (!(sender is ComboBox combo)
                || !(combo.DataContext is CeldaVuelta celda))
            {
                return;
            }

            // Las teclas de navegación/confirmación no cambian el filtro.
            // Así podemos movernos por los resultados y seleccionar con Enter
            // sin que el desplegable se reconstruya continuamente.
            if (e.Key == Key.Up
                || e.Key == Key.Down
                || e.Key == Key.Left
                || e.Key == Key.Right
                || e.Key == Key.Enter
                || e.Key == Key.Tab
                || e.Key == Key.Escape)
            {
                return;
            }

            var txt =
                combo.Template.FindName(
                    "PART_EditableTextBox",
                    combo) as TextBox;

            if (txt == null || !txt.IsKeyboardFocusWithin)
                return;

            string busqueda = (txt.Text ?? "").Trim();

            ICollectionView vista =
                CollectionViewSource.GetDefaultView(
                    celda.ListaPersonasS21);

            if (string.IsNullOrWhiteSpace(busqueda))
            {
                vista.Filter = null;
            }
            else
            {
                vista.Filter = obj =>
                {
                    if (!(obj is OpcionPersonaTerritorio p))
                        return false;

                    // Dejamos siempre disponible la opción de quitar la
                    // asignación y buscamos por cualquiera de los nombres.
                    return
                        p.NombreS21 == VinculoTerritorio.SinAsignar
                        || ContieneTextoTerritorio(p.NombreComun, busqueda)
                        || ContieneTextoTerritorio(p.NombreJWHub, busqueda)
                        || ContieneTextoTerritorio(p.NombreS21, busqueda)
                        || ContieneTextoTerritorio(p.NombreVisible, busqueda);
                };
            }

            vista.Refresh();

            // No tocamos txt.Text ni ItemsSource. Solo abrimos el desplegable.
            // Esto evita el bucle de TextChanged que provocaba las pulsaciones
            // y búsquedas aparentemente "a lo loco".
            combo.IsDropDownOpen = true;
        }

        private static List<OpcionPersonaTerritorio> OrdenarPersonasTerritorioPorSimilitud(
            IEnumerable<OpcionPersonaTerritorio> personas,
            string nombreReferencia)
        {
            var resultado = new List<OpcionPersonaTerritorio>();

            var sinAsignar = personas
                .FirstOrDefault(p => p.NombreS21 == VinculoTerritorio.SinAsignar);

            if (sinAsignar != null)
            {
                resultado.Add(new OpcionPersonaTerritorio
                {
                    NombreS21 = sinAsignar.NombreS21,
                    NombreComun = sinAsignar.NombreComun,
                    NombreJWHub = sinAsignar.NombreJWHub,
                    Coincidencia = -1
                });
            }

            var ordenadas = personas
                .Where(p => p.NombreS21 != VinculoTerritorio.SinAsignar)
                .Select(p =>
                {
                    int similitudNombreCompleto =
                        CalcularSimilitudTerritorio(nombreReferencia, p.NombreS21);
                    int similitudNombreComun =
                        CalcularSimilitudTerritorio(nombreReferencia, p.NombreComun);
                    int similitudJWHub =
                        CalcularSimilitudTerritorio(nombreReferencia, p.NombreJWHub);

                    return new OpcionPersonaTerritorio
                    {
                        NombreS21 = p.NombreS21,
                        NombreComun = p.NombreComun,
                        NombreJWHub = p.NombreJWHub,
                        Coincidencia = Math.Max(
                            similitudNombreCompleto,
                            Math.Max(similitudNombreComun, similitudJWHub))
                    };
                })
                .OrderByDescending(p => p.Coincidencia)
                .ThenBy(p => p.NombreVisible, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            resultado.AddRange(ordenadas);
            return resultado;
        }

        private static int CalcularSimilitudTerritorio(
            string referencia,
            string candidato)
        {
            string a = NormalizarNombreTerritorio(referencia);
            string b = NormalizarNombreTerritorio(candidato);

            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
                return 0;

            if (a == b)
                return 100;

            // Igual que en FormularioPersonaWindow: combinamos parecido directo,
            // parecido con las palabras ordenadas y coincidencia por tokens.
            double directa = SimilitudLevenshteinTerritorio(a, b);

            string tokensA = string.Join(
                " ",
                a.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .OrderBy(x => x));

            string tokensB = string.Join(
                " ",
                b.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                    .OrderBy(x => x));

            double porTokensOrdenados =
                SimilitudLevenshteinTerritorio(tokensA, tokensB);

            var setA = new HashSet<string>(
                a.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

            var setB = new HashSet<string>(
                b.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));

            int union = setA.Union(setB).Count();
            int interseccion = setA.Intersect(setB).Count();

            double coincidenciaTokens =
                union == 0
                    ? 0
                    : (double)interseccion / union;

            double mejor =
                Math.Max(
                    directa,
                    Math.Max(porTokensOrdenados, coincidenciaTokens));

            return Math.Max(
                0,
                Math.Min(100, (int)Math.Round(mejor * 100)));
        }

        private static string NormalizarNombreTerritorio(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return "";

            string descompuesto =
                texto.Trim()
                    .ToLowerInvariant()
                    .Normalize(System.Text.NormalizationForm.FormD);

            var sb = new System.Text.StringBuilder();
            bool ultimoEraEspacio = false;

            foreach (char c in descompuesto)
            {
                UnicodeCategory categoria =
                    CharUnicodeInfo.GetUnicodeCategory(c);

                if (categoria == UnicodeCategory.NonSpacingMark)
                    continue;

                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    ultimoEraEspacio = false;
                }
                else if (!ultimoEraEspacio && sb.Length > 0)
                {
                    sb.Append(' ');
                    ultimoEraEspacio = true;
                }
            }

            return sb.ToString()
                .Trim()
                .Normalize(System.Text.NormalizationForm.FormC);
        }

        private static double SimilitudLevenshteinTerritorio(
            string a,
            string b)
        {
            if (a == b)
                return 1.0;

            if (a.Length == 0 || b.Length == 0)
                return 0.0;

            int[] anterior = new int[b.Length + 1];
            int[] actual = new int[b.Length + 1];

            for (int j = 0; j <= b.Length; j++)
                anterior[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                actual[0] = i;

                for (int j = 1; j <= b.Length; j++)
                {
                    int coste = a[i - 1] == b[j - 1] ? 0 : 1;

                    actual[j] = Math.Min(
                        Math.Min(
                            actual[j - 1] + 1,
                            anterior[j] + 1),
                        anterior[j - 1] + coste);
                }

                var temp = anterior;
                anterior = actual;
                actual = temp;
            }

            int distancia = anterior[b.Length];
            int maximo = Math.Max(a.Length, b.Length);

            return 1.0 - ((double)distancia / maximo);
        }

        private static bool ContieneTextoTerritorio(
            string texto,
            string busqueda)
        {
            if (string.IsNullOrWhiteSpace(busqueda))
                return true;

            if (string.IsNullOrWhiteSpace(texto))
                return false;

            return CultureInfo
                       .GetCultureInfo("es-ES")
                       .CompareInfo
                       .IndexOf(
                           texto,
                           busqueda,
                           CompareOptions.IgnoreCase
                           | CompareOptions.IgnoreNonSpace)
                   >= 0;
        }

        private void BtnEliminarRegistroTerritorio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is CeldaVuelta celda && celda.RegistroId > 0)
            {
                string nombre = string.IsNullOrWhiteSpace(celda.NombreS13)
                    ? "(sin nombre)"
                    : celda.NombreS13;

                string fechas = string.IsNullOrWhiteSpace(celda.Fechas)
                    ? "sin fechas"
                    : celda.Fechas;

                var resultado = MessageBox.Show(
                    $"¿Quieres borrar este registro de territorio?\n\n" +
                    $"Nombre original: {nombre}\n" +
                    $"Fechas: {fechas}\n\n" +
                    "Solo se eliminará este registro concreto. El resto de registros del territorio no se modificarán.",
                    "Borrar registro de territorio",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (resultado == MessageBoxResult.Yes)
                {
                    DatabaseHelper.EliminarRegistroTerritorio(celda.RegistroId);

                    // Conservamos el filtro y la página actuales siempre que
                    // sigan existiendo después de eliminar el registro.
                    ActualizarUI_MesTerritorios();
                    ActualizarUI_MesMinisterio();
                }

                e.Handled = true;
            }
        }

        private void BtnEliminarTerritorio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is FilaTablaTerritorio fila)
            {
                if (MessageBox.Show($"¿Estás seguro de eliminar el territorio '{fila.Nombre}'?\n\nNo se borrarán los datos del pasado, pero dejará de aparecer y contabilizar a partir de este mes.", "Eliminar Territorio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    DatabaseHelper.MarcarTerritorioEliminado(_congreCodigo, fila.Nombre);
                    ActualizarUI_MesTerritorios();
                    ActualizarUI_MesMinisterio();
                }
            }
        }

        private void BtnEditarTerritorio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is FilaTablaTerritorio fila)
            {
                var inputWin = new Window { Title = "Renombrar Territorio", Width = 350, Height = 180, WindowStartupLocation = WindowStartupLocation.CenterScreen, WindowStyle = WindowStyle.ToolWindow, Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)) };
                var grid = new StackPanel { Margin = new Thickness(20) };
                grid.Children.Add(new TextBlock { Text = "Nuevo nombre del territorio:", Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 10) });

                var txt = new TextBox { Text = fila.Nombre, Padding = new Thickness(8), FontSize = 14, Background = new SolidColorBrush(Color.FromRgb(42, 42, 42)), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
                grid.Children.Add(txt);

                var btnSave = new Button { Content = "Guardar Cambios", Width = 120, Margin = new Thickness(0, 15, 0, 0), Background = new SolidColorBrush(Color.FromRgb(0, 120, 212)), Foreground = Brushes.White, Padding = new Thickness(8), BorderThickness = new Thickness(0), Cursor = Cursors.Hand };

                btnSave.Click += (s, args) =>
                {
                    if (!string.IsNullOrWhiteSpace(txt.Text))
                    {
                        DatabaseHelper.RenombrarTerritorioLocal(_congreCodigo, fila.Nombre, txt.Text.Trim());
                        inputWin.DialogResult = true;
                        inputWin.Close();
                    }
                };

                grid.Children.Add(btnSave);
                inputWin.Content = grid;

                if (inputWin.ShowDialog() == true) ActualizarUI_MesTerritorios();
            }
        }

        private void CargarContabilidadList(DateTime mesReferencia)
        {
            var historial = new List<FilaContabilidad>();
            string[] nombresMesesJson = { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };

            // La contabilidad se muestra por año de servicio completo:
            // septiembre del año anterior hasta agosto del año indicado.
            int anioServicio = ObtenerAnioServicio(mesReferencia);
            DateTime inicioAnioServicio = new DateTime(anioServicio - 1, 9, 1);

            for (int i = 0; i < 12; i++)
            {
                DateTime m = inicioAnioServicio.AddMonths(i);
                if (EsPosteriorALaVisita(m)) break;

                string mStr = m.ToString("yyyy-MM");
                string mVisual = char.ToUpper(nombresMesesJson[m.Month - 1][0]) + nombresMesesJson[m.Month - 1].Substring(1) + " " + m.Year;

                var datosDB = DatabaseHelper.ObtenerContabilidad(_congreCodigo, mStr);

                historial.Add(new FilaContabilidad
                {
                    MesReferencia = mStr,
                    NombreMesVisual = mVisual,
                    Gastos = FormatearMonedaContabilidad(datosDB.Gastos),
                    Mantenimiento = FormatearMonedaContabilidad(datosDB.Mantenimiento),
                    ObraMundial = FormatearMonedaContabilidad(datosDB.ObraMundial),
                    ObraResolucion = FormatearMonedaContabilidad(datosDB.ObraResolucion),
                    Saldo = FormatearMonedaContabilidad(datosDB.Saldo),
                    Conciliacion = datosDB.Conciliacion,
                    PublicadoresActivos = CalcularPublicadoresActivosContabilidad(m)
                });
            }

            TablaContabilidad.ItemsSource = historial;
        }

        private int CalcularPublicadoresActivosContabilidad(
            DateTime mes)
        {
            try
            {
                DateTime mesReferencia =
                    new DateTime(
                        mes.Year,
                        mes.Month,
                        1);

                var personas =
                    DatabaseHelper
                        .ObtenerPersonasHistoricasPorMes(
                            _congreCodigo,
                            mesReferencia.ToString("yyyy-MM"));

                int total = 0;

                foreach (Persona persona in personas)
                {
                    if (persona == null
                        || persona.Grupo <= 0)
                    {
                        continue;
                    }

                    DateTime? fechaEliminacion =
                        ParsearFecha(
                            persona.FechaEliminacion);

                    if (fechaEliminacion.HasValue
                        &&
                        new DateTime(
                            fechaEliminacion.Value.Year,
                            fechaEliminacion.Value.Month,
                            1)
                        < mesReferencia)
                    {
                        continue;
                    }

                    DateTime? fechaCreacion =
                        ParsearFecha(
                            persona.FechaCreacion);

                    bool sinCuentaJW =
                        string.IsNullOrWhiteSpace(
                            persona.NombreJWHub)
                        &&
                        string.IsNullOrWhiteSpace(
                            persona.EmailJW);

                    if (!sinCuentaJW
                        &&
                        fechaCreacion.HasValue
                        &&
                        new DateTime(
                            fechaCreacion.Value.Year,
                            fechaCreacion.Value.Month,
                            1)
                        > mesReferencia)
                    {
                        continue;
                    }

                    total++;
                }

                return total;
            }
            catch
            {
                return _totalPublicadoresActivos;
            }
        }

        private static string FormatearMonedaContabilidad(
            double valor)
        {
            return
                valor.ToString(
                    "N2",
                    CultureInfo.GetCultureInfo("es-ES"))
                + " €";
        }

        private void TablaContabilidad_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.Row.Item is FilaContabilidad fila)
                {
                    fila.NormalizarMonedas();
                    fila.ForzarActualizacionPromedio();
                    GuardarFilaContabilidad(fila);
                }
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // La conciliación también se marca o se quita a mano (la de una S-26 escaneada, por ejemplo).
        private void ChkConciliacion_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is FilaContabilidad fila)
            {
                GuardarFilaContabilidad(fila);
            }
        }

        private void GuardarFilaContabilidad(FilaContabilidad fila)
        {
            DatabaseHelper.GuardarContabilidad(
                _congreCodigo,
                fila.MesReferencia,
                new DatabaseHelper.ContabilidadMes
                {
                    Gastos = ParsearMoneda(fila.Gastos),
                    Mantenimiento = ParsearMoneda(fila.Mantenimiento),
                    ObraMundial = ParsearMoneda(fila.ObraMundial),
                    ObraResolucion = ParsearMoneda(fila.ObraResolucion),
                    Saldo = ParsearMoneda(fila.Saldo),
                    Conciliacion = fila.Conciliacion
                });
        }

        // Las S-30 y S-26 de la congregación (se abre donde las dejaron los ancianos para esta
        // visita, si las subieron): se revisa lo que cambia en cada mes y se guarda.
        private void BtnSubirCuentas_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                return;
            }

            string carpeta = Path.Combine(
                ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")),
                ArchivosProgramaWeb.Carpeta("cuentas") ?? "Cuentas de la congregación");

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "S-30 y S-26 de la congregación",
                Filter = CuentasWindow.FiltroArchivos,
                Multiselect = true
            };

            if (Directory.Exists(carpeta))
            {
                dialogo.InitialDirectory = carpeta;
            }

            if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            var ventana = new CuentasWindow(_congreCodigo, _congreNombre, dialogo.FileNames)
            {
                Owner = Window.GetWindow(this)
            };

            if (ventana.ShowDialog() == true)
            {
                ActualizarUI_MesContabilidad();
            }
        }

        // La asistencia de un año de servicio: de septiembre a agosto.
        private void CargarReunionesList(DateTime mesReferencia)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                return;
            }

            DateTime inicio = new DateTime(ObtenerAnioServicio(mesReferencia) - 1, 9, 1);
            var guardada = DatabaseHelper
                .ObtenerAsistencia(_congreCodigo, inicio.ToString("yyyy-MM"), inicio.AddMonths(11).ToString("yyyy-MM"))
                .ToDictionary(a => (a.MesReferencia, a.Tipo));

            string Texto(int? valor) => valor?.ToString(CultureInfo.InvariantCulture) ?? "";

            var filas = new List<FilaReuniones>();

            for (int i = 0; i < 12; i++)
            {
                DateTime m = inicio.AddMonths(i);
                if (EsPosteriorALaVisita(m)) break;

                string mes = m.ToString("yyyy-MM");
                guardada.TryGetValue((mes, ConvertidorS88.EntreSemana), out DatabaseHelper.AsistenciaMes? entreSemana);
                guardada.TryGetValue((mes, ConvertidorS88.FinDeSemana), out DatabaseHelper.AsistenciaMes? finDeSemana);

                var fila = new FilaReuniones
                {
                    MesReferencia = mes,
                    NombreMesVisual = FormatearMes(m),
                    ReunionesEntreSemana = Texto(entreSemana?.Reuniones),
                    AsistenciaEntreSemana = Texto(entreSemana?.Asistencia),
                    ReunionesFinDeSemana = Texto(finDeSemana?.Reuniones),
                    AsistenciaFinDeSemana = Texto(finDeSemana?.Asistencia)
                };

                fila.Guardado = fila.Firma;
                filas.Add(fila);
            }

            TablaReuniones.ItemsSource = filas;
            ActualizarPromedioReuniones();
        }

        // Como en la S-88: el promedio de los promedios semanales de los meses con datos.
        private void ActualizarPromedioReuniones()
        {
            if (TablaReuniones.ItemsSource is not List<FilaReuniones> filas)
            {
                return;
            }

            string Media(Func<FilaReuniones, double?> promedio)
            {
                List<double> valores = filas.Select(promedio).Where(v => v is not null).Select(v => v.Value).ToList();
                return valores.Count == 0 ? "—" : valores.Average().ToString("0.#", CultureInfo.GetCultureInfo("es-ES"));
            }

            TxtPromedioReuniones.Text =
                "Promedio de asistencia mensual: entre semana "
                + Media(f => FilaReuniones.PromedioDe(f.ReunionesEntreSemana, f.AsistenciaEntreSemana))
                + " · fin de semana "
                + Media(f => FilaReuniones.PromedioDe(f.ReunionesFinDeSemana, f.AsistenciaFinDeSemana));
        }

        private void TablaReuniones_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (e.Row.Item is not FilaReuniones fila)
                {
                    return;
                }

                fila.Normalizar();
                ActualizarPromedioReuniones();

                // Solo si cambió algo (al entrar y salir de una celda no se guarda nada).
                if (fila.Firma == fila.Guardado)
                {
                    return;
                }

                DatabaseHelper.GuardarAsistencia(
                    _congreCodigo,
                    new[]
                    {
                        new DatabaseHelper.AsistenciaMes
                        {
                            MesReferencia = fila.MesReferencia,
                            Tipo = ConvertidorS88.EntreSemana,
                            Reuniones = FilaReuniones.Numero(fila.ReunionesEntreSemana),
                            Asistencia = FilaReuniones.Numero(fila.AsistenciaEntreSemana)
                        },
                        new DatabaseHelper.AsistenciaMes
                        {
                            MesReferencia = fila.MesReferencia,
                            Tipo = ConvertidorS88.FinDeSemana,
                            Reuniones = FilaReuniones.Numero(fila.ReunionesFinDeSemana),
                            Asistencia = FilaReuniones.Numero(fila.AsistenciaFinDeSemana)
                        }
                    });

                fila.Guardado = fila.Firma;
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        // La S-88 de la congregación (se abre donde la dejaron los ancianos para esta visita,
        // si la subieron): se revisa lo que cambia y se guarda.
        private void BtnSubirS88_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_congreCodigo))
            {
                return;
            }

            string carpeta = Path.Combine(
                ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesPrograma.ToString("yyyy-MM")),
                ArchivosProgramaWeb.Carpeta("s88") ?? "S-88");

            var dialogo = new Microsoft.Win32.OpenFileDialog
            {
                Title = "S-88 de la congregación (una o varias)",
                Filter = AsistenciaWindow.FiltroArchivos,
                Multiselect = true
            };

            if (Directory.Exists(carpeta))
            {
                dialogo.InitialDirectory = carpeta;
            }

            if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
            {
                return;
            }

            var ventana = new AsistenciaWindow(_congreCodigo, _congreNombre, dialogo.FileNames, null)
            {
                Owner = Window.GetWindow(this)
            };

            if (ventana.ShowDialog() == true)
            {
                ActualizarUI_MesReuniones();
            }
        }

        private double ParsearMoneda(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return 0;
            }

            string limpio =
                texto
                    .Replace("€", "")
                    .Replace("\u00A0", " ")
                    .Trim();

            if (double.TryParse(
                    limpio,
                    NumberStyles.Number,
                    CultureInfo.GetCultureInfo("es-ES"),
                    out double valorEs))
            {
                return valorEs;
            }

            if (double.TryParse(
                    limpio.Replace(",", "."),
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out double valorInv))
            {
                return valorInv;
            }

            return 0;
        }

        private (string Valor, string Notas, Brush ColorValor, string Cursos) LocalizarActividadMes(List<ActividadMensual> historico, DateTime fechaTarget)
        {
            string[] nombresMesesJson = { "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre" };
            string mesBuscado = nombresMesesJson[fechaTarget.Month - 1];
            string anioServicioBuscado = (fechaTarget.Month >= 9) ? (fechaTarget.Year + 1).ToString() : fechaTarget.Year.ToString();

            var brushConv = new BrushConverter();
            var colorBlanco = Brushes.White;
            var colorVerde = (Brush)brushConv.ConvertFrom("#55C855");
            var colorRojo = (Brush)brushConv.ConvertFrom("#FF5555");
            var colorAzulAux = (Brush)brushConv.ConvertFrom("#4BA3E3");
            var colorAmaAux = (Brush)brushConv.ConvertFrom("#FFB900");

            var registro = historico.FirstOrDefault(i => i.Mes.ToLower() == mesBuscado && i.AnioServicio == anioServicioBuscado);
            if (registro == null) return ("-", null, colorBlanco, "");

            string notasDelMes = string.IsNullOrWhiteSpace(registro.Notas) ? null : registro.Notas.Trim();
            string valorVisual = "❌";
            double horasNumericas = 0;
            Brush colorFinal = colorBlanco;

            string hStr = (registro.Horas ?? "").Replace(" ", "").Replace("\t", "").Trim();

            if (!string.IsNullOrEmpty(hStr) && hStr != "0" && hStr != "0.0" && hStr != "0,0")
            {
                valorVisual = hStr;
                double.TryParse(hStr.Replace(",", "."), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out horasNumericas);
            }
            else if (registro.Participacion) { valorVisual = "✅"; colorFinal = colorVerde; }
            else colorFinal = colorRojo;

            if (notasDelMes != null) valorVisual += "*";

            if (registro.PrecursorAuxiliar && horasNumericas > 0)
            {
                if (horasNumericas >= 15) colorFinal = colorAzulAux;
                else colorFinal = colorAmaAux;
            }

            string cursosMes = (registro.CursosBiblicos ?? "").Replace(" ", "").Trim();

            return (valorVisual, notasDelMes, colorFinal, cursosMes);
        }

        /// <summary>
        /// Horas acumuladas del año de servicio hasta <paramref name="mes"/>
        /// y color: rojo si van por debajo del ritmo del requisito
        /// (50 h/mes los regulares; cuota mensual especiales/misioneros).
        /// Devuelve texto vacío si la persona no tiene requisito anual.
        /// </summary>
        private static (string Texto, Brush Color) CrearDiferenciaMes(
            List<ActividadMensual> informes,
            DateTime mes,
            int requisitoAnual,
            bool esPrecursorRegular,
            DateTime? inicioPrecursor)
        {
            double? resultado =
                RequisitoPrecursor.DiferenciaHasta(
                    informes.Select(
                        a => new HorasDeMes(
                            a.Mes,
                            a.AnioServicio,
                            RequisitoPrecursor.LeerHoras(a.Horas),
                            RequisitoPrecursor.CreditoAGuardar(a.Credito, a.Notas))),
                    mes,
                    requisitoAnual,
                    esPrecursorRegular,
                    inicioPrecursor);

            if (resultado is not double diferencia)
            {
                return ("", Brushes.Transparent);
            }

            Brush color =
                diferencia > 0
                    ? new SolidColorBrush(Color.FromRgb(0x4B, 0xA3, 0xE3))
                    : diferencia < 0
                        ? new SolidColorBrush(Color.FromRgb(0xFF, 0x9A, 0xA3))
                        : new SolidColorBrush(Color.FromRgb(0x9E, 0xA4, 0xAE));

            return (RequisitoPrecursor.TextoDiferencia(diferencia), color);
        }


        private bool EsFechaEnRango(string fechaStr, DateTime inicio, DateTime fin)
        {
            if (string.IsNullOrWhiteSpace(fechaStr)) return false;
            DateTime? fecha = ParsearFecha(fechaStr);
            if (fecha.HasValue) return fecha.Value >= inicio && fecha.Value <= fin;
            return false;
        }

        private CeldaVuelta CrearCeldaVuelta(
            TerritorioJSON asig,
            List<OpcionPersonaTerritorio> personasS21,
            Dictionary<string, string> cacheFuzzy,
            bool soloLectura)
        {
            var celda =
                new CeldaVuelta();

            if (asig == null || string.IsNullOrWhiteSpace(asig.AsignadoA))
            {
                celda.ListaPersonasS21 = personasS21;
                return celda;
            }

            celda.EsVisible = Visibility.Visible;
            celda.RegistroId = asig.Id;
            celda.NombreS13 = asig.AsignadoA;
            celda.Fechas =
                $"{(string.IsNullOrWhiteSpace(asig.FechaAsignado) ? "--" : asig.FechaAsignado)} " +
                $"al {(string.IsNullOrWhiteSpace(asig.FechaCompletado) ? "--" : asig.FechaCompletado)}";

            // El de una visita anterior: la persona que se le puso entonces, sin proponer ni guardar nada.
            if (soloLectura)
            {
                string persona = (asig.NombreVinculado ?? "").Trim();

                celda.SoloLectura = true;
                celda.NombreS21 = VinculoTerritorio.EsSinAsignar(persona)
                    ? VinculoTerritorio.TextoSinAsignar
                    : persona.Length == 0
                        ? "—"
                        : personasS21.FirstOrDefault(p => string.Equals(p.NombreS21, persona, StringComparison.OrdinalIgnoreCase))?.NombreVisible ?? persona;
                return celda;
            }

            // Cada registro de S-13 recibe su propia lista de candidatos,
            // ordenada de mayor a menor parecido con el nombre del registro.
            // Las opciones se clonan para que el porcentaje sea específico
            // de este registro y no se comparta con otras filas.
            celda.ListaPersonasS21 =
                OrdenarPersonasTerritorioPorSimilitud(
                    personasS21,
                    asig.AsignadoA);

            if (VinculoTerritorio.EsSinAsignar(asig.NombreVinculado))
            {
                celda.NombreS21 = VinculoTerritorio.SinAsignar;
            }
            else if (string.IsNullOrWhiteSpace(asig.NombreVinculado)
                && VinculoTerritorio.EsCampana(asig.AsignadoA))
            {
                // Una campaña no es de nadie: no se busca a quién se parece.
                celda.NombreS21 = VinculoTerritorio.SinAsignar;
                GuardarVinculoAutomatico(asig, celda.NombreS21);
            }
            else if (!string.IsNullOrWhiteSpace(asig.NombreVinculado)
                && personasS21.Any(
                    p =>
                        string.Equals(
                            p.NombreS21,
                            asig.NombreVinculado,
                            StringComparison.OrdinalIgnoreCase)))
            {
                celda.NombreS21 = asig.NombreVinculado;
            }
            else if (cacheFuzzy.ContainsKey(asig.AsignadoA))
            {
                celda.NombreS21 = cacheFuzzy[asig.AsignadoA];

                GuardarVinculoAutomatico(
                    asig,
                    celda.NombreS21);
            }
            else
            {
                string mejorMatch = "";
                int mayorSim = 0;
                int menorDif = 999;

                foreach (var persona in celda.ListaPersonasS21.Skip(1))
                {
                    int similitudNombre =
                        CalcularSimilitudTerritorio(
                            asig.AsignadoA,
                            persona.NombreS21);

                    int similitudNombreComun =
                        CalcularSimilitudTerritorio(
                            asig.AsignadoA,
                            persona.NombreComun);

                    int similitudJWHub =
                        CalcularSimilitudTerritorio(
                            asig.AsignadoA,
                            persona.NombreJWHub);

                    int sim =
                        Math.Max(
                            similitudNombre,
                            Math.Max(
                                similitudNombreComun,
                                similitudJWHub));

                    int dif =
                        Math.Abs(
                            asig.AsignadoA.Length
                            - persona.NombreS21.Length);

                    if (sim > mayorSim
                        || (sim == mayorSim && dif < menorDif))
                    {
                        mayorSim = sim;
                        menorDif = dif;
                        mejorMatch = persona.NombreS21;
                    }
                }

                if (mayorSim >= 50)
                {
                    celda.NombreS21 = mejorMatch;
                    cacheFuzzy[asig.AsignadoA] = mejorMatch;

                    GuardarVinculoAutomatico(
                        asig,
                        mejorMatch);
                }
                else
                {
                    cacheFuzzy[asig.AsignadoA] = "";
                }
            }

            return celda;
        }

        /// <summary>
        /// Guarda el vínculo calculado solo si el registro no tiene ninguno.
        /// Antes podía sustituir uno puesto a mano cuando esa persona no estaba
        /// en la lista del mes que se miraba, y las demás filas de un mismo
        /// nombre se mostraban sin guardarse (y no contaban como devueltos).
        /// </summary>
        private static void GuardarVinculoAutomatico(
            TerritorioJSON asig,
            string nombreS21)
        {
            if (string.IsNullOrWhiteSpace(nombreS21)
                || !string.IsNullOrWhiteSpace(asig.NombreVinculado))
            {
                return;
            }

            DatabaseHelper.ActualizarVinculacionTerritorio(
                asig.Id,
                nombreS21);
        }

        private DateTime? ParsearFecha(string fechaStr)
        {
            if (string.IsNullOrWhiteSpace(fechaStr)) return null;
            if (DateTime.TryParseExact(fechaStr.Trim(), "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out DateTime dtExact)) return dtExact;
            if (DateTime.TryParse(fechaStr.Trim(), out DateTime dtFlexible)) return dtFlexible;
            return null;
        }

        

        private void BtnEditarS303_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is Button btn)
                || !(btn.Tag is DocumentoS303UI docUI)
                || docUI.DocumentoOriginal == null)
            {
                return;
            }

            try
            {
                string rutaOrigen =
                    DatabaseHelper.ExtraerDocumentoDesdeBD(
                        docUI.DocumentoOriginal.Id,
                        docUI.DocumentoOriginal.NombreArchivo);

                if (string.IsNullOrWhiteSpace(rutaOrigen)
                    || !File.Exists(rutaOrigen))
                {
                    MessageBox.Show(
                        "No se ha podido recuperar el PDF desde la base de datos.",
                        "S-303",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                    return;
                }

                if (docUI.EsPlantilla)
                {
                    string mesRef = _mesS303.ToString("yyyy-MM");
                    string nombreCopia = $"S-303_{_congreCodigo}_{mesRef}.pdf";

                    string carpetaEdicion =
                        Path.Combine(
                            Path.GetTempPath(),
                            "SCCosmos",
                            "S303Edicion",
                            _congreCodigo ?? "Congregacion",
                            mesRef);

                    Directory.CreateDirectory(carpetaEdicion);

                    string rutaCopia =
                        Path.Combine(
                            carpetaEdicion,
                            nombreCopia);

                    // OBTENER DATOS PARA AUTO-COMPLETAR
                    var congre =
                        DatabaseHelper
                            .ObtenerCongregaciones()
                            .FirstOrDefault(c =>
                                c.Codigo == _congreCodigo);

                    string fechaVisitaStr = "";

                    using (var conn =
                           new Microsoft.Data.Sqlite.SqliteConnection(
                               $"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True"))
                    {
                        conn.Open();

                        var cmd = conn.CreateCommand();
                        cmd.CommandText =
                            "SELECT FechaMartes FROM Semanas WHERE Congregacion = @c AND Actividad = 'Visita' AND FechaMartes LIKE @m || '%' LIMIT 1";
                        cmd.Parameters.AddWithValue("@c", _congreNombre);
                        cmd.Parameters.AddWithValue("@m", mesRef);

                        var res = cmd.ExecuteScalar();

                        if (res != null
                            &&
                            DateTime.TryParse(
                                res.ToString(),
                                out DateTime fMartes))
                        {
                            DateTime fDom =
                                fMartes.AddDays(5);

                            fechaVisitaStr =
                                $"Del {fMartes.Day} de {fMartes.ToString("MMM", new CultureInfo("es-ES"))} "
                                + $"al {fDom.Day} de {fDom.ToString("MMM", new CultureInfo("es-ES"))} de {fDom.Year}";
                        }
                    }

                    string nomSC =
                        DatabaseHelper
                            .ObtenerConfiguracion(
                                "NombreSC",
                                "")
                            .Trim();

                    string apeSC =
                        DatabaseHelper.ObtenerConfiguracion(
                            "ApellidosSC",
                            "");

                    if (string.IsNullOrEmpty(apeSC))
                    {
                        apeSC =
                            DatabaseHelper.ObtenerConfiguracion(
                                "ApellidoSC",
                                "");
                    }

                    string nombreCompletoSC =
                        $"{nomSC} {apeSC}".Trim();

                    string numCirc =
                        DatabaseHelper.ObtenerConfiguracion(
                            "NumeroCircuito",
                            "");

                    using (PdfDocument pdfDoc =
                           new PdfDocument(
                               new PdfReader(rutaOrigen),
                               new PdfWriter(rutaCopia)))
                    {
                        PdfAcroForm form =
                            PdfAcroForm.GetAcroForm(
                                pdfDoc,
                                true);

                        if (form != null)
                        {
                            float tamanoLetra = 10f;

                            var f1 = form.GetField("900_1_Text_SanSerif");
                            if (f1 != null)
                            {
                                f1.SetFontSize(tamanoLetra);
                                f1.SetValue(_congreCodigo ?? "");
                            }

                            var f2 = form.GetField("900_2_Text_SanSerif");
                            if (f2 != null)
                            {
                                f2.SetFontSize(tamanoLetra);
                                f2.SetValue(fechaVisitaStr ?? "");
                            }

                            var f3 = form.GetField("900_3_Text_SanSerif");
                            if (f3 != null)
                            {
                                f3.SetFontSize(tamanoLetra);
                                f3.SetValue(_congreNombre ?? "");
                            }

                            var f4 = form.GetField("900_4_Text_SanSerif");
                            if (f4 != null)
                            {
                                f4.SetFontSize(tamanoLetra);
                                f4.SetValue(congre?.Municipio ?? "");
                            }

                            var f5 = form.GetField("900_5_Text_SanSerif");
                            if (f5 != null)
                            {
                                f5.SetFontSize(tamanoLetra);
                                f5.SetValue(congre?.Provincia ?? "");
                            }

                            var f6 = form.GetField("900_6_Text_SanSerif");
                            if (f6 != null)
                            {
                                f6.SetFontSize(tamanoLetra);
                                f6.SetValue(nombreCompletoSC);
                            }

                            var f7 = form.GetField("900_7_Text_SanSerif");
                            if (f7 != null)
                            {
                                f7.SetFontSize(tamanoLetra);
                                f7.SetValue(numCirc ?? "");
                            }
                        }
                    }

                    // La copia se guarda inmediatamente como BLOB.
                    DatabaseHelper.InsertarDocumento(
                        "S-303",
                        nombreCopia,
                        rutaCopia);

                    ArchivoDocumento documentoCreado =
                        DatabaseHelper.ObtenerS303(
                            _congreCodigo,
                            mesRef);

                    if (documentoCreado != null)
                    {
                        DocumentosAbiertos.Abrir(
                            documentoCreado.Id,
                            documentoCreado.NombreArchivo);
                    }

                    ActualizarUI_MesS303();
                }
                else
                {
                    DocumentosAbiertos.Abrir(
                        docUI.DocumentoOriginal.Id,
                        docUI.DocumentoOriginal.NombreArchivo);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo abrir o preparar el S-303.\n\n"
                    + ex.Message,
                    "S-303",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void BtnGuardarS303BD_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (sender is Button btn
                &&
                btn.Tag is DocumentoS303UI docUI
                &&
                !docUI.EsPlantilla
                &&
                docUI.DocumentoOriginal != null)
            {
                string ruta =
                    docUI.DocumentoOriginal.RutaLocal;

                if (string.IsNullOrWhiteSpace(ruta)
                    || !File.Exists(ruta))
                {
                    ruta =
                        DatabaseHelper.ExtraerDocumentoDesdeBD(
                            docUI.DocumentoOriginal.Id,
                            docUI.DocumentoOriginal.NombreArchivo);
                }

                GuardarS303EnBaseDeDatos(
                    docUI.DocumentoOriginal,
                    ruta,
                    mostrarConfirmacion: true);
            }
        }

        private void GuardarS303EnBaseDeDatos(
            ArchivoDocumento documento,
            string rutaArchivo,
            bool mostrarConfirmacion)
        {
            try
            {
                if (documento == null
                    || documento.Id <= 0
                    || string.IsNullOrWhiteSpace(rutaArchivo)
                    || !File.Exists(rutaArchivo))
                {
                    throw new FileNotFoundException(
                        "No se encuentra la copia editable del S-303.");
                }

                DatabaseHelper.ActualizarDocumentoDesdeArchivo(
                    documento.Id,
                    rutaArchivo);

                if (mostrarConfirmacion)
                {
                    MessageBox.Show(
                        "El S-303 se ha guardado en la base de datos. Los cambios estarán disponibles en los demás dispositivos que usen esta BBDD.",
                        "S-303 guardado",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }

                CargarS303yS2();
            }
            catch (Exception ex)
            {
                if (mostrarConfirmacion)
                {
                    MessageBox.Show(
                        "No se pudieron guardar los cambios del S-303 en la base de datos.\n\n"
                        + ex.Message,
                        "S-303",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private void BtnEliminarS303_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is DocumentoS303UI docUI)
            {
                if (!docUI.EsPlantilla && docUI.DocumentoOriginal != null)
                {
                    if (MessageBox.Show("¿Eliminar el S-303 de este mes? Se perderán los datos que hubieras escrito en el PDF.", "Eliminar S-303", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                    {
                        // 1. Borramos el archivo físico del disco duro
                        try { if (File.Exists(docUI.DocumentoOriginal.RutaLocal)) File.Delete(docUI.DocumentoOriginal.RutaLocal); } catch { }

                        // 2. Buscamos TODOS los registros en la base de datos asociados a este S-303 y los aniquilamos
                        string mesRef = _mesS303.ToString("yyyy-MM");

                        while (DatabaseHelper.ObtenerS303(_congreCodigo, mesRef) is { } doc)
                        {
                            DatabaseHelper.EliminarDocumento(doc.Id);
                        }

                        // 3. Vaciamos la lista por completo y la recargamos
                        ListaS303.ItemsSource = null;
                        CargarS303yS2();
                    }
                }
            }
        }

        private void CargarS303yS2()
        {
            // 1. Cargar S-303 inteligente (Busca copia o pide plantilla)
            var listaUI = new List<DocumentoS303UI>();
            string mesRef = _mesS303.ToString("yyyy-MM");

            // El mismo del Archivo del circuito › S-303 y S-2 › {congregación} › {esta visita}.
            var docEspecifico = DatabaseHelper.ObtenerS303(_congreCodigo, mesRef);

            if (docEspecifico != null)
            {
                listaUI.Add(new DocumentoS303UI
                {
                    NombreVisual = $"Informe S-303 - {_congreNombre} ({FormatearMes(_mesS303)})",
                    TextoBoton = "✏️ Abrir / Editar",
                    EsPlantilla = false,
                    DocumentoOriginal = docEspecifico
                });
            }
            else
            {
                // Se busca primero en el apartado nuevo del S-303 y, si aún no
                // hay nada, en la categoría clásica (archivos antiguos).
                var plantilla = DatabaseHelper.ObtenerDocumentos("Envío de S-303|S-303")
                    .Where(d => d.NombreArchivo.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(d => d.Id)
                    .FirstOrDefault()
                    ?? DatabaseHelper.ObtenerDocumentos("Envío de S-303")
                        .FirstOrDefault(d => d.NombreArchivo.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));

                if (plantilla != null)
                {
                    listaUI.Add(new DocumentoS303UI
                    {
                        NombreVisual = EsPasada ? "Esta visita no tiene S-303." : $"Plantilla detectada: {plantilla.NombreArchivo}",
                        TextoBoton = EsPasada ? "📄 Crear" : "📄 Crear para este mes",
                        EsPlantilla = true,
                        DocumentoOriginal = plantilla
                    });
                }
            }

            if (listaUI.Count > 0)
            {
                ListaS303.ItemsSource = null;
                ListaS303.ItemsSource = listaUI;
                ListaS303.Visibility = Visibility.Visible;
                TxtSinS303.Visibility = Visibility.Collapsed;
            }
            else
            {
                ListaS303.ItemsSource = null;
                ListaS303.Visibility = Visibility.Collapsed;
                TxtSinS303.Text = "No se ha subido la plantilla genérica del S-303.\nPor favor, súbela primero desde 'Correspondencia > Visitas a las congregaciones > Envío de S-303'.";
                TxtSinS303.Visibility = Visibility.Visible;
            }

            // 2. Cargar S-2: los nombramientos y bajas pendientes y los que ya se han tramitado, con sus cartas
            RefrescarTablaRecomendacionesS2();

            // 3. El mensaje a la congregación
            PintarMensajeS303();
        }

        // Lo que se envió y se decidió en esta visita (EnviosS303); null si no consta nada.
        private EnvioS303 _envio;

        // El mensaje ya se envió, pero se está preparando otra vez.
        private bool _enviarOtraVez;

        // El mensaje: si se envió, se ve sin poder cambiarlo; si no, se escribe aquí y se envía. En una visita
        // pasada de la que no consta ninguno, no sale nada.
        private void PintarMensajeS303()
        {
            bool enviado = _envio?.Enviado is not null && (EsPasada || !_enviarOtraVez);
            bool porEnviar = !enviado && !EsPasada;

            PanelMensajeS303.Visibility = enviado || porEnviar ? Visibility.Visible : Visibility.Collapsed;
            PanelDatosEnvioS303.Visibility = enviado ? Visibility.Visible : Visibility.Collapsed;
            BtnEnviarOtraVezS303.Visibility = enviado && !EsPasada ? Visibility.Visible : Visibility.Collapsed;
            BarraEditorEnvio.Visibility = porEnviar ? Visibility.Visible : Visibility.Collapsed;
            PanelControlesEnvio.Visibility = porEnviar ? Visibility.Visible : Visibility.Collapsed;
            TxtAsuntoEnvio.IsReadOnly = !porEnviar;

            if (enviado)
            {
                TxtDatosEnvioS303.Text = $"Enviado el {_envio.Enviado.Value.ToString("d 'de' MMMM 'de' yyyy 'a las' H:mm", new CultureInfo("es-ES"))} a {_envio.Para}"
                    + (_envio.Adjuntos.Count > 0 ? "\nCon: " + string.Join(", ", _envio.Adjuntos) : "");
            }

            TxtAsuntoEnvio.Text = enviado
                ? _envio.Asunto
                : DatabaseHelper.ObtenerConfiguracion("Asunto_Envío de S-303", "Informe S-303").Replace("[Congregacion]", _congreNombre);

            string cuerpo = enviado
                ? _envio.Cuerpo
                : DatabaseHelper.ObtenerConfiguracion("Email_Envío de S-303", "Queridos hermanos,<br><br>Adjunto el informe S-303 de la visita.<br><br>Un saludo cariñoso.").Replace("[Congregacion]", _congreNombre);

            // Inyectamos el HTML directamente en el editor visual
            WbEditorHelper.SetSoloLectura(WbEditorEnvio, enviado);
            WbEditorHelper.SetHtml(WbEditorEnvio, cuerpo);
        }

        private void BtnEnviarOtraVezS303_Click(object sender, RoutedEventArgs e)
        {
            _enviarOtraVez = true;
            PintarMensajeS303();
        }

        private void RefrescarTablaRecomendacionesS2()
        {
            using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True"))
            {
                conn.Open();
                string mes = _mesS303.ToString("yyyy-MM");
                _envio = EnviosS303.Leer(conn, _congreCodigo ?? "", mes);
                ListaCartasS303.ItemsSource = EnviosS303.Cartas(conn, _congreCodigo ?? "", mes).Select(c => new CartaS303UI { Id = c.Id, Nombre = c.Nombre }).ToList();
            }

            var recomendaciones = DatabaseHelper.ObtenerRecomendaciones()
                // Incluir tanto nombramientos como bajas. Hub puede devolver
                // congregación con código, por lo que no se exige igualdad literal.
                // Las de otra visita, en la suya (y en una pasada ya no hay pendientes).
                .Where(r => EsRecomendacionDeCongregacionActual(r.Congregacion) && EnviosS303.EsDeLaVisita(r.Fecha, _visita, _visitas, DateTime.Today))
                .Select(r => new RecomendacionS2UI { Original = r, Decision = "No" })
                .ToList();

            PanelPendientesS303.Visibility = EsPasada ? Visibility.Collapsed : Visibility.Visible;

            // Lo tramitado: en una visita pasada, siempre (también para decir que no consta nada).
            var decisiones = _envio?.Decisiones ?? new List<DecisionS2>();
            PanelTramitadosS303.Visibility = EsPasada || decisiones.Count > 0 || ListaCartasS303.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TablaTramitadosS303.ItemsSource = decisiones;
            TablaTramitadosS303.Visibility = decisiones.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            PanelCartasS303.Visibility = ListaCartasS303.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtSinTramitadosS303.Visibility = decisiones.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtSinTramitadosS303.Text = ListaCartasS303.Items.Count > 0
                ? "No consta qué se aprobó o se canceló (se anota desde la versión 2.1.147). Está lo que hay en el Archivo del circuito:"
                : "De esta visita no consta ningún nombramiento ni baja.";

            // También si no queda ninguna: al enviar se procesa lo que haya en la tabla, y las de antes ya están tramitadas.
            TablaS2.ItemsSource = recomendaciones;

            if (recomendaciones.Count > 0)
            {
                TablaS2.Visibility = Visibility.Visible;
                TxtSinS2.Visibility = Visibility.Collapsed;
            }
            else
            {
                TablaS2.Visibility = Visibility.Collapsed;
                TxtSinS2.Visibility = Visibility.Visible;
            }

            // Sin recomendaciones no hay carta de nombramientos que hacer.
            PanelCartaNombramientos.Visibility = recomendaciones.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            PintarRecomendacionesAgenda(recomendaciones);
        }

        // Una carta de la visita: solo para verla (no se vigila: lo que se cambie allí no vuelve a la base).
        private void BtnVerCartaS303_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { DataContext: CartaS303UI carta }) return;

            try
            {
                string ruta = DatabaseHelper.ExtraerDocumentoDesdeBD(carta.Id, carta.Nombre);

                if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
                {
                    throw new FileNotFoundException("No se ha podido recuperar el archivo desde la base de datos.");
                }

                Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se puede abrir.\n\n" + ex.Message, "S-303", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // Guarda en la base lo que se acaba de hacer fuera (JW Hub, el correo). Si no se puede, no para el envío: se anota.
        private static void AnotarEnEnvio(Action<Microsoft.Data.Sqlite.SqliteConnection> anotar)
        {
            try
            {
                using var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
                conn.Open();
                anotar(conn);
            }
            catch (Exception ex)
            {
                RegistroErrores.Anotar(ex, "S303.Anotar");
            }
        }

        private bool EsRecomendacionDeCongregacionActual(string congregacionHub)
        {
            string recibido = NormalizarTextoCongregacion(congregacionHub);
            string actual = NormalizarTextoCongregacion(_congreNombre);
            if (string.IsNullOrEmpty(recibido) || string.IsNullOrEmpty(actual)) return false;
            if (recibido == actual) return true;

            // Hub suele añadir el número entre paréntesis a la congregación.
            string codigo = (_congreCodigo ?? "").Trim();
            if (!string.IsNullOrEmpty(codigo))
            {
                var sinCodigo = System.Text.RegularExpressions.Regex.Replace(
                    congregacionHub ?? "", @"\s*\(" + System.Text.RegularExpressions.Regex.Escape(codigo) + @"\)\s*$", "",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (NormalizarTextoCongregacion(sinCodigo) == actual) return true;
            }
            return false;
        }

        private static string NormalizarTextoCongregacion(string valor)
        {
            string descompuesto = (valor ?? "").Trim().Normalize(System.Text.NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (char c in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(char.ToLowerInvariant(c));
            }
            return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        private static bool EsBajaDeNombramiento(RecomendacionHub rec)
        {
            string texto = ((rec?.Tipo ?? "") + " " + (rec?.RecomendadoComo ?? "")).ToLowerInvariant();
            return texto.Contains("baja") || texto.Contains("cese") || texto.Contains("cesar")
                   || texto.Contains("remoci") || texto.Contains("relevo")
                   || texto.Contains("dejar de servir") || texto.Contains("deja de servir");
        }

        // Lo que lleva la carta: lo que se aprueba ahora y lo aprobado antes que no llegó a ir en ningún mensaje
        // (JW Hub se paró a medias o el correo no salió).
        private List<RecomendacionHub> AprobadasParaCarta(IEnumerable<RecomendacionS2UI> decisiones) =>
            (_envio?.AprobadasSinEnviar ?? new List<DecisionS2>())
                .Select(d => new RecomendacionHub { Hermano = d.Hermano, Tipo = d.Tipo, RecomendadoComo = d.RecomendadoComo })
                .Concat(decisiones.Where(d => d.Aprobar).Select(d => d.Original))
                .ToList();

        // Con los mismos aprobados es la misma carta: se conserva lo que se haya cambiado en ella.
        private string FirmaSeleccionCarta(IEnumerable<RecomendacionS2UI> decisiones)
        {
            return (_congreCodigo ?? "") + "|" + _mesS303.ToString("yyyy-MM") + "|" + DateTime.Today.ToString("yyyy-MM-dd") + "|" +
                   string.Join("|", AprobadasParaCarta(decisiones)
                       .Select(r => r.Hermano + ":" + r.Tipo + ":" + r.RecomendadoComo)
                       .OrderBy(x => x, StringComparer.OrdinalIgnoreCase));
        }

        private ArchivoDocumento ObtenerPlantillaCartaNombramientos()
        {
            // Apartado nuevo de la carta; si aún no hay nada ahí, se busca el
            // archivo clásico subido en la categoría simple.
            var nueva = DatabaseHelper.ObtenerDocumentos("Envío de S-303|Carta de nombramientos")
                .OrderByDescending(d => d.Id).FirstOrDefault();

            if (nueva != null) return nueva;

            return DatabaseHelper.ObtenerDocumentos("Envío de S-303")
                .Where(d => string.Equals(d.NombreArchivo?.Trim(), "Carta de nombramiento.docx", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.Id).FirstOrDefault();
        }

        private string PrepararCartaNombramientos(List<RecomendacionS2UI> decisiones, bool regenerar)
        {
            var firma = FirmaSeleccionCarta(decisiones);
            if (!regenerar && firma == _firmaCartaNombramientos &&
                !string.IsNullOrWhiteSpace(_cartaNombramientosEditable) && File.Exists(_cartaNombramientosEditable))
                return _cartaNombramientosEditable;

            ArchivoDocumento plantilla = ObtenerPlantillaCartaNombramientos();
            if (plantilla == null) throw new FileNotFoundException(
                "No se encuentra 'Carta de nombramiento.docx' en Correspondencia > Visitas a congregaciones > Envío de S-303.");

            string rutaOrigen = DatabaseHelper.ExtraerDocumentoDesdeBD(plantilla.Id, plantilla.NombreArchivo);
            if (string.IsNullOrWhiteSpace(rutaOrigen) || !File.Exists(rutaOrigen))
                throw new IOException("El archivo de la carta no tiene contenido accesible en la base de datos.");

            string directorio = Path.Combine(Path.GetTempPath(), "SCCosmos", "CartasNombramiento", _congreCodigo ?? "SinCongregacion");
            Directory.CreateDirectory(directorio);
            string ruta = Path.Combine(directorio, "Carta_nombramiento_" + _mesS303.ToString("yyyy-MM") + "_" + Guid.NewGuid().ToString("N") + ".docx");
            File.Copy(rutaOrigen, ruta, true);

            var aprobadas = AprobadasParaCarta(decisiones);
            string nombresSiervos = string.Join(", ", aprobadas.Where(r => !EsBajaDeNombramiento(r) &&
                ((r.RecomendadoComo ?? "") + " " + (r.Tipo ?? "")).IndexOf("siervo", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(r => r.Hermano).Distinct(StringComparer.OrdinalIgnoreCase));
            string nombresAncianos = string.Join(", ", aprobadas.Where(r => !EsBajaDeNombramiento(r) &&
                ((r.RecomendadoComo ?? "") + " " + (r.Tipo ?? "")).IndexOf("anciano", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(r => r.Hermano).Distinct(StringComparer.OrdinalIgnoreCase));
            string nombresBajas = string.Join(", ", aprobadas.Where(EsBajaDeNombramiento)
                .Select(r => r.Hermano).Distinct(StringComparer.OrdinalIgnoreCase));

            string nombreSC = DatabaseHelper.ObtenerConfiguracion("NombreSC", "").Trim();
            string apellidoSC = DatabaseHelper.ObtenerConfiguracion("ApellidosSC", "").Trim();
            if (string.IsNullOrEmpty(apellidoSC)) apellidoSC = DatabaseHelper.ObtenerConfiguracion("ApellidoSC", "").Trim();
            string circuito = DatabaseHelper.ObtenerConfiguracion("NombreCircuito", "").Trim();
            if (string.IsNullOrEmpty(circuito)) circuito = DatabaseHelper.ObtenerConfiguracion("Circuito", "").Trim();
            if (string.IsNullOrEmpty(circuito)) circuito = DatabaseHelper.ObtenerConfiguracion("NumeroCircuito", "").Trim();
            string congre = (_congreNombre ?? "").Trim() + (string.IsNullOrWhiteSpace(_congreCodigo) ? "" : " (" + _congreCodigo + ")");

            var valores = new Dictionary<string, string>
            {
                ["$_FECHA"] = DateTime.Today.ToString("dd/MM/yyyy", new CultureInfo("es-ES")),
                ["$_SC"] = (nombreSC + " " + apellidoSC).Trim(),
                ["$_CIRCUITO"] = circuito,
                ["$_SM"] = nombresSiervos,
                ["$_ANCIANOS"] = nombresAncianos,
                ["$_BAJAS"] = nombresBajas,
                ["$_CONGREGACION"] = congre
            };

            using (var documento = Xceed.Words.NET.DocX.Load(ruta))
            {
                foreach (var kv in valores.OrderByDescending(kv => kv.Key.Length))
                    documento.ReplaceText(kv.Key, kv.Value ?? "");
                documento.Save();
            }
            _cartaNombramientosEditable = ruta;
            _firmaCartaNombramientos = firma;
            return ruta;
        }

        private static IWebElement esperaArchivoParaCarta(IWebDriver driver, WebDriverWait wait)
        {
            return wait.Until(d => d.FindElements(By.XPath("//input[@type='file']")).FirstOrDefault());
        }

        private static string ConvertirCartaNombramientosAPdf(string rutaDocx)
        {
            string rutaPdf = DocumentoHelper.ConvertirAPdfSiEsWord(rutaDocx);
            if (string.IsNullOrWhiteSpace(rutaPdf) ||
                !string.Equals(Path.GetExtension(rutaPdf), ".pdf", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(rutaPdf) || new FileInfo(rutaPdf).Length == 0)
            {
                throw new IOException("No se ha conseguido convertir 'Carta de nombramiento.docx' a un PDF válido. " +
                                      "Comprueba que Word/LibreOffice esté disponible y cierra el documento antes de enviar.");
            }
            return rutaPdf;
        }

        private void BtnAbrirCartaNombramiento_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var filas = (TablaS2.ItemsSource as IEnumerable<RecomendacionS2UI>)?.ToList()
                            ?? new List<RecomendacionS2UI>();
                string ruta = PrepararCartaNombramientos(filas, false);
                Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
                TxtEstadoCarta.Text = "Copia editable abierta. Guarda los cambios en Word y cierra el documento antes del envío.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Carta de nombramientos", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnRegenerarCartaNombramiento_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var filas = (TablaS2.ItemsSource as IEnumerable<RecomendacionS2UI>)?.ToList()
                            ?? new List<RecomendacionS2UI>();
                string ruta = PrepararCartaNombramientos(filas, true);
                TxtEstadoCarta.Text = "Carta regenerada desde la plantilla. Se ha creado una copia nueva; las ediciones anteriores no se transfieren.";
                Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Carta de nombramientos", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnFormato_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string comando)
            {
                try { WbEditorEnvio.InvokeScript("eval", $"document.execCommand('{comando}', false, null);"); } catch { }
            }
        }

        private void CmbTamano_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cmb && cmb.SelectedItem is ComboBoxItem item && cmb.IsLoaded)
            {
                try { WbEditorEnvio.InvokeScript("eval", $"document.execCommand('fontSize', false, '{item.Tag}');"); } catch { }
            }
        }

        private async void BtnEnviarS2_Click(object sender, RoutedEventArgs e)
        {
            string mesRef = _mesS303.ToString("yyyy-MM");

            // Verificamos que el S-303 se haya generado (con lo último que se haya escrito en él)
            DocumentosAbiertos.GuardarCambios(ya: true);
            var docEspecifico = DatabaseHelper.ObtenerS303(_congreCodigo, mesRef);

            if (docEspecifico == null || !File.Exists(docEspecifico.RutaLocal))
            {
                MessageBox.Show("No se puede enviar el correo porque aún no has creado la plantilla del S-303 para este mes.", "Falta S-303", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var congre = DatabaseHelper.ObtenerCongregaciones().FirstOrDefault(c => c.Codigo == _congreCodigo);
            string emailDestino = congre?.Email ?? "";

            if (string.IsNullOrWhiteSpace(emailDestino))
            {
                MessageBox.Show("La congregación no tiene una dirección de correo electrónico configurada. Añádela primero desde el apartado de Edición de Congregaciones.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string folderPath = NavegadorAutomatico.CarpetaPerfil();

            if (!Directory.Exists(folderPath))
            {
                MessageBox.Show("Debes ir a 'Configuración' y vincular tu cuenta de correo primero.", "Perfil no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string asunto = TxtAsuntoEnvio.Text;
            string cuerpoHtml = "";
            try { cuerpoHtml = WbEditorEnvio.InvokeScript("eval", "document.body.innerHTML").ToString(); } catch { }
            string rutaS303 = docEspecifico.RutaLocal;
            bool copiaSrv = ChkCopiaSRV.IsChecked == true;

            // Extraemos las recomendaciones (S-2) con la decisión Sí/No elegida.
            var recomendacionesS2 = (TablaS2.ItemsSource as IEnumerable<RecomendacionS2UI>)?.ToList()
                                    ?? new List<RecomendacionS2UI>();
            var recomendacionesAAprobar = recomendacionesS2.Where(r => r.Aprobar).Select(r => r.Original).ToList();
            var recomendacionesACancelar = recomendacionesS2.Where(r => !r.Aprobar).Select(r => r.Original).ToList();

            // Si ahora no se aprueba nada, la carta que ya está hecha: la que se quedó sin enviar o, al enviarlo otra
            // vez, la del último mensaje.
            (int Id, string Nombre)? cartaHecha = null;
            if (recomendacionesAAprobar.Count == 0) AnotarEnEnvio(c => cartaHecha = EnviosS303.CartaHecha(c, _congreCodigo, mesRef));
            bool conCarta = cartaHecha != null || AprobadasParaCarta(recomendacionesS2).Count > 0;

            if (recomendacionesS2.Count > 0)
            {
                var confirmacion = MessageBox.Show(
                    $"Se van a procesar {recomendacionesS2.Count} recomendaciones de {_congreNombre}:\n\n" +
                    $"  • APROBAR: {recomendacionesAAprobar.Count}\n" +
                    $"  • CANCELAR: {recomendacionesACancelar.Count}\n\n" +
                    "Las marcadas como «No» se CANCELARÁN en JW Hub. Estos cambios pueden tener consecuencias reales.\n\n" +
                    "¿Confirmas las decisiones y el envío posterior del correo S-303?",
                    "Confirmar recomendaciones y bajas", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (confirmacion != MessageBoxResult.Yes) return;
            }
            else if (MessageBox.Show(
                "No hay recomendaciones pendientes para esta congregación. " +
                (conCarta ? "¿Enviar el S-303 con la carta de nombramientos de lo que ya está aprobado?" : "¿Enviar solo el S-303?"),
                "Confirmar envío", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return;
            }

            // Si hay aprobaciones, el PDF debe existir ANTES de cambiar el estado
            // de ninguna recomendación en Hub. Si falla Word/LibreOffice, no se
            // altera Hub ni se envía una carta incompleta.
            string rutaCartaPdf = null;
            string nombreGuardada = cartaHecha?.Nombre ?? EnviosS303.NombreCarta;
            if (conCarta)
            {
                try
                {
                    rutaCartaPdf = cartaHecha is { } hecha
                        ? DatabaseHelper.ExtraerDocumentoDesdeBD(hecha.Id, hecha.Nombre)
                        : ConvertirCartaNombramientosAPdf(PrepararCartaNombramientos(recomendacionesS2, false));

                    if (!File.Exists(rutaCartaPdf)) throw new FileNotFoundException("No se ha podido recuperar la carta desde la base de datos.");
                }
                catch (Exception ex)
                {
                    MessageBox.Show("No se pudo preparar la carta de nombramientos en PDF. " +
                                    "No se ha modificado JW Hub ni enviado el correo.\n\n" + ex.Message,
                                    "Carta de nombramientos", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }

            if (PanelCargando != null) PanelCargando.Visibility = Visibility.Visible;
            var botonEnvio = sender as FrameworkElement;
            if (botonEnvio != null) botonEnvio.IsEnabled = false;

            try
            {
                // Procesamos primero Hub y luego el correo. Cada operación confirmada
                // se elimina de la bandeja local: una interrupción no debe provocar
                // que se repitan automáticamente aprobaciones ya ejecutadas.
                var decisiones = recomendacionesS2.ToList();
                string codigo = _congreCodigo;
                await Task.Run(() =>
                {
                    foreach (var fila in decisiones)
                    {
                        if (fila.Aprobar)
                        {
                            SincronizadorJWHub.AprobarRecomendacionHubSinCorreo(
                                folderPath, fila.Original, DateTime.Today);
                        }
                        else
                        {
                            SincronizadorJWHub.CancelarRecomendacionHub(
                                folderPath, fila.Original);
                        }

                        DatabaseHelper.EliminarRecomendacionProcesada(fila.Original);
                        AnotarEnEnvio(c => EnviosS303.AnotarDecision(c, codigo, mesRef,
                            new DecisionS2(fila.Hermano ?? "", fila.Tipo ?? "", fila.RecomendadoComo ?? "", fila.Aprobar, DateTime.Now)));
                    }

                    // La carta, a la carpeta de la visita en el Archivo del circuito: también si después el correo no sale.
                    if (rutaCartaPdf != null && cartaHecha == null)
                    {
                        AnotarEnEnvio(c => nombreGuardada = EnviosS303.GuardarCarta(c, codigo, mesRef, File.ReadAllBytes(rutaCartaPdf)));
                    }
                });

                await Task.Run(() =>
                {
                    // 1. AUTOMATIZACIÓN DE SELENIUM PARA EL ENVÍO DEL S-303: el navegador elegido en
                    // Configuración (NavegadorAutomatico), con su perfil.
                    IWebDriver driver = NavegadorAutomatico.Abrir(new OpcionesNavegador());

                    try
                    {
                        // Vamos al correo
                        driver.Navigate().GoToUrl("https://mail.jwpub.org/owa/#path=/mail");
                        WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));

                        // Clic en "Nuevo"
                        IWebElement btnNuevo = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[contains(@title, 'Escribir un mensaje nuevo') or .//span[text()='Nuevo']]"));
                            foreach (var btn in botones) { if (btn.Displayed && btn.Enabled) return btn; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnNuevo);

                        // Campo "Para" (Congregación)
                        IWebElement inputCorreo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@aria-label='Para' and @role='textbox']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        System.Threading.Thread.Sleep(500);
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputCorreo);

                        inputCorreo.SendKeys(emailDestino);
                        System.Threading.Thread.Sleep(500);
                        inputCorreo.SendKeys(Keys.Return);
                        System.Threading.Thread.Sleep(200);

                        // Si hay que enviar copia a SRV
                        if (copiaSrv)
                        {
                            string emailSrv = DatabaseHelper.ObtenerConfiguracion("EmailSRV", "srv.es@jwpub.org"); // Parametrizable
                            inputCorreo.SendKeys(emailSrv);
                            System.Threading.Thread.Sleep(500);
                            inputCorreo.SendKeys(Keys.Return);
                            System.Threading.Thread.Sleep(200);
                        }
                        inputCorreo.SendKeys(Keys.Tab); // Salir del campo Para

                        // Asunto
                        IWebElement inputAsunto = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[contains(@aria-label, 'Asunto') or @placeholder='Agregar un asunto']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputAsunto);
                        inputAsunto.SendKeys(asunto);

                        // Adjuntar S-303
                        IWebElement inputArchivo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@type='file']"));
                            return inputs.Count > 0 ? inputs[0] : null;
                        });
                        inputArchivo.SendKeys(rutaS303);
                        System.Threading.Thread.Sleep(1000);

                        // Esperar a que la subida del PDF termine (hasta 90 segundos si el internet va lento)
                        WebDriverWait waitSubida = new WebDriverWait(driver, TimeSpan.FromSeconds(90));
                        string nombreCortoS303 = Path.GetFileNameWithoutExtension(rutaS303);
                        if (nombreCortoS303.Length > 15) nombreCortoS303 = nombreCortoS303.Substring(0, 15);
                        try { waitSubida.Until(d => d.PageSource.Contains(nombreCortoS303)); } catch { }

                        try
                        {
                            waitSubida.Until(d => {
                                var spinners = d.FindElements(By.XPath("//div[contains(@class, 'spinnerAnimation')]"));
                                if (spinners.Count == 0)
                                {
                                    System.Threading.Thread.Sleep(1000);
                                    return d.FindElements(By.XPath("//div[contains(@class, 'spinnerAnimation')]")).Count == 0;
                                }
                                return false;
                            });
                        }
                        catch { }

                        System.Threading.Thread.Sleep(2000);

                        // Carta: SOLO se adjunta si hubo al menos una aprobación.
                        if (!string.IsNullOrWhiteSpace(rutaCartaPdf))
                        {
                            // El input original puede haberse recreado tras subir el S-303.
                            var inputCarta = esperaArchivoParaCarta(driver, wait);
                            inputCarta.SendKeys(rutaCartaPdf);
                            WebDriverWait esperaCarta = new WebDriverWait(driver, TimeSpan.FromSeconds(90));
                            string nombreCarta = Path.GetFileNameWithoutExtension(rutaCartaPdf);
                            if (nombreCarta.Length > 15) nombreCarta = nombreCarta.Substring(0, 15);
                            esperaCarta.Until(d => d.PageSource.Contains(nombreCarta));
                            esperaCarta.Until(d => !d.FindElements(By.XPath(
                                "//div[contains(@class, 'spinnerAnimation')]")).Any(x => x.Displayed));
                        }

                        // Cuerpo del mensaje (Ya está en HTML gracias al editor)
                        IWebElement inputCuerpo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//div[@role='textbox' and @aria-label='Cuerpo del mensaje']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        ((IJavaScriptExecutor)driver).ExecuteScript(
                            "arguments[0].focus(); document.execCommand('insertHTML', false, arguments[1]);",
                            inputCuerpo, cuerpoHtml);

                        System.Threading.Thread.Sleep(1000);

                        // Clic en Enviar
                        IWebElement btnEnviar = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[@aria-label='Enviar' or @title='Enviar']"));
                            foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnEnviar);

                        // Dejamos 4 segundos para asegurarnos de que da tiempo a que la página procese el envío
                        System.Threading.Thread.Sleep(4000);
                    }
                    finally
                    {
                        if (driver != null) driver.Quit();
                    }

                });

                AnotarEnEnvio(c => EnviosS303.AnotarMensaje(c, codigo, mesRef, DateTime.Now,
                    emailDestino + (copiaSrv ? ", " + DatabaseHelper.ObtenerConfiguracion("EmailSRV", "srv.es@jwpub.org") : ""),
                    asunto, cuerpoHtml,
                    new[] { docEspecifico.NombreArchivo }.Concat(rutaCartaPdf != null ? new[] { nombreGuardada } : Array.Empty<string>())));

                _enviarOtraVez = false;
                CargarS303yS2();
                MessageBox.Show("El S-303 se ha enviado. Las aprobaciones y cancelaciones de JW Hub se han procesado. " +
                                (rutaCartaPdf != null ? "Se adjuntó la carta de nombramientos en PDF." : "No se adjuntó carta porque no hubo aprobaciones."),
                                "Envío completado", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                RefrescarTablaRecomendacionesS2();
                MessageBox.Show("No se ha completado el proceso. Es posible que algunas decisiones en JW Hub " +
                                "ya estén aplicadas, pero que el correo todavía NO se haya enviado. " +
                                "Consulta la bandeja de recomendaciones y la carpeta de enviados antes de reintentar.\n\n" +
                                ex.Message, "Proceso interrumpido", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                if (botonEnvio != null) botonEnvio.IsEnabled = true;
                if (PanelCargando != null) PanelCargando.Visibility = Visibility.Collapsed;
            }
        }

        public class MesSelectorVisita { public DateTime FechaBase { get; set; } public string NombreVisual { get; set; } }

        /// <summary>Una carta (u otro archivo) de la visita, del Archivo del circuito.</summary>
        public class CartaS303UI { public int Id { get; set; } public string Nombre { get; set; } }

        public class RecomendacionS2UI : INotifyPropertyChanged
        {
            public RecomendacionHub Original { get; set; }
            public string Hermano => Original?.Hermano;
            public string Tipo => Original?.Tipo;
            public string RecomendadoComo => Original?.RecomendadoComo;

            // Decisión elegida en el select: «Sí» = aprobar en JW Hub;
            // «No» = cancelar en JW Hub al enviar.
            private string _decision = "No";
            public string Decision
            {
                get { return _decision; }
                set
                {
                    _decision = value ?? "No";
                    OnPropertyChanged("Decision");
                    OnPropertyChanged("Aprobar");
                }
            }

            public bool Aprobar =>
                string.Equals(_decision, "Sí", StringComparison.OrdinalIgnoreCase);

            public event PropertyChangedEventHandler PropertyChanged;
            protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public class FilaVisitaPublisher
        {
            public int PersonaId { get; set; }
            public int PersonaRaizId { get; set; }
            public string Nombre { get; set; }
            public string NombreComun { get; set; }
            public string NombreVisual { get; set; }
            public string AlertaTooltip { get; set; }
            public string NombreJWHub { get; set; }
            public int Grupo { get; set; }
            public string GrupoPredicacion => Grupo > 0 ? $"GRUPO {Grupo}" : "SIN ASIGNAR";
            public string Nombramiento { get; set; }
            public string Servicio { get; set; }
            public string Edad { get; set; }
            public string AniosBautizado { get; set; }
            public string Sexo { get; set; }
            public DateTime FechaNacimientoReal { get; set; }
            public string Foto { get; set; }

            public string ActividadM1 { get; set; }
            public string ActividadM2 { get; set; }
            public string ActividadM3 { get; set; }
            public string ActividadM4 { get; set; }
            public string ActividadM5 { get; set; }
            public string ActividadM6 { get; set; }

            public string NotasM1 { get; set; }
            public string NotasM2 { get; set; }
            public string NotasM3 { get; set; }
            public string NotasM4 { get; set; }
            public string NotasM5 { get; set; }
            public string NotasM6 { get; set; }

            public Brush ColorM1 { get; set; }
            public Brush ColorM2 { get; set; }
            public Brush ColorM3 { get; set; }
            public Brush ColorM4 { get; set; }
            public Brush ColorM5 { get; set; }
            public Brush ColorM6 { get; set; }

            // Diferencia con el ritmo del año de servicio hasta cada mes
            // («+15» adelanto, «-50» atraso); solo precursores.
            public string DiferenciaM1 { get; set; } = "";
            public string DiferenciaM2 { get; set; } = "";
            public string DiferenciaM3 { get; set; } = "";
            public string DiferenciaM4 { get; set; } = "";
            public string DiferenciaM5 { get; set; } = "";
            public string DiferenciaM6 { get; set; } = "";

            public Brush ColorDiferenciaM1 { get; set; } = Brushes.Gray;
            public Brush ColorDiferenciaM2 { get; set; } = Brushes.Gray;
            public Brush ColorDiferenciaM3 { get; set; } = Brushes.Gray;
            public Brush ColorDiferenciaM4 { get; set; } = Brushes.Gray;
            public Brush ColorDiferenciaM5 { get; set; } = Brushes.Gray;
            public Brush ColorDiferenciaM6 { get; set; } = Brushes.Gray;

            public string CursosUltimoMes { get; set; }
            public string TerritoriosTrabajados { get; set; }
            public bool EsPrecursor { get; set; }

            // Sin actividad informada en los últimos 6 meses.
            public bool EsInactivo { get; set; }

            // Nombre del apartado en el que se agrupa la fila dentro de la
            // tabla: los inactivos van bajo su propia cabecera al final.
            public string SeccionTabla =>
                EsInactivo ? "PUBLICADORES INACTIVOS" : "Activos";
        }

        public class FilaTablaTerritorio
        {
            public string Nombre { get; set; }
            public string UltimaVez { get; set; }

            // Estados calculados con exactamente las mismas reglas que las
            // tarjetas-resumen. Se usan para filtrar el listado al pulsarlas.
            public bool TrabajadoUltimos6Meses { get; set; }
            public bool TrabajadoAnioServicio { get; set; }
            public bool TrabajandoseEnFechaCorte { get; set; }
            public bool Caducado { get; set; }
            public bool SinTrabajar1Ano { get; set; }
            public bool SinTrabajar2Anos { get; set; }

            public List<CeldaVuelta>
                RegistrosAnioServicio
            { get; set; } =
                new List<CeldaVuelta>();
        }

        public class CeldaVuelta
        {
            public int RegistroId { get; set; }
            public string NombreS13 { get; set; }
            public string NombreS21 { get; set; }
            public string Fechas { get; set; }

            /// <summary>Debajo del selector de personas: el nombre tal como viene en el S-13.</summary>
            public string TextoNombreS13 =>
                string.IsNullOrWhiteSpace(NombreS13) ? "(sin nombre en el S-13)" : NombreS13.Trim();

            public string AyudaNombreS13 => "En el registro S-13: " + TextoNombreS13;

            /// <summary>De una visita anterior: se ve la persona, sin el selector ni el botón de borrar.</summary>
            public bool SoloLectura { get; set; }
            public Visibility VerEdicion => SoloLectura ? Visibility.Collapsed : Visibility.Visible;
            public Visibility VerSoloLectura => SoloLectura ? Visibility.Visible : Visibility.Collapsed;

            public List<OpcionPersonaTerritorio> ListaPersonasS21 { get; set; } =
                new List<OpcionPersonaTerritorio>();
            public Visibility EsVisible { get; set; } = Visibility.Collapsed;
        }

        public class OpcionPersonaTerritorio
        {
            public int PersonaId { get; set; }
            public string NombreS21 { get; set; }
            public string NombreComun { get; set; }
            public string NombreJWHub { get; set; }
            public int Coincidencia { get; set; }

            // Para mostrar una persona en Territorios usamos este orden:
            // 1) Nombre común, 2) Nombre JW Hub, 3) Nombre completo/S-21.
            public string NombreVisible
            {
                get
                {
                    if (!string.IsNullOrWhiteSpace(NombreComun))
                        return NombreComun.Trim();

                    if (!string.IsNullOrWhiteSpace(NombreJWHub))
                        return NombreJWHub.Trim();

                    return NombreS21?.Trim() ?? "";
                }
            }

            public string TextoMostrar
            {
                get
                {
                    if (NombreS21 == VinculoTerritorio.SinAsignar)
                        return VinculoTerritorio.TextoSinAsignar;

                    string nombre = NombreVisible;

                    return Coincidencia >= 0
                        ? $"{nombre} — {Coincidencia}%"
                        : nombre;
                }
            }

            public override string ToString() => TextoMostrar;
        }

        public class EstadisticasGrupo
        {
            public int NumeroGrupo { get; set; }
            public string NombreGrupo => $"Grupo {NumeroGrupo}";
            public int NumPublicadores { get; set; }
            public int NumPrecursores { get; set; }
            public int NumAncianos { get; set; }
            public int NumSM { get; set; }
            public double AnchoPublicadores => NumPublicadores * 15;
            public double AnchoPrecursores => NumPrecursores * 15;
            public double AnchoAncianos => NumAncianos * 15;
            public double AnchoSM => NumSM * 15;
        }

        public class EstadisticasInformacion
        {
            public int TotalPersonas { get; set; }
            public int TotalHombres { get; set; }
            public int TotalMujeres { get; set; }
            public int NoBautizados { get; set; }
            public int Ancianos { get; set; }
            public int SiervosMinisteriales { get; set; }
            public int PrecursoresRegulares { get; set; }
            public int PrecursoresEspeciales { get; set; }
            public int AuxiliaresMesEscogido { get; set; }
            public int Auxiliares6Meses { get; set; }
            public int BautizadosRecientes { get; set; }
            public int Irregulares { get; set; }
            public string MediaEdad { get; set; }
            public int TotalCursos { get; set; }
            public string MediaCursos { get; set; }
        }

        public class CategoriaNotas
        {
            public string Cabecera { get; set; }
            public List<NotaVisita> Preguntas { get; set; }
        }

        public class DiaProgramaUI
        {
            public string Dia { get; set; }
            public List<BotonActividadUI> Actividades { get; set; } =
                new List<BotonActividadUI>();

            public Visibility VerSinActividades =>
                Actividades == null || Actividades.Count == 0
                    ? Visibility.Visible
                    : Visibility.Collapsed;
        }

        public class FilaPrograma
        {
            public string Turno { get; set; }
            public string Persona { get; set; }
            public CeldaPrograma Miercoles { get; set; }
            public CeldaPrograma Jueves { get; set; }
            public CeldaPrograma Viernes { get; set; }
            public CeldaPrograma Sabado { get; set; }
            public CeldaPrograma Domingo { get; set; }
        }

        public class DocumentoS303UI
        {
            public string NombreVisual { get; set; }
            public string TextoBoton { get; set; }
            public bool EsPlantilla { get; set; }

            // ESTO ES LO QUE LO OCULTA SI ES UNA PLANTILLA
            public Visibility VerBotonBorrar => EsPlantilla ? Visibility.Collapsed : Visibility.Visible;

            public ArchivoDocumento DocumentoOriginal { get; set; }
        }

        public class CeldaPrograma
        {
            public string Dia { get; set; }
            public string Turno { get; set; }
            public string Responsable { get; set; }
            public Visibility VerBotonAnadir { get; set; }
            public List<BotonActividadUI> ListaActividades { get; set; }
        }

        public class BotonActividadUI
        {
            public string Hora { get; set; }
            public string TipoActividad { get; set; }
            public string Acompanante { get; set; }
            public string Ubicacion { get; set; }
            public string Notas { get; set; }

            // Se mantienen estas propiedades por compatibilidad con código
            // histórico del programa de la visita.
            public string Texto { get; set; }
            public string Dia { get; set; }
            public string Turno { get; set; }
            public string Responsable { get; set; }
            public DatabaseHelper.ActividadPrograma ActividadDB { get; set; }

            /// <summary>La insignia solo aparece si hay persona concreta.</summary>
            public System.Windows.Visibility VerResponsable =>
                string.IsNullOrWhiteSpace(Responsable)
                    ? System.Windows.Visibility.Collapsed
                    : System.Windows.Visibility.Visible;

            /// <summary>El botón de Google Maps solo aparece si hay ubicación.</summary>
            public System.Windows.Visibility VerMapa =>
                (ActividadDB != null
                 && (ActividadDB.Latitud != 0
                     || ActividadDB.Longitud != 0
                     || !string.IsNullOrWhiteSpace(
                         ActividadDB.Direccion)))
                    ? System.Windows.Visibility.Visible
                    : System.Windows.Visibility.Collapsed;
        }

        /// <summary>Un mes de la asistencia a las reuniones (S-88), con sus promedios semanales.</summary>
        public class FilaReuniones : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;

            private string _reunionesEntreSemana = "";
            private string _asistenciaEntreSemana = "";
            private string _reunionesFinDeSemana = "";
            private string _asistenciaFinDeSemana = "";

            public string MesReferencia { get; set; } = "";

            public string NombreMesVisual { get; set; } = "";

            /// <summary>Lo último guardado (para no guardar si no cambia nada).</summary>
            public string Guardado { get; set; } = "";

            public string Firma => $"{ReunionesEntreSemana}|{AsistenciaEntreSemana}|{ReunionesFinDeSemana}|{AsistenciaFinDeSemana}";

            public string ReunionesEntreSemana
            {
                get => _reunionesEntreSemana;
                set { _reunionesEntreSemana = value ?? ""; Avisar(nameof(ReunionesEntreSemana), nameof(PromedioEntreSemana)); }
            }

            public string AsistenciaEntreSemana
            {
                get => _asistenciaEntreSemana;
                set { _asistenciaEntreSemana = value ?? ""; Avisar(nameof(AsistenciaEntreSemana), nameof(PromedioEntreSemana)); }
            }

            public string ReunionesFinDeSemana
            {
                get => _reunionesFinDeSemana;
                set { _reunionesFinDeSemana = value ?? ""; Avisar(nameof(ReunionesFinDeSemana), nameof(PromedioFinDeSemana)); }
            }

            public string AsistenciaFinDeSemana
            {
                get => _asistenciaFinDeSemana;
                set { _asistenciaFinDeSemana = value ?? ""; Avisar(nameof(AsistenciaFinDeSemana), nameof(PromedioFinDeSemana)); }
            }

            public string PromedioEntreSemana => Texto(PromedioDe(ReunionesEntreSemana, AsistenciaEntreSemana));

            public string PromedioFinDeSemana => Texto(PromedioDe(ReunionesFinDeSemana, AsistenciaFinDeSemana));

            /// <summary>Un número entero (solo sus cifras); null si no hay.</summary>
            public static int? Numero(string texto)
            {
                string cifras = new string((texto ?? "").Where(char.IsDigit).ToArray());
                return cifras.Length > 0 && cifras.Length <= 6 ? int.Parse(cifras, CultureInfo.InvariantCulture) : null;
            }

            /// <summary>La asistencia media por reunión; null si falta algo.</summary>
            public static double? PromedioDe(string reuniones, string asistencia) =>
                Numero(reuniones) is int n && n > 0 && Numero(asistencia) is int total ? total / (double)n : null;

            private static string Texto(double? promedio) =>
                promedio?.ToString("0.#", CultureInfo.GetCultureInfo("es-ES")) ?? "";

            /// <summary>Deja solo las cifras de lo escrito.</summary>
            public void Normalizar()
            {
                ReunionesEntreSemana = Numero(ReunionesEntreSemana)?.ToString(CultureInfo.InvariantCulture) ?? "";
                AsistenciaEntreSemana = Numero(AsistenciaEntreSemana)?.ToString(CultureInfo.InvariantCulture) ?? "";
                ReunionesFinDeSemana = Numero(ReunionesFinDeSemana)?.ToString(CultureInfo.InvariantCulture) ?? "";
                AsistenciaFinDeSemana = Numero(AsistenciaFinDeSemana)?.ToString(CultureInfo.InvariantCulture) ?? "";
            }

            private void Avisar(params string[] propiedades)
            {
                foreach (string propiedad in propiedades)
                {
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propiedad));
                }
            }
        }

        public class FilaContabilidad : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler PropertyChanged;

            private string _gastos;
            private string _mantenimiento;
            private string _obraMundial;
            private string _obraResolucion;
            private string _saldo;
            private int _publicadoresActivos;

            public string MesReferencia { get; set; }
            public string NombreMesVisual { get; set; }

            public string Gastos
            {
                get => _gastos;
                set
                {
                    if (_gastos == value) return;
                    _gastos = value;
                    OnPropertyChanged(nameof(Gastos));
                    OnPropertyChanged(nameof(Promedio));
                }
            }

            public string Mantenimiento
            {
                get => _mantenimiento;
                set
                {
                    if (_mantenimiento == value) return;
                    _mantenimiento = value;
                    OnPropertyChanged(nameof(Mantenimiento));
                }
            }

            public string ObraMundial
            {
                get => _obraMundial;
                set
                {
                    if (_obraMundial == value) return;
                    _obraMundial = value;
                    OnPropertyChanged(nameof(ObraMundial));
                    OnPropertyChanged(nameof(Promedio));
                }
            }

            public string ObraResolucion
            {
                get => _obraResolucion;
                set
                {
                    if (_obraResolucion == value) return;
                    _obraResolucion = value;
                    OnPropertyChanged(nameof(ObraResolucion));
                }
            }

            public string Saldo
            {
                get => _saldo;
                set
                {
                    if (_saldo == value) return;
                    _saldo = value;
                    OnPropertyChanged(nameof(Saldo));
                }
            }

            /// <summary>La conciliación de la S-26: true, cuadra; false, no; null, sin dato.</summary>
            public bool? Conciliacion { get; set; }

            /// <summary>Para el check: marcado solo si cuadra (sin dato, sin marcar).</summary>
            public bool ConciliacionMarcada
            {
                get => Conciliacion == true;
                set
                {
                    if (ConciliacionMarcada == value) return;
                    Conciliacion = value;
                    OnPropertyChanged(nameof(ConciliacionMarcada));
                }
            }

            public int PublicadoresActivos
            {
                get => _publicadoresActivos;
                set
                {
                    if (_publicadoresActivos == value) return;
                    _publicadoresActivos = value;
                    OnPropertyChanged(nameof(PublicadoresActivos));
                    OnPropertyChanged(nameof(Promedio));
                }
            }

            public string Promedio
            {
                get
                {
                    // El promedio solicitado se calcula únicamente con
                    // Gastos + Obra mundial.
                    double suma =
                        ParsearMonedaHelper(Gastos)
                        +
                        ParsearMonedaHelper(ObraMundial);

                    if (PublicadoresActivos <= 0)
                    {
                        return "0,00 €";
                    }

                    return
                        (suma / PublicadoresActivos)
                            .ToString(
                                "N2",
                                CultureInfo.GetCultureInfo("es-ES"))
                        + " €";
                }
            }

            public void NormalizarMonedas()
            {
                Gastos = FormatearMonedaHelper(ParsearMonedaHelper(Gastos));
                Mantenimiento = FormatearMonedaHelper(ParsearMonedaHelper(Mantenimiento));
                ObraMundial = FormatearMonedaHelper(ParsearMonedaHelper(ObraMundial));
                ObraResolucion = FormatearMonedaHelper(ParsearMonedaHelper(ObraResolucion));
                Saldo = FormatearMonedaHelper(ParsearMonedaHelper(Saldo));
            }

            public void ForzarActualizacionPromedio()
            {
                OnPropertyChanged(nameof(Promedio));
            }

            private void OnPropertyChanged(string nombre)
            {
                PropertyChanged?.Invoke(
                    this,
                    new PropertyChangedEventArgs(nombre));
            }

            private static string FormatearMonedaHelper(double valor)
            {
                return
                    valor.ToString(
                        "N2",
                        CultureInfo.GetCultureInfo("es-ES"))
                    + " €";
            }

            private static double ParsearMonedaHelper(string texto)
            {
                if (string.IsNullOrWhiteSpace(texto))
                {
                    return 0;
                }

                string limpio =
                    texto
                        .Replace("€", "")
                        .Replace("\u00A0", " ")
                        .Trim();

                if (double.TryParse(
                        limpio,
                        NumberStyles.Number,
                        CultureInfo.GetCultureInfo("es-ES"),
                        out double valorEs))
                {
                    return valorEs;
                }

                if (double.TryParse(
                        limpio.Replace(",", "."),
                        NumberStyles.Any,
                        CultureInfo.InvariantCulture,
                        out double valorInv))
                {
                    return valorInv;
                }

                return 0;
            }
        }
    }
}