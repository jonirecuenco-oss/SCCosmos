using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SCCosmos.Sincro;

// ============================================================
// S-13 · LECTURA DEL WORD
//
// El formulario oficial en Word (.docx), sin dependencias externas (ZIP +
// XML). En cada página: una tabla con el año de servicio, la zona en un
// párrafo (si la ponen) y la tabla de los territorios, con los nombres en una
// fila y sus fechas en la de debajo. Cada tabla se pasa a una hoja como las
// del Excel y la lee el mismo código (ConvertirRegistroExcel).
// ============================================================

public static partial class ConvertidorS13
{
    private static readonly XNamespace EspacioWord =
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private static readonly XName SoloProgramasAntiguos =
        XName.Get("Fallback", "http://schemas.openxmlformats.org/markup-compatibility/2006");


    private static List<TerritorioS13> ConvertirWord(string ruta)
    {
        XDocument documento;

        using (ZipArchive zip = ZipFile.OpenRead(ruta))
        {
            ZipArchiveEntry entrada = zip.GetEntry("word/document.xml")
                ?? throw new InvalidDataException("No es un documento de Word (.docx).");

            using Stream flujo = entrada.Open();
            documento = XDocument.Load(flujo);
        }

        // Los cuadros de texto van dos veces: la segunda es para programas antiguos.
        foreach (XElement repetido in documento.Descendants(SoloProgramasAntiguos).ToList())
        {
            repetido.Remove();
        }

        XName tabla = EspacioWord + "tbl";
        XName parrafo = EspacioWord + "p";

        var hojas = new List<Dictionary<Posicion, string>>();
        string zona = "";
        bool zonaNueva = false;
        bool hayTerritorios = false;
        int ultimoNumero = 0;
        int anio = 0;
        List<CeldaWord> aMedias = null;
        string anterior = "";
        int repetidos = 1;

        foreach (XElement elemento in documento.Descendants()
                     .Where(e => (e.Name == tabla || e.Name == parrafo)
                                 && !e.Ancestors(tabla).Any()
                                 && !e.Ancestors(parrafo).Any()))
        {
            if (elemento.Name == parrafo)
            {
                if (ZonaDelParrafo(TextoWord(elemento)) is { Length: > 0 } nueva)
                {
                    zona = nueva;
                    zonaNueva = true;
                }

                continue;
            }

            List<List<CeldaWord>> filas = elemento.Elements(EspacioWord + "tr").Select(FilaWord).Where(f => f.Count > 0).ToList();

            if (filas.Count == 0)
            {
                continue;
            }

            if (Plano(filas[0][0].Texto).Contains("servicio"))
            {
                anio = AnioDeServicio(string.Join(" ", filas[0].Skip(1).Select(c => c.Texto)));
                continue;
            }

            // La cabecera. Una tabla que sigue en otra página puede no repetirla, pero tiene sus columnas:
            // el número, la última fecha y al menos una asignación, unida sobre sus dos fechas.
            int cabecera = filas.Take(3).ToList().FindIndex(f => EsCabeceraDeNumero(f[0].Texto) && f.Any(c => Plano(c.Texto).Contains("asignado")));
            int primera = cabecera + 1;

            if (cabecera >= 0)
            {
                hayTerritorios = true;

                if (primera < filas.Count && filas[primera].Any(c => Plano(c.Texto).Contains("fecha")))
                {
                    primera++;
                }
            }
            else if (!hayTerritorios && !filas.Any(f => f.Count >= 3 && Numero(f[0].Texto) > 0 && f[2].Ancho > 1))
            {
                continue;
            }

            List<List<CeldaWord>> datos = filas.Skip(primera).ToList();

            // La página cortó un territorio: aquí siguen los mismos textos y vienen sus fechas.
            if (aMedias != null && datos.Count > 0)
            {
                List<CeldaWord> resto = datos[0];
                datos[0] = aMedias.Select((c, i) => c with { Texto = Unir(c.Texto, i < resto.Count ? resto[i].Texto : "") }).ToList();
            }

            aMedias = null;

            // Otra página sin zona escrita sigue con la de antes, salvo que los números empiecen de nuevo.
            int primero = datos.Select(f => Numero(f[0].Texto)).FirstOrDefault(n => n > 0);

            if (!zonaNueva && primero > 0 && primero <= ultimoNumero)
            {
                zona = "";
            }

            zonaNueva = false;

            Dictionary<Posicion, string> hoja = NuevaHoja(anio, datos.Select(f => f.Count).DefaultIfEmpty(0).Max());
            int fila = 4;

            for (int i = 0; i < datos.Count; i++)
            {
                List<CeldaWord> nombres = datos[i];

                if (nombres[0].Texto.Length == 0 || EsCabeceraDeNumero(nombres[0].Texto))
                {
                    continue;
                }

                var fechas = new List<CeldaWord>();

                if (i + 1 < datos.Count && datos[i + 1][0].Texto.Length == 0)
                {
                    fechas = datos[++i];
                }
                else if (i + 1 == datos.Count && primera + datos.Count > 2)
                {
                    aMedias = nombres;
                    break;
                }

                string territorio = nombres[0].Texto;

                repetidos = territorio == anterior && EsNumeroCortado(anterior) ? repetidos + 1 : 1;
                anterior = territorio;

                if (repetidos > 1)
                {
                    territorio += $" ({repetidos})";
                }
                else if (Numero(territorio) > 0)
                {
                    ultimoNumero = Numero(territorio);

                    if (zona.Length > 0)
                    {
                        territorio += " " + NormalizarZona(zona);
                    }
                }

                Poner(hoja, fila, 1, territorio);
                Poner(hoja, fila, 2, nombres.Count > 1 ? FechasWord(nombres[1].Texto).LastOrDefault() ?? "" : "");

                // Cada asignación, con las fechas que tiene debajo.
                for (int c = 2; c < nombres.Count; c++)
                {
                    (string asignado, string completado) = FechasDebajo(nombres[c], fechas);

                    Poner(hoja, fila, 2 * c - 1, nombres[c].Texto);
                    Poner(hoja, fila + 1, 2 * c - 1, asignado);
                    Poner(hoja, fila + 1, 2 * c, completado);
                }

                fila += 2;
            }

            hojas.Add(hoja);
        }

        return ConvertirRegistroExcel(hojas);
    }


