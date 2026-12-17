using System;
using System.Collections.Generic;
using System.Windows;
using System.Text.Json;
using Microsoft.Win32;

namespace SCCosmos
{
    public partial class ImportarArchivosActividad : Wpf.Ui.Controls.FluentWindow
    {
        private string _congreCodigo;
        private string _congreNombre;
        private bool _yaImportado;
        private string _rutaS21;
        private string _rutaTerritorios;
        private string _rutaJsonConvertido;
        private List<string> _rutasContactos = new();
        private List<string> _rutasS88 = new();
        private List<string> _rutasCuentas = new();
        private readonly string _mesReferencia;

        public ImportarArchivosActividad(string congreCodigo, string congreNombre, bool yaImportado, string mesReferencia = null)
        {
            InitializeComponent();
            _congreCodigo = congreCodigo;
            _congreNombre = congreNombre;
            _yaImportado = yaImportado;
            _mesReferencia = string.IsNullOrWhiteSpace(mesReferencia)
                ? DateTime.Now.ToString("yyyy-MM")
                : mesReferencia;
            TxtSubtitulo.Text = $"{congreNombre.ToUpper()}";

            if (_yaImportado)
            {
                PanelAviso.Visibility = Visibility.Visible;
            }

            BuscarContactosSubidos();
            BuscarS88Subida();
            BuscarCuentasSubidas();
        }

        // Las S-30 y S-26 que subieron los ancianos para esta visita, si las hay (un archivo puede
        // traer las dos y varios meses).
        private void BuscarCuentasSubidas()
        {
            try
            {
                string carpeta = System.IO.Path.Combine(
                    ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesReferencia),
                    SCCosmos.Sincro.ArchivosProgramaWeb.Carpeta("cuentas") ?? "Cuentas de la congregación");

                if (!System.IO.Directory.Exists(carpeta))
                {
                    return;
                }

                var archivos = new System.IO.DirectoryInfo(carpeta).GetFiles()
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToList();
                var pdfs = archivos
                    .Where(f => f.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.FullName)
                    .ToList();

                if (pdfs.Count > 0)
                {
                    ElegirCuentas(pdfs, true);
                }
                else if (archivos.Count > 0)
                {
                    TxtCuentas.Text = $"Los ancianos subieron «{archivos[0].Name}», que no se puede leer: la S-30 y la S-26 tienen que estar en PDF.";
                }
            }
            catch (Exception)
            {
                // Sin la carpeta de los ancianos se eligen a mano.
            }
        }

