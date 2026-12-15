#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace SCCosmos.Sincro;

// ============================================================
// FORMULARIO DE LOS ANCIANOS: CONTRASEÑA Y CAMBIOS POR DATO
//
// Contraseña: cada enlace tiene la suya (6 cifras), en Configuración junto
// al código; va con el enlace en el correo y al copiarlo. El dispositivo que
// la escribe bien recibe una marca (cookie) que la recuerda.
//
// Cambios: varios ancianos pueden rellenar a la vez. Cada página manda solo
// lo que ha cambiado, como operaciones sobre lo guardado:
//   { "poner":  ruta, "valor": … }          un dato (o una lista sin clave)
//   { "anadir": ruta, "valor": {…} }        un elemento nuevo en una lista
//   { "quitar": ruta, "k": clave, "v": … }  quitar un elemento de una lista
// La ruta es una lista de pasos: un nombre («comidas») o, dentro de una
// lista, el elemento por su clave ({ "k": "dia", "v": "Jueves" }). Las
// listas se reconocen por su nombre (Claves); las que no lo tienen
// (fisico) se ponen enteras.
// ============================================================

public static class ProgramaWebCambios
{
    // ---- Contraseña ----

    public static string ClaveContrasena(string congregacion, string mes) =>
        $"ProgramaWeb_Contrasena_{congregacion}_{mes}";

    /// <summary>Seis cifras al azar (fáciles de escribir en el móvil).</summary>
    public static string NuevaContrasena() =>
        RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    public static bool ContrasenaValida(string? contrasena) =>
        contrasena is { Length: 6 } && contrasena.All(char.IsAsciiDigit);

    /// <summary>
    /// La contraseña del enlace de una visita; si aún no tiene (enlaces de antes), se crea y se
    /// guarda (se sincroniza con los demás dispositivos).
    /// </summary>
    public static string Contrasena(string congregacion, string mes, Func<string, string> leer, Action<string, string> guardar)
    {
        string clave = ClaveContrasena(congregacion, mes);
        string contrasena = (leer(clave) ?? "").Trim();

        if (!ContrasenaValida(contrasena))
        {
            contrasena = NuevaContrasena();
            guardar(clave, contrasena);
        }

        return contrasena;
    }

