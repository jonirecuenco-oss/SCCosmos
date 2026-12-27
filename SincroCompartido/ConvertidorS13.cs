using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Data;
using iText.Kernel.Pdf.Canvas.Parser.Listener;

using Path = System.IO.Path;

namespace SCCosmos.Sincro;

// ============================================================
// CONVERSOR DE REGISTROS DE TERRITORIOS (S-13)
//
// Lee el formulario oficial «Registro de asignación de territorio»
// (S-13-S) sea cual sea el reparto de sus columnas, los registros con
// un territorio por página y los tableros de control en Excel.
//
// De cada territorio se queda la ÚLTIMA asignación, salvo en el Excel y el Word del
// formulario oficial y en los PDF con la columna «Tipo» o con el número arriba de su
// casilla, que dan todas (un registro por asignación). Al convertir una carpeta con varios registros (Fusionar) queda
// una por territorio; con uno solo, lo que dé ese.
// ============================================================

public sealed class TerritorioS13
{
    // Los nombres del JSON coinciden con los de la clase TerritorioJSON
    // que importa la aplicación.
    [JsonPropertyName("Nombre")]
    public string Nombre { get; set; } = "";

    [JsonPropertyName("UltimaFechaCompletado")]
    public string UltimaFechaCompletado { get; set; } = "";

    [JsonPropertyName("AsignadoA")]
    public string AsignadoA { get; set; } = "";

    [JsonPropertyName("FechaAsignado")]
    public string FechaAsignado { get; set; } = "";

    [JsonPropertyName("FechaCompletado")]
    public string FechaCompletado { get; set; } = "";

    [JsonIgnore]
    public string Area { get; set; } = "";

    [JsonIgnore]
    public string Localidad { get; set; } = "";
}


public sealed class ResultadoConversionS13
{
    public List<TerritorioS13> Territorios { get; set; } = new();

    public List<string> Archivos { get; set; } = new();

    public List<OmitidoS13> Omitidos { get; set; } = new();

    public int Paginas { get; set; }
}


public sealed class OmitidoS13
{
    public string Archivo { get; set; } = "";
    public string Motivo { get; set; } = "";
}


public static partial class ConvertidorS13
{
    // ========================================================
    // FECHAS
    // ========================================================