        private void BtnCuentas_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = CuentasWindow.FiltroArchivos,
                Title = "Seleccionar las S-30 y S-26 (una o varias)",
                Multiselect = true
            };

            if (ofd.ShowDialog() == true)
            {
                ElegirCuentas(ofd.FileNames, false);
            }
        }

        // Se leen ya, para decir cuántos meses traen (o por qué no se pueden leer): se quedan los
        // archivos con cuentas.
        private void ElegirCuentas(IReadOnlyList<string> rutas, bool deLosAncianos)
        {
            var validas = new List<string>();
            var conS30 = new HashSet<string>(StringComparer.Ordinal);
            var conS26 = new HashSet<string>(StringComparer.Ordinal);
            var sinCuentas = new List<string>();
            string motivo = "";

            foreach (string ruta in rutas)
            {
                string nombre = System.IO.Path.GetFileName(ruta);

                try
                {
                    var lectura = SCCosmos.Sincro.ConvertidorCuentas.Leer(ruta);

                    if (lectura.Aviso is not null)
                    {
                        sinCuentas.Add(nombre);
                        motivo = lectura.Aviso;
                        continue;
                    }

                    validas.Add(ruta);
                    conS30.UnionWith(lectura.Informes.Select(i => i.Mes));
                    conS26.UnionWith(lectura.Conciliaciones.Select(c => c.Mes));
                }
                catch (Exception ex)
                {
                    sinCuentas.Add(nombre);
                    motivo = ex.Message;
                }
            }

            _rutasCuentas = validas;

            if (validas.Count == 0)
            {
                TxtCuentas.Text = sinCuentas.Count == 1
                    ? $"{sinCuentas[0]}: {motivo}"
                    : $"Ninguno trae cuentas ({string.Join(", ", sinCuentas)}): tienen que ser la S-30 o la S-26 en PDF con su texto.";
                TxtCuentas.Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorTertiaryBrush");
                TxtCuentas.FontStyle = FontStyles.Italic;
                return;
            }

            int meses = conS30.Union(conS26).Count();
            string Meses(int n) => n == 1 ? "1 mes" : $"{n} meses";

            TxtCuentas.Text = (validas.Count == 1 ? System.IO.Path.GetFileName(validas[0]) : $"{validas.Count} archivos")
                + (deLosAncianos ? (validas.Count == 1 ? " (lo subieron los ancianos)" : " (los subieron los ancianos)") : "")
                + $" · {Meses(meses)}: S-30 de {Meses(conS30.Count)} y S-26 de {Meses(conS26.Count)}"
                + (sinCuentas.Count > 0 ? $" · sin cuentas: {string.Join(", ", sinCuentas)}" : "");
            TxtCuentas.Foreground = System.Windows.Media.Brushes.LightGreen;
            TxtCuentas.FontStyle = FontStyles.Normal;
        }

        // El último paso: las cuentas (qué meses cambian).
        private bool AbrirCuentas(string? paso)
        {
            var ventana = new CuentasWindow(_congreCodigo, _congreNombre, _rutasCuentas, paso)
            {
                Owner = Window.GetWindow(this)
            };

            return ventana.ShowDialog() == true;
        }

        // Las listas de contactos que subieron los ancianos para esta visita, si las hay: todas las que
        // se puedan leer (en la revisión, quien sale en varias queda una vez y manda la más reciente).
        private void BuscarContactosSubidos()
        {
            try
            {
                string carpeta = System.IO.Path.Combine(
                    ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesReferencia),
                    SCCosmos.Sincro.ArchivosProgramaWeb.Carpeta("contactos") ?? "Datos de contacto");

                if (!System.IO.Directory.Exists(carpeta))
                {
                    return;
                }

                var archivos = new System.IO.DirectoryInfo(carpeta).GetFiles()
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToList();
                bool Legible(System.IO.FileInfo f) => SCCosmos.Sincro.ConvertidorContactos.Extensiones.Contains(f.Extension.ToLowerInvariant());

                if (archivos.Any(Legible))
                {
                    ElegirContactos(archivos.Where(Legible).Select(f => f.FullName).ToList(), true,
                        archivos.Where(f => !Legible(f)).Select(f => f.Name).ToList());
                }
                else if (archivos.Count > 0)
                {
                    TxtContactos.Text = $"Los ancianos subieron «{archivos[0].Name}», que todavía no se puede leer: solo Excel, Word, PDF con texto o CSV.";
                }
            }
            catch (Exception)
            {
                // Sin la carpeta de los ancianos se eligen a mano.
            }
        }

        private void BtnContactos_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = ContactosWindow.FiltroArchivos,
                Title = "Seleccionar la lista de contactos (una o varias)",
                Multiselect = true
            };

            if (ofd.ShowDialog() == true)
            {
                ElegirContactos(ofd.FileNames, false);
            }
        }

        // Se leen ya, para decir cuántas personas traen (o por qué no se pueden leer): se quedan las
        // que se pueden leer. ilegibles: los que ya se sabe que no (fotos…), para decirlo.
        private void ElegirContactos(IReadOnlyList<string> rutas, bool deLosAncianos, IReadOnlyList<string> ilegibles = null)
        {
            var validas = new List<string>();
            var contactos = new List<SCCosmos.Sincro.ConvertidorContactos.Contacto>();
            var sinLeer = new List<string>(ilegibles ?? Array.Empty<string>());
            string motivo = "";

            foreach (string ruta in rutas)
            {
                try
                {
                    contactos.AddRange(SCCosmos.Sincro.ConvertidorContactos.Leer(ruta)
                        .Select(t => SCCosmos.Sincro.ConvertidorContactos.Analizar(t))
                        .SelectMany(SCCosmos.Sincro.ConvertidorContactos.Contactos));
                    validas.Add(ruta);
                }
                catch (Exception ex)
                {
                    sinLeer.Add(System.IO.Path.GetFileName(ruta));
                    motivo = ex.Message;
                }
            }

            _rutasContactos = validas;

            if (validas.Count == 0)
            {
                TxtContactos.Text = sinLeer.Count == 1
                    ? $"{sinLeer[0]}: {motivo}"
                    : $"Ninguna se puede leer ({string.Join(", ", sinLeer)}): {motivo}";
                TxtContactos.Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorTertiaryBrush");
                TxtContactos.FontStyle = FontStyles.Italic;
                return;
            }

            int personas = SCCosmos.Sincro.ConvertidorContactos.SinRepetir(contactos).Count;

            TxtContactos.Text = (validas.Count == 1 ? System.IO.Path.GetFileName(validas[0]) : $"{validas.Count} archivos: {string.Join(", ", validas.Select(System.IO.Path.GetFileName))}")
                + (deLosAncianos ? (validas.Count == 1 ? " (la subieron los ancianos)" : " (las subieron los ancianos)") : "")
                + (personas == 0
                    ? " · no se ve ninguna persona con datos: en el paso siguiente elige qué es cada columna."
                    : $" · {personas} {(personas == 1 ? "persona" : "personas")} con datos")
                + (sinLeer.Count > 0 ? $" · no se puede leer: {string.Join(", ", sinLeer)}" : "");
            TxtContactos.Foreground = System.Windows.Media.Brushes.LightGreen;
            TxtContactos.FontStyle = FontStyles.Normal;
        }
        // Paso 2: los datos de contacto, con las personas ya al día.
        private bool AbrirContactos(bool trasPersonas)
        {
            var ventana = new ContactosWindow(_congreCodigo, _congreNombre, _rutasContactos, trasPersonas)
            {
                Owner = Window.GetWindow(this)
            };

            return ventana.ShowDialog() == true;
        }

        // Las S-88 que subieron los ancianos para esta visita, si las hay: todas las que traen
        // asistencia (en la revisión, si dos traen el mismo mes, gana la más reciente).
        private void BuscarS88Subida()
        {
            try
            {
                string carpeta = System.IO.Path.Combine(
                    ProgramaWebPc.CarpetaArchivos(_congreCodigo, _mesReferencia),
                    SCCosmos.Sincro.ArchivosProgramaWeb.Carpeta("s88") ?? "S-88");

                if (!System.IO.Directory.Exists(carpeta))
                {
                    return;
                }

                var archivos = new System.IO.DirectoryInfo(carpeta).GetFiles()
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToList();
                var pdfs = archivos
                    .Where(f => f.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    .Select(f => f.FullName)
                    .ToList();

                if (pdfs.Count > 0)
                {
                    ElegirS88(pdfs, true);
                }
                else if (archivos.Count > 0)
                {
                    TxtS88.Text = $"Los ancianos subieron «{archivos[0].Name}», que no se puede leer: la S-88 tiene que estar en PDF.";
                }
            }
            catch (Exception)
            {
                // Sin la carpeta de los ancianos se elige a mano.
            }
        }

        private void BtnS88_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog
            {
                Filter = AsistenciaWindow.FiltroArchivos,
                Title = "Seleccionar la S-88 (una o varias)",
                Multiselect = true
            };

            if (ofd.ShowDialog() == true)
            {
                ElegirS88(ofd.FileNames, false);
            }
        }

        // Se leen ya, para decir cuántos meses traen (o por qué no se pueden leer): se quedan las
        // que traen asistencia.
        private void ElegirS88(IReadOnlyList<string> rutas, bool deLosAncianos)
        {
            var validas = new List<string>();
            var meses = new HashSet<string>(StringComparer.Ordinal);
            var sinAsistencia = new List<string>();
            string motivo = "";

            foreach (string ruta in rutas)
            {
                string nombre = System.IO.Path.GetFileName(ruta);

                try
                {
                    var datos = SCCosmos.Sincro.ConvertidorS88.Leer(ruta);

                    if (datos.Count == 0)
                    {
                        sinAsistencia.Add(nombre);
                        motivo = "no se encuentra la asistencia: tiene que ser la S-88, el formulario relleno o impreso a PDF.";
                        continue;
                    }

                    validas.Add(ruta);
                    meses.UnionWith(datos.Select(d => d.Mes));
                }
                catch (Exception ex)
                {
                    sinAsistencia.Add(nombre);
                    motivo = ex.Message;
                }
            }

            _rutasS88 = validas;

            if (validas.Count == 0)
            {
                TxtS88.Text = sinAsistencia.Count == 1
                    ? $"{sinAsistencia[0]}: {motivo}"
                    : $"Ninguna trae asistencia ({string.Join(", ", sinAsistencia)}): tiene que ser la S-88, el formulario relleno o impreso a PDF.";
                TxtS88.Foreground = (System.Windows.Media.Brush)FindResource("TextFillColorTertiaryBrush");
                TxtS88.FontStyle = FontStyles.Italic;
                return;
            }

            TxtS88.Text = (validas.Count == 1 ? System.IO.Path.GetFileName(validas[0]) : $"{validas.Count} archivos")
                + (deLosAncianos ? (validas.Count == 1 ? " (la subieron los ancianos)" : " (las subieron los ancianos)") : "")
                + $" · {meses.Count} {(meses.Count == 1 ? "mes" : "meses")} con asistencia"
                + (sinAsistencia.Count > 0 ? $" · sin asistencia: {string.Join(", ", sinAsistencia)}" : "");
            TxtS88.Foreground = System.Windows.Media.Brushes.LightGreen;
            TxtS88.FontStyle = FontStyles.Normal;
        }

        // El último paso: la asistencia de las S-88 (qué meses cambian).
        private bool AbrirAsistencia(string? paso)
        {
            var ventana = new AsistenciaWindow(_congreCodigo, _congreNombre, _rutasS88, paso)
            {
                Owner = Window.GetWindow(this)
            };

            return ventana.ShowDialog() == true;
        }

        private void BtnS21_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog { Filter = "Archivos JSON (*.json)|*.json", Title = "Seleccionar S-21" };
            if (ofd.ShowDialog() == true)
            {
                _rutaS21 = ofd.FileName;
                TxtS21.Text = System.IO.Path.GetFileName(_rutaS21);
                TxtS21.Foreground = System.Windows.Media.Brushes.LightGreen;
                TxtS21.FontStyle = FontStyles.Normal;
            }
        }

        private void BtnTerritorios_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog { Filter = "Archivos JSON (*.json)|*.json", Title = "Seleccionar Territorios" };
            if (ofd.ShowDialog() == true)
            {
                _rutaTerritorios = ofd.FileName;
                TxtTerritorios.Text = System.IO.Path.GetFileName(_rutaTerritorios);
                TxtTerritorios.Foreground = System.Windows.Media.Brushes.LightBlue;
                TxtTerritorios.FontStyle = FontStyles.Normal;
            }
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }

        private async void BtnConvertirPdf_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new OpenFolderDialog
            {
                Title = "Carpeta con las tarjetas S-21 (PDF)"
            };

            if (dialogo.ShowDialog(this) != true)
            {
                return;
            }

            string carpeta = dialogo.FolderName;

            TxtPdfS21.Text = "Convirtiendo tarjetas…";
            TxtPdfS21.Foreground = System.Windows.Media.Brushes.LightYellow;
            BtnVerJsonS21.Visibility = Visibility.Collapsed;

            int anio = SCCosmos.Sincro.ConvertidorS21.AnioCicloActual(
                DateTime.Parse(_mesReferencia + "-01"));

            SCCosmos.Sincro.ResultadoConversionS21 resultado = null;
            string rutaJson = null;
            string error = null;

            await System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    resultado = SCCosmos.Sincro.ConvertidorS21
                        .ConvertirCarpeta(carpeta, anio);

                    rutaJson = SCCosmos.Sincro.ConvertidorS21
                        .GuardarJson(resultado.Tarjetas, carpeta);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            });

            if (error != null)
            {
                TxtPdfS21.Text = "No se pudo convertir: " + error;
                TxtPdfS21.Foreground = System.Windows.Media.Brushes.Salmon;
                return;
            }

            if (resultado == null || resultado.Tarjetas.Count == 0)
            {
                TxtPdfS21.Text = "No se encontraron tarjetas S-21 en esa carpeta.";
                TxtPdfS21.Foreground = System.Windows.Media.Brushes.Salmon;
                return;
            }

            _rutaJsonConvertido = rutaJson;
            _rutaS21 = rutaJson;

            TxtS21.Text = System.IO.Path.GetFileName(rutaJson)
                + " (" + resultado.Tarjetas.Count
                + " tarjetas, generado desde PDF)";
            TxtS21.Foreground = System.Windows.Media.Brushes.LightGreen;
            TxtS21.FontStyle = FontStyles.Normal;

            TxtPdfS21.Text = resultado.Tarjetas.Count + " tarjetas de "
                + resultado.ArchivosPdf + " PDFs ("
                + resultado.Repetidas + " repetidas): "
                + SCCosmos.Sincro.ConvertidorS21.PersonasYAnios(resultado.Tarjetas)
                + ". Puedes ver el JSON generado.";
            TxtPdfS21.Foreground = System.Windows.Media.Brushes.LightGreen;

            // Casi todas las personas llevan marcado el sexo en alguna tarjeta: si
            // falta en muchas, lo normal es que no se hayan podido leer las casillas
            // (nombramiento y precursor tampoco).
            var personas = resultado.Tarjetas
                .GroupBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase)
                .ToList();

            int sinCasillas = personas.Count(p => p.All(t => string.IsNullOrWhiteSpace(t.Sexo)));

            if (sinCasillas * 3 > personas.Count)
            {
                TxtPdfS21.Text += " Atención: en " + sinCasillas + " de " + personas.Count
                    + " personas no se han leído las casillas (sexo, nombramiento, precursor). Revísalas antes de importar.";
                TxtPdfS21.Foreground = System.Windows.Media.Brushes.Orange;
            }
            BtnVerJsonS21.Visibility = Visibility.Visible;
        }

        private void BtnVerJsonS21_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_rutaJsonConvertido)
                && System.IO.File.Exists(_rutaJsonConvertido))
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(_rutaJsonConvertido)
                    {
                        UseShellExecute = true
                    });
            }
        }


        // =========================================================
        // S-13 · TERRITORIOS DESDE PDF, EXCEL O WORD
        // =========================================================

        private string _rutaJsonTerritorios;

        private async void BtnConvertirS13_Click(object sender, RoutedEventArgs e)
        {
            var dialogo = new OpenFolderDialog
            {
                Title = "Carpeta con el registro de territorios (PDF, Excel o Word)"
            };

            if (dialogo.ShowDialog(this) != true)
            {
                return;
            }

            string carpeta = dialogo.FolderName;

            TxtPdfS13.Text = "Leyendo territorios…";
            TxtPdfS13.Foreground = System.Windows.Media.Brushes.LightYellow;
            BtnVerJsonS13.Visibility = Visibility.Collapsed;

            SCCosmos.Sincro.ResultadoConversionS13 resultado = null;
            string rutaJson = null;
            string error = null;

            await System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    resultado = SCCosmos.Sincro.ConvertidorS13
                        .ConvertirCarpeta(carpeta);

                    if (resultado.Territorios.Count > 0)
                    {
                        rutaJson = SCCosmos.Sincro.ConvertidorS13
                            .GuardarJson(resultado.Territorios, carpeta);
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            });

            if (error != null)
            {
                TxtPdfS13.Text = "No se pudo convertir: " + error;
                TxtPdfS13.Foreground = System.Windows.Media.Brushes.Salmon;
                return;
            }

            if (resultado == null || resultado.Territorios.Count == 0)
            {
                TxtPdfS13.Text = "No se reconocieron territorios en esa carpeta.";
                TxtPdfS13.Foreground = System.Windows.Media.Brushes.Salmon;
                return;
            }

            _rutaJsonTerritorios = rutaJson;
            _rutaTerritorios = rutaJson;

            int territorios = resultado.Territorios.Select(t => t.Nombre).Distinct(StringComparer.OrdinalIgnoreCase).Count();

            TxtTerritorios.Text = System.IO.Path.GetFileName(rutaJson)
                + " (" + territorios
                + " territorios, generado)";
            TxtTerritorios.Foreground = System.Windows.Media.Brushes.LightBlue;
            TxtTerritorios.FontStyle = FontStyles.Normal;

            string detalle = territorios + " territorios de "
                + resultado.Archivos.Count + " archivo(s)"
                + (resultado.Territorios.Count > territorios ? $", con {resultado.Territorios.Count} registros." : ".");

            if (resultado.Omitidos.Count > 0)
            {
                detalle += " No se pudieron leer: "
                    + string.Join(", ", resultado.Omitidos
                        .Take(3)
                        .Select(o => o.Archivo));
            }

            TxtPdfS13.Text = detalle;
            TxtPdfS13.Foreground = System.Windows.Media.Brushes.LightGreen;
            BtnVerJsonS13.Visibility = Visibility.Visible;
        }


        private void BtnVerJsonS13_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_rutaJsonTerritorios)
                && System.IO.File.Exists(_rutaJsonTerritorios))
            {
                System.Diagnostics.Process.Start(
                    new System.Diagnostics.ProcessStartInfo(_rutaJsonTerritorios)
                    {
                        UseShellExecute = true
                    });
            }
        }

        // Las personas del S-21 y sus territorios. Si ya se ha importado una visita posterior, se guardan solo como
        // los de esta, sin nada que revisar: las fichas de ahora no cambian.
        private bool ImportarPersonas(List<PersonaJson> personas, List<TerritorioJSON> territorios)
        {
            if (!DatabaseHelper.HayVisitaPosterior(_congreCodigo, _mesReferencia))
            {
                return new SyncJsonWindow(_congreCodigo, personas, territorios, _mesReferencia) { Owner = Window.GetWindow(this) }.ShowDialog() == true;
            }

            if (MessageBox.Show(SCCosmos.Sincro.ImportadorVisitaPasada.Pregunta(_congreNombre, _mesReferencia), "Visita anterior", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                return false;
            }

            var resultado = DatabaseHelper.ImportarVisitaPasada(_congreCodigo, _mesReferencia, personas);

            if (territorios != null)
            {
                DatabaseHelper.GuardarTerritoriosImportados(_congreCodigo, territorios, _mesReferencia);
            }

            MessageBox.Show(SCCosmos.Sincro.ImportadorVisitaPasada.Resumen(resultado, _mesReferencia), "Visita anterior", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }

        private void BtnProcesar_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_rutaS21))
            {
                // Solo los datos de contacto, la S-88 o las cuentas: no es una importación de
                // actividad (la semana no se marca como importada).
                if (_rutasContactos.Count > 0 || _rutasS88.Count > 0 || _rutasCuentas.Count > 0)
                {
                    bool guardado = _rutasContactos.Count > 0 && AbrirContactos(false);

                    if (_rutasS88.Count > 0)
                    {
                        guardado = AbrirAsistencia(null) || guardado;
                    }

                    if (_rutasCuentas.Count > 0)
                    {
                        guardado = AbrirCuentas(null) || guardado;
                    }

                    if (guardado)
                    {
                        this.DialogResult = false;
                        this.Close();
                    }

                    return;
                }

                MessageBox.Show("Debes seleccionar al menos el archivo S-21 (o solo la lista de contactos, la S-88 o las cuentas) para continuar.", "Archivo faltante", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                string contenidoS21 = System.IO.File.ReadAllText(_rutaS21).Trim();
                if (!contenidoS21.StartsWith("[")) contenidoS21 = "[" + contenidoS21 + "]";

                var opcionesConfig = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var listaPersonas = JsonSerializer.Deserialize<List<PersonaJson>>(contenidoS21, opcionesConfig);

                List<TerritorioJSON> listaTerritorios = null;

                if (!string.IsNullOrEmpty(_rutaTerritorios))
                {
                    string contenidoS13 = System.IO.File.ReadAllText(_rutaTerritorios).Trim();
                    if (!contenidoS13.StartsWith("[")) contenidoS13 = "[" + contenidoS13 + "]";
                    listaTerritorios = JsonSerializer.Deserialize<List<TerritorioJSON>>(contenidoS13, opcionesConfig);
                }

                if (listaPersonas != null)
                {
                    if (ImportarPersonas(listaPersonas, listaTerritorios))
                    {
                        // Tras las personas (paso 1), cada uno de los demás con su número.
                        int paso = 1;

                        if (_rutasContactos.Count > 0)
                        {
                            paso++;
                            AbrirContactos(true);
                        }

                        if (_rutasS88.Count > 0)
                        {
                            paso++;
                            AbrirAsistencia($"Paso {paso}");
                        }

                        if (_rutasCuentas.Count > 0)
                        {
                            paso++;
                            AbrirCuentas($"Paso {paso}");
                        }

                        this.DialogResult = true;
                        this.Close();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ocurrió un error inesperado al leer los archivos JSON:\n{ex.Message}", "Error Crítico", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
