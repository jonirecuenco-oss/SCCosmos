#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SCCosmos.Sincro;

// ============================================================
// LAS DIRECCIONES DE LAS PERSONAS: LIMPIARLAS, SITUARLAS Y CORREGIRLAS
//
// Limpiar, sin internet: la vía escrita entera («C/» → «Calle», «Avda.» →
// «Avenida»…), sin «nº», con los espacios y las comas en su sitio y, si todo
// venía en mayúsculas o en minúsculas, con mayúscula inicial. El piso y la
// puerta, como vengan.
//
// Situar (sus coordenadas): Google (Geocoding API) si hay clave; si no
// contesta o no la encuentra, TomTom (si hay clave) y, si tampoco,
// OpenStreetMap (Nominatim, como mucho una petición por segundo, como piden
// sus normas). De Google y de TomTom solo vale la calle: lo que solo da el
// pueblo pondría a la persona en el centro del pueblo. De OpenStreetMap, como
// hasta ahora, lo que encuentre.
//
// Corregir: Google devuelve la dirección bien escrita (la calle, el código
// postal y el municipio). Si la encontró sin dudas, se propone con el piso y
// la puerta de la original; si con ella se perdería algo (un número distinto,
// un nombre que Google no trae, tras el número algo que no es el piso ni la
// puerta), no se propone. Nunca se cambia sola: decide el usuario.
// ============================================================

public static class DireccionesPersonas
{
    /// <summary>Dónde está, quién lo dijo y, si Google la encontró sin dudas, la dirección bien escrita (null si ya lo estaba).</summary>
    public sealed record Ubicacion(double Latitud, double Longitud, string Fuente, string? Corregida);

    private const string UrlGoogle = "https://maps.googleapis.com/maps/api/geocode/json";

    private const string UrlTomTom = "https://api.tomtom.com/search/2/geocode/";

    private const string UrlNominatim = "https://nominatim.openstreetmap.org/search";

    private const string UrlSesionTeselas = "https://tile.googleapis.com/v1/createSession";

    // OpenStreetMap pide como mucho una petición por segundo.
    private static readonly SemaphoreSlim TurnoNominatim = new(1, 1);

    private static DateTime _ultimaNominatim = DateTime.MinValue;


    // ========================================================
    // LIMPIAR
    // ========================================================

    // La vía al principio, abreviada o no, y cómo se escribe entera. Una abreviatura sin punto
    // solo si detrás no sigue una letra («Rda. Norte», «Rda Norte»; «Rdaxxx», no; «Callejón», no).
    private static readonly (Regex Abreviada, string Entera)[] Vias =
    {
        (Via(@"c\s*/", @"c\.", A("cl"), @"cl\s*/", A("calle")), "Calle"),
        (Via(A("avda"), A("avd"), A("av"), @"av\s*/", A("avenida")), "Avenida"),
        (Via(A("pza"), A("plza"), A("plz"), A("pl"), A("plaza")), "Plaza"),
        (Via(A("ctra"), A("crta"), A("carretera")), "Carretera"),
        (Via(A("bda"), A("barriada")), "Barriada"),
        (Via(A("urb"), A("urbanizaci[oó]n")), "Urbanización"),
        (Via(@"p\s*[º°]\.?", @"p\.\s*[º°]", A("pso"), A("paseo")), "Paseo"),
        (Via(A("trav"), A("trva"), A("traves[ií]a")), "Travesía"),
        (Via(A("cmno"), A("cno"), A("camino")), "Camino"),
        (Via(A("rda"), A("ronda")), "Ronda"),
        (Via(A("glta"), A("glorieta")), "Glorieta"),
        (Via(A("pje"), A("psje"), A("pasaje")), "Pasaje")
    };

    // «avda» con punto o sin una letra detrás.
    private static string A(string abreviatura) => abreviatura + @"(?:\.|(?![a-záéíóúüñ]))";