    // Una celda: su texto, la columna en la que empieza y cuántas ocupa.
    private sealed record CeldaWord(string Texto, int Columna, int Ancho);


    // Las dos fechas de una asignación: cuándo se asignó y cuándo se completó. Con una sola, cuál es se sabe
    // por el lado en el que está. Hay documentos con las dos en la misma celda.
    private static (string Asignado, string Completado) FechasDebajo(CeldaWord nombre, List<CeldaWord> fechas)
    {
        var suyas = fechas
            .Where(f => f.Columna >= nombre.Columna && f.Columna < nombre.Columna + nombre.Ancho)
            .SelectMany(f => FechasWord(f.Texto).Select(fecha => (Fecha: fecha, f.Columna)))
            .ToList();

        return suyas.Count switch
        {
            0 => ("", ""),
            1 => nombre.Ancho > 1 && suyas[0].Columna >= nombre.Columna + nombre.Ancho / 2
                ? ("", suyas[0].Fecha)
                : (suyas[0].Fecha, ""),
            _ => (suyas[0].Fecha, suyas[^1].Fecha)
        };
    }


    // Una hoja con los títulos del formulario oficial, para leerla como las del Excel: «celdas» es lo que
    // ocupa la fila de los nombres (el número, la última fecha y las asignaciones).
    private static Dictionary<Posicion, string> NuevaHoja(int anio, int celdas)
    {
        var hoja = new Dictionary<Posicion, string>();

        Poner(hoja, 1, 1, "Año de servicio:");
        Poner(hoja, 1, 2, anio.ToString(CultureInfo.InvariantCulture));
        Poner(hoja, 2, 1, "Núm. de terr.");
        Poner(hoja, 2, 2, "Última fecha en que se completó");

        for (int c = 2; c < celdas; c++)
        {
            Poner(hoja, 2, 2 * c - 1, "Asignado a");
            Poner(hoja, 3, 2 * c - 1, "Fecha en que se asignó");
            Poner(hoja, 3, 2 * c, "Fecha en que se completó");
        }

        return hoja;
    }


