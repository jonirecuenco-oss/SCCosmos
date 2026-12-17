#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using iText.Forms;
using iText.Forms.Fields;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using Trozo = SCCosmos.Sincro.ConvertidorContactos.Trozo;

namespace SCCosmos.Sincro;

/// <summary>
/// La S-88 (Registro de asistencia a las reuniones de congregación) en PDF: el formulario
/// oficial rellenable, por sus campos, o el mismo impreso a PDF, por la posición del texto.
/// Trae dos años de servicio de las reuniones de entre semana y del fin de semana: por
/// mes, el número de reuniones y la asistencia total. La tarjeta (tres años, con los meses
/// abreviados, y cada reunión en una cara) también se lee.
/// </summary>
public static class ConvertidorS88
{
    public const string EntreSemana = "EntreSemana";

    public const string FinDeSemana = "FinDeSemana";

    /// <summary>Un mes («yyyy-MM») de una reunión: cuántas hubo y la asistencia total.</summary>
    public sealed record Dato(string Mes, string Tipo, int? Reuniones, int? Asistencia);

    // Los meses del año de servicio, de septiembre a agosto.
    private static readonly string[] Meses =
    {
        "septiembre", "octubre", "noviembre", "diciembre", "enero", "febrero",
        "marzo", "abril", "mayo", "junio", "julio", "agosto"
    };

    /// <summary>La asistencia que trae la S-88 (vacío si no se encuentra ninguna).</summary>
    public static List<Dato> Leer(string ruta)
    {
        if (!Path.GetExtension(ruta).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("La S-88 tiene que ser un PDF (el formulario, relleno o impreso a PDF).");
        }

        using var lector = new PdfReader(ruta);
        lector.SetUnethicalReading(true);
        using var documento = new PdfDocument(lector);

        IDictionary<string, PdfFormField>? campos = PdfAcroForm.GetAcroForm(documento, false)?.GetAllFormFields();

        if (campos is not null && campos.ContainsKey("1-Meeting_1"))
        {
            return DeCampos(campos.ToDictionary(c => c.Key, c => (c.Value.GetValueAsString() ?? "").Trim()));
        }

        var datos = new List<Dato>();

        for (int p = 1; p <= documento.GetNumberOfPages(); p++)
        {
            var escucha = new ConvertidorContactos.EscuchaPdf();
            new PdfCanvasProcessor(escucha).ProcessPageContent(documento.GetPage(p));

            List<List<Trozo>> lineas = ConvertidorContactos.LineasPdf(escucha.Letras);
            List<Dato> deLaPagina = DeLaPagina(lineas);
            datos.AddRange(deLaPagina.Count > 0 ? deLaPagina : DeLaTarjeta(lineas));
        }

        // Lo mismo en dos páginas, una vez (con lo que traiga la primera).
        return datos
            .GroupBy(d => (d.Mes, d.Tipo))
            .Select(g => g.First())
            .ToList();
    }

    /// <summary>
    /// Los valores de los campos del formulario oficial: los bloques 1 y 2 son las reuniones
    /// de entre semana (el año de la izquierda y el de la derecha), y los 3 y 4, las del fin
    /// de semana. El mes 1 es septiembre.
    /// </summary>
    public static List<Dato> DeCampos(IReadOnlyDictionary<string, string> campos)
    {
        string Valor(string nombre) => campos.TryGetValue(nombre, out string? valor) ? valor.Trim() : "";

        var datos = new List<Dato>();

        // El año de cada bloque o, si está vacío, el del otro bloque del mismo lado. Si pusieron
        // el mismo en los dos, la izquierda es el anterior; si los pusieron al revés (el más
        // reciente a la izquierda, como en algunas), cada uno el suyo.
        var anios = new int?[5];

        for (int bloque = 1; bloque <= 4; bloque++)
        {
            anios[bloque] = Anio(Valor($"Service Year_{bloque}")) ?? Anio(Valor($"Service Year_{(bloque > 2 ? bloque - 2 : bloque + 2)}"));
        }

        foreach ((int izquierda, int derecha) in new[] { (1, 2), (3, 4) })
        {
            if (anios[izquierda] is int i && anios[derecha] is int d && i == d)
            {
                anios[izquierda] = d - 1;
            }
        }

        for (int bloque = 1; bloque <= 4; bloque++)
        {
            if (anios[bloque] is not int anio)
            {
                continue;
            }

            for (int mes = 1; mes <= 12; mes++)
            {
                Anadir(
                    datos,
                    anio,
                    mes - 1,
                    bloque <= 2 ? EntreSemana : FinDeSemana,
                    Entero(Valor($"{bloque}-Meeting_{mes}")),
                    Entero(Valor($"{bloque}-Attendance_{mes}")),
                    Decimal(Valor($"{bloque}-Average_{mes}")));
            }
        }

        return datos;
    }