    /// <summary>¿Es la contraseña? Solo cuentan las cifras (sin espacios) y se compara sin atajos.</summary>
    public static bool ContrasenaCorrecta(string? escrita, string? contrasena)
    {
        string limpia = new string((escrita ?? "").Where(char.IsAsciiDigit).ToArray());

        return ContrasenaValida(contrasena)
               && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(limpia), Encoding.ASCII.GetBytes(contrasena!));
    }

    /// <summary>
    /// La marca (cookie) de un dispositivo que ya escribió la contraseña de ese enlace: depende
    /// del código y de la contraseña (si cambia la contraseña, deja de valer).
    /// </summary>
    public static string MarcaAcceso(string codigo, string contrasena)
    {
        byte[] firma = HMACSHA256.HashData(Encoding.UTF8.GetBytes(contrasena), Encoding.UTF8.GetBytes("programa:" + codigo));

        return Convert.ToBase64String(firma).TrimEnd('=').Replace('+', '-').Replace('/', '_')[..32];
    }

    /// <summary>El enlace y su contraseña, para un correo (HTML).</summary>
    public static string EnlaceHtml(string enlace, string? contrasena) =>
        ProgramaWeb.EnlaceHtml(enlace)
        + (ContrasenaValida(contrasena) ? $"<br>Contraseña: <b>{contrasena}</b>" : "");

    /// <summary>El enlace y su contraseña, en texto (para copiarlos).</summary>
    public static string EnlaceTexto(string enlace, string? contrasena) =>
        enlace + (ContrasenaValida(contrasena) ? Environment.NewLine + "Contraseña: " + contrasena : "");


    // ---- Cambios por dato ----

    /// <summary>Las listas y el dato que identifica cada elemento (las demás se ponen enteras).</summary>
    public static readonly IReadOnlyDictionary<string, string> Claves = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["comidas"] = "dia",
        ["predicacion"] = "franja",
        ["pastoreo"] = "_id",
        ["asuntos"] = "_id",
        ["sc"] = "_id",
        ["esposa"] = "_id",
    };

    private const int MaxPasos = 8;

    private const int MaxCambios = 300;

    /// <summary>
    /// Aplica las operaciones a lo guardado; las que no se pueden (un elemento que otro ya ha
    /// quitado, una ruta mal formada) se saltan. Devuelve cuántas se han aplicado.
    /// </summary>
    public static int Aplicar(JsonObject datos, JsonArray cambios)
    {
        int aplicados = 0;

        foreach (JsonNode? cambio in cambios.Take(MaxCambios))
        {
            if (cambio is JsonObject op && AplicarUno(datos, op))
            {
                aplicados++;
            }
        }

        return aplicados;
    }

    private static bool AplicarUno(JsonObject datos, JsonObject op)
    {
        try
        {
            if (op["poner"] is JsonArray rutaPoner)
            {
                return Poner(datos, rutaPoner, op["valor"]);
            }

            if (op["anadir"] is JsonArray rutaAnadir && op["valor"] is JsonObject elemento)
            {
                return Anadir(datos, rutaAnadir, elemento);
            }

            if (op["quitar"] is JsonArray rutaQuitar && op["k"]?.GetValue<string>() is { } k)
            {
                return Quitar(datos, rutaQuitar, k, Texto(op["v"]));
            }
        }
        catch (Exception)
        {
            // Una operación rara no estropea las demás.
        }

        return false;
    }

    private static bool Poner(JsonObject datos, JsonArray ruta, JsonNode? valor)
    {
        if (ruta.Count == 0 || ruta.Count > MaxPasos)
        {
            return false;
        }

        // «version» no se toca: dice cómo leer lo demás.
        if (ruta.Count == 1 && Texto(ruta[0]) == "version")
        {
            return false;
        }

        JsonNode? contenedor = Recorrer(datos, ruta, ruta.Count - 1, crear: true);

        if (contenedor is JsonObject objeto && ruta[^1] is JsonValue paso && paso.TryGetValue(out string? nombre) && nombre.Length > 0)
        {
            objeto[nombre] = valor?.DeepClone();
            return true;
        }

        return false;
    }

    private static bool Anadir(JsonObject datos, JsonArray ruta, JsonObject elemento)
    {
        if (ruta.Count == 0 || ruta.Count > MaxPasos)
        {
            return false;
        }

        JsonNode? lista = Recorrer(datos, ruta, ruta.Count, crear: true, ultimoEsLista: true);

        if (lista is not JsonArray array)
        {
            return false;
        }

        // El mismo elemento (otra página ya lo había añadido): se cambia, no se repite.
        string? k = Claves.TryGetValue(Texto(ruta[^1]), out string? clave) ? clave : null;
        string? v = k is null ? null : Texto(elemento[k]);
        JsonNode? igual = k is null || string.IsNullOrEmpty(v) ? null : array.FirstOrDefault(e => e is JsonObject o && Texto(o[k]) == v);

        if (igual is not null)
        {
            array[array.IndexOf(igual)] = elemento.DeepClone();
        }
        else
        {
            array.Add(elemento.DeepClone());
        }

        return true;
    }

    private static bool Quitar(JsonObject datos, JsonArray ruta, string k, string v)
    {
        if (ruta.Count == 0 || ruta.Count > MaxPasos)
        {
            return false;
        }

        if (Recorrer(datos, ruta, ruta.Count, crear: false) is not JsonArray array)
        {
            return false;
        }

        var quitar = array.Where(e => e is JsonObject o && Texto(o[k]) == v).ToList();

        foreach (JsonNode? elemento in quitar)
        {
            array.Remove(elemento);
        }

        return quitar.Count > 0;
    }

    // El nodo al que lleva la ruta hasta «pasos» pasos (los que faltan, se crean si «crear»): un
    // nombre entra en un objeto; un {k, v}, en el elemento de la lista con esa clave (si no está y
    // su clave no es «_id», como el día de una comida, se crea).
    private static JsonNode? Recorrer(JsonObject raiz, JsonArray ruta, int pasos, bool crear, bool ultimoEsLista = false)
    {
        JsonNode actual = raiz;

        for (int i = 0; i < pasos; i++)
        {
            JsonNode? paso = ruta[i];
            bool siguienteEsLista = i + 1 < pasos ? ruta[i + 1] is JsonObject : ultimoEsLista && i + 1 == pasos;

            if (paso is JsonValue valor && valor.TryGetValue(out string? nombre) && nombre.Length > 0)
            {
                if (actual is not JsonObject objeto)
                {
                    return null;
                }

                JsonNode? hijo = objeto[nombre];

                if (hijo is null)
                {
                    if (!crear)
                    {
                        return null;
                    }

                    hijo = siguienteEsLista ? new JsonArray() : new JsonObject();
                    objeto[nombre] = hijo;
                }

                actual = hijo;
            }
            else if (paso is JsonObject selector && Texto(selector["k"]) is { Length: > 0 } k)
            {
                if (actual is not JsonArray lista)
                {
                    return null;
                }

                string v = Texto(selector["v"]);
                JsonNode? elemento = lista.FirstOrDefault(e => e is JsonObject o && Texto(o[k]) == v);

                if (elemento is null)
                {
                    if (!crear || k == "_id" || v.Length == 0)
                    {
                        return null;
                    }

                    elemento = new JsonObject { [k] = v };
                    lista.Add(elemento);
                }

                actual = elemento;
            }
            else
            {
                return null;
            }
        }

        return actual;
    }

    // Un valor como texto («» si no es un valor sencillo).
    private static string Texto(JsonNode? nodo) =>
        nodo is JsonValue valor
            ? valor.TryGetValue(out string? texto) ? texto : valor.ToJsonString().Trim('"')
            : "";

    /// <summary>
    /// Pone una «_id» a los elementos de las listas que se identifican así y no la tienen (lo
    /// guardado antes de esta versión), para que todas las páginas los llamen igual. Devuelve
    /// si ha puesto alguna.
    /// </summary>
    public static bool AsegurarIds(JsonObject datos)
    {
        bool puestas = false;

        void Lista(JsonNode? nodo)
        {
            if (nodo is not JsonArray lista)
            {
                return;
            }

            foreach (JsonObject elemento in lista.OfType<JsonObject>())
            {
                if (Texto(elemento["_id"]).Length == 0)
                {
                    elemento["_id"] = NuevoId();
                    puestas = true;
                }
            }
        }

        Lista(datos["pastoreo"]);
        Lista(datos["asuntos"]);

        if (datos["predicacion"] is JsonArray salidas)
        {
            foreach (JsonObject salida in salidas.OfType<JsonObject>())
            {
                Lista(salida["sc"]);
                Lista(salida["esposa"]);
            }
        }

        // Los asuntos de antes eran solo el texto: ahora, con quién lo propone y su «_id».
        if (datos["asuntos"] is JsonArray asuntos)
        {
            for (int i = 0; i < asuntos.Count; i++)
            {
                if (asuntos[i] is JsonValue texto && texto.TryGetValue(out string? t))
                {
                    asuntos[i] = new JsonObject { ["texto"] = t, ["propone"] = "", ["_id"] = NuevoId() };
                    puestas = true;
                }
            }
        }

        return puestas;
    }

    public static string NuevoId() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
}