    private static Regex Via(params string[] formas) =>
        new(@"^(?:" + string.Join("|", formas) + @")\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // «nº 5», «n.º5», «núm. 5», «número 5» delante del número: «, 5».
    private static readonly Regex NumeroEscrito = new(
        @"\s*,?\s*\b(?:n\s*\.?\s*[º°]|n[uú]m\.?|n[uú]mero)\s*(?=\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Las palabras que van en minúscula (salvo al principio).
    private static readonly HashSet<string> Menores = new(StringComparer.Ordinal)
    {
        "de", "del", "la", "las", "los", "el", "y", "e", "en", "a", "al", "o"
    };


    /// <summary>La dirección limpia: la vía entera, sin «nº», espacios y comas en su sitio y, si venía toda en mayúsculas o minúsculas, con mayúscula inicial.</summary>
    public static string Limpiar(string? direccion)
    {
        string texto = string.Join(" ", (direccion ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (texto.Length == 0)
        {
            return "";
        }

        // Toda en mayúsculas o toda en minúsculas: se le ponen las mayúsculas (si no, se respetan).
        bool mayusculas = !texto.Any(char.IsLower) || !texto.Any(char.IsUpper);

        string via = "";

        foreach ((Regex abreviada, string entera) in Vias)
        {
            Match m = abreviada.Match(texto);

            if (m.Success && m.Length < texto.Length)
            {
                via = entera;
                texto = texto.Substring(m.Length);
                break;
            }
        }

        texto = NumeroEscrito.Replace(texto, ", ");

        if (mayusculas)
        {
            texto = ConMayusculas(texto, via.Length == 0);
        }

        // Espacios y comas: sin espacio antes de la coma, uno después, sin comas repetidas ni al final.
        texto = Regex.Replace(texto, @"\s*,\s*", ", ");
        texto = Regex.Replace(texto, @"(,\s*)+", ", ");
        texto = texto.Trim(' ', ',', '.');

        return via.Length == 0 ? texto : via + " " + texto;
    }

    // «MAYOR 5 2ºB DE MÉRIDA» → «Mayor 5 2ºB de Mérida».
    private static string ConMayusculas(string texto, bool alPrincipio)
    {
        var palabras = texto.Split(' ');

        for (int i = 0; i < palabras.Length; i++)
        {
            string palabra = palabras[i];
            string minuscula = palabra.ToLower(CultureInfo.GetCultureInfo("es-ES"));

            if (palabra.Any(char.IsDigit))
            {
                palabras[i] = palabra.ToUpper(CultureInfo.GetCultureInfo("es-ES"));
            }
            else if (Menores.Contains(minuscula.Trim(',', '.')) && !(i == 0 && alPrincipio)
                && (minuscula.Trim(',', '.').Length > 1 || EntreNombres(palabras, i)))
            {
                palabras[i] = minuscula;
            }
            else
            {
                var letras = minuscula.ToCharArray();
                bool siguienteMayuscula = true;

                for (int k = 0; k < letras.Length; k++)
                {
                    if (char.IsLetter(letras[k]))
                    {
                        if (siguienteMayuscula)
                        {
                            letras[k] = char.ToUpper(letras[k], CultureInfo.GetCultureInfo("es-ES"));
                        }

                        siguienteMayuscula = false;
                    }
                    else
                    {
                        siguienteMayuscula = letras[k] is '-' or '(' or '/' or '\'';
                    }
                }

                palabras[i] = new string(letras);
            }
        }

        return string.Join(" ", palabras);
    }


    // ========================================================
    // SITUAR
    // ========================================================

    /// <summary>
    /// Las coordenadas de una dirección: Google, TomTom y OpenStreetMap, por ese orden (los dos
    /// primeros, si hay clave). Ubicación null: nadie la encuentra (con la calle). Contesto false:
    /// ninguno ha contestado (sin conexión), y entonces no hay que darla por no encontrada.
    /// </summary>
    public static async Task<(Ubicacion? Ubicacion, bool Contesto)> SituarAsync(
        HttpClient http,
        string? direccion,
        string? claveGoogle,
        string? claveTomTom,
        CancellationToken token)
    {
        string limpia = Limpiar(direccion);

        if (limpia.Length == 0)
        {
            return (null, true);
        }

        bool contesto = false;

        if (!string.IsNullOrWhiteSpace(claveGoogle))
        {
            (Ubicacion? deGoogle, bool google) = await GoogleAsync(http, limpia, claveGoogle.Trim(), token);
            contesto |= google;

            if (deGoogle is not null)
            {
                return (deGoogle, true);
            }
        }

        if (!string.IsNullOrWhiteSpace(claveTomTom))
        {
            (Ubicacion? deTomTom, bool tomTom) = await TomTomAsync(http, limpia, claveTomTom.Trim(), token);
            contesto |= tomTom;

            if (deTomTom is not null)
            {
                return (deTomTom, true);
            }
        }

        (Ubicacion? deOsm, bool osm) = await NominatimAsync(http, limpia, token);

        return (deOsm, contesto || osm);
    }


    /// <summary>
    /// Lo que se propone para una dirección: la de Google bien escrita (si hay clave y la encontró
    /// sin dudas) o, si no, la limpia. Igual que la original si no hay nada que mejorar.
    /// </summary>
    public static async Task<string> CorregirAsync(HttpClient http, string? direccion, string? claveGoogle, CancellationToken token)
    {
        string limpia = Limpiar(direccion);

        if (limpia.Length > 0 && !string.IsNullOrWhiteSpace(claveGoogle))
        {
            (Ubicacion? deGoogle, _) = await GoogleAsync(http, limpia, claveGoogle.Trim(), token);

            if (deGoogle?.Corregida is { } corregida)
            {
                return corregida;
            }
        }

        return limpia.Length > 0 ? limpia : (direccion ?? "").Trim();
    }


    // Una clave que Google rechaza (la API sin activar) o que ha llegado a su límite: no se le
    // vuelve a preguntar en un rato (una tanda de direcciones no gasta una negativa por cada una).
    private static (string Clave, DateTime Hasta)? _googleNo;


    private static async Task<(Ubicacion?, bool)> GoogleAsync(HttpClient http, string direccion, string clave, CancellationToken token)
    {
        // Una clave rechazada, en pausa; sin cupo gratis (CupoGoogle), no se pregunta: lo buscan los demás.
        if ((_googleNo is { } no && no.Clave == clave && DateTime.UtcNow < no.Hasta)
            || !CupoGoogle.Gastar(CupoGoogle.Servicio.Geocoding))
        {
            return (null, false);
        }

        string url = $"{UrlGoogle}?address={Uri.EscapeDataString(direccion)}&components=country:ES&language=es&region=es&key={Uri.EscapeDataString(clave)}";
        (JsonNode? respuesta, bool contesto) = await PedirAsync(http, new HttpRequestMessage(HttpMethod.Get, url), token);
        string estado = respuesta?["status"]?.ToString() ?? "";

        if (estado is "REQUEST_DENIED" or "OVER_QUERY_LIMIT" or "OVER_DAILY_LIMIT")
        {
            _googleNo = (clave, DateTime.UtcNow.AddMinutes(10));
        }

        // REQUEST_DENIED, ZERO_RESULTS, OVER_QUERY_LIMIT…: no la da.
        if (estado != "OK" || (respuesta?["results"] as JsonArray)?.FirstOrDefault() is not JsonNode resultado)
        {
            return (null, contesto);
        }

        double? lat = Numero(resultado["geometry"]?["location"]?["lat"]);
        double? lon = Numero(resultado["geometry"]?["location"]?["lng"]);
        string precision = resultado["geometry"]?["location_type"]?.ToString() ?? "";
        bool parcial = resultado["partial_match"]?.ToString() == "true";

        // Solo el pueblo (o la zona): no sirve.
        if (lat is null || lon is null || precision == "APPROXIMATE")
        {
            return (null, true);
        }

        // La dirección bien escrita, si la encontró entera (no a medias).
        string? corregida = parcial ? null : Componer(resultado, direccion);

        if (corregida is not null && corregida == direccion)
        {
            corregida = null;
        }

        return (new Ubicacion(lat.Value, lon.Value, "Google", corregida), true);
    }


    private static async Task<(Ubicacion?, bool)> TomTomAsync(HttpClient http, string direccion, string clave, CancellationToken token)
    {
        string url = $"{UrlTomTom}{Uri.EscapeDataString(direccion)}.json?key={Uri.EscapeDataString(clave)}&countrySet=ES&language=es-ES&limit=1";
        (JsonNode? respuesta, bool contesto) = await PedirAsync(http, new HttpRequestMessage(HttpMethod.Get, url), token);
        JsonNode? resultado = (respuesta?["results"] as JsonArray)?.FirstOrDefault();

        // La casa, el tramo o la calle; un municipio («Geography») o un sitio, no.
        if (resultado?["type"]?.ToString() is not ("Point Address" or "Address Range" or "Street" or "Cross Street"))
        {
            return (null, contesto);
        }

        double? lat = Numero(resultado["position"]?["lat"]);
        double? lon = Numero(resultado["position"]?["lon"]);

        return lat is null || lon is null ? (null, true) : (new Ubicacion(lat.Value, lon.Value, "TomTom", null), true);
    }


    private static async Task<(Ubicacion?, bool)> NominatimAsync(HttpClient http, string direccion, CancellationToken token)
    {
        await TurnoNominatim.WaitAsync(token);

        try
        {
            TimeSpan espera = _ultimaNominatim.AddMilliseconds(1100) - DateTime.UtcNow;

            if (espera > TimeSpan.Zero)
            {
                await Task.Delay(espera, token);
            }

            _ultimaNominatim = DateTime.UtcNow;

            var peticion = new HttpRequestMessage(HttpMethod.Get, $"{UrlNominatim}?q={Uri.EscapeDataString(direccion)}&format=jsonv2&limit=1&countrycodes=es");
            peticion.Headers.UserAgent.ParseAdd("SCCosmos/2 (uso privado)");
            (JsonNode? respuesta, bool contesto) = await PedirAsync(http, peticion, token);
            JsonNode? resultado = (respuesta as JsonArray)?.FirstOrDefault();

            if (resultado is null)
            {
                return (null, contesto);
            }

            double? lat = Numero(resultado["lat"]);
            double? lon = Numero(resultado["lon"]);

            return lat is null || lon is null ? (null, true) : (new Ubicacion(lat.Value, lon.Value, "OpenStreetMap", null), true);
        }
        finally
        {
            TurnoNominatim.Release();
        }
    }


    // La dirección de Google con el piso y la puerta de la original: «Calle Mayor, 5, 2ºB, 06800 Mérida».
    // Null si con ella se perdería algo de la original: un número distinto, un nombre que Google no
    // trae (ni parecido) o, tras el número, algo que no es el piso, la puerta, el código postal ni el
    // municipio. Entonces, mejor no proponer nada.
    private static string? Componer(JsonNode resultado, string original)
    {
        var partes = (resultado["address_components"] as JsonArray ?? new JsonArray())
            .Where(c => c is not null)
            .Select(c => (Nombre: c!["long_name"]?.ToString() ?? "", Tipos: (c["types"] as JsonArray ?? new JsonArray()).Select(t => t?.ToString() ?? "").ToArray()))
            .ToList();

        string Parte(string tipo) => partes.FirstOrDefault(p => p.Tipos.Contains(tipo)).Nombre ?? "";

        string calle = Parte("route");
        string numero = Parte("street_number");
        string cp = Parte("postal_code");
        string municipio = Parte("locality") is { Length: > 0 } localidad ? localidad : Parte("administrative_area_level_4");

        if (calle.Length == 0)
        {
            return null;
        }

        // Si Google no sabe el código postal, el de la original.
        if (cp.Length == 0)
        {
            cp = Regex.Match(original, @"(?<!\d)\d{5}(?!\d)").Value;
        }

        // Lo que Google sabe de ella (la calle, el barrio, el municipio, la provincia…), palabra a palabra.
        var conocidas = partes.SelectMany(p => Palabras(p.Nombre)).ToHashSet(StringComparer.Ordinal);

        // El número de la casa: el primer número suelto tras el nombre (no «2º» ni el código postal). Tiene que ser el de Google.
        Match? casa = Regex.Matches(original, @"(?<![\dºª°])\d{1,4}(?![\dºª°])")
            .FirstOrDefault(m => original.Substring(0, m.Index).Any(char.IsLetter));

        if (numero.Length > 0 ? casa?.Value != numero : casa is not null)
        {
            return null;
        }

        string antes = casa is null ? original : original.Substring(0, casa.Index);
        string despues = casa is null ? "" : original.Substring(casa.Index + casa.Length);

        // Un nombre de la original que Google no trae (de cinco letras o más: las cortas pueden ser abreviaturas).
        if (Palabras(antes).Any(p => p.Length >= 5 && !p.All(char.IsDigit) && !TiposVia.Contains(p) && !Conocida(p, conocidas)))
        {
            return null;
        }

        // Sin número no se sabe dónde empiezan el piso y la puerta: si los hay, no se propone.
        if (casa is null && Palabras(antes).Any(p => p.Length >= 3 && !p.All(char.IsDigit) && PisoPuerta.IsMatch(p) && !Conocida(p, conocidas)))
        {
            return null;
        }

        // Tras el número, el piso y la puerta, como vengan; el código postal, el municipio y la provincia, fuera (los pone Google).
        string detalles = despues;

        foreach (Match trozo in Regex.Matches(despues, @"[^\s,()/\-]+").Reverse())
        {
            string llano = Llano(trozo.Value).Trim('.');

            if (llano.Length == 0 || (!Regex.IsMatch(llano, @"^\d{5}$") && PisoPuerta.IsMatch(llano)))
            {
                continue;
            }

            if (!Regex.IsMatch(llano, @"^\d{5}$") && !Menores.Contains(llano) && !Conocida(llano, conocidas))
            {
                return null;
            }

            detalles = detalles.Remove(trozo.Index, trozo.Length);
        }

        detalles = Regex.Replace(detalles, @"[()]", " ");
        detalles = Regex.Replace(detalles, @"\s*,\s*", ", ");
        detalles = Regex.Replace(detalles, @"(,\s*)+", ", ");
        detalles = string.Join(" ", detalles.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim(' ', ',', '.', '-', '/');

        if (casa is null && Regex.IsMatch(original, @"\bs\s*/\s*n\b", RegexOptions.IgnoreCase))
        {
            detalles = "s/n";
        }

        var trozos = new List<string> { calle };

        if (numero.Length > 0)
        {
            trozos.Add(numero);
        }

        if (detalles.Length > 0)
        {
            trozos.Add(detalles);
        }

        if ((cp + " " + municipio).Trim() is { Length: > 0 } lugar)
        {
            trozos.Add(lugar);
        }

        return string.Join(", ", trozos);
    }


    // Los tipos de vía (sin tildes): que Google la llame «Avenida» y la original «Calle» no es perder nada.
    private static readonly HashSet<string> TiposVia = new(StringComparer.Ordinal)
    {
        "calle", "avenida", "plaza", "carretera", "barriada", "urbanizacion", "paseo", "travesia", "camino", "ronda",
        "glorieta", "pasaje", "callejon", "calleja", "bulevar", "senda", "cuesta", "rambla", "poligono", "plazuela", "carrera"
    };

    // El piso, la puerta, el bloque… (sin tildes y en minúsculas): «2ºb», «2.º», «3», «b», «bajo», «izda», «esc»…
    private const string PalabrasPisoPuerta =
        "bajos?|bj|bjo|atico|sobreatico|entresuelo|entlo|entreplanta|principal|pral|ppal|sotano|semisotano"
        + "|izda|izq|izqda|izquierda|dcha|dch|dcho|der|drcha|derecha|centro|ctro|puerta|pta|piso|planta|plta|pl"
        + "|esc|escalera|bloque|blq|bq|bl|portal|letra|local|casa|chalet|apartamento|apto|interior|int|exterior|ext"
        + "|bis|km|nave|parcela|manzana|mz|edificio|edif";

    private static readonly Regex PisoPuerta = new(
        @"^(?:\d+\.?[ºª°]?\.?(?:[a-z]|" + PalabrasPisoPuerta + @")?|[a-z]|[ºª°]|" + PalabrasPisoPuerta + ")$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);


    // «y», «e», «o», «a», en minúscula solo entre dos nombres («Santos y Mártires»); si no, son una letra («Bloque A»).
    private static bool EntreNombres(string[] palabras, int i)
    {
        if (i == 0 || i == palabras.Length - 1 || palabras[i - 1].EndsWith(','))
        {
            return false;
        }

        string antes = Llano(palabras[i - 1]).Trim(',', '.');
        string despues = Llano(palabras[i + 1]).Trim(',', '.');

        return antes.Length > 1 && antes.All(char.IsLetter) && !PisoPuerta.IsMatch(antes)
            && despues.Length > 1 && despues.All(char.IsLetter);
    }

    // Sin tildes y en minúsculas: «Mérida» → «merida».
    private static string Llano(string texto) =>
        new string(texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            .ToArray()).ToLowerInvariant();

    // Las palabras de un texto, sin tildes y en minúsculas.
    private static IEnumerable<string> Palabras(string texto) =>
        Regex.Split(Llano(texto), @"[^\p{L}\p{N}]+").Where(p => p.Length > 0);

    // Si Google la trae (sin mirar tildes); de cinco letras o más, también parecida (una letra cambiada; dos, si es larga).
    private static bool Conocida(string palabra, HashSet<string> conocidas) =>
        conocidas.Contains(palabra)
        || (palabra.Length >= 5 && conocidas.Any(c => Distancia(c, palabra) <= (palabra.Length >= 8 ? 2 : 1)));

    // Cuántas letras hay que cambiar, quitar o poner para pasar de una palabra a otra (3 o más: muy distintas).
    private static int Distancia(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2)
        {
            return 3;
        }

        int[] fila = Enumerable.Range(0, b.Length + 1).ToArray();

        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = fila[0];
            fila[0] = i;

            for (int j = 1; j <= b.Length; j++)
            {
                int arriba = fila[j];
                fila[j] = Math.Min(Math.Min(fila[j] + 1, fila[j - 1] + 1), diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = arriba;
            }
        }

        return fila[b.Length];
    }


    // ========================================================
    // EL CALLEJERO DE GOOGLE (Map Tiles API)
    // ========================================================

    private static readonly object CerrojoSesion = new();

    private static (string Clave, string Url, DateTime Caduca)? _sesion;


    /// <summary>
    /// La dirección de las teselas del callejero de Google para Leaflet («…/{z}/{x}/{y}?session=…»).
    /// La sesión dura días: se reutiliza mientras no caduque. Null sin clave, sin cupo gratis de
    /// teselas (CupoGoogle) o si Google no la da (la Map Tiles API sin activar): entonces, OpenStreetMap.
    /// Cada tesela que pide el mapa se apunta aparte (en el mapa, con window.external).
    /// </summary>
    public static async Task<string?> CallejeroGoogleAsync(HttpClient http, string? clave, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(clave) || !CupoGoogle.Queda(CupoGoogle.Servicio.Teselas))
        {
            return null;
        }

        clave = clave.Trim();

        lock (CerrojoSesion)
        {
            if (_sesion is { } sesion && sesion.Clave == clave && DateTime.UtcNow < sesion.Caduca)
            {
                return sesion.Url;
            }
        }

        // Crear la sesión también se apunta, por si Google la cuenta.
        if (!CupoGoogle.Gastar(CupoGoogle.Servicio.Teselas))
        {
            return null;
        }

        var peticion = new HttpRequestMessage(HttpMethod.Post, $"{UrlSesionTeselas}?key={Uri.EscapeDataString(clave)}")
        {
            Content = new StringContent("""{"mapType":"roadmap","language":"es-ES","region":"ES"}""", Encoding.UTF8, "application/json")
        };

        (JsonNode? respuesta, _) = await PedirAsync(http, peticion, token);
        string? nueva = respuesta?["session"]?.ToString();

        if (string.IsNullOrEmpty(nueva))
        {
            return null;
        }

        DateTime caduca = long.TryParse(respuesta?["expiry"]?.ToString(), out long segundos)
            ? DateTimeOffset.FromUnixTimeSeconds(segundos).UtcDateTime.AddHours(-1)
            : DateTime.UtcNow.AddDays(1);
        string url = $"https://tile.googleapis.com/v1/2dtiles/{{z}}/{{x}}/{{y}}?session={Uri.EscapeDataString(nueva)}&key={Uri.EscapeDataString(clave)}";

        lock (CerrojoSesion)
        {
            _sesion = (clave, url, caduca);
        }

        return url;
    }


    // ========================================================

    private static double? Numero(JsonNode? nodo) =>
        double.TryParse(nodo?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) ? valor : null;

    // La respuesta (null si no es JSON o no es un 2xx) y si el servidor ha contestado (sin conexión, no).
    private static async Task<(JsonNode?, bool)> PedirAsync(HttpClient http, HttpRequestMessage peticion, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage respuesta = await http.SendAsync(peticion, token);

            if (!respuesta.IsSuccessStatusCode)
            {
                return (null, true);
            }

            return (JsonNode.Parse(await respuesta.Content.ReadAsStringAsync(token)), true);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return (null, false);
        }
    }
}