    // Impresa a PDF: las partes de entre semana y del fin de semana, de arriba abajo; en
    // cada una, los dos años lado a lado; y en cada mes, sus cifras bajo los títulos de las
    // columnas («… reuniones», «… total», «… semanal»), en la que les queda más cerca (lo
    // que queda lejos de todas, como el «24» de «septiembre 24», no cuenta).
    private static List<Dato> DeLaPagina(List<List<Trozo>> lineas)
    {
        var datos = new List<Dato>();
        List<Trozo> palabras = lineas.SelectMany(l => l).ToList();
        var partes = new List<(string Tipo, float Y)>();

        foreach (List<Trozo> linea in lineas)
        {
            if (TipoDeLaLinea(linea) is { } tipo)
            {
                partes.Add((tipo, linea[0].Y));
            }
        }

        if (palabras.Count == 0 || partes.Count == 0)
        {
            return datos;
        }

        partes = partes.OrderByDescending(p => p.Y).ToList();
        float mitad = (palabras.Min(p => p.X0) + palabras.Max(p => p.X1)) / 2;

        for (int s = 0; s < partes.Count; s++)
        {
            float arriba = partes[s].Y;
            float abajo = s + 1 < partes.Count ? partes[s + 1].Y : float.MinValue;
            var lados = new List<(List<Trozo> Palabras, List<(Trozo Palabra, int Indice)> Meses, List<Trozo> Encima, int? Anio)>();

            foreach (bool derecha in new[] { false, true })
            {
                List<Trozo> lado = palabras.Where(p => p.Y < arriba - 0.5f && p.Y > abajo + 0.5f && p.X0 >= mitad == derecha).ToList();
                var meses = lado
                    .Select(p => (Palabra: p, Indice: Array.IndexOf(Meses, ConvertidorContactos.Normalizar(p.Texto))))
                    .Where(m => m.Indice >= 0)
                    .ToList();

                if (meses.Count == 0)
                {
                    lados.Add((lado, meses, new List<Trozo>(), null));
                    continue;
                }

                float primero = meses.Max(m => m.Palabra.Y);
                List<Trozo> encima = lado.Where(p => p.Y > primero + 1).OrderBy(p => p.Y).ToList();

                // El año: el más cercano por encima de los meses («2025», «2024/2025»).
                int? anio = encima
                    .Select(p => Regex.IsMatch(p.Texto.Replace(".", ""), @"^20\d\d([-/](20)?\d\d)?$") ? Anio(p.Texto) : null)
                    .FirstOrDefault(a => a is not null);

                lados.Add((lado, meses, encima, anio));
            }

            // La izquierda es el año anterior a la derecha si pusieron el mismo en los dos (al
            // revés, cada uno el suyo).
            if (lados[0].Anio is int izquierda && lados[1].Anio is int derecho && izquierda == derecho)
            {
                lados[0] = (lados[0].Palabras, lados[0].Meses, lados[0].Encima, derecho - 1);
            }

            foreach (var (lado, meses, encima, anio) in lados)
            {
                if (anio is null)
                {
                    continue;
                }

                float? Columna(params string[] titulos) =>
                    titulos
                        .Select(t => encima.Where(p => ConvertidorContactos.Normalizar(p.Texto) == t).Select(p => (float?)((p.X0 + p.X1) / 2)).FirstOrDefault())
                        .FirstOrDefault(x => x is not null);

                float?[] columnas = { Columna("reuniones", "numero", "cantidad"), Columna("total"), Columna("semanal", "promedio") };
                bool conTitulos = columnas.All(c => c is not null);
                float separacion = conTitulos
                    ? Math.Min(Math.Abs(columnas[1]!.Value - columnas[0]!.Value), Math.Abs(columnas[2]!.Value - columnas[1]!.Value))
                    : 0;

                List<float> filas = meses.Select(m => m.Palabra.Y).OrderByDescending(y => y).ToList();
                float alto = filas.Count > 1 ? ConvertidorContactos.Mediana(filas.Zip(filas.Skip(1), (a, b) => a - b)) : 15f;

                foreach (var (mes, indice) in meses)
                {
                    List<Trozo> numeros = lado
                        .Where(p => p.X0 > mes.X1 && Math.Abs(p.Y - mes.Y) <= alto * 0.6f && Regex.IsMatch(p.Texto, @"^\d+([.,]\d+)?$"))
                        .OrderBy(p => p.X0)
                        .ToList();
                    var valores = new string?[3];
                    int orden = 0;

                    foreach (Trozo numero in numeros)
                    {
                        float centro = (numero.X0 + numero.X1) / 2;

                        if (conTitulos)
                        {
                            int columna = Enumerable.Range(0, 3).OrderBy(c => Math.Abs(columnas[c]!.Value - centro)).First();

                            if (Math.Abs(columnas[columna]!.Value - centro) <= separacion * 0.6f)
                            {
                                valores[columna] ??= numero.Texto;
                            }
                        }
                        else if (orden < 3)
                        {
                            valores[orden++] = numero.Texto;
                        }
                    }

                    Anadir(datos, anio.Value, indice, partes[s].Tipo, Entero(valores[0] ?? ""), Entero(valores[1] ?? ""), Decimal(valores[2] ?? ""));
                }
            }
        }

        return datos;
    }

