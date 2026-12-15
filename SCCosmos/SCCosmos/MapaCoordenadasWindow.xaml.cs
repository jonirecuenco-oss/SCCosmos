using System;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using SCCosmos.Sincro;

namespace SCCosmos
{
    public partial class MapaCoordenadasWindow : Window
    {
        public double LatitudFinal { get; private set; }
        public double LongitudFinal { get; private set; }

        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private bool _buscando;

        public MapaCoordenadasWindow(double latInicial, double lonInicial, string direccionContexto)
        {
            InitializeComponent();

            LatitudFinal = latInicial;
            LongitudFinal = lonInicial;

            TxtBuscador.Text = direccionContexto;
        }

        private void WbMapa_Loaded(object sender, RoutedEventArgs e)
        {
            // Conectamos el mapa HTML con nuestro código C#
            WbMapa.ObjectForScripting = new MapInterop(this);

            string html = @"
            <!DOCTYPE html>
            <html>
            <head>
                <meta http-equiv='X-UA-Compatible' content='IE=edge' />
                <link rel='stylesheet' href='https://unpkg.com/leaflet@1.7.1/dist/leaflet.css' />
                <script src='https://unpkg.com/leaflet@1.7.1/dist/leaflet.js'></script>
                <style> body, html, #map { margin: 0; padding: 0; height: 100%; width: 100%; background-color: #2A2A2A; } </style>
            </head>
            <body>
                <div id='map'></div>
                <script>
                    var map = L.map('map').setView([40.4168, -3.7038], 6); // Por defecto España
                    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png').addTo(map);
                    var marker;

                    function setViewAndMarker(lat, lng, zoom) {
                        var latlng = new L.LatLng(lat, lng);
                        map.setView(latlng, zoom);
                        if(marker) map.removeLayer(marker);
                        marker = L.marker(latlng).addTo(map);
                    }

                    map.on('click', function(e) {
                        if(marker) map.removeLayer(marker);
                        marker = L.marker(e.latlng).addTo(map);
                        // Enviamos los datos a C#
                        window.external.SetCoords(e.latlng.lat.toString(), e.latlng.lng.toString());
                    });
                </script>
            </body>
            </html>";

            WbMapa.NavigateToString(html);

            // Si ya teníamos coordenadas, centramos el mapa allí tras un segundo de carga
            if (LatitudFinal != 0 && LongitudFinal != 0)
            {
                TxtCoordenadas.Text = $"{LatitudFinal:F5}, {LongitudFinal:F5}";
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                timer.Tick += (s, args) =>
                {
                    timer.Stop();
                    try { WbMapa.InvokeScript("setViewAndMarker", new object[] { LatitudFinal, LongitudFinal, 17 }); } catch { }
                };
                timer.Start();
            }
        }

        // Esta función es llamada desde el Javascript del HTML al hacer clic
        public void ActualizarDesdeMapa(double lat, double lon)
        {
            LatitudFinal = lat;
            LongitudFinal = lon;
            TxtCoordenadas.Text = $"{LatitudFinal:F5}, {LongitudFinal:F5}";
        }

        // Google, TomTom y OpenStreetMap, por ese orden (DireccionesPersonas, con su cupo de Google):
        // lo que encuentre queda como las coordenadas elegidas.
        private async void BtnBuscar_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(TxtBuscador.Text) || _buscando) return;

            _buscando = true;
            TxtCoordenadas.Text = "buscando…";

            try
            {
                var (ubicacion, contesto) = await DireccionesPersonas.SituarAsync(_httpClient, TxtBuscador.Text,
                    DatabaseHelper.ObtenerConfiguracion(LugaresGoogle.ClaveApi, ""), DatabaseHelper.ObtenerConfiguracion(LugaresTomTom.ClaveApi, ""),
                    System.Threading.CancellationToken.None);

                if (ubicacion is not null)
                {
                    LatitudFinal = ubicacion.Latitud;
                    LongitudFinal = ubicacion.Longitud;
                    TxtCoordenadas.Text = $"{LatitudFinal:F5}, {LongitudFinal:F5} (de {ubicacion.Fuente})";

                    try { WbMapa.InvokeScript("setViewAndMarker", new object[] { LatitudFinal, LongitudFinal, 17 }); } catch { }
                    return;
                }

                MostrarElegidas();
                MessageBox.Show(contesto ? "No se encontró esa dirección." : "No se ha podido buscar: no hay conexión.", "Búsqueda",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch
            {
                MostrarElegidas();
            }
            finally
            {
                _buscando = false;
            }
        }

        // Las que había (sin búsqueda que las cambie).
        private void MostrarElegidas() =>
            TxtCoordenadas.Text = LatitudFinal != 0 || LongitudFinal != 0 ? $"{LatitudFinal:F5}, {LongitudFinal:F5}" : "Ninguna";

        private void TxtBuscador_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnBuscar_Click(null, null);
        }

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            if (LatitudFinal == 0 && LongitudFinal == 0)
            {
                MessageBox.Show("Debes hacer clic en el mapa para seleccionar un punto.", "Atención", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            this.DialogResult = true;
            this.Close();
        }

        private void BtnCancelar_Click(object sender, RoutedEventArgs e) { this.DialogResult = false; this.Close(); }
    }

    // Clase puente obligatoria para que el navegador WebBrowser pueda hablar con C#
    [System.Runtime.InteropServices.ComVisible(true)]
    public class MapInterop
    {
        private MapaCoordenadasWindow _window;
        public MapInterop(MapaCoordenadasWindow window) { _window = window; }

        public void SetCoords(string latStr, string lonStr)
        {
            if (double.TryParse(latStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(lonStr, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double lon))
            {
                _window.ActualizarDesdeMapa(lat, lon);
            }
        }
    }
}