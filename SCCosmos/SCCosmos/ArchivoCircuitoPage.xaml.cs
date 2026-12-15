using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

// Librerías PDF (iText7)
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Element;
using iText.Layout.Properties;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.IO.Font.Constants;

using Color = iText.Kernel.Colors.Color;
using Path = System.IO.Path;
using TextAlignment = iText.Layout.Properties.TextAlignment;
using Paragraph = iText.Layout.Element.Paragraph;
using Table = iText.Layout.Element.Table;
using Cell = iText.Layout.Element.Cell;

namespace SCCosmos
{
    public partial class ArchivoCircuitoPage : Page, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        // Todo está en la base (ArchivoCircuitoDatos): se sincroniza, sin carpetas de este PC.
        private ContenidoArchivo _contenido = new();

        public ObservableCollection<HermanoSCS> DatosSCS { get; set; }
        public ObservableCollection<HermanoPotencial> DatosPotencial { get; set; }
        public ObservableCollection<ProblemaPendiente> DatosProblemas { get; set; }
        public ObservableCollection<string> ListaCongregaciones { get; set; }
        public ObservableCollection<HermanoDropdown> ListaTodosAncianosSiervos { get; set; }

        // Variables para el Modal y Estado de UI
        private Action<string> _modalCallback;
        private HashSet<string> _nodosExpandidos = new HashSet<string>();
        private string _nodoSeleccionadoId = null;
        private string _seccionActualId = null;
        private string _expandirAlCargar = null;

        public ArchivoCircuitoPage()
        {
            InitializeComponent();
            this.DataContext = this;

            DatosSCS = new ObservableCollection<HermanoSCS>();
            DatosPotencial = new ObservableCollection<HermanoPotencial>();
            DatosProblemas = new ObservableCollection<ProblemaPendiente>();

            _guardarTablas.Tick += (_, _) => GuardarTablas();

            this.Loaded += ArchivoCircuitoPage_Loaded;
            this.Unloaded += (_, _) =>
            {
                DocumentosAbiertos.Guardado -= DocumentoGuardado;
                if (_guardarTablas.IsEnabled) GuardarTablas();
            };
        }

        private async void ArchivoCircuitoPage_Loaded(object sender, RoutedEventArgs e)
        {
            // Dejar que la página se pinte antes de cargar los datos.
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);

            DocumentosAbiertos.Guardado -= DocumentoGuardado;
            DocumentosAbiertos.Guardado += DocumentoGuardado;