    // De qué reunión habla una línea («ﬁn», con las letras unidas, también es «fin»); null si de ninguna.
    private static string? TipoDeLaLinea(List<Trozo> linea)
    {
        string texto = ConvertidorContactos.Normalizar(string.Join(" ", linea.Select(p => p.Texto)).Normalize(NormalizationForm.FormKC));

        return texto.Contains("entre semana") || texto.Contains("mitad de semana") || texto.Contains("vida y ministerio") ? EntreSemana
            : texto.Contains("fin de semana") || texto.Contains("reunion publica") ? FinDeSemana
            : null;
    }

    // Los meses abreviados, en su lugar del año de servicio.
    private static readonly string[] MesesAbreviados = { "sep sept", "oct", "nov", "dic", "en ene", "feb", "mzo mar", "abr", "may mayo", "jun", "jul", "ag ago agto" };

    // «Sept.», «En.», «Mzo.»…; -1 si no es un mes.
    private static int MesAbreviado(string texto)
    {
        string mes = ConvertidorContactos.Normalizar(texto);
        return Array.FindIndex(MesesAbreviados, formas => formas.Split(' ').Contains(mes));
    }

    // La tarjeta: una reunión por cara y hasta tres años lado a lado, cada uno con sus meses abreviados, su
    // año («24/25») encima de ellos y, a la derecha de cada mes, las reuniones, la asistencia y el promedio.
    private static List<Dato> DeLaTarjeta(List<List<Trozo>> lineas)
    {
        var datos = new List<Dato>();
        List<Trozo> palabras = lineas.SelectMany(l => l).ToList();
        string? tipo = lineas.Select(TipoDeLaLinea).FirstOrDefault(t => t is not null);
        List<(Trozo Palabra, int Indice)> meses = palabras.Select(p => (p, MesAbreviado(p.Texto))).Where(m => m.Item2 >= 0).ToList();
        List<float> inicios = meses.Where(m => m.Indice == 0).Select(m => m.Palabra.X0).OrderBy(x => x).ToList();

        if (tipo is null || meses.Select(m => m.Indice).Distinct().Count() < 12)
        {
            return datos;
        }

        for (int b = 0; b < inicios.Count; b++)
        {
            float desde = inicios[b] - 8;
            float hasta = b + 1 < inicios.Count ? inicios[b + 1] - 8 : float.MaxValue;
            List<Trozo> bloque = palabras.Where(p => p.X0 >= desde && p.X0 < hasta).ToList();
            List<(Trozo Palabra, int Indice)> suyos = meses.Where(m => m.Palabra.X0 >= desde && m.Palabra.X0 < hasta).ToList();
            float primero = suyos.Max(m => m.Palabra.Y);

            int? anio = bloque
                .Where(p => p.Y > primero + 1 && Regex.IsMatch(p.Texto.Trim(), @"^(20)?\d\d([-/](20)?\d\d)?$"))
                .OrderBy(p => p.Y)
                .Select(p => Anio(p.Texto))
                .FirstOrDefault(a => a is not null);

            if (anio is null)
            {
                continue;
            }

            foreach ((Trozo mes, int indice) in suyos)
            {
                List<string> numeros = bloque
                    .Where(p => p.X0 >= mes.X1 - 1 && Math.Abs(p.Y - mes.Y) <= 4 && Regex.IsMatch(p.Texto.Trim(), @"^\d+([.,]\d+)?$"))
                    .OrderBy(p => p.X0)
                    .Select(p => p.Texto)
                    .ToList();

                Anadir(datos, anio.Value, indice, tipo, Entero(numeros.ElementAtOrDefault(0) ?? ""), Entero(numeros.ElementAtOrDefault(1) ?? ""), Decimal(numeros.ElementAtOrDefault(2) ?? ""));
            }
        }

        return datos;
    }

