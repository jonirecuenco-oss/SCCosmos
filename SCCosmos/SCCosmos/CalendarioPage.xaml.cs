using iText.Forms;
using iText.Kernel.Pdf;
using OpenQA.Selenium;
using OpenQA.Selenium.Firefox;
using OpenQA.Selenium.Support.UI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using System.Windows.Input;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace SCCosmos
{
    public partial class CalendarioPage : Page, IActualizablePorSincro
    {
        public ObservableCollection<SemanaCalendario> ColeccionSemanas { get; set; }
        private ICollectionView _vistaAgrupada;

        /// <summary>
        /// Semana que debe resaltarse brevemente al abrir el calendario
        /// (la fija el enlace «Próxima» del Inicio). Formato yyyy-MM-dd.
        /// </summary>
        public static string SemanaDestacadaPendiente = "";

        private bool _cargaIniciada;
        private bool _cancelarCarga;
        private bool _cargandoCalendario;
        private bool _recargaPendiente;

        // Importación nativa de Windows para simular el teclado
        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);
        private const byte VK_RETURN = 0x0D; // Código de la tecla ENTER
        private const int KEYEVENTF_KEYUP = 0x0002;

        private bool _vistaCalendario;
        private DateTime _mesCalendario =
            new DateTime(
                DateTime.Today.Year,
                DateTime.Today.Month,
                1);

        public CalendarioPage()
        {
            InitializeComponent();

            // La esposa del SC en el calendario solo ve "Ver visita":
            // sin configurar ciclo ni cargadores de meses.
            if (!PerfilAcceso.AccesoCompleto)
            {
                BtnCiclo.Visibility = Visibility.Collapsed;
            }

            ColeccionSemanas = new ObservableCollection<SemanaCalendario>();
            _vistaAgrupada = CollectionViewSource.GetDefaultView(ColeccionSemanas);

            _vistaAgrupada.SortDescriptions.Add(new SortDescription("FechaMartes", ListSortDirection.Ascending));
            _vistaAgrupada.SortDescriptions.Add(new SortDescription("Id", ListSortDirection.Ascending));
            _vistaAgrupada.GroupDescriptions.Add(new PropertyGroupDescription("Banner"));

            // La tabla se enlaza vacía; los datos se cargan después, en
            // segundo plano, con el aviso de «Cargando…» ya en pantalla.
            TablaRuta.ItemsSource = _vistaAgrupada;

            PintarBotonTareas();

            this.Loaded += CalendarioPage_Loaded;
            this.Unloaded += CalendarioPage_Unloaded;
        }

        /// <summary>
        /// Prepara en segundo plano todas las semanas del calendario (el rango
        /// con datos más un año por cada lado), sin tocar la interfaz.
        /// </summary>
        private async Task<List<SemanaCalendario>> ConstruirSemanasAsync()
        {
            return await Task.Run(() =>
            {
                DateTime hoy = DateTime.Today;
                DateTime martesActual = hoy;
                while (martesActual.DayOfWeek != DayOfWeek.Tuesday)
                {
                    martesActual = martesActual.AddDays(-1);
                }

                // Se carga de una vez todo el rango con datos (más un año de
                // margen por cada lado): así al desplazarse ya no hay que ir
                // añadiendo meses y el scroll no tiene tirones.
                DateTime inicio = martesActual.AddDays(-52 * 7);
                DateTime fin = martesActual.AddDays(52 * 7);

                List<SemanaCalendario> todas = DatabaseHelper.ObtenerTodasLasSemanas();

                foreach (SemanaCalendario semana in todas)
                {
                    if (semana.FechaMartes.AddDays(-52 * 7) < inicio)
                    {
                        inicio = semana.FechaMartes.AddDays(-52 * 7);
                    }

                    if (semana.FechaMartes.AddDays(52 * 7) > fin)
                    {
                        fin = semana.FechaMartes.AddDays(52 * 7);
                    }
                }

                var porFecha = new Dictionary<DateTime, List<SemanaCalendario>>();

                foreach (SemanaCalendario semana in todas)
                {
                    DateTime clave = semana.FechaMartes.Date;

                    if (!porFecha.TryGetValue(clave, out List<SemanaCalendario> listaFecha))
                    {
                        listaFecha = new List<SemanaCalendario>();
                        porFecha[clave] = listaFecha;
                    }

                    listaFecha.Add(semana);
                }

                var resultado = new List<SemanaCalendario>();

                DateTime bucleFecha = inicio;
                while (bucleFecha <= fin)
                {
                    if (!porFecha.TryGetValue(bucleFecha.Date, out List<SemanaCalendario> semanasEnEstaFecha))
                    {
                        semanasEnEstaFecha = new List<SemanaCalendario>
                        {
                            new SemanaCalendario
                            {
                                FechaMartes = bucleFecha,
                                Actividad = "",
                                Congregacion = "",
                                Acompanante = "",
                                Tipo = "",
                                Alojamiento = ""
                            }
                        };
                    }

                    for (int i = 0; i < semanasEnEstaFecha.Count; i++)
                    {
                        SemanaCalendario s = semanasEnEstaFecha[i];

                        if (i > 0)
                        {
                            s.EsClonada = Visibility.Visible;
                        }

                        resultado.Add(delayEstado(s));
                    }

                    bucleFecha = bucleFecha.AddDays(7);
                }

                return resultado;
            });
        }

        private List<SemanaCalendario> LeerSemanasDeBD(DateTime fecha)
        {
            string isoId = fecha.ToString("yyyy-MM-dd");
            List<SemanaCalendario> semanasEnEstaFecha = DatabaseHelper.ObtenerTodasSemanasPorFecha(isoId);

            if (semanasEnEstaFecha.Count == 0)
            {
                var semanaVacia = new SemanaCalendario
                {
                    FechaMartes = fecha,
                    Actividad = "",
                    Congregacion = "",
                    Acompanante = "",
                    Tipo = "",
                    Alojamiento = ""
                };
                semanasEnEstaFecha.Add(semanaVacia);
            }

            for (int i = 0; i < semanasEnEstaFecha.Count; i++)
            {
                var s = semanasEnEstaFecha[i];
                if (i > 0) s.EsClonada = Visibility.Visible;

                semanasEnEstaFecha[i] = delayEstado(s);
            }

            return semanasEnEstaFecha;
        }

        private void InsertarSemanasDesdeDB(DateTime fecha, bool addToBottom)
        {
            foreach (var s in LeerSemanasDeBD(fecha))
            {
                if (addToBottom) ColeccionSemanas.Add(s);
                else ColeccionSemanas.Insert(0, s);
            }
        }

        private void BtnSolaparActividad_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaBase = boton.DataContext as SemanaCalendario;

            if (semanaBase != null)
            {
                var nuevaSemanaSolapada = new SemanaCalendario
                {
                    FechaMartes = semanaBase.FechaMartes,
                    Actividad = "",
                    Congregacion = "",
                    Acompanante = "",
                    Tipo = "",
                    Alojamiento = "",
                    EsClonada = Visibility.Visible
                };

                DatabaseHelper.GuardarSemana(nuevaSemanaSolapada);
                RecargarFechaEspecifica(semanaBase.FechaMartes);

                var ultimaInsertada = ColeccionSemanas.LastOrDefault(s => s.FechaMartes == semanaBase.FechaMartes);
                if (ultimaInsertada != null)
                {
                    FormularioSemana ventanaForm = new FormularioSemana(ultimaInsertada);
                    ventanaForm.Owner = Window.GetWindow(this);

                    if (ventanaForm.ShowDialog() == true)
                    {
                        DatabaseHelper.GuardarSemana(ultimaInsertada);
                        _vistaAgrupada.Refresh();
                    }
                    else
                    {
                        DatabaseHelper.EliminarSemanaCalendario(ultimaInsertada.Id);
                        RecargarFechaEspecifica(semanaBase.FechaMartes);
                    }
                }
            }
        }

        // La ruta en PDF: los meses que se elijan (ExportarRutaWindow), con la semana, la actividad y
        // la congregación (RutaPdf). Se guarda en SCCosmos\PDFs y se abre.
        private async void BtnExportarPdf_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                List<SemanaCalendario> guardadas = await Task.Run(DatabaseHelper.ObtenerTodasLasSemanas);

                var ventana = new ExportarRutaWindow(guardadas) { Owner = Window.GetWindow(this) };

                if (ventana.ShowDialog() != true)
                {
                    return;
                }

                List<SemanaCalendario> semanas = RutaPdf.SemanasDeLosMeses(guardadas, ventana.MesesElegidos);

                string circuito = DatabaseHelper.ObtenerConfiguracion("NombreCircuito", "").Trim();
                if (circuito.Length == 0) circuito = DatabaseHelper.ObtenerConfiguracion("Circuito", "").Trim();
                string titulo = circuito.Length > 0 ? $"Ruta del circuito {circuito}" : "Ruta";

                string carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos", "PDFs");
                Directory.CreateDirectory(carpeta);

                DateTime primero = ventana.MesesElegidos.Min(), ultimo = ventana.MesesElegidos.Max();
                string nombre = primero == ultimo ? $"Ruta {primero:yyyy-MM}" : $"Ruta {primero:yyyy-MM} a {ultimo:yyyy-MM}";
                string ruta = Path.Combine(carpeta, nombre + ".pdf");

                try
                {
                    await Task.Run(() => RutaPdf.Generar(ruta, titulo, semanas));
                }
                catch (IOException)
                {
                    // El de antes sigue abierto en el visor: con otro nombre.
                    ruta = Path.Combine(carpeta, $"{nombre} ({DateTime.Now:HHmmss}).pdf");
                    await Task.Run(() => RutaPdf.Generar(ruta, titulo, semanas));
                }

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo generar el PDF:\n\n{ex.Message}", "Exportar la ruta", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Desde esta semana, todas una más tarde o una antes (hasta otra o el final).
        private void BtnDesplazarSemanas_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not SemanaCalendario semana)
            {
                return;
            }

            var ventana = new DesplazarSemanasWindow(semana.FechaMartes) { Owner = Window.GetWindow(this) };

            if (ventana.ShowDialog() == true)
            {
                DatosActualizados();
            }
        }

        private void BtnEliminarActividad_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semana = boton.DataContext as SemanaCalendario;

            if (semana != null)
            {
                if (MessageBox.Show("¿Seguro que deseas eliminar esta actividad paralela de esta semana?", "Eliminar Actividad", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    DatabaseHelper.EliminarSemanaCalendario(semana.Id);
                    ColeccionSemanas.Remove(semana);
                    _vistaAgrupada.Refresh();
                }
            }
        }

        private void RecargarFechaEspecifica(DateTime fechaTarget)
        {
            var aBorrar = ColeccionSemanas.Where(s => s.FechaMartes == fechaTarget).ToList();
            foreach (var item in aBorrar) ColeccionSemanas.Remove(item);

            InsertarSemanasDesdeDB(fechaTarget, addToBottom: true);
            _vistaAgrupada.Refresh();
        }

        private SemanaCalendario delayEstado(SemanaCalendario s) => s;

        private void BtnVerVisita_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaSeleccionada = boton.DataContext as SemanaCalendario;
            if (semanaSeleccionada == null) return;

            string congreCodigo = DatabaseHelper.ObtenerCodigoCongregacion(semanaSeleccionada.Congregacion);
            if (!string.IsNullOrEmpty(congreCodigo))
            {
                VisitasPage.CodigoPendiente = congreCodigo;
                VisitasPage.NombrePendiente = semanaSeleccionada.Congregacion;
                VisitasPage.MesPendiente = semanaSeleccionada.FechaMartes.ToString("yyyy-MM");

                var ventanaPrincipal = Application.Current.MainWindow as MainWindow;
                if (ventanaPrincipal != null)
                {
                    ventanaPrincipal.MenuPrincipal.Navigate(typeof(VisitasPage));
                }
            }
        }

        // ==========================================
        // NUEVO MÉTODOS DE WHATSAPP
        // ==========================================
        private async void BtnWhatsAppCoordinador_Click(object sender, RoutedEventArgs e)
        {
            var btn = sender as FrameworkElement;
            var semana = btn?.DataContext as SemanaCalendario;
            if (semana == null || string.IsNullOrEmpty(semana.Congregacion)) return;

            var congregacion = DatabaseHelper.ObtenerPersonas().Where(p => p.CongregacionNombre == semana.Congregacion).ToList();
            var coordinador = congregacion.FirstOrDefault(p => !string.IsNullOrEmpty(p.Privilegios) && p.Privilegios.Contains("Coordinador"));

            if (coordinador == null || string.IsNullOrEmpty(coordinador.Telefono))
            {
                MessageBox.Show($"No se ha encontrado el teléfono del coordinador para la congregación {semana.Congregacion} en la Base de Datos.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            //string telefono = coordinador.Telefono.Replace(" ", "").Replace("+", "").Replace("-", "");
            //if (!telefono.StartsWith("34") && telefono.Length == 9) telefono = "34" + telefono;

            string telefono = "34600394693";
            // RECUPERAR PLANTILLA DE WHATSAPP
            string plantillaHtml = DatabaseHelper.ObtenerConfiguracion("Email_WhatsApp al CCA", "Querido hermano [Coordinador], te escribo en relación a la próxima visita...");

            // CONVERSIÓN DE HTML A FORMATO WHATSAPP
            // 1. Reemplazamos los saltos de línea web por saltos reales
            string mensajePlano = plantillaHtml.Replace("<br>", "\n").Replace("<br/>", "\n").Replace("<br />", "\n").Replace("</p>", "\n\n");

            // 2. Convertimos el estilo enriquecido (WPF suele inyectar B, STRONG, I, EM) al de WhatsApp
            mensajePlano = mensajePlano.Replace("<b>", "*").Replace("</b>", "*")
                                       .Replace("<strong>", "*").Replace("</strong>", "*")
                                       .Replace("<i>", "_").Replace("</i>", "_")
                                       .Replace("<em>", "_").Replace("</em>", "_");

            // 3. Eliminamos el resto de la "basura" HTML que no soporta WhatsApp (U, FONT, P, DIV...)
            mensajePlano = System.Text.RegularExpressions.Regex.Replace(mensajePlano, "<.*?>", string.Empty);

            // 4. Decodificamos entidades HTML (ej: &nbsp;, &amp;)
            mensajePlano = System.Net.WebUtility.HtmlDecode(mensajePlano);

            // 5. Inyectamos la variable [Coordinador] y limpiamos los espacios extras en blanco al final e inicio
            string nombreHermano = !string.IsNullOrEmpty(coordinador.NombreComun) ? coordinador.NombreComun : coordinador.Nombre;
            string mensajeFinal = mensajePlano.Replace("[Coordinador]", nombreHermano).Trim();

            // LANZAR WHATSAPP
            string url = $"https://wa.me/{telefono}?text={Uri.EscapeDataString(mensajeFinal)}";
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

                // 1. Esperamos 3 segundos a que cargue WhatsApp Desktop
                await Task.Delay(3000);

                // 2. Simulamos la pulsación física de ENTER de forma nativa
                keybd_event(VK_RETURN, 0, 0, 0);             // Pulsar tecla
                keybd_event(VK_RETURN, 0, KEYEVENTF_KEYUP, 0); // Soltar tecla
            }
            catch { }
        }

        private ScrollViewer ObtenerScrollViewer(DependencyObject depObj)
        {
            if (depObj is ScrollViewer viewer) return viewer;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(depObj); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(depObj, i);
                var result = ObtenerScrollViewer(child);
                if (result != null) return result;
            }
            return null;
        }

        /// <summary>
        /// Coloca la fila de la semana indicada a una fila (34 px) del borde
        /// superior de la zona visible, usando su posición real.
        /// </summary>
        private void AjustarFilaArriba(ScrollViewer scroll, SemanaCalendario destino, bool reintentar)
        {
            try
            {
                DataGridRow? fila = BuscarFilaDe(TablaRuta, destino);

                if (fila == null)
                {
                    // Lejos de la estimación: se trae a la vista y se ajusta
                    // una vez más.
                    if (reintentar)
                    {
                        TablaRuta.ScrollIntoView(destino);

                        _ = Dispatcher.InvokeAsync(
                            () => AjustarFilaArriba(scroll, destino, false),
                            DispatcherPriority.ContextIdle);
                    }

                    return;
                }

                var zona =
                    scroll.Template?.FindName("PART_ScrollContentPresenter", scroll) as FrameworkElement
                    ?? scroll;

                double ajuste =
                    fila.TranslatePoint(new Point(0, 0), zona).Y - 34.0;

                if (Math.Abs(ajuste) > 1)
                {
                    scroll.ScrollToVerticalOffset(
                        Math.Max(0, scroll.VerticalOffset + ajuste));
                }
            }
            catch
            {
            }
        }

        private static DataGridRow? BuscarFilaDe(DependencyObject raiz, object elemento)
        {
            if (raiz is DataGridRow fila && ReferenceEquals(fila.Item, elemento))
            {
                return fila;
            }

            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                DataGridRow? encontrada =
                    BuscarFilaDe(VisualTreeHelper.GetChild(raiz, i), elemento);

                if (encontrada != null)
                {
                    return encontrada;
                }
            }

            return null;
        }

        private void CalendarioPage_Loaded(object sender, RoutedEventArgs e)
        {
            ScrollExteriorPagina.Desactivar(this);

            if (_cargaIniciada)
            {
                // La página puede reutilizarse: si venimos del enlace
                // «Próxima» del Inicio, se resalta igualmente.
                _ = ResaltarSemanaPendienteAsync();

                return;
            }

            _cargaIniciada = true;

            OverlayCargando.Visibility = Visibility.Visible;

            _ = CargarCalendarioAsync();
        }

        /// <summary>
        /// Rellena el calendario con el aviso de carga ya en pantalla: primero
        /// se preparan las semanas en segundo plano y después se vuelcan en la
        /// tabla (sin enlazar, para que no procese cada fila) y se coloca la
        /// vista en el mes actual.
        /// </summary>
        public void DatosActualizados()
        {
            try
            {
                // Si ya hay una recarga en curso, no se lanza otra: se
                // marca pendiente y se relanza al terminar (evita que se
                // dupliquen o se solapen las semanas).
                if (_cargandoCalendario)
                {
                    _recargaPendiente = true;

                    return;
                }

                _ = CargarCalendarioAsync();
            }
            catch
            {
            }
        }


        /// <summary>
        /// Lleva la tabla a una fila concreta moviendo su scroll (las filas
        /// miden 34 px fijos), sin forzar la maquetación de toda la tabla.
        /// </summary>
        private void DesplazarTablaA(int indice)
        {
            if (indice < 0 || indice >= ColeccionSemanas.Count)
            {
                return;
            }

            try
            {
                var scroll = BuscarScrollViewer(TablaRuta);

                if (scroll == null)
                {
                    return;
                }

                SemanaCalendario destino = ColeccionSemanas[indice];

                // Posición real de la fila: las semanas miden 34 px y entre
                // cada mes hay una cabecera más alta. Se cuentan las filas y
                // las cabeceras que quedan por encima y se mueve el scroll,
                // sin obligar a maquetar la tabla entera (ScrollIntoView
                // tardaba segundos o no hacía nada con la tabla agrupada).
                int filasAntes = 0;
                int gruposAntes = 0;

                try
                {
                    foreach (var grupoObjeto in _vistaAgrupada.Groups)
                    {
                        if (grupoObjeto is not System.Windows.Data.CollectionViewGroup grupo)
                        {
                            continue;
                        }

                        var elementos = grupo.Items.Cast<object>().ToList();

                        if (elementos.Contains(destino))
                        {
                            break;
                        }

                        filasAntes += elementos.Count;
                        gruposAntes++;
                    }
                }
                catch
                {
                    filasAntes = indice;
                    gruposAntes = 0;
                }

                double alturaCabecera = 36;

                var grupoVisual = BuscarPrimer<System.Windows.Controls.GroupItem>(TablaRuta);

                if (grupoVisual != null)
                {
                    var panel = VisualTreeHelper.GetChild(grupoVisual, 0);

                    if (panel != null && VisualTreeHelper.GetChildrenCount(panel) > 0)
                    {
                        if (VisualTreeHelper.GetChild(panel, 0) is FrameworkElement cabecera
                            && cabecera.ActualHeight > 0)
                        {
                            alturaCabecera = cabecera.ActualHeight;
                        }
                    }
                }

                double desplazamiento =
                    filasAntes * 34.0 + gruposAntes * alturaCabecera;

                scroll.ScrollToVerticalOffset(Math.Max(0, desplazamiento - 34.0));

                // Con la tabla virtualizada esa posición es una estimación:
                // en cuanto la fila de destino existe, se coloca exactamente
                // a una fila del borde superior (como antes).
                _ = Dispatcher.InvokeAsync(
                    () => AjustarFilaArriba(scroll, destino, true),
                    DispatcherPriority.ContextIdle);
            }
            catch
            {
            }
        }

        private static T BuscarPrimer<T>(System.Windows.DependencyObject raiz)
            where T : System.Windows.DependencyObject
        {
            if (raiz is T encontrado)
            {
                return encontrado;
            }

            int hijos = System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz);

            for (int i = 0; i < hijos; i++)
            {
                var resultado = BuscarPrimer<T>(
                    System.Windows.Media.VisualTreeHelper.GetChild(raiz, i));

                if (resultado != null)
                {
                    return resultado;
                }
            }

            return null;
        }

        private static System.Windows.Controls.ScrollViewer BuscarScrollViewer(
            System.Windows.DependencyObject raiz)
        {
            if (raiz is System.Windows.Controls.ScrollViewer encontrado)
            {
                return encontrado;
            }

            int hijos = System.Windows.Media.VisualTreeHelper.GetChildrenCount(raiz);

            for (int i = 0; i < hijos; i++)
            {
                var resultado = BuscarScrollViewer(
                    System.Windows.Media.VisualTreeHelper.GetChild(raiz, i));

                if (resultado != null)
                {
                    return resultado;
                }
            }

            return null;
        }


        private async Task CargarCalendarioAsync()
        {
            if (_cargandoCalendario)
            {
                _recargaPendiente = true;

                return;
            }

            _cargandoCalendario = true;

            var reloj = System.Diagnostics.Stopwatch.StartNew();

            bool completado = false;

            try
            {
                // Dejar que la página termine de dibujarse (con el aviso ya a
                // la vista) antes de ponerse con el trabajo.
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);

                List<SemanaCalendario> semanas = await ConstruirSemanasAsync();

                PonerTareas(semanas);
                PonerEnlaces(semanas);

                Perf.Registrar("Calendario.DB", reloj.ElapsedMilliseconds);

                if (_cancelarCarga)
                {
                    return;
                }

                // Se llena la colección con la tabla DESENLAZADA y se enlaza
                // una sola vez al final. Antes cada alta refrescaba el
                // DataGrid y las ~105 semanas tardaban más de 1,6 s.
                TablaRuta.ItemsSource = null;

                ColeccionSemanas.Clear();

                foreach (SemanaCalendario semana in semanas)
                {
                    ColeccionSemanas.Add(semana);
                }

                TablaRuta.ItemsSource = _vistaAgrupada;

                // Con las altas por tandas, WPF deja mal repartidos los anchos
                // en estrella de las columnas: se piden de nuevo al terminar.
                foreach (DataGridColumn columna in TablaRuta.Columns)
                {
                    if (columna.Width.IsStar)
                    {
                        double valorEstrella = columna.Width.Value;
                        columna.Width = new DataGridLength(1, DataGridLengthUnitType.Auto);
                        columna.Width = new DataGridLength(valorEstrella, DataGridLengthUnitType.Star);
                    }
                }

                if (_cancelarCarga)
                {
                    return;
                }

                int indiceActual = -1;
                DateTime martesActual = DateTime.Today;
                while (martesActual.DayOfWeek != DayOfWeek.Tuesday) martesActual = martesActual.AddDays(-1);

                for (int i = 0; i < ColeccionSemanas.Count; i++)
                {
                    if (ColeccionSemanas[i].FechaMartes.Year == martesActual.Year &&
                        ColeccionSemanas[i].FechaMartes.Month == martesActual.Month)
                    {
                        indiceActual = i;
                        break;
                    }
                }

                Perf.Registrar("Calendario.Relleno", reloj.ElapsedMilliseconds);

                if (indiceActual != -1)
                {
                    int indiceConMargen = Math.Max(0, indiceActual - 1);

                    // El salto se hace cuando la página ya está cargada y la
                    // tabla maquetada; si se programa antes, la tabla todavía
                    // no tiene altura y el desplazamiento no surte efecto.
                    if (!this.IsLoaded)
                    {
                        void AlCargarPagina(object remitente, RoutedEventArgs args)
                        {
                            this.Loaded -= AlCargarPagina;

                            _ = Dispatcher.InvokeAsync(
                                () => DesplazarTablaA(indiceConMargen),
                                DispatcherPriority.ContextIdle);
                        }

                        this.Loaded += AlCargarPagina;
                    }
                    else
                    {
                        _ = Dispatcher.InvokeAsync(
                            () => DesplazarTablaA(indiceConMargen),
                            DispatcherPriority.ContextIdle);
                    }
                }

                Perf.Registrar("Calendario", reloj.ElapsedMilliseconds);

                completado = true;
            }
            catch (Exception)
            {
                // Si algo falla al cargar, el aviso se retira igualmente.
            }
            finally
            {
                _cargandoCalendario = false;

                OverlayCargando.Visibility = Visibility.Collapsed;

                if (_recargaPendiente
                    && !_cancelarCarga)
                {
                    _recargaPendiente = false;

                    _ = CargarCalendarioAsync();
                }
            }

            if (completado)
            {
                if (_vistaCalendario)
                {
                    PintarMesCalendario();
                }

                await ResaltarSemanaPendienteAsync();
            }
        }

        // =========================================================
        // VISTA DE CALENDARIO (MES) Y BOTÓN HOY
        // =========================================================

        private void BtnCambiarVista_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                _vistaCalendario =
                    !_vistaCalendario;

                TablaRuta.Visibility =
                    _vistaCalendario
                        ? Visibility.Collapsed
                        : Visibility.Visible;

                PanelCalendario.Visibility =
                    _vistaCalendario
                        ? Visibility.Visible
                        : Visibility.Collapsed;

                BtnVista.Icon =
                    new Wpf.Ui.Controls.SymbolIcon(
                        _vistaCalendario
                            ? Wpf.Ui.Controls.SymbolRegular.TextBulletListLtr24
                            : Wpf.Ui.Controls.SymbolRegular.CalendarLtr24);

                if (_vistaCalendario)
                {
                    PintarMesCalendario();
                }
            }
            catch
            {
            }
        }


        private void BtnMesAnterior_Click(
            object sender,
            RoutedEventArgs e)
        {
            _mesCalendario =
                _mesCalendario.AddMonths(-1);

            PintarMesCalendario();
        }


        private void BtnMesSiguiente_Click(
            object sender,
            RoutedEventArgs e)
        {
            _mesCalendario =
                _mesCalendario.AddMonths(1);

            PintarMesCalendario();
        }


        // «Tareas»: también las tareas (en la lista, bajo cada semana; en el
        // mes, en los días). Se recuerda mientras la app está abierta.
        private static bool _mostrarTareas;

        private List<Tarea> _tareasCalendario = new();


        private async void BtnTareas_Click(object sender, RoutedEventArgs e)
        {
            _mostrarTareas = !_mostrarTareas;

            PintarBotonTareas();

            await CargarCalendarioAsync();
        }


        private void PintarBotonTareas()
        {
            BtnTareas.Appearance =
                _mostrarTareas
                    ? Wpf.Ui.Controls.ControlAppearance.Primary
                    : Wpf.Ui.Controls.ControlAppearance.Secondary;
        }


        /// <summary>
        /// Las visitas que ya tienen enlace del formulario de los ancianos: su
        /// botón va en verde, como el de la documentación enviada.
        /// </summary>
        private static void PonerEnlaces(List<SemanaCalendario> semanas)
        {
            try
            {
                var conEnlace = DatabaseHelper.VisitasConEnlaceProgramaWeb();

                if (conEnlace.Count == 0)
                {
                    return;
                }

                // Por el nombre de la congregación, como al crear el enlace (ObtenerCodigoCongregacion).
                var codigos = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (var congregacion in DatabaseHelper.ObtenerCongregaciones())
                {
                    if (!string.IsNullOrEmpty(congregacion.Nombre))
                    {
                        codigos.TryAdd(congregacion.Nombre, congregacion.Codigo ?? "");
                    }
                }

                foreach (SemanaCalendario semana in semanas)
                {
                    string codigo = "", mes = semana.FechaMartes.ToString("yyyy-MM");

                    semana.EnlaceGenerado =
                        semana.Actividad == "Visita"
                        && codigos.TryGetValue(semana.Congregacion ?? "", out codigo)
                        && conEnlace.Contains(codigo + "_" + mes);

                    // Lo que han subido los ancianos, para su botón de descarga: aquí o en otro PC.
                    semana.ArchivosAncianos = semana.EnlaceGenerado ? ProgramaWebPc.ArchivosSubidos(codigo, mes) : 0;
                    semana.DireccionArchivosAncianos = "";

                    if (semana.EnlaceGenerado
                        && semana.ArchivosAncianos == 0
                        && ProgramaWebPc.ArchivosEnOtroPc(codigo, mes) is { } enOtroPc)
                    {
                        semana.ArchivosAncianos = enOtroPc.Numero;
                        semana.DireccionArchivosAncianos = enOtroPc.Direccion;
                    }
                }
            }
            catch (Exception ex)
            {
                RegistroErrores.AnotarSilencioso(ex, "Calendario.Enlaces");
            }
        }


        /// <summary>
        /// Con «Tareas», cada semana (de lunes a domingo; en la primera fila,
        /// no en las paralelas) lleva las suyas.
        /// </summary>
        private void PonerTareas(List<SemanaCalendario> semanas)
        {
            _tareasCalendario = new List<Tarea>();

            if (_mostrarTareas && semanas.Count > 0)
            {
                try
                {
                    _tareasCalendario = DatabaseHelper.ObtenerTareas().ToList();
                }
                catch
                {
                }
            }

            DateTime desde = semanas.Count > 0 ? semanas.Min(s => s.FechaLunes).Date : DateTime.Today;
            DateTime hasta = semanas.Count > 0 ? semanas.Max(s => s.FechaDomingo).Date : DateTime.Today;

            var conFechas = ConFechas(desde, hasta);
            var vistas = new HashSet<DateTime>();

            foreach (SemanaCalendario semana in semanas.OrderBy(s => s.FechaMartes).ThenBy(s => s.Id))
            {
                semana.TareasSemana =
                    vistas.Add(semana.FechaMartes.Date)
                        ? TareasEntre(conFechas, semana.FechaLunes.Date, semana.FechaDomingo.Date)
                        : new List<TareaCalendarioFila>();
            }
        }


        // Los días de cada tarea (las leídas con el calendario) en el intervalo.
        private List<(Tarea Tarea, List<DateTime> Dias)> ConFechas(DateTime desde, DateTime hasta)
        {
            return _tareasCalendario
                .Select(t => (Tarea: t, Dias: SCCosmos.Sincro.FechasTarea.EnIntervalo(t.FechaInicio, t.FechaFin, t.Repeticion, desde, hasta)))
                .Where(x => x.Dias.Count > 0)
                .ToList();
        }


        private static List<TareaCalendarioFila> TareasEntre(
            List<(Tarea Tarea, List<DateTime> Dias)> conFechas,
            DateTime desde,
            DateTime hasta)
        {
            return conFechas
                .Select(x => (x.Tarea, Dias: x.Dias.Where(d => d >= desde && d <= hasta).ToList()))
                .Where(x => x.Dias.Count > 0)
                .OrderBy(x => x.Dias[0])
                .ThenBy(x => x.Tarea.TodoElDia ? "" : x.Tarea.Hora)
                .Select(x => new TareaCalendarioFila(x.Tarea, x.Dias))
                .ToList();
        }


        // Al pulsar una tarea (en la lista o en el mes) se abre; sin abrir también la semana.
        private async void TareaCalendario_Click(object sender, MouseButtonEventArgs e)
        {
            if ((sender as FrameworkElement)?.Tag is not Tarea tarea)
            {
                return;
            }

            e.Handled = true;

            var ventana = new FormularioTarea(tarea)
            {
                Owner = Window.GetWindow(this)
            };

            if (ventana.ShowDialog() == true)
            {
                await CargarCalendarioAsync();
            }
        }


        private void PintarMesCalendario()
        {
            try
            {
                GridMesCalendario.Children.Clear();
                GridMesCalendario.ColumnDefinitions.Clear();
                GridMesCalendario.RowDefinitions.Clear();

                for (int c = 0; c < 8; c++)
                {
                    GridMesCalendario.ColumnDefinitions.Add(
                        new ColumnDefinition
                        {
                            Width =
                                c < 7
                                    ? new GridLength(
                                        1,
                                        GridUnitType.Star)
                                    : new GridLength(
                                        2,
                                        GridUnitType.Star)
                        });
                }

                for (int r = 0; r < 7; r++)
                {
                    GridMesCalendario.RowDefinitions.Add(
                        new RowDefinition
                        {
                            Height =
                                GridLength.Auto
                        });
                }

                string[] nombresDias =
                {
                    "Lun", "Mar", "Mié", "Jue", "Vie", "Sáb", "Dom"
                };

                for (int c = 0; c < 7; c++)
                {
                    var cabecera =
                        new TextBlock
                        {
                            Text = nombresDias[c],
                            Foreground =
                                new SolidColorBrush(
                                    (Color)ColorConverter
                                        .ConvertFromString("#8A929C")),
                            FontSize = 12,
                            FontWeight =
                                FontWeights.SemiBold,
                            HorizontalAlignment =
                                HorizontalAlignment.Center,
                            Margin =
                                new Thickness(0, 0, 0, 6)
                        };

                    Grid.SetRow(cabecera, 0);
                    Grid.SetColumn(cabecera, c);
                    GridMesCalendario.Children.Add(cabecera);
                }

                DateTime primero =
                    new DateTime(
                        _mesCalendario.Year,
                        _mesCalendario.Month,
                        1);

                DateTime inicio =
                    primero.AddDays(
                        -(((int)primero.DayOfWeek + 6) % 7));

                // Con «Tareas»: puntos en cada día y, junto a cada semana, sus tareas.
                var tareasMes = ConFechas(inicio, inicio.AddDays(41));

                for (int i = 0; i < 42; i++)
                {
                    DateTime dia =
                        inicio.AddDays(i);

                    bool enMes =
                        dia.Month == _mesCalendario.Month
                        && dia.Year == _mesCalendario.Year;

                    var celda =
                        new Border
                        {
                            Height = 42,
                            Margin =
                                new Thickness(2),
                            CornerRadius =
                                new CornerRadius(8),
                            BorderThickness =
                                new Thickness(1),
                            BorderBrush =
                                new SolidColorBrush(
                                    (Color)ColorConverter
                                        .ConvertFromString("#2A3038")),
                            Background =
                                new SolidColorBrush(
                                    (Color)ColorConverter
                                        .ConvertFromString("#1C2028")),
                            Child =
                                new TextBlock
                                {
                                    Text = dia.Day.ToString(),
                                    FontSize = 13,
                                    FontWeight =
                                        FontWeights.SemiBold,
                                    Foreground =
                                        enMes
                                            ? Brushes.White
                                            : new SolidColorBrush(
                                                (Color)ColorConverter
                                                    .ConvertFromString("#5E6672")),
                                    HorizontalAlignment =
                                        HorizontalAlignment.Center,
                                    VerticalAlignment =
                                        VerticalAlignment.Center
                                }
                        };

                    if (enMes)
                    {
                        SolidColorBrush? fondo =
                            BrushDeActividad(
                                ActividadDeLaFecha(dia));

                        if (fondo != null)
                        {
                            celda.Background = fondo;
                        }
                    }

                    if (dia.Date == DateTime.Today)
                    {
                        celda.BorderBrush =
                            new SolidColorBrush(
                                (Color)ColorConverter
                                    .ConvertFromString("#FFB900"));

                        celda.BorderThickness =
                            new Thickness(2);
                    }

                    int tareasDia =
                        tareasMes.Count(x => x.Dias.Contains(dia.Date));

                    if (tareasDia > 0
                        && celda.Child is TextBlock numero)
                    {
                        celda.Child = null;

                        celda.Child =
                            new StackPanel
                            {
                                VerticalAlignment = VerticalAlignment.Center,
                                Children =
                                {
                                    numero,
                                    new TextBlock
                                    {
                                        Text = SCCosmos.Sincro.FechasTarea.Puntos(tareasDia),
                                        Foreground =
                                            new SolidColorBrush(
                                                (Color)ColorConverter
                                                    .ConvertFromString("#EBCB8B")),
                                        FontSize = 10,
                                        HorizontalAlignment = HorizontalAlignment.Center,
                                        Margin = new Thickness(0, -3, 0, 0)
                                    }
                                }
                            };
                    }

                    Grid.SetRow(celda, 1 + i / 7);
                    Grid.SetColumn(celda, i % 7);
                    GridMesCalendario.Children.Add(celda);
                }

                for (int fila = 0; fila < 6; fila++)
                {
                    DateTime martesFila =
                        inicio.AddDays(
                            fila * 7 + 1);

                    string texto =
                        EventosDeLaSemana(martesFila);

                    List<TareaCalendarioFila> tareasFila =
                        TareasEntre(
                            tareasMes,
                            inicio.AddDays(fila * 7),
                            inicio.AddDays(fila * 7 + 6));

                    if (texto.Length == 0
                        && tareasFila.Count == 0)
                    {
                        continue;
                    }

                    var bloque =
                        new StackPanel
                        {
                            VerticalAlignment =
                                VerticalAlignment.Center,
                            Margin =
                                new Thickness(12, 0, 4, 0)
                        };

                    if (texto.Length > 0)
                    {
                        bloque.Children.Add(
                            new TextBlock
                            {
                                Text = texto,
                                Foreground =
                                    new SolidColorBrush(
                                        (Color)ColorConverter
                                            .ConvertFromString("#AAB2BC")),
                                FontSize = 12,
                                TextTrimming =
                                    TextTrimming.CharacterEllipsis
                            });
                    }

                    foreach (TareaCalendarioFila tarea in tareasFila)
                    {
                        var linea =
                            new TextBlock
                            {
                                Text = tarea.Texto,
                                Opacity = tarea.Opacidad,
                                Foreground =
                                    new SolidColorBrush(
                                        (Color)ColorConverter
                                            .ConvertFromString("#EBCB8B")),
                                FontSize = 12,
                                Padding = new Thickness(0, 1, 0, 1),
                                TextTrimming =
                                    TextTrimming.CharacterEllipsis,
                                Cursor = Cursors.Hand,
                                ToolTip = "Abrir la tarea",
                                Tag = tarea.Tarea
                            };

                        linea.MouseLeftButtonUp += TareaCalendario_Click;
                        bloque.Children.Add(linea);
                    }

                    Grid.SetRow(bloque, 1 + fila);
                    Grid.SetColumn(bloque, 7);
                    GridMesCalendario.Children.Add(bloque);
                }

                TxtMesCalendario.Text =
                    primero.ToString(
                        "MMMM yyyy",
                        System.Globalization.CultureInfo
                            .GetCultureInfo("es-ES"))
                    .ToUpperInvariant();
            }
            catch
            {
            }
        }


        /// <summary>Eventos de la semana de ese martes, para su fila del mes.</summary>
        private string EventosDeLaSemana(
            DateTime martes)
        {
            var partes =
                new List<string>();

            foreach (SemanaCalendario semana in ColeccionSemanas)
            {
                if (semana.FechaMartes.Date != martes.Date)
                {
                    continue;
                }

                string act =
                    (semana.Actividad ?? "").Trim();

                string texto =
                    act.Equals(
                        "Visita",
                        StringComparison.OrdinalIgnoreCase)
                        ? (string.IsNullOrWhiteSpace(
                               semana.Congregacion)
                            ? "Visita"
                            : "Visita · "
                              + semana.Congregacion.Trim())
                        : act;

                if (texto.Length > 0
                    && !partes.Contains(texto))
                {
                    partes.Add(texto);
                }
            }

            return string.Join(
                "   ·   ",
                partes);
        }


        private string ActividadDeLaFecha(
            DateTime fecha)
        {
            DateTime martes =
                MartesDeLaFecha(fecha);

            string actividad =
                "";

            int prioridad =
                -1;

            foreach (SemanaCalendario semana in ColeccionSemanas)
            {
                if (semana.FechaMartes.Date != martes.Date)
                {
                    continue;
                }

                string act =
                    (semana.Actividad ?? "").Trim();

                int p =
                    act.Equals("Visita", StringComparison.OrdinalIgnoreCase) ? 4
                    : act.Equals("Asamblea de circuito", StringComparison.OrdinalIgnoreCase) ? 3
                    : act.Equals("Asamblea regional", StringComparison.OrdinalIgnoreCase) ? 2
                    : act.StartsWith("Semana de precursor", StringComparison.OrdinalIgnoreCase) ? 1
                    : act.Length > 0 ? 0
                    : -1;

                if (p > prioridad)
                {
                    prioridad = p;
                    actividad = act;
                }
            }

            return actividad;
        }


        private static DateTime MartesDeLaFecha(
            DateTime fecha)
        {
            DateTime lunes =
                fecha.AddDays(
                    -(((int)fecha.DayOfWeek + 6) % 7));

            return lunes.AddDays(1);
        }


        private static SolidColorBrush? BrushDeActividad(
            string actividad)
        {
            string a =
                (actividad ?? "").Trim();

            if (a.Equals("Visita", StringComparison.OrdinalIgnoreCase))
            {
                return new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#2C5C8F"));
            }

            if (a.Equals("Asamblea de circuito", StringComparison.OrdinalIgnoreCase))
            {
                return new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#8A5A1E"));
            }

            if (a.Equals("Asamblea regional", StringComparison.OrdinalIgnoreCase))
            {
                return new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#5E3F90"));
            }

            if (a.StartsWith("Semana de precursor", StringComparison.OrdinalIgnoreCase))
            {
                return new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#2F6B3C"));
            }

            if (a.Length > 0)
            {
                return new SolidColorBrush(
                    (Color)ColorConverter.ConvertFromString("#2A3140"));
            }

            return null;
        }


        private void BtnHoy_Click(
            object sender,
            RoutedEventArgs e)
        {
            try
            {
                if (_vistaCalendario)
                {
                    _mesCalendario =
                        new DateTime(
                            DateTime.Today.Year,
                            DateTime.Today.Month,
                            1);

                    PintarMesCalendario();

                    return;
                }

                DateTime martes =
                    DateTime.Today;

                while (martes.DayOfWeek
                       != DayOfWeek.Tuesday)
                {
                    martes =
                        martes.AddDays(-1);
                }

                SemanaCalendario? objetivo =
                    null;

                foreach (SemanaCalendario semana in ColeccionSemanas)
                {
                    if (semana.FechaMartes.Date
                        == martes.Date)
                    {
                        objetivo =
                            semana;

                        break;
                    }

                    if (objetivo == null
                        && semana.FechaMartes.Date
                           > martes.Date)
                    {
                        objetivo =
                            semana;
                    }
                }

                if (objetivo != null)
                {
                    TablaRuta.ScrollIntoView(
                        objetivo);
                }
            }
            catch
            {
            }
        }


        private void CalendarioPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _cancelarCarga = true;

            ScrollExteriorPagina.Restaurar(this);
        }

        /// <summary>
        /// Si el Inicio dejó una semana pendiente, se desplaza hasta ella
        /// y se resalta un momento (borde y fondo), volviendo después a
        /// su estado normal.
        /// </summary>
        private async Task ResaltarSemanaPendienteAsync()
        {
            string pendiente = SemanaDestacadaPendiente;

            SemanaDestacadaPendiente = "";

            if (string.IsNullOrWhiteSpace(pendiente))
            {
                return;
            }

            // Si hay una recarga en curso (p. ej. por sincronización), se
            // espera un momento; si sigue, se reintenta cuando acabe.
            for (int intento = 0;
                 intento < 8
                 && OverlayCargando.Visibility
                    == Visibility.Visible;
                 intento++)
            {
                await Task.Delay(200);
            }

            if (OverlayCargando.Visibility
                == Visibility.Visible)
            {
                SemanaDestacadaPendiente = pendiente;

                return;
            }

            SemanaCalendario objetivo = null;

            for (int intento = 0;
                 intento < 30 && objetivo == null;
                 intento++)
            {
                objetivo =
                    ColeccionSemanas.FirstOrDefault(s =>
                        string.Equals(
                            s.IdIso,
                            pendiente,
                            StringComparison.OrdinalIgnoreCase));

                if (objetivo == null)
                {
                    await Task.Delay(200);
                }
            }

            if (objetivo == null)
            {
                return;
            }

            TablaRuta.ScrollIntoView(objetivo);
            TablaRuta.UpdateLayout();

            await Dispatcher.InvokeAsync(
                () => { },
                DispatcherPriority.Loaded);

            DataGridRow fila = null;

            for (int intento = 0;
                 intento < 10 && fila == null;
                 intento++)
            {
                fila =
                    TablaRuta.ItemContainerGenerator
                        .ContainerFromItem(objetivo)
                    as DataGridRow
                    ?? BuscarFilaSemana(TablaRuta, objetivo);

                if (fila == null)
                {
                    await Task.Delay(150);
                }
            }

            if (fila == null)
            {
                return;
            }

            fila.Background =
                new SolidColorBrush(
                    Color.FromArgb(0x66, 0xFF, 0x9E, 0x2C));

            fila.BorderBrush =
                new SolidColorBrush(
                    Color.FromArgb(0xFF, 0xFF, 0xC8, 0x3C));

            await Task.Delay(1800);

            fila.ClearValue(
                Control.BackgroundProperty);

            fila.ClearValue(
                Control.BorderBrushProperty);
        }


        private static DataGridRow BuscarFilaSemana(
            DependencyObject raiz,
            object item)
        {
            int total =
                VisualTreeHelper.GetChildrenCount(raiz);

            for (int i = 0; i < total; i++)
            {
                DependencyObject hijo =
                    VisualTreeHelper.GetChild(raiz, i);

                if (hijo is DataGridRow fila
                    && ReferenceEquals(
                        fila.Item,
                        item))
                {
                    return fila;
                }

                DataGridRow encontrada =
                    BuscarFilaSemana(hijo, item);

                if (encontrada != null)
                {
                    return encontrada;
                }
            }

            return null;
        }

        private void BtnEditar_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaSeleccionada = boton.DataContext as SemanaCalendario;

            if (semanaSeleccionada != null)
            {
                FormularioSemana ventanaForm = new FormularioSemana(semanaSeleccionada);
                ventanaForm.Owner = Window.GetWindow(this);

                if (ventanaForm.ShowDialog() == true)
                {
                    DatabaseHelper.GuardarSemana(semanaSeleccionada);
                    _vistaAgrupada.Refresh();
                }
            }
        }

        private void BtnImportar_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaSeleccionada = boton.DataContext as SemanaCalendario;

            if (semanaSeleccionada == null) return;
            if (string.IsNullOrEmpty(semanaSeleccionada.Congregacion))
            {
                MessageBox.Show("Debes asignar una congregación a esta semana antes de importar.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string congreCodigo = DatabaseHelper.ObtenerCodigoCongregacion(semanaSeleccionada.Congregacion);

            string mesReferencia = semanaSeleccionada.FechaMartes.ToString("yyyy-MM");
            ImportarArchivosActividad ventanaArchivos = new ImportarArchivosActividad(
                congreCodigo,
                semanaSeleccionada.Congregacion,
                semanaSeleccionada.TieneDatosImportados,
                mesReferencia);
            ventanaArchivos.Owner = Window.GetWindow(this);

            if (ventanaArchivos.ShowDialog() == true)
            {
                semanaSeleccionada.TieneDatosImportados = true;
                DatabaseHelper.GuardarSemana(semanaSeleccionada);
                _vistaAgrupada.Refresh();
            }
        }

        private async void BtnEnviarS302_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaSeleccionada = boton.DataContext as SemanaCalendario;
            if (semanaSeleccionada == null) return;

            // NUEVA LÓGICA DE DETECCIÓN
            bool esSCS = semanaSeleccionada.Tipo != null && (semanaSeleccionada.Tipo.Contains("SCS", StringComparison.OrdinalIgnoreCase) || semanaSeleccionada.Tipo.Equals("Visita de SCS", StringComparison.OrdinalIgnoreCase));
            string categoriaS302 = esSCS ? "Aviso S-302 (visita de SCS)" : "Aviso de la visita"; // Usamos la pestaña normal o la nueva según toque

            var archivosS302 = DatabaseHelper.ObtenerDocumentos(categoriaS302);

            if (archivosS302 == null || archivosS302.Count == 0)
            {
                MessageBox.Show($"No has subido ningún archivo en el apartado Documentación > {categoriaS302}.\n\nPor favor, sube el archivo S-302 maestro antes de continuar.", "Envío bloqueado", MessageBoxButton.OK, MessageBoxImage.Stop);
                return;
            }

            string congreNombre = semanaSeleccionada.Congregacion;
            DateTime fechaMartes = semanaSeleccionada.FechaMartes;
            string rutaPdfOriginal = archivosS302[0].RutaLocal;
            string rutaPdfRelleno = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), $"S-302_{congreNombre}.pdf");

            string nombreSC = DatabaseHelper.ObtenerConfiguracion("NombreSC", "Jonatán");
            string apellidoSC = DatabaseHelper.ObtenerConfiguracion("ApellidoSC", "Recuenco");
            string nombreCompletoSC = $"{nombreSC} {apellidoSC}".Trim();

            string nombrePrincipalSCS = "";
            string apellidoPrincipalSCS = "";

            if (!string.IsNullOrEmpty(semanaSeleccionada.Acompanante))
            {
                string rawName = semanaSeleccionada.Acompanante;
                string[] partesY = rawName.Split(new[] { " y " }, StringSplitOptions.None);
                string maridoFull = partesY[0].Trim();

                if (maridoFull.Contains(","))
                {
                    var partesComa = maridoFull.Split(',');
                    apellidoPrincipalSCS = partesComa[0].Trim();
                    nombrePrincipalSCS = partesComa[1].Trim();
                }
                else
                {
                    nombrePrincipalSCS = maridoFull;
                }
            }
            string nombreComunSCS = $"{nombrePrincipalSCS} {apellidoPrincipalSCS}".Trim();

            string text2Value = nombreCompletoSC;
            if (semanaSeleccionada.Tipo != null &&
               (semanaSeleccionada.Tipo.Contains("SCS", StringComparison.OrdinalIgnoreCase) ||
                semanaSeleccionada.Tipo.Equals("Visita de SCS", StringComparison.OrdinalIgnoreCase)))
            {
                // CORRECCIÓN: Si es visita de SCS, escribimos estrictamente "SCS"
                text2Value = "SCS";
            }

            string text4Value = nombreCompletoSC;

            DateTime fechaInicio = fechaMartes;
            DateTime fechaFin = fechaInicio.AddDays(5);
            string textoFechas = $"Del {fechaInicio.ToString("dd-MMM-yy").ToLower()} al {fechaFin.ToString("dd-MMM-yy").ToLower()}";

            try
            {
                using (PdfDocument pdfDoc = new PdfDocument(new PdfReader(rutaPdfOriginal), new PdfWriter(rutaPdfRelleno)))
                {
                    PdfAcroForm form = PdfAcroForm.GetAcroForm(pdfDoc, true);
                    if (form != null)
                    {
                        form.GetField("Text1")?.SetValue(congreNombre);
                        form.GetField("Text2")?.SetValue(text2Value);
                        form.GetField("Text3")?.SetValue(textoFechas);
                        form.GetField("Text4")?.SetValue(text4Value);
                        form.FlattenFields();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"No se pudo generar el PDF S-302.\nAsegúrate de que no está abierto en otro programa.\n\nError: {ex.Message}", "Error de PDF", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var archivosParaPreview = new List<ArchivoDocumento>
            {
                new ArchivoDocumento
                {
                    Id = archivosS302[0].Id,
                    NombreArchivo = $"S-302_{congreNombre}.pdf",
                    RutaLocal = rutaPdfRelleno,
                    Categoria = archivosS302[0].Categoria
                }
            };

            // EXTRAER CONFIGURACIÓN DEL EMAIL DINÁMICO SEGÚN LA CATEGORÍA (Normal o SCS)
            string asuntoEmailS302 = DatabaseHelper.ObtenerConfiguracion("Asunto_" + categoriaS302, "Aviso de la visita");
            string mensajeHtmlS302 = DatabaseHelper.ObtenerConfiguracion("Email_" + categoriaS302, "Queridos compañeros,<br><br>Os dejo adjunto el formulario S-302 con la fecha de la próxima visita.");
            
            // Reemplazamos posibles etiquetas dinámicas
            asuntoEmailS302 = asuntoEmailS302.Replace("[Congregacion]", congreNombre);
            mensajeHtmlS302 = mensajeHtmlS302.Replace("[Congregacion]", congreNombre);

            // PASAMOS LOS DATOS A LA VENTANA
            var popup = new ConfirmarEnvioWindow($"Enviar Aviso: {congreNombre}", semanaSeleccionada.S302Enviado, archivosParaPreview, asuntoEmailS302, mensajeHtmlS302);
            popup.Owner = Window.GetWindow(this);

            bool? procederEnvio = popup.ShowDialog();

            if (popup.EstadoModificadoManual && procederEnvio != true)
            {
                semanaSeleccionada.S302Enviado = popup.EstadoEnviadoActual;
                DatabaseHelper.GuardarSemana(semanaSeleccionada);
                _vistaAgrupada.Refresh();
            }

            if (procederEnvio != true) return;

            // RECUPERAMOS LOS DATOS EDITADOS
            asuntoEmailS302 = popup.AsuntoFinal;
            mensajeHtmlS302 = popup.CuerpoFinal;

            string congreCodigo = DatabaseHelper.ObtenerCodigoCongregacion(congreNombre);
            string correoCongregacion = $"CONG601{congreCodigo}@jwpub.org";
            string folderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCCosmos", "PerfilFirefoxCorreo");

            if (!Directory.Exists(folderPath))
            {
                MessageBox.Show("Debes ir a 'Configuración' y vincular tu cuenta de correo primero.", "Perfil no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            OverlayCargando.Visibility = Visibility.Visible;

            try
            {
                await Task.Run(() =>
                {
                    var service = FirefoxDriverService.CreateDefaultService();
                    service.HideCommandPromptWindow = true;

                    var options = new FirefoxOptions();
                    options.AddArgument("-profile");
                    options.AddArgument(folderPath);
                    options.AddArgument("-no-remote");

                    IWebDriver driver = new FirefoxDriver(service, options);

                    try
                    {
                        driver.Navigate().GoToUrl("https://mail.jwpub.org/owa/#path=/mail");
                        WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));

                        IWebElement btnNuevo = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[contains(@title, 'Escribir un mensaje nuevo') or .//span[text()='Nuevo']]"));
                            foreach (var btn in botones) { if (btn.Displayed && btn.Enabled) return btn; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnNuevo);

                        IWebElement inputCorreo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@aria-label='Para' and @role='textbox']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        System.Threading.Thread.Sleep(500);
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputCorreo);

                        inputCorreo.SendKeys(correoCongregacion);
                        System.Threading.Thread.Sleep(500);
                        inputCorreo.SendKeys(Keys.Return);
                        System.Threading.Thread.Sleep(200);
                        inputCorreo.SendKeys(Keys.Tab);

                        IWebElement inputAsunto = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[contains(@aria-label, 'Asunto') or @placeholder='Agregar un asunto']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputAsunto);
                        inputAsunto.SendKeys(asuntoEmailS302);

                        IWebElement inputArchivo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@type='file']"));
                            return inputs.Count > 0 ? inputs[0] : null;
                        });

                        inputArchivo.SendKeys(rutaPdfRelleno);
                        System.Threading.Thread.Sleep(1000);

                        WebDriverWait waitSubida = new WebDriverWait(driver, TimeSpan.FromSeconds(90));

                        string nombreCortoS302 = Path.GetFileNameWithoutExtension(rutaPdfRelleno);
                        if (nombreCortoS302.Length > 15) nombreCortoS302 = nombreCortoS302.Substring(0, 15);
                        try { waitSubida.Until(d => d.PageSource.Contains(nombreCortoS302)); } catch { }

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

                        IWebElement inputCuerpo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//div[@role='textbox' and @aria-label='Cuerpo del mensaje']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        ((IJavaScriptExecutor)driver).ExecuteScript(
                            "arguments[0].focus(); document.execCommand('insertHTML', false, arguments[1]);",
                            inputCuerpo, mensajeHtmlS302);

                        System.Threading.Thread.Sleep(1000);

                        IWebElement btnEnviar = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[@aria-label='Enviar' or @title='Enviar']"));
                            foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnEnviar);

                        System.Threading.Thread.Sleep(4000);
                    }
                    finally
                    {
                        if (driver != null) driver.Quit();
                    }
                });

                semanaSeleccionada.S302Enviado = true;
                DatabaseHelper.GuardarSemana(semanaSeleccionada);
                _vistaAgrupada.Refresh();

                MessageBox.Show("S-302 generado y enviado con éxito.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Hubo un error al procesar el archivo o abrir el navegador:\n\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                OverlayCargando.Visibility = Visibility.Collapsed;
            }
        }

        // El enlace del formulario de los ancianos de esa visita (el mismo que va en la documentación).
        private void BtnCopiarEnlace_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not SemanaCalendario semana)
            {
                return;
            }

            try
            {
                string enlace = ProgramaWebPc.EnlaceDeSemana(semana.Congregacion, semana.FechaMartes);

                if (string.IsNullOrEmpty(enlace))
                {
                    MessageBox.Show($"No se encuentra el código de la congregación «{semana.Congregacion}».", "Copiar enlace", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                ProgramaWebPc.CopiarEnlace(enlace, ProgramaWebPc.ContrasenaDeSemana(semana.Congregacion, semana.FechaMartes));

                // Si se acaba de crear, su botón pasa a verde.
                if (!semana.EnlaceGenerado)
                {
                    semana.EnlaceGenerado = true;
                    _vistaAgrupada.Refresh();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo preparar el enlace:\n" + ex.Message, "Copiar enlace", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // Los archivos que han subido los ancianos con el formulario: una copia en la
        // carpeta que se elija (se propone la de la congregación en Documentos). Si
        // están en el PC que sirvió el formulario, se descargan de él (encendido).
        private async void BtnDescargarArchivos_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is not SemanaCalendario semana)
            {
                return;
            }

            try
            {
                string codigo = DatabaseHelper.ObtenerCongregaciones()
                    .FirstOrDefault(c => c.Nombre == semana.Congregacion)?.Codigo ?? "";

                string mes = semana.FechaMartes.ToString("yyyy-MM");
                string origen = ProgramaWebPc.CarpetaArchivos(codigo, mes);
                bool aqui = codigo.Length > 0 && ProgramaWebPc.ArchivosSubidos(codigo, mes) > 0;
                var enOtroPc = aqui || codigo.Length == 0 ? null : ProgramaWebPc.ArchivosEnOtroPc(codigo, mes);

                if (!aqui && enOtroPc is null)
                {
                    MessageBox.Show("No hay archivos de los ancianos para esta visita.", "Archivos de los ancianos", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var dialogo = new Microsoft.Win32.OpenFolderDialog
                {
                    Title = "Carpeta donde guardar los archivos de los ancianos",
                    InitialDirectory = ProgramaWebPc.CarpetaVisitaEnDocumentos(semana.Congregacion)
                        ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                };

                if (dialogo.ShowDialog(Window.GetWindow(this)) != true)
                {
                    return;
                }

                // En una subcarpeta, con las suyas (S-21\G1, S-61…); lo ya descargado igual no se repite.
                string destino = System.IO.Path.Combine(dialogo.FolderName, "Archivos de los ancianos");

                if (aqui)
                {
                    SCCosmos.Sincro.ArchivosProgramaWeb.Copiar(origen, destino);
                }
                else
                {
                    string otroPc = new Uri(enOtroPc.Value.Direccion).Host.Split('.')[0];

                    OverlayCargando.Visibility = Visibility.Visible;

                    try
                    {
                        await ProgramaWebPc.DescargarDeOtroPcAsync(codigo, mes, enOtroPc.Value.Direccion, destino);
                    }
                    catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
                    {
                        MessageBox.Show($"Los archivos están en «{otroPc}», y no contesta. Tiene que estar encendido y con SCCosmos abierto.", "Archivos de los ancianos", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        MessageBox.Show($"{ex.Message} Los archivos están en «{otroPc}»: la clave de sincronización tiene que ser la misma en los dos PC.", "Archivos de los ancianos", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    finally
                    {
                        OverlayCargando.Visibility = Visibility.Collapsed;
                    }
                }

                System.IO.Directory.CreateDirectory(destino);

                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = destino, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudieron descargar los archivos:\n" + ex.Message, "Archivos de los ancianos", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnEnviarDoc_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semanaSeleccionada = boton.DataContext as SemanaCalendario;
            if (semanaSeleccionada == null) return;

            string categoriaBase = "";
            if (semanaSeleccionada.Tipo == "Visita SC") categoriaBase = "Documentación";
            else if (semanaSeleccionada.Tipo == "Visita (con SCS)") categoriaBase = "Documentación (con SCS)";
            else if (semanaSeleccionada.Tipo == "Visita (de pastoreo)") categoriaBase = "Documentación (con visita de pastoreo)";

            string subCategoria = "Sin alojamiento";
            if (!string.IsNullOrEmpty(semanaSeleccionada.Alojamiento))
            {
                string aloj = semanaSeleccionada.Alojamiento.ToLower();

                if (categoriaBase == "Documentación")
                {
                    if (aloj.Contains("sin")) subCategoria = "Sin alojamiento";
                    else subCategoria = "Con alojamiento";
                }
                else
                {
                    if (aloj.Contains("sin")) subCategoria = "Sin alojamiento";
                    else if (aloj.Contains("ambos")) subCategoria = "Alojamiento (ambos)";
                    else if (aloj.Contains("solo acomp") || aloj.Contains("acompañante")) subCategoria = "Solo acomp";
                    else if (aloj.Contains("solo yo")) subCategoria = "Aloj (solo yo)";
                    else subCategoria = "Con alojamiento";
                }
            }

            string tagBusqueda = $"{categoriaBase}|{subCategoria}";
            var archivosOriginales = DatabaseHelper.ObtenerDocumentos(tagBusqueda);

            if ((archivosOriginales == null || archivosOriginales.Count == 0) && subCategoria.Contains("Alojamiento"))
            {
                subCategoria = "Con alojamiento";
                tagBusqueda = $"{categoriaBase}|{subCategoria}";
                archivosOriginales = DatabaseHelper.ObtenerDocumentos(tagBusqueda);
            }

            // Sin documentos subidos también se envía: el correo va sin adjuntos.
            archivosOriginales ??= new List<ArchivoDocumento>();

            string nombrePrincipal = "";
            string apellidoPrincipal = "";
            string nombreEsposa = "";

            if (!string.IsNullOrEmpty(semanaSeleccionada.Acompanante))
            {
                string rawName = semanaSeleccionada.Acompanante;
                string[] partesY = rawName.Split(new[] { " y " }, StringSplitOptions.None);

                string maridoFull = partesY[0].Trim();

                if (maridoFull.Contains(","))
                {
                    var partesComa = maridoFull.Split(',');
                    apellidoPrincipal = partesComa[0].Trim();
                    nombrePrincipal = partesComa[1].Trim();
                }
                else
                {
                    nombrePrincipal = maridoFull;
                }

                if (partesY.Length > 1)
                {
                    string esposaFull = partesY[1].Trim();
                    if (esposaFull.Contains(","))
                        nombreEsposa = esposaFull.Split(',')[1].Trim();
                    else
                        nombreEsposa = esposaFull;
                }
            }

            string varNombreSCS = DatabaseHelper.ObtenerConfiguracion("VarSCS", "$_NOMBRE_SCS");
            string varApellidoSCS = DatabaseHelper.ObtenerConfiguracion("VarApSCS", "$_APELLIDO_SCS");
            string varEspSCS = DatabaseHelper.ObtenerConfiguracion("VarEsposaSCS", "$_ESPOSA_SCS");

            string varNombrePast = DatabaseHelper.ObtenerConfiguracion("VarPastoreo", "$_NOMBRE_VISITA");
            string varApellidoPast = DatabaseHelper.ObtenerConfiguracion("VarApPastoreo", "$_APELLIDO_VISITA");
            string varEspPast = DatabaseHelper.ObtenerConfiguracion("VarEsposaPastoreo", "$_ESPOSA_VISITA");

            string carpetaTemp = Path.Combine(Path.GetTempPath(), "SCCosmos_Docs_" + semanaSeleccionada.Congregacion);
            if (Directory.Exists(carpetaTemp)) Directory.Delete(carpetaTemp, true);
            Directory.CreateDirectory(carpetaTemp);

            List<ArchivoDocumento> archivosProcesados = new List<ArchivoDocumento>();

            foreach (var arch in archivosOriginales)
            {
                string rutaNueva = Path.Combine(carpetaTemp, arch.NombreArchivo);
                File.Copy(arch.RutaLocal, rutaNueva, true);

                if (Path.GetExtension(rutaNueva).ToLower() == ".docx")
                {
                    try
                    {
                        using (var document = Xceed.Words.NET.DocX.Load(rutaNueva))
                        {
                            if (semanaSeleccionada.Tipo == "Visita (con SCS)")
                            {
                                document.ReplaceText(varNombreSCS, nombrePrincipal);
                                document.ReplaceText(varApellidoSCS, apellidoPrincipal);
                                document.ReplaceText(varEspSCS, string.IsNullOrEmpty(nombreEsposa) ? "" : nombreEsposa);
                            }
                            else if (semanaSeleccionada.Tipo == "Visita (de pastoreo)")
                            {
                                document.ReplaceText(varNombrePast, nombrePrincipal);
                                document.ReplaceText(varApellidoPast, apellidoPrincipal);
                                document.ReplaceText(varEspPast, string.IsNullOrEmpty(nombreEsposa) ? "" : nombreEsposa);
                            }
                            document.Save();
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Error modificando archivo {arch.NombreArchivo}.\n{ex.Message}");
                    }
                }

                // Los Word van tal cual, sin pasarlos a PDF.
                string nombreFinalArchivo = Path.GetFileName(rutaNueva);

                archivosProcesados.Add(new ArchivoDocumento
                {
                    Id = arch.Id,
                    NombreArchivo = nombreFinalArchivo,
                    RutaLocal = rutaNueva,
                    Categoria = arch.Categoria
                });
            }

            // EXTRAER CONFIGURACIÓN DEL EMAIL
            string asuntoEmailDoc = DatabaseHelper.ObtenerConfiguracion("Asunto_" + categoriaBase, "Documentación de la visita");
            string mensajeHtmlDoc = DatabaseHelper.ObtenerConfiguracion("Email_" + categoriaBase, "Queridos hermanos,<br><br>Adjuntamos la documentación.");

            asuntoEmailDoc = asuntoEmailDoc.Replace("[Congregacion]", semanaSeleccionada.Congregacion);
            mensajeHtmlDoc = mensajeHtmlDoc.Replace("[Congregacion]", semanaSeleccionada.Congregacion);

            // El enlace del formulario de los ancianos: se crea (o se reutiliza)
            // al enviar la documentación y va donde la plantilla tenga $_ENLACEDOCU.
            string enlaceAncianos = "";
            string contrasenaAncianos = "";

            try
            {
                enlaceAncianos = ProgramaWebPc.EnlaceDeSemana(semanaSeleccionada.Congregacion, semanaSeleccionada.FechaMartes) ?? "";
                contrasenaAncianos = ProgramaWebPc.ContrasenaDeSemana(semanaSeleccionada.Congregacion, semanaSeleccionada.FechaMartes) ?? "";
            }
            catch (Exception ex)
            {
                RegistroErrores.AnotarSilencioso(ex, "ProgramaWeb.EnlaceDocumentacion");
            }

            // Al preparar la documentación se crea el enlace: su botón pasa a verde.
            if (enlaceAncianos.Length > 0 && !semanaSeleccionada.EnlaceGenerado)
            {
                semanaSeleccionada.EnlaceGenerado = true;
                _vistaAgrupada.Refresh();
            }

            string variableEnlace = SCCosmos.Sincro.ProgramaWeb.VariableEnlace;

            asuntoEmailDoc = asuntoEmailDoc.Replace(variableEnlace, enlaceAncianos);
            // Con el enlace, debajo, su contraseña.
            mensajeHtmlDoc = mensajeHtmlDoc.Replace(
                variableEnlace,
                enlaceAncianos.Length > 0 ? SCCosmos.Sincro.ProgramaWebCambios.EnlaceHtml(enlaceAncianos, contrasenaAncianos) : "");

            // PASAMOS LOS DATOS A LA VENTANA
            var popup = new ConfirmarEnvioWindow($"Doc: {semanaSeleccionada.Congregacion}", semanaSeleccionada.DocEnviada, archivosProcesados, asuntoEmailDoc, mensajeHtmlDoc, enlaceAncianos, contrasenaAncianos);
            popup.Owner = Window.GetWindow(this);

            bool? procederEnvio = popup.ShowDialog();

            if (popup.EstadoModificadoManual && procederEnvio != true)
            {
                semanaSeleccionada.DocEnviada = popup.EstadoEnviadoActual;
                DatabaseHelper.GuardarSemana(semanaSeleccionada);
                _vistaAgrupada.Refresh();
            }

            if (procederEnvio == true)
            {
                // RECUPERAMOS LOS DATOS EDITADOS
                asuntoEmailDoc = popup.AsuntoFinal;
                mensajeHtmlDoc = popup.CuerpoFinal;

                string congreNombre = semanaSeleccionada.Congregacion;
                string congreCodigo = DatabaseHelper.ObtenerCodigoCongregacion(congreNombre);
                string correoCongregacion = $"CONG601{congreCodigo}@jwpub.org";
                string folderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCCosmos", "PerfilFirefoxCorreo");

                if (!Directory.Exists(folderPath))
                {
                    MessageBox.Show("Debes ir a 'Configuración' y vincular tu cuenta de correo primero.", "Perfil no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                OverlayCargando.Visibility = Visibility.Visible;

                try
                {
                    await Task.Run(() =>
                    {
                        var service = FirefoxDriverService.CreateDefaultService();
                        service.HideCommandPromptWindow = true;

                        var options = new FirefoxOptions();
                        options.AddArgument("-profile");
                        options.AddArgument(folderPath);
                        options.AddArgument("-no-remote");

                        IWebDriver driver = new FirefoxDriver(service, options);

                        try
                        {
                            driver.Navigate().GoToUrl("https://mail.jwpub.org/owa/#path=/mail");
                            WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));

                            IWebElement btnNuevo = wait.Until(d => {
                                var botones = d.FindElements(By.XPath("//button[contains(@title, 'Escribir un mensaje nuevo') or .//span[text()='Nuevo']]"));
                                foreach (var btn in botones) { if (btn.Displayed && btn.Enabled) return btn; }
                                return null;
                            });
                            ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnNuevo);

                            IWebElement inputCorreo = wait.Until(d => {
                                var inputs = d.FindElements(By.XPath("//input[@aria-label='Para' and @role='textbox']"));
                                foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                                return null;
                            });

                            System.Threading.Thread.Sleep(500);
                            ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputCorreo);

                            inputCorreo.SendKeys(correoCongregacion);
                            System.Threading.Thread.Sleep(500);
                            inputCorreo.SendKeys(Keys.Return);
                            System.Threading.Thread.Sleep(200);
                            inputCorreo.SendKeys(Keys.Tab);

                            IWebElement inputAsunto = wait.Until(d => {
                                var inputs = d.FindElements(By.XPath("//input[contains(@aria-label, 'Asunto') or @placeholder='Agregar un asunto']"));
                                foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                                return null;
                            });
                            ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputAsunto);
                            inputAsunto.SendKeys(asuntoEmailDoc);

                            // Sin documentos, el correo va sin adjuntos.
                            if (archivosProcesados.Count > 0)
                            {
                                IWebElement inputArchivo = wait.Until(d => {
                                    var inputs = d.FindElements(By.XPath("//input[@type='file']"));
                                    return inputs.Count > 0 ? inputs[0] : null;
                                });

                                string rutasUnidas = string.Join("\n", archivosProcesados.Select(a => a.RutaLocal));
                                inputArchivo.SendKeys(rutasUnidas);

                                System.Threading.Thread.Sleep(1000 * archivosProcesados.Count);

                                WebDriverWait waitSubida = new WebDriverWait(driver, TimeSpan.FromSeconds(90));

                                foreach (var arch in archivosProcesados)
                                {
                                    string nombreCorto = Path.GetFileNameWithoutExtension(arch.NombreArchivo);
                                    if (nombreCorto.Length > 15) nombreCorto = nombreCorto.Substring(0, 15);
                                    try { waitSubida.Until(d => d.PageSource.Contains(nombreCorto)); } catch { }
                                }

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
                            }

                            System.Threading.Thread.Sleep(2000);

                            IWebElement inputCuerpo = wait.Until(d => {
                                var inputs = d.FindElements(By.XPath("//div[@role='textbox' and @aria-label='Cuerpo del mensaje']"));
                                foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                                return null;
                            });

                            ((IJavaScriptExecutor)driver).ExecuteScript(
                                "arguments[0].focus(); document.execCommand('insertHTML', false, arguments[1]);",
                                inputCuerpo, mensajeHtmlDoc);

                            System.Threading.Thread.Sleep(1000);

                            IWebElement btnEnviar = wait.Until(d => {
                                var botones = d.FindElements(By.XPath("//button[@aria-label='Enviar' or @title='Enviar']"));
                                foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                                return null;
                            });
                            ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnEnviar);

                            System.Threading.Thread.Sleep(4000);
                        }
                        finally
                        {
                            if (driver != null) driver.Quit();
                        }
                    });

                    semanaSeleccionada.DocEnviada = true;
                    DatabaseHelper.GuardarSemana(semanaSeleccionada);
                    _vistaAgrupada.Refresh();

                    MessageBox.Show("Documentación procesada y enviada con éxito.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Hubo un error al procesar el archivo o abrir el navegador:\n\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    OverlayCargando.Visibility = Visibility.Collapsed;
                }
            }
        }

        private async void BtnEnviarRepBetel_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semana = boton?.DataContext as SemanaCalendario;
            if (semana == null) return;

            if (string.IsNullOrWhiteSpace(semana.RepBetelEmail))
            {
                MessageBox.Show("No has introducido ningún correo electrónico para el representante de Betel en la configuración de esta semana.", "Falta el Email", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var archivosRepBetel = DatabaseHelper.ObtenerDocumentos("Mensaje a rep. de Betel") ?? new List<ArchivoDocumento>();

            // EXTRAER CONFIGURACIÓN DEL EMAIL
            string asuntoEmail = DatabaseHelper.ObtenerConfiguracion("Asunto_Mensaje a rep. de Betel", "Información de la asamblea de circuito");
            string mensajeHtml = DatabaseHelper.ObtenerConfiguracion("Email_Mensaje a rep. de Betel", "Querido hermano [Representante],<br><br>Te enviamos adjunta información útil para la asamblea.");

            // Reemplazamos variables dinámicas
            string nombreRep = string.IsNullOrWhiteSpace(semana.RepBetelNombre) ? "hermano" : semana.RepBetelNombre;
            asuntoEmail = asuntoEmail.Replace("[Representante]", nombreRep).Replace("[Seccion]", semana.SeccionAsamblea);
            mensajeHtml = mensajeHtml.Replace("[Representante]", nombreRep).Replace("[Seccion]", semana.SeccionAsamblea);

            // VENTANA DE PREVISUALIZACIÓN Y EDICIÓN
            var popup = new ConfirmarEnvioWindow($"Mensaje al Rep. Betel", semana.RepBetelMensajeEnviado, archivosRepBetel, asuntoEmail, mensajeHtml);
            popup.Owner = Window.GetWindow(this);

            bool? procederEnvio = popup.ShowDialog();

            if (popup.EstadoModificadoManual && procederEnvio != true)
            {
                semana.RepBetelMensajeEnviado = popup.EstadoEnviadoActual;
                DatabaseHelper.GuardarSemana(semana);
                _vistaAgrupada.Refresh();
            }

            if (procederEnvio != true) return;

            // RECUPERAMOS LOS TEXTOS EDITADOS
            asuntoEmail = popup.AsuntoFinal;
            mensajeHtml = popup.CuerpoFinal;

            string folderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCCosmos", "PerfilFirefoxCorreo");
            if (!Directory.Exists(folderPath))
            {
                MessageBox.Show("Debes ir a 'Configuración' y vincular tu cuenta de correo primero.", "Perfil no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            OverlayCargando.Visibility = Visibility.Visible;

            try
            {
                await Task.Run(() =>
                {
                    var service = OpenQA.Selenium.Firefox.FirefoxDriverService.CreateDefaultService();
                    service.HideCommandPromptWindow = true;

                    var options = new OpenQA.Selenium.Firefox.FirefoxOptions();
                    options.AddArgument("-profile");
                    options.AddArgument(folderPath);
                    options.AddArgument("-no-remote");

                    OpenQA.Selenium.IWebDriver driver = new OpenQA.Selenium.Firefox.FirefoxDriver(service, options);

                    try
                    {
                        driver.Navigate().GoToUrl("https://mail.jwpub.org/owa/#path=/mail");
                        WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));

                        IWebElement btnNuevo = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[contains(@title, 'Escribir un mensaje nuevo') or .//span[text()='Nuevo']]"));
                            foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnNuevo);

                        IWebElement inputCorreo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@aria-label='Para' and @role='textbox']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        System.Threading.Thread.Sleep(500);
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputCorreo);

                        inputCorreo.SendKeys(semana.RepBetelEmail.Trim());
                        System.Threading.Thread.Sleep(500);
                        inputCorreo.SendKeys(OpenQA.Selenium.Keys.Return);
                        System.Threading.Thread.Sleep(200);
                        inputCorreo.SendKeys(OpenQA.Selenium.Keys.Tab);

                        IWebElement inputAsunto = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[contains(@aria-label, 'Asunto') or @placeholder='Agregar un asunto']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputAsunto);
                        inputAsunto.SendKeys(asuntoEmail);

                        if (archivosRepBetel.Count > 0)
                        {
                            IWebElement inputArchivo = wait.Until(d => {
                                var inputs = d.FindElements(By.XPath("//input[@type='file']"));
                                return inputs.Count > 0 ? inputs[0] : null;
                            });

                            string rutasUnidas = string.Join("\n", archivosRepBetel.Select(a => a.RutaLocal));
                            inputArchivo.SendKeys(rutasUnidas);

                            System.Threading.Thread.Sleep(1000 * archivosRepBetel.Count);

                            WebDriverWait waitSubida = new WebDriverWait(driver, TimeSpan.FromSeconds(90));
                            foreach (var arch in archivosRepBetel)
                            {
                                string nombreCorto = Path.GetFileNameWithoutExtension(arch.NombreArchivo);
                                if (nombreCorto.Length > 15) nombreCorto = nombreCorto.Substring(0, 15);
                                try { waitSubida.Until(d => d.PageSource.Contains(nombreCorto)); } catch { }
                            }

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
                        }

                        IWebElement inputCuerpo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//div[@role='textbox' and @aria-label='Cuerpo del mensaje']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        ((IJavaScriptExecutor)driver).ExecuteScript(
                            "arguments[0].focus(); document.execCommand('insertHTML', false, arguments[1]);",
                            inputCuerpo, mensajeHtml);

                        System.Threading.Thread.Sleep(1000);

                        IWebElement btnEnviar = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[@aria-label='Enviar' or @title='Enviar']"));
                            foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnEnviar);

                        System.Threading.Thread.Sleep(4000);
                    }
                    finally
                    {
                        if (driver != null) driver.Quit();
                    }
                });

                semana.RepBetelMensajeEnviado = true;
                DatabaseHelper.GuardarSemana(semana);
                _vistaAgrupada.Refresh();

                MessageBox.Show("Mensaje procesado y enviado con éxito al representante de Betel.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Hubo un error al procesar el archivo o abrir el navegador:\n\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                OverlayCargando.Visibility = Visibility.Collapsed;
            }
        }

        private async void BtnEnviarRecordatorio_Click(object sender, RoutedEventArgs e)
        {
            var boton = sender as FrameworkElement;
            var semana = boton.DataContext as SemanaCalendario;

            if (semana == null) return;

            var archivosVacios = new List<ArchivoDocumento>();
            var popup = new ConfirmarEnvioWindow($"Recordatorio Sec. {semana.SeccionAsamblea}", semana.RecordatorioEnviado, archivosVacios);
            popup.Owner = Window.GetWindow(this);

            bool? procederEnvio = popup.ShowDialog();

            if (popup.EstadoModificadoManual && procederEnvio != true)
            {
                semana.RecordatorioEnviado = popup.EstadoEnviadoActual;
                DatabaseHelper.GuardarSemana(semana);
                _vistaAgrupada.Refresh();
            }

            if (procederEnvio != true) return;

            string folderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCCosmos", "PerfilFirefoxCorreo");

            if (!Directory.Exists(folderPath))
            {
                MessageBox.Show("Debes ir a 'Configuración' y vincular tu cuenta de correo primero.", "Perfil no encontrado", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var todasLasCongregaciones = DatabaseHelper.ObtenerCongregaciones();

            var correosSeccion = todasLasCongregaciones
                .Where(c => c.NombreSeccion == semana.SeccionAsamblea && !string.IsNullOrWhiteSpace(c.Email))
                .Select(c => c.Email.Trim())
                .ToList();

            if (correosSeccion.Count == 0)
            {
                MessageBox.Show($"No se han encontrado correos electrónicos registrados para las congregaciones de la Sección {semana.SeccionAsamblea}.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string destinatarios = string.Join(";", correosSeccion);
            string asunto = DatabaseHelper.ObtenerConfiguracion("Asunto_Recordatorio de asamblea de circuito", "Recordatorio de asamblea de circuito");
            string cuerpoHtml = DatabaseHelper.ObtenerConfiguracion("Email_Recordatorio de asamblea de circuito", "Queridos hermanos...");

            OverlayCargando.Visibility = Visibility.Visible;

            try
            {
                await Task.Run(() =>
                {
                    var service = FirefoxDriverService.CreateDefaultService();
                    service.HideCommandPromptWindow = true;

                    var options = new FirefoxOptions();
                    options.AddArgument("-profile");
                    options.AddArgument(folderPath);
                    options.AddArgument("-no-remote");

                    IWebDriver driver = new FirefoxDriver(service, options);

                    try
                    {
                        driver.Navigate().GoToUrl("https://mail.jwpub.org/owa/#path=/mail");
                        WebDriverWait wait = new WebDriverWait(driver, TimeSpan.FromSeconds(20));

                        IWebElement btnNuevo = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[contains(@title, 'Escribir un mensaje nuevo') or .//span[text()='Nuevo']]"));
                            foreach (var btn in botones) { if (btn.Displayed && btn.Enabled) return btn; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnNuevo);

                        IWebElement inputCorreo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[@aria-label='Para' and @role='textbox']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        System.Threading.Thread.Sleep(500);
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputCorreo);

                        inputCorreo.SendKeys(destinatarios);
                        System.Threading.Thread.Sleep(500);
                        inputCorreo.SendKeys(Keys.Return);
                        System.Threading.Thread.Sleep(200);
                        inputCorreo.SendKeys(Keys.Tab);

                        IWebElement inputAsunto = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//input[contains(@aria-label, 'Asunto') or @placeholder='Agregar un asunto']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].focus(); arguments[0].click();", inputAsunto);
                        inputAsunto.SendKeys(asunto);


                        IWebElement inputCuerpo = wait.Until(d => {
                            var inputs = d.FindElements(By.XPath("//div[@role='textbox' and @aria-label='Cuerpo del mensaje']"));
                            foreach (var input in inputs) { if (input.Displayed && input.Enabled) return input; }
                            return null;
                        });

                        ((IJavaScriptExecutor)driver).ExecuteScript(
                            "arguments[0].focus(); document.execCommand('insertHTML', false, arguments[1]);",
                            inputCuerpo, cuerpoHtml);

                        System.Threading.Thread.Sleep(1000);

                        IWebElement btnEnviar = wait.Until(d => {
                            var botones = d.FindElements(By.XPath("//button[@aria-label='Enviar' or @title='Enviar']"));
                            foreach (var b in botones) { if (b.Displayed && b.Enabled) return b; }
                            return null;
                        });
                        ((IJavaScriptExecutor)driver).ExecuteScript("arguments[0].click();", btnEnviar);

                        System.Threading.Thread.Sleep(4000);
                    }
                    finally
                    {
                        if (driver != null) driver.Quit();
                    }
                });

                semana.RecordatorioEnviado = true;
                DatabaseHelper.GuardarSemana(semana);
                _vistaAgrupada.Refresh();

                MessageBox.Show("Recordatorio procesado y enviado con éxito.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Hubo un error al procesar el archivo o abrir el navegador:\n\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                OverlayCargando.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnConfigurarCiclo_Click(object sender, RoutedEventArgs e)
        {
            CicloVisitasWindow ventanaCiclo = new CicloVisitasWindow();
            ventanaCiclo.Owner = Window.GetWindow(this);
            ventanaCiclo.ShowDialog();
        }

        private void FilaSemana_Click(object sender, MouseButtonEventArgs e)
        {
            // La esposa del SC no abre la edición de la semana al pulsar
            // la fila: en el calendario solo tiene "Ver visita".
            if (!PerfilAcceso.AccesoCompleto) return;

            if (e.OriginalSource is DependencyObject source)
            {
                var esBotonEstandar = FindParent<Button>(source) != null;
                var esBotonWpfUi = FindParent<Wpf.Ui.Controls.Button>(source) != null;

                if (esBotonEstandar || esBotonWpfUi) return;
            }

            var row = sender as DataGridRow;
            var semanaSeleccionada = row?.DataContext as SemanaCalendario;

            if (semanaSeleccionada != null)
            {
                FormularioSemana ventanaForm = new FormularioSemana(semanaSeleccionada);
                ventanaForm.Owner = Window.GetWindow(this);

                if (ventanaForm.ShowDialog() == true)
                {
                    DatabaseHelper.GuardarSemana(semanaSeleccionada);
                    _vistaAgrupada.Refresh();
                }
            }
        }

        private T FindParent<T>(DependencyObject child) where T : DependencyObject
        {
            DependencyObject parentObject = VisualTreeHelper.GetParent(child);
            if (parentObject == null) return null;
            T parent = parentObject as T;
            return parent ?? FindParent<T>(parentObject);
        }
    }
}