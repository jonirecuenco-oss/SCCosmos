#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SCCosmos.Sincro;

/// <summary>Un pueblo del territorio de una congregación (además del del salón).</summary>
public sealed record PuebloTerritorio(
    string Ine,
    double Latitud,
    double Longitud)
{
    public string Nombre => TiempoAemet.NombreMunicipio(Ine, Ine);
}


/// <summary>
/// Los pueblos del territorio de cada congregación, para ver su tiempo y
/// avisar de sus avisos rojos. Van en Configuracion
/// («Tiempo_Pueblos_{código}» = «ine|lat|lon;…»), que se sincroniza entre el
/// PC y el móvil, sin tocar las tablas.
/// </summary>
public static class PueblosTerritorio
{
    public const string Prefijo = "Tiempo_Pueblos_";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly HttpClient Http = CrearHttp();


    private static HttpClient CrearHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        // OpenStreetMap pide que cada app diga quién es.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SCCosmos/2.1");

        return http;
    }


    public static string Clave(string codigoCongregacion) =>
        Prefijo + (codigoCongregacion ?? "").Trim();


    public static List<PuebloTerritorio> Leer(string? valor)
    {
        var lista = new List<PuebloTerritorio>();

        foreach (string parte in (valor ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] c = parte.Split('|');

            if (c.Length >= 3
                && c[0].Trim().Length == 5
                && double.TryParse(c[1], NumberStyles.Float, Inv, out double latitud)
                && double.TryParse(c[2], NumberStyles.Float, Inv, out double longitud)
                && lista.All(p => p.Ine != c[0].Trim()))
            {
                lista.Add(new PuebloTerritorio(c[0].Trim(), latitud, longitud));
            }
        }

        return lista;
    }


    public static string Escribir(IEnumerable<PuebloTerritorio> pueblos) =>
        string.Join(
            ";",
            pueblos
                .GroupBy(p => p.Ine)
                .Select(g => g.First())
                .Select(p => $"{p.Ine}|{p.Latitud.ToString("0.####", Inv)}|{p.Longitud.ToString("0.####", Inv)}"));


    /// <summary>
    /// Los pueblos donde viven sus publicadores (MunicipioDeDireccion), sin el
    /// del salón, con cuántos son: para elegir los del territorio.
    /// </summary>
    public static List<(string Ine, string Nombre, int Personas)> Sugerencias(
        IEnumerable<string> direcciones,
        string ineSalon) =>
        DondeViven(direcciones.Select(d => (d, 0.0, 0.0)), ineSalon)
            .Select(x => (x.Pueblo.Ine, x.Pueblo.Nombre, x.Personas))
            .ToList();


    /// <summary>
    /// Más lejos del salón que esto, el pueblo de una casa no es del territorio (una dirección
    /// antigua o mal puesta).
    /// </summary>
    public const double DistanciaMaximaKm = 60;


    // Cada dirección se lee una vez en memoria (MunicipioDeDireccion).
    private static readonly ConcurrentDictionary<string, string?> Leidas = new();


    // =========================================================================
    // EL PUEBLO DE CADA CASA, CALCULADO UNA VEZ
    //
    // Por sus coordenadas (el municipio de la capital más cercana:
    // TiempoAemet.MunicipioMasCercano) o, sin ellas (0, o 999: «no se encontró
    // en el mapa»), por su dirección. Se guarda en un archivo de este
    // dispositivo (TiempoAemet.CarpetaCache) con una huella de la dirección y
    // las coordenadas, no con ellas: solo se calcula la casa nueva o la que
    // cambia. Cada app lo hace al arrancar, en segundo plano, para que el menú
    // del tiempo no tenga que esperar.
    // =========================================================================

    // Si cambia la regla, sube y se calcula todo de nuevo.
    private const string VersionCalculo = "1";

    private static readonly ConcurrentDictionary<string, string> Calculados = new();

    private static readonly object CandadoArchivo = new();

    private static bool _cargados;

    private static string ArchivoCalculados =>
        Path.Combine(TiempoAemet.CarpetaCache, "pueblos_de_las_casas.txt");


    /// <summary>Si unas coordenadas sirven: ni 0 ni 999 («no se encontró en el mapa»).</summary>
    public static bool CoordenadasCreibles(double latitud, double longitud) =>
        (latitud != 0 || longitud != 0) && Math.Abs(latitud) <= 90 && Math.Abs(longitud) <= 180;


    /// <summary>El municipio de una casa: por sus coordenadas o, sin ellas, por su dirección. Null si no se sabe.</summary>
    public static string? MunicipioDeCasa(string? direccion, double latitud, double longitud, string ineSalon) =>
        CoordenadasCreibles(latitud, longitud)
            ? TiempoAemet.MunicipioMasCercano(latitud, longitud)
            : MunicipioDeDireccion(direccion, ineSalon);


    /// <summary>
    /// El municipio de cada casa (null si no se sabe), en el mismo orden: del archivo si ya se
    /// calculó; las nuevas o cambiadas se calculan y se guardan.
    /// </summary>
    public static List<string?> MunicipiosDeCasas(
        IEnumerable<(string Direccion, double Latitud, double Longitud)> casas,
        string ineSalon)
    {
        CargarCalculados();

        string provincia = ineSalon.Length >= 2 ? ineSalon[..2] : "";
        var lista = new List<string?>();
        bool nuevas = false;

        foreach (var (direccion, latitud, longitud) in casas)
        {
            string huella = Huella(direccion ?? "", latitud, longitud, provincia);

            if (!Calculados.TryGetValue(huella, out string? ine))
            {
                ine = MunicipioDeCasa(direccion, latitud, longitud, ineSalon) ?? "";
                Calculados[huella] = ine;
                nuevas = true;
            }

            lista.Add(ine.Length == 0 ? null : ine);
        }

        if (nuevas)
        {
            GuardarCalculados();
        }

        return lista;
    }


    private static string Huella(string direccion, double latitud, double longitud, string provincia) =>
        Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(
                    $"{VersionCalculo}|{provincia}|{direccion.Trim()}|{latitud.ToString("R", Inv)}|{longitud.ToString("R", Inv)}")),
            0,
            12);


    private static void CargarCalculados()
    {
        if (_cargados)
        {
            return;
        }

        lock (CandadoArchivo)
        {
            if (_cargados)
            {
                return;
            }

            try
            {
                if (File.Exists(ArchivoCalculados))
                {
                    foreach (string linea in File.ReadAllLines(ArchivoCalculados))
                    {
                        int separador = linea.IndexOf(';');

                        if (separador > 0)
                        {
                            Calculados[linea[..separador]] = linea[(separador + 1)..];
                        }
                    }
                }
            }
            catch
            {
                // Sin archivo que leer: se calcula de nuevo.
            }

            _cargados = true;
        }
    }


    private static void GuardarCalculados()
    {
        lock (CandadoArchivo)
        {
            try
            {
                Directory.CreateDirectory(TiempoAemet.CarpetaCache);

                string temporal = ArchivoCalculados + ".tmp";
                File.WriteAllLines(temporal, Calculados.Select(x => x.Key + ";" + x.Value));
                File.Move(temporal, ArchivoCalculados, overwrite: true);
            }
            catch
            {
                // Si no se puede guardar, la próxima vez se vuelve a calcular.
            }
        }
    }


    /// <summary>
    /// El municipio (código del INE) de una dirección: el que va tras el código postal o, sin él, el
    /// último trozo que sea un pueblo («…, V. de los Pinares, Teruel, España» → Villarroya de los Pinares), sin
    /// el país, la provincia ni el primero (la calle). Null si no se sabe: una pedanía (Almorchón) no
    /// es un municipio, y su tiempo es el del suyo.
    /// </summary>
    public static string? MunicipioDeDireccion(string? direccion, string ineSalon)
    {
        string texto = (direccion ?? "").Trim();

        if (texto.Length == 0)
        {
            return null;
        }

        string provincia = ineSalon.Length >= 2 ? ineSalon[..2] : "";

        return Leidas.GetOrAdd(provincia + "|" + texto, _ => Buscar(texto, provincia));

        static string? Buscar(string texto, string provincia)
        {
            // «…, 44559 Villarluengo», «44140 - CANTAVIEJA (Teruel)»: el de la provincia del código.
            Match m = Regex.Match(texto, @"\b(\d{5})\s*-?\s*([^,(\d]+)");

            if (m.Success
                && int.TryParse(m.Groups[1].Value[..2], out int codigo) && codigo is >= 1 and <= 52
                && TiempoAemet.BuscarIneAproximado(m.Groups[2].Value.Trim(' ', '-'), m.Groups[1].Value[..2]) is string porCodigo)
            {
                return porCodigo;
            }

            string[] trozos =
                texto.Split(',')
                    .Select(t => Regex.Replace(t, @"\([^)]*\)", " ").Trim(' ', '-'))
                    .ToArray();

            // Del último hacia delante, sin la calle (el primero, si hay más), ni lo que lleva números
            // (portales, códigos). La provincia, solo si no hay otro: «Calle Mayor, Teruel» es la ciudad.
            foreach (bool conProvincia in new[] { false, true })
            {
                for (int i = trozos.Length - 1; i >= (trozos.Length > 1 ? 1 : 0); i--)
                {
                    string t = trozos[i];

                    if (t.Length < 2
                        || Regex.IsMatch(t, @"\d")
                        || TiempoAemet.EsPaisOProvincia(t) != conProvincia)
                    {
                        continue;
                    }

                    if (TiempoAemet.BuscarIneAproximado(t, provincia) is string ine)
                    {
                        return ine;
                    }
                }
            }

            return null;
        }
    }


    /// <summary>
    /// Los pueblos donde viven los publicadores (el de cada casa: MunicipiosDeCasas), sin el del
    /// salón, con cuántos son y las coordenadas de su capital (para su zona de aviso). Con el salón
    /// situado, sin los de más de DistanciaMaximaKm.
    /// </summary>
    public static List<(PuebloTerritorio Pueblo, int Personas)> DondeViven(
        IEnumerable<(string Direccion, double Latitud, double Longitud)> domicilios,
        string ineSalon,
        double latitudSalon = 0,
        double longitudSalon = 0)
    {
        var casas = domicilios.ToList();
        List<string?> municipios = MunicipiosDeCasas(casas, ineSalon);
        var personas = new Dictionary<string, int>();

        foreach (string? ine in municipios)
        {
            if (ine is not null && ine != ineSalon)
            {
                personas[ine] = personas.GetValueOrDefault(ine) + 1;
            }
        }

        bool salonSituado = latitudSalon != 0 || longitudSalon != 0;
        var lista = new List<(PuebloTerritorio Pueblo, int Personas)>();

        foreach (var (ine, cuantas) in personas)
        {
            var (latitud, longitud) = TiempoAemet.CoordenadasMunicipio(ine) ?? (0, 0);

            if (salonSituado
                && (latitud != 0 || longitud != 0)
                && DistanciaKm(latitud, longitud, latitudSalon, longitudSalon) > DistanciaMaximaKm)
            {
                continue;
            }

            lista.Add((new PuebloTerritorio(ine, latitud, longitud), cuantas));
        }

        return lista
            .OrderByDescending(x => x.Personas)
            .ThenBy(x => x.Pueblo.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }


    /// <summary>
    /// Los pueblos del territorio de una congregación, sin el del salón: los suyos (Circuito ›
    /// Pueblos) y, detrás, donde viven sus publicadores (DondeViven). Para su tiempo, el menú del
    /// tiempo de la visita y los avisos rojos.
    /// </summary>
    public static List<PuebloTerritorio> DelTerritorio(
        IEnumerable<PuebloTerritorio> suyos,
        IEnumerable<(string Direccion, double Latitud, double Longitud)> domicilios,
        string ineSalon,
        double latitudSalon,
        double longitudSalon)
    {
        var lista = new List<PuebloTerritorio>();

        foreach (PuebloTerritorio pueblo in suyos.Concat(DondeViven(domicilios, ineSalon, latitudSalon, longitudSalon).Select(x => x.Pueblo)))
        {
            if (pueblo.Ine != ineSalon && lista.All(p => p.Ine != pueblo.Ine))
            {
                lista.Add(pueblo);
            }
        }

        return lista;
    }


    /// <summary>Distancia en línea recta entre dos puntos, en km.</summary>
    public static double DistanciaKm(double latitud1, double longitud1, double latitud2, double longitud2)
    {
        static double Radianes(double grados) => grados * Math.PI / 180;

        double dLat = Radianes(latitud2 - latitud1);
        double dLon = Radianes(longitud2 - longitud1);
        double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                   + Math.Cos(Radianes(latitud1)) * Math.Cos(Radianes(latitud2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        return 6371 * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }


    /// <summary>
    /// Coordenadas del pueblo (de OpenStreetMap, como las direcciones), para
    /// saber en qué zona de aviso de AEMET cae. Null si no se encuentran.
    /// </summary>
    public static async Task<(double Latitud, double Longitud)?> CoordenadasAsync(
        string ine,
        CancellationToken ct)
    {
        try
        {
            string consulta =
                $"{TiempoAemet.NombreMunicipio(ine, ine)}, {TiempoAemet.ProvinciaDe(ine)}, España";

            using HttpResponseMessage respuesta =
                await Http.GetAsync(
                    "https://nominatim.openstreetmap.org/search?format=json&limit=1&countrycodes=es&q="
                    + Uri.EscapeDataString(consulta),
                    ct);

            if (!respuesta.IsSuccessStatusCode)
            {
                return null;
            }

            using JsonDocument documento =
                JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(ct));

            if (documento.RootElement.ValueKind != JsonValueKind.Array
                || documento.RootElement.GetArrayLength() == 0)
            {
                return null;
            }

            JsonElement sitio = documento.RootElement[0];

            return double.TryParse(sitio.GetProperty("lat").GetString(), NumberStyles.Float, Inv, out double latitud)
                   && double.TryParse(sitio.GetProperty("lon").GetString(), NumberStyles.Float, Inv, out double longitud)
                ? (latitud, longitud)
                : null;
        }
        catch
        {
            return null;
        }
    }
}