    // Un mes del año de servicio (0, septiembre) en el calendario; sin la asistencia, la
    // del promedio por el número de reuniones.
    private static void Anadir(List<Dato> datos, int anio, int indice, string tipo, int? reuniones, int? asistencia, double? promedio)
    {
        if (asistencia is null && promedio is > 0 && reuniones is > 0)
        {
            asistencia = (int)Math.Round(promedio.Value * reuniones.Value);
        }

        if (reuniones is null && asistencia is null)
        {
            return;
        }

        int mes = indice < 4 ? indice + 9 : indice - 3;
        datos.Add(new Dato($"{(indice < 4 ? anio - 1 : anio):0000}-{mes:00}", tipo, reuniones, asistencia));
    }

    /// <summary>El año de servicio (el último que se lee: «2025», «2.025», «2024-2025», «2024/25», «24.25»).</summary>
    public static int? Anio(string texto)
    {
        // «24.25», con un punto en medio: los dos años, si son seguidos («95.25» es un promedio).
        if (Regex.Match(texto, @"^\s*(?:20)?(\d\d)\s*\.\s*(?:20)?(\d\d)\s*$") is { Success: true } dos
            && int.Parse(dos.Groups[2].Value, CultureInfo.InvariantCulture) is int ultimo
            && ultimo == int.Parse(dos.Groups[1].Value, CultureInfo.InvariantCulture) + 1)
        {
            return 2000 + ultimo;
        }

        List<int> anios = Regex.Matches(texto.Replace(".", "").Replace(" ", ""), @"\d+")
            .Select(m => m.Value.Length == 2 ? 2000 + int.Parse(m.Value, CultureInfo.InvariantCulture)
                : m.Value.Length == 4 ? int.Parse(m.Value, CultureInfo.InvariantCulture)
                : 0)
            .Where(a => a is >= 2000 and <= 2100)
            .ToList();

        return anios.Count > 0 ? anios.Max() : null;
    }

    // Un entero («280», «1.234»); null si no lo hay.
    private static int? Entero(string texto)
    {
        string limpio = texto.Trim();

        if (Regex.IsMatch(limpio, @"^\d{1,3}([.,]\d{3})+$"))
        {
            limpio = limpio.Replace(".", "").Replace(",", "");
        }

        return double.TryParse(limpio.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) && valor is >= 0 and < 100000
            ? (int)Math.Round(valor)
            : null;
    }

    private static double? Decimal(string texto) =>
        double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double valor) ? valor : null;
}