    private static void Poner(Dictionary<Posicion, string> hoja, int fila, int columna, string texto)
    {
        if (texto.Length > 0)
        {
            hoja[new Posicion { Fila = fila, Columna = columna }] = texto;
        }
    }


    private static List<CeldaWord> FilaWord(XElement fila)
    {
        var celdas = new List<CeldaWord>();
        int columna = 0;

        foreach (XElement celda in fila.Elements(EspacioWord + "tc"))
        {
            string ancho = (string)celda.Element(EspacioWord + "tcPr")?.Element(EspacioWord + "gridSpan")?.Attribute(EspacioWord + "val");
            int columnas = int.TryParse(ancho, out int n) && n > 1 ? n : 1;

            celdas.Add(new CeldaWord(TextoWord(celda), columna, columnas));
            columna += columnas;
        }

        return celdas;
    }


    private static string TextoWord(XElement elemento) =>
        Regex.Replace(
            string.Concat(elemento.Descendants().Select(e =>
                e.Name == EspacioWord + "t" ? e.Value
                : e.Name == EspacioWord + "tab" || e.Name == EspacioWord + "br" || e.Name == EspacioWord + "p" ? " "
                : "")),
            @"\s+",
            " ").Trim();


    private static string Unir(string a, string b) =>
        a.Length == 0 || b.Length == 0 || a.EndsWith('-') ? a + b : a + " " + b;


    private static int Numero(string territorio) =>
        Regex.Match(territorio, @"^(\d{1,4})[A-Za-z]?$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;


    // «25/26», «2024-25», «2024/2025» o «2026»: el año en que acaba.
    private static int AnioDeServicio(string texto)
    {
        Match m = Regex.Match(texto, @"(\d{4}|\d{2})(?!.*\d)");
        return m.Success ? AnioCompleto(int.Parse(m.Value)) : 0;
    }


    // «CENTRO», encima de la tabla (a veces, en el mismo párrafo que el título). Ni la nota del pie
    // («*Cuando comience una nueva página…») ni el año de servicio.
    private static string ZonaDelParrafo(string texto)
    {
        string zona = Regex.Replace(texto, @"registro\s+de\s+asignaci[oó]n\s+de\s+territorios?", " ", RegexOptions.IgnoreCase).Trim();

        if (zona.StartsWith('*') || Plano(zona).Contains("servicio"))
        {
            return "";
        }

        zona = Regex.Replace(zona, @"^territorios?\s+(de\s+)?", "", RegexOptions.IgnoreCase).Trim(' ', '.', ':', '-');

        return zona.Length <= 50 && zona.Count(char.IsLetter) >= 3 ? zona : "";
    }


    // Las fechas de una celda. «Marzo 25», sin el día, es «03/2025», como «3/25».
    private static List<string> FechasWord(string texto)
    {
        string t = texto.Trim();

        if (t.Length == 0 || EsFecha(t))
        {
            return t.Length == 0 ? new List<string>() : new List<string> { t };
        }

        Match m = Regex.Match(t, @"^(\p{L}{3,10})\.?\s*(?:de\s+|[/\-]\s*)?(\d{4}|\d{2})$", RegexOptions.IgnoreCase);

        if (m.Success && MesesEs.TryGetValue(m.Groups[1].Value[..3], out int mes))
        {
            return new List<string> { string.Format(CultureInfo.InvariantCulture, "{0:00}/{1:0000}", mes, AnioCompleto(int.Parse(m.Groups[2].Value))) };
        }

        return Regex.Matches(t, @"\d{1,2}\s?[/\-.]\s?\d{1,2}\s?[/\-.]\s?(\d{4}|\d{2})(?!\d)").Select(f => f.Value).ToList();
    }
}
