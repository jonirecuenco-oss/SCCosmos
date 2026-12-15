#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;

namespace SCCosmos.Sincro;

/// <summary>
/// Las cuentas de la congregación en PDF, impresas con su texto desde la página de las
/// cuentas. De la S-30 (Informe mensual de las cuentas de la congregación): lo recibido
/// para la congregación, lo enviado a mantenimiento, la obra mundial y la resolución de los
/// desembolsos, y los fondos disponibles al final del mes. De la S-26 (Hoja de cuentas): si
/// cuadra su conciliación. Cada página se lee por separado (un PDF puede traer varios meses).
/// </summary>
public static class ConvertidorCuentas
{
    /// <summary>Lo que trae la S-30 de un mes («yyyy-MM»); null, lo que no trae.</summary>
    public sealed record InformeMes(
        string Mes,
        string? Congregacion,
        decimal? Recibido,
        decimal? Mantenimiento,
        decimal? ObraMundial,
        decimal? Resolucion,
        decimal? Saldo);

    /// <summary>La conciliación de la S-26 de un mes: si cuadra (null, no se puede saber) y por qué.</summary>
    public sealed record ConciliacionMes(string Mes, bool? Cuadra, string Motivo);

    /// <summary>Lo que se lee de un archivo y, si no se lee nada, por qué.</summary>
    public sealed record Lectura(List<InformeMes> Informes, List<ConciliacionMes> Conciliaciones, string? Aviso);

    private const RegexOptions Opciones = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // Una cantidad: «1.668,71», «1668,71 €», «70».
    private const string Numero = @"(-?[\d.]*\d,\d\d|-?\d+)\s*€?";

    private const string NombresMeses = "enero|febrero|marzo|abril|mayo|junio|julio|agosto|septiembre|setiembre|octubre|noviembre|diciembre";

    private const string PuntoVacio = "el punto 9 está vacío";

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static Lectura Leer(string ruta)
    {
        var informes = new List<InformeMes>();
        var conciliaciones = new List<ConciliacionMes>();

        if (!Path.GetExtension(ruta).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return new Lectura(informes, conciliaciones, "solo se leen las S-30 y S-26 en PDF");
        }

        using var lector = new PdfReader(ruta);
        lector.SetUnethicalReading(true);
        using var documento = new PdfDocument(lector);
        int letras = 0;

        for (int p = 1; p <= documento.GetNumberOfPages(); p++)
        {
            var escucha = new ConvertidorContactos.EscuchaPdf();
            new PdfCanvasProcessor(escucha).ProcessPageContent(documento.GetPage(p));
            letras += escucha.Letras.Count;

            string pagina = string.Join("\n", ConvertidorContactos.LineasPdf(escucha.Letras).Select(l => string.Join(" ", l.Select(t => t.Texto))));

            if (DeTextoS30(pagina) is InformeMes informe)
            {
                informes.Add(informe);
            }
            else if (DeTextoS26(pagina) is ConciliacionMes conciliacion)
            {
                conciliaciones.Add(conciliacion);
            }
        }

        // Un mes, una vez: si dos páginas lo traen, la lectura más completa (en la conciliación,
        // la que encuentra el punto 9 antes que la que lo da por vacío).
        static int Completo(InformeMes i) => new[] { i.Recibido, i.Mantenimiento, i.ObraMundial, i.Resolucion, i.Saldo }.Count(v => v is not null);
        static int Peso(ConciliacionMes c) => c.Cuadra == true ? 3 : c.Cuadra is null ? 1 : c.Motivo == PuntoVacio ? 0 : 2;
        informes = informes.GroupBy(i => i.Mes).Select(g => g.OrderByDescending(Completo).First()).ToList();
        conciliaciones = conciliaciones.GroupBy(c => c.Mes).Select(g => g.OrderByDescending(Peso).First()).ToList();

        string? aviso = informes.Count + conciliaciones.Count > 0
            ? null
            : letras < 50
                ? "está escaneado (sin texto): hay que escribirlo a mano"
                : "no se reconoce: no es una S-30 ni una S-26 impresa desde la página de las cuentas";

        return new Lectura(informes, conciliaciones, aviso);
    }

    /// <summary>
    /// La página de datos de la S-30: el mes y el número de la congregación de la cabecera,
    /// «Total recibido para la congregación», de los desembolsos la obra mundial, la
    /// resolución y lo enviado a mantenimiento, y los fondos disponibles al final del mes.
    /// </summary>
    public static InformeMes? DeTextoS30(string pagina)
    {
        Match recibido = Regex.Match(pagina, @"Total\s+recibido\s+para\s+la\s+congregaci[oó]n\s*:?\s*" + Numero, Opciones);

        if (!recibido.Success || MesDe(pagina) is not string mes)
        {
            return null;
        }

        // Los desembolsos: desde su título (en mayúsculas, como en la S-30).
        int inicio = pagina.IndexOf("DESEMBOLSOS", StringComparison.Ordinal);
        string desembolsos = inicio >= 0 ? pagina[inicio..] : "";

        decimal? Suma(string patron)
        {
            MatchCollection lineas = Regex.Matches(desembolsos, patron, Opciones | RegexOptions.Multiline);
            return lineas.Count == 0 ? null : lineas.Sum(m => Cifra(m.Groups[1].Value) ?? 0);
        }

        return new InformeMes(
            mes,
            Regex.Match(pagina, @"\((\d{2,6})\)") is { Success: true } numero ? numero.Groups[1].Value : null,
            Cifra(recibido.Groups[1].Value),
            Suma(@"^(?!Total).*manten\w*.*?\s" + Numero + @"\s*$"),
            // «Obra mundial 70,00» u «Obra mundial (OM) 70,00», pero no la de la resolución.
            Suma(@"^\s*Obra\s+mundial(?!\s*\(resoluci)(?:\s+[^\s\d]\S*){0,2}\s+" + Numero + @"\s*$"),
            Suma(@"^\s*(?:Obra\s+mundial\s+\(resoluci[oó]n\)|Resoluci[oó]n\s+de\s+donaciones\s+mensuales)\s*" + Numero + @"\s*$"),
            // «… DISPONIBLES AL FINAL DEL MES 1686,06», también con su referencia delante de la
            // cifra («(h)», «([e] – [g])»).
            Regex.Match(pagina, @"DISPONIBLES\s+AL\s+FINAL\s+DEL\s+MES(?:\s+[^\s\d]\S*){0,3}\s+" + Numero, Opciones) is { Success: true } saldo ? Cifra(saldo.Groups[1].Value) : null);
    }