            PasarArchivoAntiguo();
            CargarDesplegables();
            Recargar();
        }

        // =========================================================
        // NÚCLEO DEL SISTEMA DE ARCHIVOS VIRTUAL (VFS)
        // =========================================================
        private static T EnBase<T>(Func<SqliteConnection, T> hacer)
        {
            using var conexion = new SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conexion.Open();
            return hacer(conexion);
        }

        // Un cambio en el Archivo y, después, la página al día. Si no se puede, dice por qué.
        private bool Hacer(Action<SqliteConnection> cambio, string expandir = null, string seccion = null)
        {
            try
            {
                EnBase(c => { cambio(c); return true; });
            }
            catch (Exception error) when (error is InvalidOperationException or SqliteException or IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(error.Message, "Archivo del circuito", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            Recargar(expandir, seccion);
            return true;
        }

        // Las secciones, con la elegida (o la primera) abierta.
        private void Recargar(string expandir = null, string seccion = null)
        {
            if (_guardarTablas.IsEnabled) GuardarTablas();

            seccion ??= (ListaCategorias.SelectedItem as SeccionVfs)?.Id ?? _seccionActualId;
            _contenido = EnBase(ArchivoCircuitoDatos.Leer);
            _expandirAlCargar = expandir;
            ListaCategorias.ItemsSource = _contenido.Secciones;
            ListaCategorias.SelectedItem = _contenido.Secciones.FirstOrDefault(s => s.Id == seccion) ?? _contenido.Secciones.FirstOrDefault();
        }

        // Hasta la v2.1.144, los archivos iban sueltos en una carpeta de cada PC: lo que haya, a la base (una vez).
        private void PasarArchivoAntiguo()
        {
            if (DatabaseHelper.RutaParaPruebas != null) return;

            try
            {
                (int pasados, int noEncontrados) = PasarCarpetaAntigua(DatabaseHelper.RutaDirectorioDatos);

                if (noEncontrados > 0)
                {
                    MessageBox.Show(
                        $"El Archivo del circuito se guarda ahora dentro del programa. Se han pasado {pasados} archivos; {noEncontrados} no se han podido pasar (no están en «{Path.Combine(DatabaseHelper.RutaDirectorioDatos, "ArchivosGuardados")}» u ocupan más de {ArchivoCircuitoDatos.MaxBytes / 1048576} MB).",
                        "Archivo del circuito", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception error)
            {
                RegistroErrores.Anotar(error, "Archivo antiguo");
            }
        }

        /// <summary>Pasa a la base lo de esa carpeta y aparta sus listas («.pasado»); los archivos no se tocan.</summary>
        public static (int Pasados, int NoEncontrados) PasarCarpetaAntigua(string carpeta)
        {
            string[] listas = { "Archivo_SeccionesVFS.json", "Archivo_CarpetasVFS.json", "Archivo_FicherosVFS.json", "Archivo_HermanosPotencial.json", "Archivo_ProblemasPendientes.json" };
            string[] rutas = listas.Select(l => Path.Combine(carpeta, l)).ToArray();

            if (!rutas.Any(File.Exists)) return (0, 0);

            string[] textos = rutas.Select(r => File.Exists(r) ? File.ReadAllText(r) : null).ToArray();

            byte[] Leer(string nombre)
            {
                string ruta = Path.Combine(carpeta, "ArchivosGuardados", Path.GetFileName(nombre));
                return File.Exists(ruta) ? File.ReadAllBytes(ruta) : null;
            }

            (int Archivos, int NoEncontrados) resultado = EnBase(c => ArchivoCircuitoDatos.Migrar(c, textos[0], textos[1], textos[2], textos[3], textos[4], Leer));

            foreach (string ruta in rutas.Where(File.Exists))
            {
                File.Move(ruta, ruta + ".pasado", true);
            }

            return resultado;
        }

        // =========================================================
        // CONTROL DE SECCIONES Y MODALES
        // =========================================================
        private void MostrarModal(string titulo, string valorDefecto, Action<string> callback)
        {
            TxtModalTitulo.Text = titulo;
            TxtModalInput.Text = valorDefecto;
            _modalCallback = callback;
            ModalOverlay.Visibility = Visibility.Visible;
            TxtModalInput.Focus();
            TxtModalInput.SelectAll();
        }

        private void BtnModalCancelar_Click(object sender, RoutedEventArgs e) { ModalOverlay.Visibility = Visibility.Collapsed; }
        private void BtnModalAceptar_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtModalInput.Text)) return;
            ModalOverlay.Visibility = Visibility.Collapsed;
            _modalCallback?.Invoke(TxtModalInput.Text.Trim());
        }

        private void BtnNuevaSeccion_Click(object sender, RoutedEventArgs e)
        {
            MostrarModal("Nombre de la nueva sección:", "", (nuevoNombre) => {
                string id = null;
                if (Hacer(c => id = ArchivoCircuitoDatos.CrearSeccion(c, nuevoNombre.ToUpper()))) Recargar(seccion: id);
            });
        }

        private void MenuRenombrarSeccion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && mi.Tag is SeccionVfs sec)
            {
                MostrarModal("Renombrar sección:", sec.NombreLimpio, (nuevoNombre) => {
                    Hacer(c => ArchivoCircuitoDatos.RenombrarSeccion(c, sec, nuevoNombre.ToUpper()));
                });
            }
        }

        private void MenuEliminarSeccion_Click(object sender, RoutedEventArgs e)
        {
            if (sender is MenuItem mi && mi.Tag is SeccionVfs sec)
            {
                if (MessageBox.Show($"¿Eliminar completamente la sección '{sec.NombreLimpio}' y TODO su contenido?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                {
                    Hacer(c => ArchivoCircuitoDatos.EliminarSeccion(c, sec));
                }
            }
        }

        private void ListaCategorias_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ListaCategorias.SelectedItem is SeccionVfs sec)
            {
                PanelSCS.Visibility = Visibility.Collapsed; PanelPotencial.Visibility = Visibility.Collapsed; PanelProblemas.Visibility = Visibility.Collapsed; BtnGenerarPDF.Visibility = Visibility.Collapsed;
                if (sec.IdEspecial == 4 || sec.IdEspecial == 8 || sec.IdEspecial == 10 || sec.IdEspecial == 12 || sec.IdEspecial == 13 || sec.IdEspecial == 14) BtnGenerarPDF.Visibility = Visibility.Visible;
                if (sec.IdEspecial == 10) { PanelSCS.Visibility = Visibility.Visible; CargarTablaSCS(); }
                if (sec.IdEspecial == 12) { PanelPotencial.Visibility = Visibility.Visible; CargarTablaPotencial(); }
                if (sec.IdEspecial == 14) { PanelProblemas.Visibility = Visibility.Visible; CargarTablaProblemas(); }

                ConstruirArbolVirtual(sec, _expandirAlCargar);
                _expandirAlCargar = null;
            }
        }

        // =========================================================
        // MEMORIA VISUAL (Gestor de estado del árbol)
        // =========================================================
        private void GuardarEstadoArbol()
        {
            _nodosExpandidos.Clear();
            _nodoSeleccionadoId = null;

            if (ListaCategorias.SelectedItem is SeccionVfs sec)
            {
                if (_seccionActualId != sec.Id)
                {
                    _seccionActualId = sec.Id;
                    return; // Si cambiamos de sección, empezamos limpios
                }
            }
            RecorrerNodos(ArbolArchivos.Items);
        }

        private void RecorrerNodos(ItemCollection items)
        {
            foreach (TreeViewItem item in items)
            {
                if (item.Tag is InfoNodo info)
                {
                    string id = info.EsSeccionRaiz ? info.SeccionId : (info.EsCarpeta ? info.CarpetaVFS.Id : (info.EsArchivo ? info.ArchivoVFS.Id : null));
                    if (id != null)
                    {
                        if (item.IsExpanded) _nodosExpandidos.Add(id);
                        if (item.IsSelected) _nodoSeleccionadoId = id;
                    }
                }
                if (item.Items.Count > 0) RecorrerNodos(item.Items);
            }
        }

        // =========================================================
        // CONSTRUCCIÓN DEL ÁRBOL VIRTUAL
        // =========================================================
        private void ConstruirArbolVirtual(SeccionVfs sec, string forzarExpansionId = null)
        {
            GuardarEstadoArbol();

            if (forzarExpansionId != null) _nodosExpandidos.Add(forzarExpansionId);

            ArbolArchivos.Items.Clear();
            OcultarPreviews();

            var infoRaiz = new InfoNodo { EsSeccionRaiz = true, SeccionId = sec.Id, Nombre = sec.NombreLimpio };
            bool expandirRaiz = _nodosExpandidos.Count == 0 || _nodosExpandidos.Contains(sec.Id);

            var spRaiz = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
            spRaiz.Children.Add(new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Library24, FontSize = 18, Margin = new Thickness(0, 0, 8, 0), Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#EBCB8B")) });
            spRaiz.Children.Add(new TextBlock { Text = sec.NombreLimpio, VerticalAlignment = System.Windows.VerticalAlignment.Center });

            var nodoRaiz = new TreeViewItem
            {
                Header = spRaiz,
                Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#EBCB8B")),
                FontWeight = System.Windows.FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 5),
                Cursor = System.Windows.Input.Cursors.Hand,
                Tag = infoRaiz,
                IsExpanded = expandirRaiz
            };

            if (_nodoSeleccionadoId == sec.Id) nodoRaiz.IsSelected = true;

            spRaiz.MouseLeftButtonUp += (s, ev) => { nodoRaiz.IsExpanded = !nodoRaiz.IsExpanded; };

            nodoRaiz.ContextMenu = CrearMenuCarpeta(infoRaiz);

            PoblarNodoCarpeta(nodoRaiz, sec.Id, null);
            ArbolArchivos.Items.Add(nodoRaiz);
        }

        private void PoblarNodoCarpeta(TreeViewItem parentNode, string seccionId, string parentFolderId)
        {
            var subcarpetas = _contenido.Carpetas.Where(c => c.SeccionId == seccionId && c.ParentId == parentFolderId).OrderBy(c => c.Orden).ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var c in subcarpetas)
            {
                var infoCarpeta = new InfoNodo { EsCarpeta = true, CarpetaVFS = c, Nombre = c.Nombre };

                var spFolder = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent };
                spFolder.Children.Add(new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Folder24, FontSize = 16, Margin = new Thickness(0, 0, 8, 0), Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#8FBCBB")) });
                spFolder.Children.Add(new TextBlock { Text = c.Nombre, VerticalAlignment = System.Windows.VerticalAlignment.Center });

                // Cuántos archivos tiene dentro, para no tener que abrir una a una.
                int dentro = ArchivosDentro(c.Id);
                if (dentro > 0) spFolder.Children.Add(new TextBlock { Text = $"  {dentro}", Opacity = 0.6, VerticalAlignment = System.Windows.VerticalAlignment.Center });

                var nodoFolder = new TreeViewItem
                {
                    Header = spFolder,
                    Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#8FBCBB")),
                    Margin = new Thickness(0, 0, 0, 2),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Tag = infoCarpeta,
                    IsExpanded = _nodosExpandidos.Contains(c.Id)
                };

                if (_nodoSeleccionadoId == c.Id) nodoFolder.IsSelected = true;

                spFolder.MouseLeftButtonUp += (s, ev) => { nodoFolder.IsExpanded = !nodoFolder.IsExpanded; };

                nodoFolder.ContextMenu = CrearMenuCarpeta(infoCarpeta);

                PoblarNodoCarpeta(nodoFolder, seccionId, c.Id);
                parentNode.Items.Add(nodoFolder);
            }

            var archivos = _contenido.Archivos.Where(a => a.SeccionId == seccionId && a.CarpetaId == parentFolderId).OrderBy(a => a.NombreOriginal, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (var a in archivos)
            {
                var infoArchivo = new InfoNodo { EsArchivo = true, ArchivoVFS = a, Nombre = a.NombreOriginal };

                var spFile = new StackPanel { Orientation = Orientation.Horizontal };
                spFile.Children.Add(new Wpf.Ui.Controls.SymbolIcon { Symbol = Wpf.Ui.Controls.SymbolRegular.Document24, FontSize = 16, Margin = new Thickness(0, 0, 8, 0), Foreground = Brushes.WhiteSmoke });
                spFile.Children.Add(new TextBlock { Text = a.NombreOriginal, VerticalAlignment = System.Windows.VerticalAlignment.Center });

                var nodoArchivo = new TreeViewItem
                {
                    Header = spFile,
                    Foreground = Brushes.WhiteSmoke,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Margin = new Thickness(0, 0, 0, 2),
                    Tag = infoArchivo
                };

                if (_nodoSeleccionadoId == a.Id) nodoArchivo.IsSelected = true;

                var menuArch = new ContextMenu();
                var mnuAbrir = new MenuItem { Header = "📄 Abrir / Editar" }; mnuAbrir.Click += (s, ev) => AbrirArchivo(a);
                var mnuRen = new MenuItem { Header = "✏️ Renombrar archivo" }; mnuRen.Click += (s, ev) => RenombrarArchivo(a);
                var mnuDel = new MenuItem { Header = "🗑️ Eliminar archivo", Foreground = Brushes.Red }; mnuDel.Click += (s, ev) => EliminarArchivo(a);
                menuArch.Items.Add(mnuAbrir);
                // El S-303 de una visita se llama siempre como su congregación.
                if (!a.EsS303) menuArch.Items.Add(mnuRen);
                menuArch.Items.Add(mnuDel);
                nodoArchivo.ContextMenu = menuArch;

                nodoArchivo.MouseDoubleClick += (s, ev) => {
                    ev.Handled = true;
                    AbrirArchivo(a);
                };
                parentNode.Items.Add(nodoArchivo);
            }
        }

        private int ArchivosDentro(string carpetaId) =>
            _contenido.Archivos.Count(a => a.CarpetaId == carpetaId)
            + _contenido.Carpetas.Where(c => c.ParentId == carpetaId).Sum(c => ArchivosDentro(c.Id));

        // Con su programa; lo que se cambie allí se guarda solo.
        private static void AbrirArchivo(ArchivoVfs archivo)
        {
            try { DocumentosAbiertos.Abrir(archivo.DocumentoId, archivo.NombreArchivo); }
            catch (Exception error) { MessageBox.Show("No se ha podido abrir el archivo.\n\n" + error.Message, archivo.NombreOriginal, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private ContextMenu CrearMenuCarpeta(InfoNodo info)
        {
            var menu = new ContextMenu();
            var mnuSubir = new MenuItem { Header = "⬆️ Subir archivo aquí", Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#4CAF50")) };
            mnuSubir.Click += (s, e) => LanzarDialogoSubida(info);
            menu.Items.Add(mnuSubir);

            var mnuCrear = new MenuItem { Header = "➕ Crear subcarpeta" };
            mnuCrear.Click += (s, e) => CrearSubcarpeta(info);
            menu.Items.Add(mnuCrear);

            // Las congregaciones y las visitas salen del calendario: no se renombran ni se borran.
            if (info.EsCarpeta && !info.CarpetaVFS.Fija)
            {
                menu.Items.Add(new Separator());
                var mnuRen = new MenuItem { Header = "✏️ Renombrar carpeta" }; mnuRen.Click += (s, e) => RenombrarCarpeta(info.CarpetaVFS);
                var mnuDel = new MenuItem { Header = "🗑️ Eliminar carpeta y contenido", Foreground = Brushes.Red }; mnuDel.Click += (s, e) => EliminarCarpeta(info.CarpetaVFS);
                menu.Items.Add(mnuRen); menu.Items.Add(mnuDel);
            }
            return menu;
        }

        // =========================================================
        // ACCIONES CRUD VFS (Carpetas y Archivos)
        // =========================================================
        private void CrearSubcarpeta(InfoNodo padreInfo)
        {
            string secId = padreInfo.EsSeccionRaiz ? padreInfo.SeccionId : padreInfo.CarpetaVFS.SeccionId;
            string parentId = padreInfo.EsSeccionRaiz ? null : padreInfo.CarpetaVFS.Id;

            MostrarModal("Nombre de la nueva carpeta:", "", (nombre) => {
                Hacer(c => ArchivoCircuitoDatos.CrearCarpeta(c, secId, parentId, nombre), parentId ?? secId);
            });
        }

        private void RenombrarCarpeta(CarpetaVfs carpeta)
        {
            MostrarModal("Renombrar carpeta:", carpeta.Nombre, (nuevoNombre) => {
                Hacer(c => ArchivoCircuitoDatos.RenombrarCarpeta(c, carpeta, nuevoNombre));
            });
        }

        private void EliminarCarpeta(CarpetaVfs carpeta)
        {
            if (MessageBox.Show($"¿Eliminar '{carpeta.Nombre}' y todo su contenido?", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                Hacer(c => ArchivoCircuitoDatos.EliminarCarpeta(c, carpeta));
            }
        }

        private void RenombrarArchivo(ArchivoVfs archivo)
        {
            MostrarModal("Renombrar archivo (mantén la extensión):", archivo.NombreOriginal, (nuevoNombre) => {
                Hacer(c => ArchivoCircuitoDatos.RenombrarArchivo(c, archivo.DocumentoId, nuevoNombre));
            });
        }

        private void EliminarArchivo(ArchivoVfs archivo)
        {
            string aviso = archivo.EsS303 ? "\n\nEs el mismo de Visitas › S-303: se borrará también allí." : "";

            if (MessageBox.Show($"¿Eliminar archivo '{archivo.NombreOriginal}'?{aviso}", "Confirmar", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                DatabaseHelper.EliminarDocumento(archivo.DocumentoId);
                Recargar();
            }
        }

        // =========================================================
        // SUBIDA DE ARCHIVOS
        // =========================================================
        private void LanzarDialogoSubida(InfoNodo destinoInfo)
        {
            string secId = destinoInfo.EsSeccionRaiz ? destinoInfo.SeccionId : destinoInfo.CarpetaVFS.SeccionId;
            string carpId = destinoInfo.EsSeccionRaiz ? null : destinoInfo.CarpetaVFS.Id;

            OpenFileDialog ofd = new OpenFileDialog { Title = $"Subir a {destinoInfo.Nombre}", Multiselect = true };
            if (ofd.ShowDialog() == true)
            {
                Subir(carpId ?? secId, ofd.FileNames);
            }
        }

        private void Subir(string destino, IEnumerable<string> rutas)
        {
            var errores = new List<string>();

            foreach (string ruta in rutas)
            {
                string nombre = Path.GetFileName(ruta);

                try
                {
                    if (ArchivoCircuitoDatos.EsS303DeVisita(destino, nombre)
                        && EnBase(c => ArchivoCircuitoDatos.HayS303(c, destino))
                        && MessageBox.Show($"Esta visita ya tiene su S-303.\n\n¿Sustituirlo por «{nombre}»?", "S-303", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    {
                        continue;
                    }

                    EnBase(c => ArchivoCircuitoDatos.GuardarArchivo(c, destino, nombre, File.ReadAllBytes(ruta)));
                }
                catch (InvalidOperationException error) { errores.Add(error.Message); }
                catch (Exception error) { errores.Add($"«{nombre}»: {error.Message}"); }
            }

            Recargar(destino);

            if (errores.Count > 0)
            {
                MessageBox.Show("No se han podido guardar:\n\n" + string.Join("\n", errores), "Archivo del circuito", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnSubirArchivoGeneral_Click(object sender, RoutedEventArgs e)
        {
            if (ListaCategorias.SelectedItem is SeccionVfs sec)
            {
                var info = new InfoNodo { EsSeccionRaiz = true, SeccionId = sec.Id, Nombre = sec.NombreLimpio };
                LanzarDialogoSubida(info);
            }
        }
        private void BtnSubirEnCarpeta_Click(object sender, RoutedEventArgs e) { if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is InfoNodo info) LanzarDialogoSubida(info); }
        private void BtnCrearSubcarpeta_Click(object sender, RoutedEventArgs e) { if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is InfoNodo info) CrearSubcarpeta(info); }

        // =========================================================
        // PREVISUALIZADOR Y GESTIÓN DE EVENTOS DE INTERFAZ
        // =========================================================
        private void ArbolArchivos_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (ArbolArchivos.Items.Count == 0) return; // Evita parpadeos al vaciar la lista internamente

            OcultarPreviews();
            if (((TreeView)sender).SelectedItem is TreeViewItem item && item.Tag is InfoNodo info)
            {
                if (info.EsArchivo)
                {
                    string ruta = DatabaseHelper.ExtraerDocumentoDesdeBD(info.ArchivoVFS.DocumentoId, info.ArchivoVFS.NombreArchivo);
                    BtnAbrirOffice.Tag = info.ArchivoVFS;
                    if (ruta != null && File.Exists(ruta)) MostrarPreview(ruta, info.ArchivoVFS.NombreOriginal);
                }
                else
                {
                    IconoCarpetaPreview.Symbol = info.EsSeccionRaiz ? Wpf.Ui.Controls.SymbolRegular.Library24 : Wpf.Ui.Controls.SymbolRegular.FolderOpen24;
                    TxtNombreCarpetaPreview.Text = info.Nombre;
                    BtnSubirEnCarpeta.Tag = info;
                    BtnCrearSubcarpeta.Tag = info;
                    PreviewCarpeta.Visibility = Visibility.Visible;
                }
            }
            else PreviewDefault.Visibility = Visibility.Visible;
        }

        // Se ha cambiado en su programa el que se está viendo.
        private void DocumentoGuardado(int documentoId)
        {
            if (ArbolArchivos.SelectedItem is TreeViewItem { Tag: InfoNodo { EsArchivo: true } info } && info.ArchivoVFS.DocumentoId == documentoId && PreviewPdf.Visibility == Visibility.Visible)
            {
                try { PreviewPdf.Reload(); } catch (InvalidOperationException) { }
            }
        }

        private void OcultarPreviews()
        {
            PreviewDefault.Visibility = Visibility.Collapsed; PreviewCarpeta.Visibility = Visibility.Collapsed;
            PreviewImage.Visibility = Visibility.Collapsed; PreviewText.Visibility = Visibility.Collapsed;
            PreviewPdf.Visibility = Visibility.Collapsed; PreviewOfficeDirecto.Visibility = Visibility.Collapsed; PreviewNoSoportado.Visibility = Visibility.Collapsed;
            PreviewImage.Source = null; PreviewText.Text = string.Empty;
            try { PreviewPdf.Source = new Uri("about:blank"); } catch { }
        }

        private void MostrarPreview(string rutaFisica, string nombreOriginal)
        {
            try
            {
                string extension = Path.GetExtension(nombreOriginal).ToLower();
                if (extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".bmp" || extension == ".gif")
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit(); bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bitmap.UriSource = new Uri(rutaFisica); bitmap.EndInit();
                    PreviewImage.Source = bitmap; PreviewImage.Visibility = Visibility.Visible;
                }
                else if (extension == ".txt" || extension == ".csv" || extension == ".json" || extension == ".log" || extension == ".xml")
                {
                    string contenido = File.ReadAllText(rutaFisica);
                    if (contenido.Length > 10000) contenido = contenido.Substring(0, 10000) + "\n\n... [Contenido truncado] ...";
                    PreviewText.Text = contenido; PreviewText.Visibility = Visibility.Visible;
                }
                else if (extension == ".pdf") { PreviewPdf.Source = new Uri(rutaFisica); PreviewPdf.Visibility = Visibility.Visible; }
                else if (extension == ".doc" || extension == ".docx")
                {
                    IconoOffice.Symbol = Wpf.Ui.Controls.SymbolRegular.Document24; IconoOffice.Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#2B579A"));
                    TxtNombreOffice.Text = nombreOriginal; BtnAbrirOffice.Content = "Abrir en Word"; PreviewOfficeDirecto.Visibility = Visibility.Visible;
                }
                else if (extension == ".xls" || extension == ".xlsx")
                {
                    IconoOffice.Symbol = Wpf.Ui.Controls.SymbolRegular.DocumentData24; IconoOffice.Foreground = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString("#217346"));
                    TxtNombreOffice.Text = nombreOriginal; BtnAbrirOffice.Content = "Abrir en Excel"; PreviewOfficeDirecto.Visibility = Visibility.Visible;
                }
                else { TxtNombreArchivoPreview.Text = nombreOriginal; PreviewNoSoportado.Visibility = Visibility.Visible; }
            }
            catch { TxtNombreArchivoPreview.Text = nombreOriginal; PreviewNoSoportado.Visibility = Visibility.Visible; }
        }

        private void BtnAbrirOffice_Click(object sender, RoutedEventArgs e) { if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is ArchivoVfs archivo) AbrirArchivo(archivo); }

        // =========================================================
        // CARGA DE TABLAS Y DESPLEGABLES
        // =========================================================
        private void CargarDesplegables()
        {
            var congs = DatabaseHelper.ObtenerListaCongregaciones(); ListaCongregaciones = new ObservableCollection<string>(congs);
            var personas = DatabaseHelper.ObtenerPersonas(); var listaGente = new List<HermanoDropdown>();
            foreach (var p in personas) { string nom = p.Nombramiento?.ToLower() ?? ""; if (nom.Contains("anciano") || nom.Contains("siervo ministerial")) listaGente.Add(new HermanoDropdown { Id = p.Id, Nombre = p.Nombre, Congregacion = p.CongregacionNombre }); }
            ListaTodosAncianosSiervos = new ObservableCollection<HermanoDropdown>(listaGente.OrderBy(x => x.Nombre));
        }
        private void CargarTablaSCS()
        {
            DatosSCS.Clear(); foreach (var p in DatabaseHelper.ObtenerPersonas()) { string privs = p.Privilegios?.ToLower() ?? ""; string nom = p.Nombramiento?.ToLower() ?? ""; if (privs.Contains("scs") || privs.Contains("sustituto") || nom.Contains("scs") || nom.Contains("sustituto")) DatosSCS.Add(new HermanoSCS { Nombre = p.Nombre, Congregacion = p.CongregacionNombre, Telefono = p.Telefono, Email = !string.IsNullOrWhiteSpace(p.EmailJW) ? p.EmailJW : p.Email }); }
            TablaSCS.ItemsSource = DatosSCS;
        }
        private void CargarTablaPotencial()
        {
            DatosPotencial.Clear();

            foreach (FilaPotencial f in EnBase(ArchivoCircuitoDatos.LeerPotencial))
            {
                AnadirFila(DatosPotencial, new HermanoPotencial { Id = f.Id, PersonaId = f.PersonaId, Descripcion = f.Descripcion });
            }

            TablaPotencial.ItemsSource = DatosPotencial;
        }

        private void CargarTablaProblemas()
        {
            DatosProblemas.Clear();

            foreach (FilaProblema f in EnBase(ArchivoCircuitoDatos.LeerProblemas))
            {
                AnadirFila(DatosProblemas, new ProblemaPendiente { Id = f.Id, Congregacion = f.Congregacion, Descripcion = f.Descripcion });
            }

            TablaProblemas.ItemsSource = DatosProblemas;
        }

        private void AnadirFila<T>(ObservableCollection<T> tabla, T fila) where T : INotifyPropertyChanged
        {
            fila.PropertyChanged += (_, _) => ProgramarGuardado();
            tabla.Add(fila);
        }

        // Al dejar de escribir, no en cada letra (cada cambio viaja a los demás dispositivos).
        private readonly System.Windows.Threading.DispatcherTimer _guardarTablas = new() { Interval = TimeSpan.FromMilliseconds(800) };

        private void ProgramarGuardado() { _guardarTablas.Stop(); _guardarTablas.Start(); }

        private void GuardarTablas()
        {
            _guardarTablas.Stop();

            EnBase(c =>
            {
                foreach (HermanoPotencial h in DatosPotencial) ArchivoCircuitoDatos.GuardarPotencial(c, new FilaPotencial(h.Id, h.PersonaId, h.Descripcion ?? ""));
                foreach (ProblemaPendiente p in DatosProblemas) ArchivoCircuitoDatos.GuardarProblema(c, new FilaProblema(p.Id, p.Congregacion ?? "", p.Descripcion ?? ""));
                return true;
            });
        }

        private void BtnAñadirPotencial_Click(object sender, RoutedEventArgs e) { AnadirFila(DatosPotencial, new HermanoPotencial()); GuardarTablas(); }
        private void BtnEliminarPotencial_Click(object sender, RoutedEventArgs e) { if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is HermanoPotencial h) { DatosPotencial.Remove(h); EnBase(c => { ArchivoCircuitoDatos.EliminarPotencial(c, h.Id); return true; }); } }
        private void CmbPotencial_SelectionChanged(object sender, SelectionChangedEventArgs e) { ProgramarGuardado(); }
        private void BtnAñadirProblema_Click(object sender, RoutedEventArgs e) { AnadirFila(DatosProblemas, new ProblemaPendiente()); GuardarTablas(); }
        private void BtnEliminarProblema_Click(object sender, RoutedEventArgs e) { if (sender is Wpf.Ui.Controls.Button btn && btn.Tag is ProblemaPendiente p) { DatosProblemas.Remove(p); EnBase(c => { ArchivoCircuitoDatos.EliminarProblema(c, p.Id); return true; }); } }
        private void CmbProblema_SelectionChanged(object sender, SelectionChangedEventArgs e) { ProgramarGuardado(); }

        // =========================================================
        // GENERACIÓN DE PDFs 
        // =========================================================
        private PdfFont GetFont(bool bold = false) { try { return PdfFontFactory.CreateFont(bold ? StandardFonts.HELVETICA_BOLD : StandardFonts.HELVETICA); } catch { return null; } }
        private void BtnGenerarPDF_Click(object sender, RoutedEventArgs e)
        {
            if (ListaCategorias.SelectedItem is SeccionVfs sec)
            {
                string nombreOriginal = $"Reporte_{sec.NombreLimpio}_{DateTime.Now.ToString("dd-MM-yyyy")}.pdf";
                using var memoria = new MemoryStream();

                try
                {
                    using (PdfWriter writer = new PdfWriter(memoria))
                    using (PdfDocument pdf = new PdfDocument(writer))
                    using (Document doc = new Document(pdf))
                    {
                        doc.SetMargins(20, 20, 20, 20); doc.Add(new Paragraph(sec.NombreLimpio).SetFont(GetFont(true)).SetFontSize(16).SetTextAlignment(TextAlignment.CENTER).SetMarginBottom(20));
                        switch (sec.IdEspecial) { case 4: GenerarPDF_Oradores(doc); break; case 8: GenerarPDF_Organizacion(doc); break; case 10: GenerarPDF_SCS(doc); break; case 12: GenerarPDF_Potencial(doc); break; case 13: GenerarPDF_Historico(doc); break; case 14: GenerarPDF_Problemas(doc); break; }
                    }
                    int id = EnBase(c => ArchivoCircuitoDatos.GuardarArchivo(c, sec.Id, nombreOriginal, memoria.ToArray()));
                    Recargar(sec.Id); DocumentosAbiertos.Abrir(id, nombreOriginal);
                }
                catch (Exception ex) { MessageBox.Show($"Error generando el PDF:\n{ex.Message}", "Error PDF", MessageBoxButton.OK, MessageBoxImage.Error); }
            }
        }
        private void GenerarPDF_Oradores(Document doc) { doc.Add(new Paragraph("Listado global de oradores.").SetFont(GetFont()).SetFontSize(10).SetMarginBottom(10)); Table t = new Table(new float[] { 3, 2, 1 }).UseAllAvailableWidth(); t.AddHeaderCell(new Cell().Add(new Paragraph("NOMBRE").SetFont(GetFont(true)))); t.AddHeaderCell(new Cell().Add(new Paragraph("CONGREGACIÓN").SetFont(GetFont(true)))); t.AddHeaderCell(new Cell().Add(new Paragraph("TELÉFONO").SetFont(GetFont(true)))); foreach (var p in DatabaseHelper.ObtenerPersonas().OrderBy(x => x.Nombre)) { string n = p.Nombramiento?.ToLower() ?? ""; if (n.Contains("anciano") || n.Contains("precursor")) { t.AddCell(new Cell().Add(new Paragraph(p.Nombre ?? "").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(p.CongregacionNombre ?? "").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(p.Telefono ?? "").SetFont(GetFont()).SetFontSize(9))); } } doc.Add(t); }
        private void GenerarPDF_Organizacion(Document doc) { doc.Add(new Paragraph("Ve a la pestaña Asambleas para el organigrama.").SetFont(GetFont(true)).SetFontSize(12).SetTextAlignment(TextAlignment.CENTER)); }
        private void GenerarPDF_SCS(Document doc) { if (DatosSCS.Count == 0) { doc.Add(new Paragraph("No hay SCS.")); return; } Table t = new Table(new float[] { 2, 2, 1, 2 }).UseAllAvailableWidth(); t.AddHeaderCell(new Cell().Add(new Paragraph("HERMANO").SetFont(GetFont(true)).SetFontSize(10))); t.AddHeaderCell(new Cell().Add(new Paragraph("CONGREGACIÓN").SetFont(GetFont(true)).SetFontSize(10))); t.AddHeaderCell(new Cell().Add(new Paragraph("TELÉFONO").SetFont(GetFont(true)).SetFontSize(10))); t.AddHeaderCell(new Cell().Add(new Paragraph("EMAIL").SetFont(GetFont(true)).SetFontSize(10))); foreach (var p in DatosSCS) { t.AddCell(new Cell().Add(new Paragraph(p.Nombre ?? "").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(p.Congregacion ?? "").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(p.Telefono ?? "").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(p.Email ?? "").SetFont(GetFont()).SetFontSize(9))); } doc.Add(t); }
        private void GenerarPDF_Potencial(Document doc) { if (DatosPotencial.Count == 0) { doc.Add(new Paragraph("No hay datos.")); return; } Table t = new Table(new float[] { 2, 4 }).UseAllAvailableWidth(); t.AddHeaderCell(new Cell().Add(new Paragraph("HERMANO").SetFont(GetFont(true)))); t.AddHeaderCell(new Cell().Add(new Paragraph("DESCRIPCIÓN").SetFont(GetFont(true)))); foreach (var d in DatosPotencial) { string nombre = ListaTodosAncianosSiervos.FirstOrDefault(x => x.Id == d.PersonaId)?.NombreMuestra ?? "Desconocido"; t.AddCell(new Cell().Add(new Paragraph(nombre).SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph(d.Descripcion ?? "").SetFont(GetFont()).SetFontSize(9))); } doc.Add(t); }
        private void GenerarPDF_Historico(Document doc) { doc.Add(new Paragraph("Histórico de visitas.").SetFont(GetFont()).SetFontSize(10).SetMarginBottom(10)); Table t = new Table(new float[] { 2, 1, 1 }).UseAllAvailableWidth(); t.AddHeaderCell(new Cell().Add(new Paragraph("CONGREGACIÓN").SetFont(GetFont(true)))); t.AddHeaderCell(new Cell().Add(new Paragraph("ÚLTIMA VISITA").SetFont(GetFont(true)))); t.AddHeaderCell(new Cell().Add(new Paragraph("PRÓXIMA VISITA").SetFont(GetFont(true)))); foreach (var c in DatabaseHelper.ObtenerListaCongregaciones().OrderBy(x => x)) { t.AddCell(new Cell().Add(new Paragraph(c).SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph("-").SetFont(GetFont()).SetFontSize(9))); t.AddCell(new Cell().Add(new Paragraph("-").SetFont(GetFont()).SetFontSize(9))); } doc.Add(t); }
        private void GenerarPDF_Problemas(Document doc) { if (DatosProblemas.Count == 0) { doc.Add(new Paragraph("No hay problemas.")); return; } foreach (var p in DatosProblemas) { doc.Add(new Paragraph("Congregación: " + p.Congregacion).SetFont(GetFont(true)).SetFontSize(12)); doc.Add(new Paragraph(p.Descripcion ?? "Sin descripción.").SetFont(GetFont()).SetFontSize(10).SetMarginBottom(15)); doc.Add(new Paragraph(new string('-', 50)).SetFontColor(ColorConstants.GRAY).SetMarginBottom(15)); } }
    }

    // =========================================================
    // CLASES DE DATOS VFS Y TABLAS
    // =========================================================
    public class InfoNodo { public bool EsSeccionRaiz { get; set; } public bool EsCarpeta { get; set; } public bool EsArchivo { get; set; } public string Nombre { get; set; } public string SeccionId { get; set; } public CarpetaVfs CarpetaVFS { get; set; } public ArchivoVfs ArchivoVFS { get; set; } }
    public class HermanoSCS { public string Nombre { get; set; } public string Congregacion { get; set; } public string Telefono { get; set; } public string Email { get; set; } }
    public class HermanoDropdown { public int Id { get; set; } public string Nombre { get; set; } public string Congregacion { get; set; } public string NombreMuestra => $"{Nombre} ({Congregacion})"; }
    public class HermanoPotencial : INotifyPropertyChanged { public string Id { get; set; } = Guid.NewGuid().ToString(); private int _personaId; public int PersonaId { get => _personaId; set { _personaId = value; OnPropertyChanged("PersonaId"); } } private string _descripcion; public string Descripcion { get => _descripcion; set { _descripcion = value; OnPropertyChanged("Descripcion"); } } public event PropertyChangedEventHandler PropertyChanged; protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }
    public class ProblemaPendiente : INotifyPropertyChanged { public string Id { get; set; } = Guid.NewGuid().ToString(); private string _congregacion; public string Congregacion { get => _congregacion; set { _congregacion = value; OnPropertyChanged("Congregacion"); } } private string _descripcion; public string Descripcion { get => _descripcion; set { _descripcion = value; OnPropertyChanged("Descripcion"); } } public event PropertyChangedEventHandler PropertyChanged; protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name)); }
}