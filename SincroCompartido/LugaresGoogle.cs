#nullable enable

using System;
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
// DIRECCIONES CON GOOGLE MAPS (Places API (New))
//
// El buscador de direcciones del formulario de los ancianos: el
// navegador se lo pide al PC (ServidorProgramaWeb) y el PC a Google,
// así la clave no sale nunca en la página. Mientras escriben,
// sugerencias (Autocomplete); al elegir una, sus coordenadas (Place
// Details, solo «location» y «formattedAddress»: el nivel Essentials).
// Las dos peticiones llevan el mismo token de sesión: Google cobra la
// sesión como una sola consulta de detalles. Sin clave, si Google
// falla o si no encuentra nada, TomTom (LugaresTomTom) y, si tampoco,
// OpenStreetMap (Photon). Solo valen direcciones con calle (o un sitio
// concreto): un pueblo, una provincia o un código postal, no.
// ============================================================

public static class LugaresGoogle
{
    /// <summary>La clave de la API de Google Maps (Configuración; vacía: sin Google).</summary>
    public const string ClaveApi = "GoogleMaps_ClaveApi";

    private const string UrlSugerencias = "https://places.googleapis.com/v1/places:autocomplete";

    private const string UrlLugar = "https://places.googleapis.com/v1/places/";

    // Alrededor de la congregación (las direcciones de fuera también salen, más abajo).
    private const double RadioSesgo = 30000;

    private static readonly Regex IdValido = new("^[A-Za-z0-9_-]{10,300}$", RegexOptions.Compiled);

    private static readonly Regex SesionValida = new("^[A-Za-z0-9_-]{8,64}$", RegexOptions.Compiled);


    public static bool IdLugarValido(string? id) => id is not null && IdValido.IsMatch(id);

    public static bool SesionValidaTexto(string? sesion) => sesion is not null && SesionValida.IsMatch(sesion);


    // Lo que tiene al menos una calle: una dirección, una calle, un cruce,
    // un edificio o un sitio (bar, salón…). Un pueblo o una zona, no.
    private static readonly string[] TiposConCalle =
    {
        "street_address", "route", "intersection", "premise", "subpremise", "establishment", "point_of_interest"
    };


    /// <summary>Si una sugerencia tiene calle, por sus tipos (sin tipos, no: puede ser un pueblo).</summary>
    public static bool ConCalle(string[] tipos) =>
        tipos.Any(t => TiposConCalle.Contains(t));


    // El lugar elegido tiene calle si es una dirección, una calle, un cruce o un edificio, o si
    // una de sus partes es la calle («route»). Un sitio de un pueblo sin calle, no.
    private static readonly string[] TiposDireccion =
    {
        "street_address", "route", "intersection", "premise", "subpremise"
    };


    /// <summary>Si el lugar elegido (sus «types» y «addressComponents») tiene calle.</summary>
    public static bool LugarConCalle(JsonNode? lugar) =>
        (lugar?["types"] as JsonArray ?? new JsonArray()).Any(t => TiposDireccion.Contains(t?.ToString()))
        || (lugar?["addressComponents"] as JsonArray ?? new JsonArray())
            .Any(c => (c?["types"] as JsonArray ?? new JsonArray()).Any(t => t?.ToString() == "route"));


    // Lo que señala un sitio concreto aunque no lleve número: una dirección, un edificio, un
    // local o un cruce. Una calle entera, no.
    private static readonly string[] TiposConcretos =
    {
        "street_address", "premise", "subpremise", "intersection", "establishment", "point_of_interest"
    };


    /// <summary>
    /// Si el lugar elegido no lleva número (una calle entera, pero también un edificio, un local o un
    /// cruce): la página pide el número o que se marque en el mapa.
    /// </summary>
    public static bool LugarSinNumero(JsonNode? lugar) =>
        !(lugar?["addressComponents"] as JsonArray ?? new JsonArray())
            .Any(c => (c?["types"] as JsonArray ?? new JsonArray()).Any(t => t?.ToString() == "street_number"));


    /// <summary>
    /// Si señala un sitio concreto, aunque sea sin número: al buscarlo dentro del mapa se marca ahí;
    /// de una calle entera hay que tocar la puerta.
    /// </summary>
    public static bool LugarConcreto(JsonNode? lugar) =>
        (lugar?["types"] as JsonArray ?? new JsonArray()).Any(t => TiposConcretos.Contains(t?.ToString()));