    private static readonly Dictionary<string, int> MesesEs =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["ene"] = 1, ["feb"] = 2, ["mar"] = 3, ["abr"] = 4,
            ["may"] = 5, ["jun"] = 6, ["jul"] = 7, ["ago"] = 8,
            ["sep"] = 9, ["sept"] = 9, ["set"] = 9, ["oct"] = 10,
            ["nov"] = 11, ["dic"] = 12,
        };

    private static readonly Regex FechaNumerica = new(
        @"^\d{1,2}\s*[/\-.]\s*\d{1,2}\s*[/\-.]\s*\d{2,4}$");

    private static readonly Regex FechaMesAnio = new(
        @"^(\d{1,2})\s*[/\-.]\s*(\d{2}|\d{4})$");

    private static readonly Regex FechaTexto = new(
        @"^(\d{1,2})\s*[-\s]\s*([a-zA-Záéíóúñ]{3,10})\.?\s*[-\s,]\s*(\d{2,4})$",
        RegexOptions.IgnoreCase);


    private static int AnioCompleto(int anio)
    {
        if (anio < 100)
        {
            return anio <= 40 ? 2000 + anio : 1900 + anio;
        }

        // Erratas habituales: 3025 en lugar de 2025, 2926 en lugar de 2026.
        return anio > 2100 ? 2000 + anio % 100 : anio;
    }


    public static bool EsFecha(string texto)
    {
        string t = (texto ?? "").Trim().TrimEnd('*');

        if (t.Length == 0)
        {
            return false;
        }

        return FechaNumerica.IsMatch(t)
            || FechaMesAnio.IsMatch(t)
            || FechaTexto.IsMatch(t);
    }


    public static string NormalizarFecha(string texto)
    {
        string t = (texto ?? "").Trim().TrimEnd('*');

        if (t.Length == 0)
        {
            return "";
        }

        if (FechaNumerica.IsMatch(t))
        {
            var partes = Regex.Split(t, @"\s*[/\-.]\s*");

            if (partes.Length == 3
                && int.TryParse(partes[0], out int dia)
                && int.TryParse(partes[1], out int mes)
                && int.TryParse(partes[2], out int anio))
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:00}/{1:00}/{2:0000}",
                    dia,
                    mes,
                    AnioCompleto(anio));
            }
        }

        var m = FechaTexto.Match(t);

        if (m.Success
            && int.TryParse(m.Groups[1].Value, out int diaTexto)
            && int.TryParse(m.Groups[3].Value, out int anioTexto))
        {
            string nombreMes = m.Groups[2].Value.ToLowerInvariant();

            if (MesesEs.TryGetValue(nombreMes, out int mes))
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:00}/{1:00}/{2:0000}",
                    diaTexto,
                    mes,
                    AnioCompleto(anioTexto));
            }
        }

        var mm = FechaMesAnio.Match(t);

        if (mm.Success
            && int.TryParse(mm.Groups[1].Value, out int mesNum)
            && int.TryParse(mm.Groups[2].Value, out int anioNum))
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:00}/{1:0000}",
                mesNum,
                AnioCompleto(anioNum));
        }

        return t;
    }


    private static int ClaveFecha(string texto)
    {
        string normal = NormalizarFecha(texto);

        var m = Regex.Match(normal, @"^(\d{2})/(\d{2})/(\d{4})$");

        if (m.Success)
        {
            return int.Parse(m.Groups[3].Value) * 10000
                + int.Parse(m.Groups[2].Value) * 100
                + int.Parse(m.Groups[1].Value);
        }

        m = Regex.Match(normal, @"^(\d{2})/(\d{4})$");

        if (m.Success)
        {
            return int.Parse(m.Groups[2].Value) * 10000
                + int.Parse(m.Groups[1].Value) * 100;
        }

        return 0;
    }


    private static string Plano(string texto)
    {
        string descompuesto = (texto ?? "").ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);

        var sb = new StringBuilder();

        foreach (char c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c)
                != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Trim();
    }


    private static readonly HashSet<string> Etiquetas = new(StringComparer.OrdinalIgnoreCase)
    {
        "entregado", "devuelto", "fecha", "asignado", "asignó", "asigno",
        "completó", "completo", "completado", "completa", "el:", "el",
        "en", "que", "se", "de", "del", "territorio", "terr.", "num.",
        "última", "ultima", "año", "ano", "servicio", "asignación",
        "registro", "aún", "aun", "no", "pendiente", "sin", "asignar",
        "devuelta", "entregada", "ene", "feb", "mar", "abr", "may",
        "jun", "jul", "ago", "sep", "sept", "set", "oct", "nov", "dic",
    };


    private static bool EsNombre(string texto)
    {
        string t = (texto ?? "").Trim();

        if (t.Length == 0 || EsFecha(t))
        {
            return false;
        }

        if (Regex.IsMatch(t, @"^[\d\W_]+$"))
        {
            return false;
        }

        if (Etiquetas.Contains(Plano(t).Trim(':', '.')))
        {
            return false;
        }

        return Regex.IsMatch(t, "[A-Za-zÁÉÍÓÚÜÑáéíóúüñ]");
    }


    // ========================================================
    // API
    // ========================================================

    public static ResultadoConversionS13 ConvertirCarpeta(string carpeta)
    {
        var resultado = new ResultadoConversionS13();

        if (!Directory.Exists(carpeta))
        {
            return resultado;
        }

        var archivos = Directory
            .EnumerateFiles(carpeta, "*", SearchOption.AllDirectories)
            .Where(EsArchivoDeTerritorios)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToList();

        resultado.Archivos = archivos
            .Select(Path.GetFileName)
            .ToList();

        var territorios = new Dictionary<string, TerritorioS13>(
            StringComparer.OrdinalIgnoreCase);

        var orden = new List<string>();
        var leidos = new List<List<TerritorioS13>>();

        // El Word, al final, y solo si no está el mismo documento en PDF o en Excel.
        var conTexto = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string ruta in archivos.OrderBy(EsWord))
        {
            if (EsWord(ruta) && conTexto.Contains(Path.ChangeExtension(ruta, null)))
            {
                continue;
            }

            List<TerritorioS13> lista;

            try
            {
                lista = LeerArchivo(ruta);
            }
            catch (Exception ex)
            {
                resultado.Omitidos.Add(new OmitidoS13
                {
                    Archivo = Path.GetFileName(ruta),
                    Motivo = "no se pudo leer (" + ex.Message + ")",
                });

                continue;
            }

            if (lista.Count == 0)
            {
                resultado.Omitidos.Add(new OmitidoS13
                {
                    Archivo = Path.GetFileName(ruta),
                    Motivo = "no se reconoce el registro de territorios",
                });

                continue;
            }

            // El formulario de Word en blanco (solo los números), junto a los registros.
            if (EsWord(ruta) && leidos.Count > 0 && lista.All(t => t.AsignadoA.Length + t.FechaAsignado.Length + t.UltimaFechaCompletado.Length == 0))
            {
                continue;
            }

            leidos.Add(lista);
            conTexto.Add(Path.ChangeExtension(ruta, null));
        }

        // Un solo registro, con todas sus asignaciones: igual que al elegir el archivo.
        if (leidos.Count == 1)
        {
            resultado.Territorios = ComponerNombres(leidos[0]);
            return resultado;
        }

        foreach (var territorio in leidos.SelectMany(lista => lista))
        {
            Fusionar(territorios, orden, territorio);
        }

        // Los nombres se componen una vez, al final («1 Cedrillas»): si cada archivo ya los
        // trajera compuestos, la zona saldría dos veces («1 Cedrillas Cedrillas»).
        resultado.Territorios = ComponerNombres(orden.Select(clave => territorios[clave]));
        return resultado;
    }


    public static List<TerritorioS13> ConvertirArchivo(string ruta)
    {
        // El PDF, con el nombre compuesto («1 Cedrillas»); el Excel, como lo trae.
        return Path.GetExtension(ruta).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? ComponerNombres(LeerArchivo(ruta))
            : LeerArchivo(ruta);
    }


    // Lo que trae un archivo, sin componer los nombres (el número y, aparte, la zona).
    private static List<TerritorioS13> LeerArchivo(string ruta)
    {
        string extension = Path.GetExtension(ruta).ToLowerInvariant();

        if (extension == ".xlsx" || extension == ".xlsm")
        {
            return ConvertirExcel(ruta);
        }

        if (extension == ".pdf")
        {
            return LeerPdf(ruta);
        }

        if (EsWord(ruta))
        {
            return ConvertirWord(ruta);
        }

        return new List<TerritorioS13>();
    }


    private static bool EsWord(string ruta) =>
        Path.GetExtension(ruta).Equals(".docx", StringComparison.OrdinalIgnoreCase);


    /// <summary>¿El nombre del archivo sugiere un registro de territorios?</summary>
    public static bool EsArchivoDeTerritorios(string ruta)
    {
        string nombre = Path.GetFileName(ruta).ToLowerInvariant();
        string extension = Path.GetExtension(nombre);

        // («~$…» es el aviso de que Word lo tiene abierto.)
        if (extension is not (".pdf" or ".xlsx" or ".xlsm" or ".docx") || nombre.StartsWith("~$"))
        {
            return false;
        }

        if (nombre.Contains("territorios para") || nombre.Contains("para predicar"))
        {
            return false;
        }

        return nombre.Contains("s-13")
            || nombre.Contains("s13")
            || nombre.Contains("territor");
    }


    // El mismo territorio en varias páginas o archivos: la zona y el número.
    private static string ClaveDeTerritorio(TerritorioS13 territorio) =>
        (territorio.Area ?? "").Trim() + "|" + territorio.Nombre;


    private static void Fusionar(
        Dictionary<string, TerritorioS13> territorios,
        List<string> orden,
        TerritorioS13 nuevo)
    {
        string clave = ClaveDeTerritorio(nuevo);

        if (!territorios.TryGetValue(clave, out var anterior))
        {
            territorios[clave] = nuevo;
            orden.Add(clave);
            return;
        }

        if (ClaveFecha(nuevo.FechaAsignado) > ClaveFecha(anterior.FechaAsignado))
        {
            string ultima = anterior.UltimaFechaCompletado;

            territorios[clave] = nuevo;

            if (ClaveFecha(ultima) > ClaveFecha(nuevo.UltimaFechaCompletado))
            {
                nuevo.UltimaFechaCompletado = ultima;
            }
        }
        else if (ClaveFecha(nuevo.UltimaFechaCompletado)
                 > ClaveFecha(anterior.UltimaFechaCompletado))
        {
            anterior.UltimaFechaCompletado = nuevo.UltimaFechaCompletado;
        }

        if (string.IsNullOrWhiteSpace(territorios[clave].AsignadoA)
            && !string.IsNullOrWhiteSpace(anterior.AsignadoA))
        {
            territorios[clave].AsignadoA = anterior.AsignadoA;
        }
    }


    // «NEGOCIOS-1-…»: en el documento no cabe el número entero. Varios seguidos con el mismo nombre son
    // territorios distintos; con el nombre entero o con la zona cortada («T-1-CEDRI…»), uno que sigue debajo.
    private static bool EsNumeroCortado(string nombre) => Regex.IsMatch(nombre, @"\d-…$");


    private static List<TerritorioS13> ComponerNombres(IEnumerable<TerritorioS13> territorios)
    {
        var resultado = new List<TerritorioS13>();

        foreach (var t in territorios)
        {

            // Formato: «1 Cedrillas» (número y, si la hay, la zona o la
            // localidad).
            string sufijo = (t.Area ?? "").Trim();

            if (sufijo.Length == 0)
            {
                sufijo = (t.Localidad ?? "").Trim();
            }

            // «NEGOCIOS-2», en la página de «NEGOCIOS», ya la lleva.
            t.Nombre = sufijo.Length > 0 && !Plano(t.Nombre).Contains(Plano(sufijo))
                ? t.Nombre + " " + NormalizarZona(sufijo)
                : t.Nombre;

            resultado.Add(t);
        }

        return resultado;
    }


    /// <summary>
    /// Pone en minúsculas las partículas y capitaliza las zonas escritas
    /// en mayúsculas («CEDRILLAS» → «Cedrillas»).
    /// </summary>
    internal static string NormalizarZona(string texto)
    {
        string limpio = string.Join(" ",
            (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (limpio.Length == 0)
        {
            return "";
        }

        bool todoMayusculas = limpio == limpio.ToUpperInvariant();

        if (!todoMayusculas)
        {
            return limpio;
        }

        var cultura = CultureInfo.GetCultureInfo("es-ES");

        var particulas = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "de", "del", "la", "las", "los", "y", "el",
        };

        var palabras = limpio.ToLower(cultura)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);

        for (int i = 0; i < palabras.Length; i++)
        {
            // Las partículas, en minúscula salvo al empezar o tras « - » («Las Moreras - La Cañada»).
            if (i > 0 && palabras[i - 1] != "-" && particulas.Contains(palabras[i]))
            {
                continue;
            }

            // Cada parte de un nombre con guion, también («SANCTI-SPIRITU» → «Sancti-Spiritu»).
            palabras[i] = string.Join("-", palabras[i]
                .Split('-')
                .Select(parte => parte.Length > 0
                    ? char.ToUpper(parte[0], cultura) + parte.Substring(1)
                    : parte));
        }

        return string.Join(" ", palabras);
    }


    public static string GenerarJson(List<TerritorioS13> territorios)
    {
        var opciones = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder
                .UnsafeRelaxedJsonEscaping,
        };

        return JsonSerializer.Serialize(territorios, opciones);
    }


    /// <summary>Guarda el JSON en la carpeta (con copia .bak).</summary>
    public static string GuardarJson(
        List<TerritorioS13> territorios,
        string carpeta,
        string nombreArchivo = "datos_s13.json")
    {
        string ruta = Path.Combine(carpeta, nombreArchivo);

        if (File.Exists(ruta))
        {
            try
            {
                File.Copy(ruta, ruta + ".bak", true);
            }
            catch
            {
            }
        }

        File.WriteAllText(
            ruta,
            GenerarJson(territorios),
            new UTF8Encoding(false));

        return ruta;
    }
}
