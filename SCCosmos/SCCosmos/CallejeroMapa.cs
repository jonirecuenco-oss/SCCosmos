using System.Runtime.InteropServices;
using SCCosmos.Sincro;

namespace SCCosmos
{
    /// <summary>
    /// El callejero de los mapas (Leaflet en el WebBrowser, que es el de IE: JavaScript ES5).
    /// El de Google si hay sesión (DireccionesPersonas.CallejeroGoogleAsync) y queda cupo gratis:
    /// cada tesela se apunta antes de pedirla (CupoGoogle, con window.external.Tesela()) y, en
    /// cuanto se acaba el cupo del día o del mes (o no se puede apuntar), el mapa pasa al de
    /// OpenStreetMap. Sin sesión, OpenStreetMap, como siempre.
    /// </summary>
    public static class CallejeroMapa
    {
        private const string Osm = "https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png";

        /// <summary>El JavaScript que pone el callejero en la variable «map» de la página.</summary>
        public static string Js(string urlGoogle)
        {
            if (string.IsNullOrEmpty(urlGoogle) || !CupoGoogle.Queda(CupoGoogle.Servicio.Teselas))
            {
                return $"L.tileLayer('{Osm}', {{ attribution: '© OpenStreetMap contributors', maxZoom: 19 }}).addTo(map);";
            }

            string google = urlGoogle.Replace("\\", "").Replace("'", "");

            return $@"
                    var capaOsm = L.tileLayer('{Osm}', {{ attribution: '© OpenStreetMap contributors · sin cupo de Google por hoy', maxZoom: 19 }});
                    var sinCupo = false;
                    var CapaGoogle = L.TileLayer.extend({{
                        getTileUrl: function (coords) {{
                            if (!sinCupo) {{
                                var sigue = false;
                                try {{ sigue = window.external.Tesela(); }} catch (e) {{ }}
                                if (sigue) {{ return L.TileLayer.prototype.getTileUrl.call(this, coords); }}
                                sinCupo = true;
                                setTimeout(function () {{ map.removeLayer(capaGoogle); capaOsm.addTo(map); }}, 0);
                            }}
                            return '';
                        }}
                    }});
                    var capaGoogle = new CapaGoogle('{google}', {{ attribution: 'Datos del mapa © Google', maxZoom: 21 }});
                    capaGoogle.addTo(map);";
        }

        /// <summary>Apunta una tesela de Google; false si ya no queda cupo (para window.external).</summary>
        public static bool Tesela() => CupoGoogle.Gastar(CupoGoogle.Servicio.Teselas);
    }

    /// <summary>Lo que puede pedir un mapa sin más puente (window.external): apuntar sus teselas de Google.</summary>
    [ComVisible(true)]
    public class PuenteCallejero
    {
        public bool Tesela() => CallejeroMapa.Tesela();
    }
}