    /// <summary>
    /// Sugerencias para lo escrito: «[{"id","texto"}]» (null si Google no
    /// contesta bien). centro: la congregación, para que salga antes lo cercano.
    /// </summary>
    public static async Task<string?> SugerenciasAsync(
        HttpClient http,
        string clave,
        string texto,
        string sesion,
        (double Lat, double Lon)? centro,
        CancellationToken token)
    {
        texto = (texto ?? "").Trim();

        if (clave.Length == 0 || texto.Length < 3 || texto.Length > 200 || !SesionValidaTexto(sesion))
        {
            return null;
        }

        var cuerpo = new JsonObject
        {
            ["input"] = texto,
            ["languageCode"] = "es",
            ["regionCode"] = "es",
            ["includedRegionCodes"] = new JsonArray(JsonValue.Create("es")),
            ["sessionToken"] = sesion
        };

        if (centro is { } c && (c.Lat != 0 || c.Lon != 0))
        {
            cuerpo["locationBias"] = new JsonObject
            {
                ["circle"] = new JsonObject
                {
                    ["center"] = new JsonObject { ["latitude"] = c.Lat, ["longitude"] = c.Lon },
                    ["radius"] = RadioSesgo
                }
            };
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, UrlSugerencias)
        {
            Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json")
        };

        peticion.Headers.Add("X-Goog-Api-Key", clave);
        peticion.Headers.Add("X-Goog-FieldMask", "suggestions.placePrediction.placeId,suggestions.placePrediction.text.text,suggestions.placePrediction.types");

        JsonNode? respuesta = await PedirAsync(http, peticion, token);

        if (respuesta is null)
        {
            return null;
        }

        var lista = new JsonArray();

        foreach (JsonNode? sugerencia in respuesta["suggestions"]?.AsArray() ?? new JsonArray())
        {
            string id = sugerencia?["placePrediction"]?["placeId"]?.GetValue<string>() ?? "";
            string nombre = SinPais(sugerencia?["placePrediction"]?["text"]?["text"]?.GetValue<string>() ?? "");
            string[] tipos = (sugerencia?["placePrediction"]?["types"] as JsonArray ?? new JsonArray())
                .Select(t => t?.ToString() ?? "")
                .ToArray();

            if (IdLugarValido(id) && nombre.Length > 0 && ConCalle(tipos))
            {
                lista.Add(new JsonObject { ["id"] = id, ["texto"] = nombre });
            }
        }

        return lista.ToJsonString();
    }


    /// <summary>
    /// Las coordenadas del lugar elegido: «{"lat","lon","direccion"}» (con «"sinNumero":true» si no
    /// lleva número, y «"sitio":true» si aun así es un sitio concreto y no una calle entera); «{"sinCalle":true}» si no tiene calle (la página pide otra); null si Google
    /// no contesta bien. Los campos pedidos son todos de la tarifa básica (Place Details Essentials).
    /// </summary>
    public static async Task<string?> LugarAsync(
        HttpClient http,
        string clave,
        string id,
        string sesion,
        CancellationToken token)
    {
        if (clave.Length == 0 || !IdLugarValido(id) || !SesionValidaTexto(sesion))
        {
            return null;
        }

        using var peticion = new HttpRequestMessage(
            HttpMethod.Get,
            UrlLugar + id + "?languageCode=es&regionCode=es&sessionToken=" + Uri.EscapeDataString(sesion));

        peticion.Headers.Add("X-Goog-Api-Key", clave);
        peticion.Headers.Add("X-Goog-FieldMask", "location,formattedAddress,addressComponents,types");

        JsonNode? lugar = await PedirAsync(http, peticion, token);

        double lat = Numero(lugar?["location"]?["latitude"]);
        double lon = Numero(lugar?["location"]?["longitude"]);

        if (lugar is null || (lat == 0 && lon == 0))
        {
            return null;
        }

        if (!LugarConCalle(lugar))
        {
            return new JsonObject { ["sinCalle"] = true }.ToJsonString();
        }

        var elegido = new JsonObject
        {
            ["lat"] = lat,
            ["lon"] = lon,
            ["direccion"] = SinPais(lugar["formattedAddress"]?.GetValue<string>() ?? "")
        };

        if (LugarSinNumero(lugar))
        {
            elegido["sinNumero"] = true;

            if (LugarConcreto(lugar))
            {
                elegido["sitio"] = true;
            }
        }

        return elegido.ToJsonString();
    }


    // «…, Cantavieja, España» → «…, Cantavieja»: todas son de España.
    private static string SinPais(string texto)
    {
        texto = texto.Trim();

        return texto.EndsWith(", España", StringComparison.OrdinalIgnoreCase)
            ? texto[..^", España".Length].TrimEnd()
            : texto;
    }


    private static double Numero(JsonNode? nodo)
    {
        try
        {
            return nodo?.GetValue<double>() ?? 0;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException)
        {
            return double.TryParse(nodo?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) ? valor : 0;
        }
    }


    private static async Task<JsonNode?> PedirAsync(HttpClient http, HttpRequestMessage peticion, CancellationToken token)
    {
        try
        {
            using HttpResponseMessage respuesta = await http.SendAsync(peticion, token);

            if (!respuesta.IsSuccessStatusCode)
            {
                return null;
            }

            return JsonNode.Parse(await respuesta.Content.ReadAsStringAsync(token));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