    /// <summary>
    /// La página de la conciliación de la S-26: cuadra si el punto 9 (el saldo bancario
    /// conciliado) coincide con el total de fondos al final del mes o, si queda efectivo sin
    /// ingresar, con la cuenta bancaria, que es la cantidad que da la nota del formulario.
    /// </summary>
    public static ConciliacionMes? DeTextoS26(string pagina)
    {
        bool esConciliacion = Regex.IsMatch(pagina, @"l[ií]neas\s+6\s+a\s+8|\(l[ií]nea\s+9\)", Opciones)
            || Regex.IsMatch(pagina, @"TOTAL\s+DE\s+FONDOS\s+AL\s+FINAL\s+DEL", Opciones);

        if (!esConciliacion || MesS26(pagina) is not string mes)
        {
            return null;
        }

        decimal? Buscar(string patron) =>
            Regex.Match(pagina, patron + Numero, Opciones) is { Success: true } m ? Cifra(m.Groups[1].Value) : null;

        // El punto 9: «9. Saldo bancario… (reste a la línea 4 las líneas 6 a 8): 1.668,71 €» o,
        // en el diseño anterior, «Saldo final de la Hoja de cuentas (línea 9) 1.766,90».
        decimal? nueve = Buscar(@"l[ií]neas\s+6\s+a\s+8\)\s*:\s*") ?? Buscar(@"\(l[ií]nea\s+9\)\s*");
        decimal? cuenta = Buscar(@"debe\s+coincidir\s+con\s*");
        decimal? total = Buscar(@"TOTAL\s+DE\s+FONDOS\s+AL\s+FINAL\s+DEL\s*(?:MES\s*)?");

        if (nueve is null)
        {
            return new ConciliacionMes(mes, false, PuntoVacio);
        }

        if (total is not null && nueve == total)
        {
            return new ConciliacionMes(mes, true, "el punto 9 coincide con el total de fondos");
        }

        if (cuenta is not null && nueve == cuenta)
        {
            return new ConciliacionMes(mes, true, "el punto 9 coincide con la cuenta bancaria (queda efectivo sin ingresar)");
        }

        return total is null && cuenta is null
            ? new ConciliacionMes(mes, null, "no se encuentra el total de fondos")
            : new ConciliacionMes(mes, false, $"el punto 9 ({Texto(nueve)}) no coincide con el total de fondos ({Texto(total ?? cuenta)})");
    }

    /// <summary>Una cantidad escrita a la española («1.668,71 €», «1668,71», «70»); null si no lo es.</summary>
    public static decimal? Cifra(string texto)
    {
        string s = texto.Replace("€", "").Replace(" ", "").Trim();

        if (s.Length == 0)
        {
            return null;
        }

        // Con coma, es la de los decimales; los puntos, siempre de los miles.
        s = s.Contains(',') ? s.Replace(".", "").Replace(',', '.') : s.Replace(".", "");

        return decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal cifra)
            ? cifra
            : null;
    }

    /// <summary>«1.668,71 €»; «—» si no hay.</summary>
    public static string Texto(decimal? cifra) => cifra is decimal c ? c.ToString("N2", Es) + " €" : "—";

    // El primer «mayo de 2025» de la página (en la S-30, el de la cabecera).
    private static string? MesDe(string pagina)
    {
        Match m = Regex.Match(pagina, $@"\b({NombresMeses})\s+(?:de\s+|del\s+)?(20\d\d)\b", Opciones);
        return m.Success ? Mes(m.Groups[1].Value, m.Groups[2].Value) : null;
    }

    // «PARA EL MES QUE TERMINA EL: 31 DE MAYO DE 2025», aunque el mes quede en la línea de
    // abajo detrás de otro texto («31 DE» … «CUENTA BANCARIA MAYO DE 2025»); si no, la primera
    // fecha completa («jueves 30 de junio de 2022»).
    private static string? MesS26(string pagina)
    {
        Match m = Regex.Match(pagina, $@"MES\s+QUE\s+\S+\s+EL\s*:?\s*(?:\S+\s+)?\d{{1,2}}\s+DE\b[\s\S]{{0,40}}?\b({NombresMeses})\s+DE\s+(20\d\d)", Opciones);

        if (!m.Success)
        {
            m = Regex.Match(pagina, $@"\b\d{{1,2}}\s+de\s+({NombresMeses})\s+de\s+(20\d\d)\b", Opciones);
        }

        return m.Success ? Mes(m.Groups[1].Value, m.Groups[2].Value) : null;
    }

    private static string Mes(string nombre, string anio)
    {
        string n = ConvertidorContactos.Normalizar(nombre);
        int numero = Array.IndexOf(Meses, n == "setiembre" ? "septiembre" : n) + 1;
        return $"{anio}-{numero:00}";
    }

    private static readonly string[] Meses =
    {
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    };
}
