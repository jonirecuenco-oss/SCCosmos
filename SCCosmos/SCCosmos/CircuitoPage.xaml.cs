using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SCCosmos
{
    public partial class CircuitoPage : Page, IActualizablePorSincro
    {
        public ObservableCollection<Congregacion> ListaCongregaciones { get; set; }
        public ObservableCollection<SeccionCircuito> ListaSecciones { get; set; }

        public CircuitoPage()
        {
            InitializeComponent();
            this.Loaded += CircuitoPage_Loaded;
        }

        private async void CircuitoPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Dejar que la página se pinte antes de cargar los datos.
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
            CargarDatos();
        }

        public void DatosActualizados()
        {
            try
            {
                CargarDatos();
            }
            catch
            {
            }
        }


        private void CargarDatos()
        {
            ListaSecciones = new ObservableCollection<SeccionCircuito>(DatabaseHelper.ObtenerSecciones());
            TablaSecciones.ItemsSource = ListaSecciones;

            ListaCongregaciones = new ObservableCollection<Congregacion>(DatabaseHelper.ObtenerCongregaciones());

            string diasComidaGenerales = DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDiasComida, "");

            var visitas = DatabaseHelper.ObtenerVisitasGuardadas();

            foreach (Congregacion congregacion in ListaCongregaciones)
            {
                PonerTextoComidas(congregacion, diasComidaGenerales);
                congregacion.ConVisitas = visitas.GetValueOrDefault((congregacion.Nombre ?? "").Trim())?.Any(v => v.ConDatos) == true;
            }

            TablaCongregaciones.ItemsSource = ListaCongregaciones;
        }

        // ========================================================
        // COMIDAS CON LA CONGREGACIÓN: los días de Configuración o los
        // propios de cada congregación. El formulario de los ancianos
        // solo pide esos días en Hospitalidad.
        // ========================================================

        private static void PonerTextoComidas(Congregacion congregacion, string diasComidaGenerales)
        {
            string codigo = congregacion.Codigo?.Trim() ?? "";
            string propios = codigo.Length == 0
                ? ""
                : DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDiasComidaCongregacion(codigo), "").Trim();

            congregacion.ComidasPorDefecto = propios.Length == 0;
            congregacion.TextoComidas = SCCosmos.Sincro.ProgramaWeb.ResumenDiasComida(
                SCCosmos.Sincro.ProgramaWeb.DiasComida(propios.Length > 0 ? propios : diasComidaGenerales));
        }

        private void BtnComidasCongregacion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement boton
                || boton.Tag is not Congregacion congregacion
                || string.IsNullOrWhiteSpace(congregacion.Codigo))
            {
                return;
            }

            string codigo = congregacion.Codigo.Trim();
            var elegidos = new HashSet<string>(ProgramaWebPc.DiasComida(codigo));
            bool cambiado = false;

            var menu = new ContextMenu
            {
                PlacementTarget = boton,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom
            };

            string textoPorDefecto =
                "Como en Configuración (" + SCCosmos.Sincro.ProgramaWeb.ResumenDiasComida(ProgramaWebPc.DiasComida()) + ")";

            var porDefecto = new MenuItem
            {
                Header = (ProgramaWebPc.TieneDiasComidaPropios(codigo) ? "☐  " : "☑  ") + textoPorDefecto
            };

            foreach (string dia in SCCosmos.Sincro.ProgramaWeb.DiasComidaPosibles)
            {
                var opcion = new MenuItem
                {
                    Header = (elegidos.Contains(dia) ? "☑  " : "☐  ") + dia,
                    StaysOpenOnClick = true
                };

                // Cada día se guarda al pulsarlo (desde entonces, días propios de la congregación).
                opcion.Click += (s, a) =>
                {
                    if (!elegidos.Remove(dia))
                    {
                        elegidos.Add(dia);
                    }

                    opcion.Header = (elegidos.Contains(dia) ? "☑  " : "☐  ") + dia;
                    porDefecto.Header = "☐  " + textoPorDefecto;

                    ProgramaWebPc.GuardarDiasComida(codigo, elegidos);
                    cambiado = true;
                };

                menu.Items.Add(opcion);
            }

            menu.Items.Add(new Separator());

            porDefecto.Click += (s, a) =>
            {
                ProgramaWebPc.GuardarDiasComida(codigo, null);
                cambiado = true;
            };

            menu.Items.Add(porDefecto);

            menu.Closed += (s, a) =>
            {
                if (cambiado)
                {
                    PonerTextoComidas(congregacion, DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.ProgramaWeb.ClaveDiasComida, ""));
                    TablaCongregaciones.Items.Refresh();
                }
            };

            menu.IsOpen = true;
        }

        private string TraducirDia(string diaIngles)
        {
            switch (diaIngles.Trim().ToUpper())
            {
                case "MON": return "Lunes";
                case "TUE": return "Martes";
                case "WED": return "Miércoles";
                case "THU": return "Jueves";
                case "FRI": return "Viernes";
                case "SAT": return "Sábado";
                case "SUN": return "Domingo";
                default: return diaIngles;
            }
        }

        private string ConvertirHora24(string hora12)
        {
            string limpia = hora12.Trim().ToUpper().Replace("  ", " ");
            if (DateTime.TryParseExact(limpia, new[] { "h:mm tt", "hh:mm tt", "H:mm tt", "HH:mm tt" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dt))
                return dt.ToString("HH:mm");

            if (DateTime.TryParse(limpia, out DateTime dt2))
                return dt2.ToString("HH:mm");

            return hora12.Trim();
        }

        private string EscapeJsString(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "").Replace("\n", "").Replace("\u2028", "").Replace("\u2029", "");
        }

        private void BtnCrearSeccion_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtLetraSeccion.Text) || string.IsNullOrWhiteSpace(TxtLugarAsamblea.Text))
            {
                MessageBox.Show("Debes rellenar la letra de la sección y el lugar de asamblea.");
                return;
            }

            DatabaseHelper.GuardarSeccion(new SeccionCircuito { Nombre = TxtLetraSeccion.Text.Trim().ToUpper(), LugarAsamblea = TxtLugarAsamblea.Text.Trim() });
            TxtLetraSeccion.Clear();
            TxtLugarAsamblea.Clear();
            CargarDatos();
        }

        private void BtnBorrarSeccion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.Tag is int idSeccion)
            {
                if (MessageBox.Show("¿Seguro que deseas eliminar esta sección?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    DatabaseHelper.EliminarSeccion(idSeccion);
                    CargarDatos();
                }
            }
        }

        private void BtnAnadirCongregacion_Click(object sender, RoutedEventArgs e)
        {
            FormularioCongregacion ventanaForm = new FormularioCongregacion();
            ventanaForm.Owner = Window.GetWindow(this);

            if (ventanaForm.ShowDialog() == true)
            {
                if (ListaCongregaciones.Any(c => c.Codigo.Trim() == ventanaForm.CongregacionResult.Codigo))
                {
                    MessageBox.Show("Ese código de congregación ya existe.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                DatabaseHelper.InsertarCongregacion(ventanaForm.CongregacionResult);
                CargarDatos();
            }
        }

        // ========================================================
        // TIEMPO (AEMET) DE CADA CONGREGACIÓN: debajo de su fila
        // ========================================================

        private readonly Dictionary<string, TiempoCongregacionVista> _tiempos = new Dictionary<string, TiempoCongregacionVista>();

        // Las estadísticas de JW Hub de la congregación, mes a mes (EstadisticasCongregacionWindow).
        private void BtnEstadisticasCongregacion_Click(object sender, RoutedEventArgs e)
        {
            if ((sender as FrameworkElement)?.DataContext is Congregacion congregacion)
            {
                new EstadisticasCongregacionWindow(congregacion) { Owner = Window.GetWindow(this) }.ShowDialog();
            }
        }

        private void BtnTiempoCongregacion_Click(object sender, RoutedEventArgs e)
        {
            if (DataGridRow.GetRowContainingElement(sender as FrameworkElement) is DataGridRow fila)
            {
                fila.DetailsVisibility =
                    fila.DetailsVisibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        // Al desplegarse por primera vez se descarga el tiempo de hoy.
        private async void TablaCongregaciones_LoadingRowDetails(object sender, DataGridRowDetailsEventArgs e)
        {
            if (!(e.Row.Item is Congregacion congregacion) || e.DetailsElement == null)
            {
                return;
            }

            string clave = congregacion.Codigo + "|" + congregacion.Nombre;
            bool nueva = !_tiempos.TryGetValue(clave, out TiempoCongregacionVista vista);

            if (nueva)
            {
                vista = new TiempoCongregacionVista(congregacion);
                _tiempos[clave] = vista;
            }

            e.DetailsElement.DataContext = vista;

            if (nueva)
            {
                await vista.CargarAsync(DateTime.Today);
            }

            DesplazarHoras(e.Row, vista);
        }

        // Un clic en el tiempo no abre la edición de la congregación.
        private void DetalleTiempo_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
        }

        // Al pulsar un pueblo de la fila, su tiempo.
        private async void PuebloTiempo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.DataContext is PuebloTiempoUI pueblo)
            {
                await pueblo.Vista.ElegirPuebloAsync(pueblo.Indice);
                DesplazarHoras(DataGridRow.GetRowContainingElement(boton), pueblo.Vista);
            }
        }

        // Los pueblos del territorio de la congregación (además del del salón).
        private async void BtnPueblosTerritorio_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.DataContext is TiempoCongregacionVista vista)
            {
                new PueblosTerritorioWindow(vista.Congregacion) { Owner = Window.GetWindow(this) }.ShowDialog();

                await vista.RecargarPueblosAsync();
                DesplazarHoras(DataGridRow.GetRowContainingElement(boton), vista);
            }
        }

        // Al pulsar uno de los 7 días, se ven sus horas.
        private async void DiaTiempo_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.DataContext is DiaTiempoUI dia)
            {
                await dia.Vista.CargarAsync(dia.Fecha);
                DesplazarHoras(DataGridRow.GetRowContainingElement(boton), dia.Vista);
            }
        }

        // Hoy, las horas se ven desde la actual (como en Inicio).
        private static void DesplazarHoras(DataGridRow fila, TiempoCongregacionVista vista)
        {
            fila?.Dispatcher.BeginInvoke(
                new Action(() =>
                {
                    if (Descendiente<ScrollViewer>(fila) is ScrollViewer scroll)
                    {
                        scroll.ScrollToHorizontalOffset(vista.IndiceActual * 74);
                    }
                }),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static T Descendiente<T>(DependencyObject raiz) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(raiz); i++)
            {
                DependencyObject hijo = VisualTreeHelper.GetChild(raiz, i);

                if (hijo is T encontrado)
                {
                    return encontrado;
                }

                if (Descendiente<T>(hijo) is T dentro)
                {
                    return dentro;
                }
            }

            return null;
        }

        // Al pulsar el icono de un aviso, qué aviso es (sin depender del color).
        private void AvisoTiempo_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            InicioPage.MostrarAvisos(sender);
        }

        // La rueda mueve la tabla, no la fila de horas (esa va con su barra).
        private void ScrollTiempo_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (e.Handled || !(sender is FrameworkElement elemento) || !(elemento.Parent is UIElement padre))
            {
                return;
            }

            e.Handled = true;

            padre.RaiseEvent(
                new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                {
                    RoutedEvent = UIElement.MouseWheelEvent,
                    Source = sender
                });
        }

        // ========================================================
        // NUEVO: UN SOLO CLIC PARA EDITAR
        // ========================================================
        private void RowCongregacion_Click(object sender, MouseButtonEventArgs e)
        {
            // 1. Evitamos que se abra la ventana si el usuario ha pulsado los botones de Acciones (Eliminar/Editar)
            var visual = e.OriginalSource as DependencyObject;
            while (visual != null)
            {
                if (visual is Wpf.Ui.Controls.Button || visual is System.Windows.Controls.Button)
                    return;
                visual = VisualTreeHelper.GetParent(visual);
            }

            // 2. Abrimos la edición
            if (sender is DataGridRow row && row.Item is Congregacion congreSeleccionada)
            {
                AbrirFormularioEdicion(congreSeleccionada);
            }
        }

        // El nombre: a la página Visitas, en la última visita que se ha hecho.
        private void EnlaceVisitas_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: Congregacion congregacion })
            {
                VisitasPage.Abrir(congregacion.Codigo, congregacion.Nombre, null);
            }
        }

        private void BtnEditarCongregacion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.Tag is Congregacion congreSeleccionada)
            {
                AbrirFormularioEdicion(congreSeleccionada);
            }
        }

        private void AbrirFormularioEdicion(Congregacion congreSeleccionada)
        {
            FormularioCongregacion ventanaForm = new FormularioCongregacion(congreSeleccionada);
            ventanaForm.Owner = Window.GetWindow(this);

            if (ventanaForm.ShowDialog() == true)
            {
                DatabaseHelper.ActualizarCongregacion(congreSeleccionada);
                CargarDatos();
            }
        }

        private void BtnBorrarCongregacion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement boton && boton.Tag is Congregacion congreSeleccionada)
            {
                if (MessageBox.Show($"¿Estás seguro de eliminar '{congreSeleccionada.Nombre}'?", "Confirmar baja", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    DatabaseHelper.EliminarCongregacion(congreSeleccionada.Codigo);
                    ListaCongregaciones.Remove(congreSeleccionada);
                }
            }
        }

        private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.Source is TabControl tc && tc.SelectedIndex == 1) DibujarMapa();
        }

        private void DibujarMapa()
        {
            var sb = new System.Text.StringBuilder();
            var elementosKml = DatabaseHelper.ObtenerElementosMapa();

            foreach (var elem in elementosKml)
            {
                string nombreJS = EscapeJsString(elem.Nombre);
                string descHTML = EscapeJsString(elem.Descripcion.Replace("\n", "<br>"));
                string popupHtml = $"<div style=\\'max-height:250px; overflow-y:auto; font-family:Segoe UI;\\'><h3 style=\\'margin-top:0px; margin-bottom:5px; color:#1e1e1e;\\'>{nombreJS}</h3>{descHTML}</div>";

                if (elem.Tipo == "Point")
                {
                    sb.AppendLine($"var marker = L.marker({elem.Coordenadas}).addTo(map).bindPopup('{popupHtml}'); markers.push(marker);");
                }
                else if (elem.Tipo == "Polygon")
                {
                    sb.AppendLine($"var poly = L.polygon({elem.Coordenadas}, {{color: '#4BA3E3', weight: 2, fillOpacity: 0.15}}).addTo(map).bindPopup('{popupHtml}'); polygons.push(poly);");
                }
            }

            string html = $@"
            <!DOCTYPE html>
            <html><head>
                <meta http-equiv='X-UA-Compatible' content='IE=edge' />
                <meta charset='UTF-8'>
                <link rel='stylesheet' href='https://unpkg.com/leaflet@1.7.1/dist/leaflet.css' />
                <script src='https://unpkg.com/leaflet@1.7.1/dist/leaflet.js'></script>
                <style>body{{margin:0;padding:0;font-family:Segoe UI, sans-serif;}} #map{{height:100vh;background:#252526;}}</style>
            </head><body>
                <div id='map'></div>
                <script>
                    var map = L.map('map').setView([40.4168, -3.7038], 6);
                    L.tileLayer('https://{{s}}.tile.openstreetmap.org/{{z}}/{{x}}/{{y}}.png', {{ attribution: '© OpenStreetMap contributors' }}).addTo(map);
                    var markers = []; var polygons = [];
                    {sb.ToString()}
                    var bounds = L.latLngBounds();
                    markers.forEach(function(m) {{ bounds.extend(m.getLatLng()); }});
                    polygons.forEach(function(p) {{ bounds.extend(p.getBounds()); }});
                    if (bounds.isValid()) {{ map.fitBounds(bounds, {{padding: [30, 30]}}); }}
                </script>
            </body></html>";

            MapaWebBrowser.NavigateToString(html);
        }

        private void BtnSubirKMZ_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog { Title = "Seleccionar Mapa KMZ", Filter = "Archivos KMZ o KML (*.kmz;*.kml)|*.kmz;*.kml" };
            if (ofd.ShowDialog() == true)
            {
                try
                {
                    string contenidoKml = "";
                    if (ofd.FileName.EndsWith(".kmz", StringComparison.OrdinalIgnoreCase))
                    {
                        using (var archive = ZipFile.OpenRead(ofd.FileName))
                        {
                            var entradaKml = archive.Entries.FirstOrDefault(ent => ent.FullName.EndsWith(".kml", StringComparison.OrdinalIgnoreCase));
                            if (entradaKml != null)
                            {
                                using (var stream = entradaKml.Open())
                                using (var reader = new StreamReader(stream)) { contenidoKml = reader.ReadToEnd(); }
                            }
                        }
                    }
                    else { contenidoKml = File.ReadAllText(ofd.FileName); }

                    if (string.IsNullOrEmpty(contenidoKml)) { MessageBox.Show("No se encontró información en el archivo.", "Error", MessageBoxButton.OK, MessageBoxImage.Warning); return; }

                    DatabaseHelper.LimpiarElementosMapa();
                    XDocument doc = XDocument.Parse(contenidoKml);
                    XNamespace ns = doc.Root.GetDefaultNamespace();
                    var placemarks = doc.Descendants(ns + "Placemark");

                    int elementosGeograficos = 0; int salonesActualizados = 0; int territoriosActualizados = 0;

                    foreach (var pm in placemarks)
                    {
                        string nombrePm = pm.Element(ns + "name")?.Value?.Trim() ?? "";
                        string descOriginal = pm.Element(ns + "description")?.Value?.Trim() ?? "";

                        foreach (var coordNode in pm.Descendants(ns + "coordinates"))
                        {
                            string coordsRaw = coordNode.Value;
                            var pairs = coordsRaw.Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                            List<string> latlons = new List<string>();
                            foreach (var p in pairs)
                            {
                                var parts = p.Split(',');
                                if (parts.Length >= 2) latlons.Add($"[{parts[1].Trim().Replace(",", ".")}, {parts[0].Trim().Replace(",", ".")}]");
                            }

                            if (latlons.Count > 0)
                            {
                                string tipo = latlons.Count == 1 ? "Point" : "Polygon";
                                string jsCoords = latlons.Count == 1 ? latlons[0] : "[" + string.Join(", ", latlons) + "]";
                                DatabaseHelper.InsertarElementoMapa(new ElementoMapa { Nombre = nombrePm, Tipo = tipo, Coordenadas = jsCoords, Descripcion = descOriginal });
                                elementosGeograficos++;
                            }
                        }

                        string descLimpia = Regex.Replace(Regex.Replace(descOriginal, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase), @"<[^>]+>", "");

                        double ptoLat = 0, ptoLon = 0;
                        var punto = pm.Descendants(ns + "Point").FirstOrDefault()?.Element(ns + "coordinates")?.Value?.Trim();
                        if (!string.IsNullOrEmpty(punto))
                        {
                            var tPunto = punto.Split(',');
                            if (tPunto.Length >= 2) { double.TryParse(tPunto[0], NumberStyles.Any, CultureInfo.InvariantCulture, out ptoLon); double.TryParse(tPunto[1], NumberStyles.Any, CultureInfo.InvariantCulture, out ptoLat); }
                        }

                        if (descLimpia.Contains("Seating:"))
                        {
                            string direccion = ""; int capacidad = 0;
                            var dirMatch = Regex.Match(descLimpia, @"^(.*?)(?=\nType:|\r\nType:)", RegexOptions.Singleline);
                            if (dirMatch.Success) direccion = dirMatch.Groups[1].Value.Trim().Replace("\n", ", ").Replace("\r", "");
                            var seatMatch = Regex.Match(descLimpia, @"Seating:\s*(\d+)");
                            if (seatMatch.Success) int.TryParse(seatMatch.Groups[1].Value, out capacidad);

                            string[] lineas = descLimpia.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                            string congreEnCurso = "", diaFds = "", horaFds = "", diaSemana = "", horaSemana = "";

                            for (int i = 0; i < lineas.Length; i++)
                            {
                                if (lineas[i].StartsWith("Formed Date:") && i > 0) { congreEnCurso = Regex.Replace(lineas[i - 1].Trim(), @"\s*\([A-Z]+\)$", "").Trim(); diaFds = ""; horaFds = ""; diaSemana = ""; horaSemana = ""; }
                                if (!string.IsNullOrEmpty(congreEnCurso))
                                {
                                    if (lineas[i].StartsWith("Weekend Meeting:")) { var m = Regex.Match(lineas[i], @"Weekend Meeting:\s*([A-Z]{3})\s+([^-]+)"); if (m.Success) { diaFds = TraducirDia(m.Groups[1].Value); horaFds = ConvertirHora24(m.Groups[2].Value); } }
                                    else if (lineas[i].StartsWith("Midweek Meeting:")) { var m = Regex.Match(lineas[i], @"Midweek Meeting:\s*([A-Z]{3})\s+([^-]+)"); if (m.Success) { diaSemana = TraducirDia(m.Groups[1].Value); horaSemana = ConvertirHora24(m.Groups[2].Value); } }
                                    else if (lineas[i].StartsWith("Pubs:"))
                                    {
                                        var congreBD = ListaCongregaciones.FirstOrDefault(c => c.Nombre.IndexOf(congreEnCurso, StringComparison.OrdinalIgnoreCase) >= 0 || congreEnCurso.IndexOf(c.Nombre, StringComparison.OrdinalIgnoreCase) >= 0);
                                        if (congreBD != null) { DatabaseHelper.ActualizarDatosSalonKMZ(congreBD.Codigo, direccion, ptoLat, ptoLon, capacidad, diaSemana, horaSemana, diaFds, horaFds); salonesActualizados++; }
                                        congreEnCurso = "";
                                    }
                                }
                            }
                        }
                        else if (descLimpia.Contains("Population:"))
                        {
                            int poblacion = 0;
                            var popMatch = Regex.Match(descLimpia, @"Population:\s*([\d\.,]+)");
                            if (popMatch.Success) int.TryParse(popMatch.Groups[1].Value.Replace(".", "").Replace(",", ""), out poblacion);

                            var congreBD = ListaCongregaciones.FirstOrDefault(c => c.Nombre.IndexOf(nombrePm, StringComparison.OrdinalIgnoreCase) >= 0 || nombrePm.IndexOf(c.Nombre, StringComparison.OrdinalIgnoreCase) >= 0);
                            if (congreBD != null && poblacion > 0) { DatabaseHelper.ActualizarPoblacionKMZ(congreBD.Codigo, poblacion); territoriosActualizados++; }
                        }
                    }

                    MessageBox.Show($"¡Mapeo Inteligente Completado!\n\nSe han extraído:\n- {elementosGeograficos} zonas cartográficas.\n- {salonesActualizados} horarios.\n- {territoriosActualizados} poblaciones.", "Éxito", MessageBoxButton.OK, MessageBoxImage.Information);
                    CargarDatos(); DibujarMapa();
                }
                catch (Exception ex) { MessageBox.Show($"Error en KMZ:\n\n{ex.Message}", "Fallo", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }
    }
}