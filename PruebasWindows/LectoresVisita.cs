using System.Globalization;
using System.IO;
using System.IO.Compression;
using SCCosmos.Sincro;

// Dos casos de los archivos de una visita que se leían mal (datos inventados): la S-21 de una persona cuyo primer
// apellido es un mes y los rótulos que el S-13 en Excel repite en cada página.
internal static partial class Programa
{
    // Tarjetas S-21 impresas con los dos años de servicio en dos bloques completos de la página, cada uno con su
    // «Nombre:», de una persona cuyo primer apellido es un mes: la línea del nombre no es una fila de la tabla.
    private static void TarjetaS21ConUnMesEnElNombre()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "sccosmos_s21_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(raiz, "S-21"));

        try
        {
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(Path.Combine(raiz, "S-21", "S-21.pdf"))))
            {
                var fuente = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                string[] meses = { "septiembre", "octubre", "noviembre", "diciembre", "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto" };
                var pagina = documento.AddNewPage(iText.Kernel.Geom.PageSize.A4);
                float alto = pagina.GetPageSize().GetHeight();
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(pagina);

                void Texto(float x, float y, string texto) =>
                    lienzo.BeginText().SetFontAndSize(fuente, 7).MoveText(x, alto - y).ShowText(texto).EndText();

                foreach (var (anio, arriba, horas) in new[] { ("2027", 20f, new[] { "30", "25" }), ("2026", 420f, new[] { "12", "13" }) })
                {
                    Texto(150, arriba + 10, "REGISTRO DE PUBLICADOR DE LA CONGREGACION");
                    Texto(17, arriba + 30, "Nombre:");
                    Texto(60, arriba + 30, "Junio Valacloche, Eulalio");
                    Texto(17, arriba + 110, "Ano de servicio");
                    Texto(17, arriba + 120, anio);
                    Texto(270, arriba + 110, "Horas");
                    Texto(360, arriba + 110, "Notas");

                    for (int i = 0; i < 12; i++)
                    {
                        float y = arriba + 140 + i * 14;
                        Texto(17, y, meses[i]);

                        if (i < horas.Length)
                        {
                            Texto(270, y, horas[i]);
                        }
                    }
                }
            }

            var resultado = ConvertidorS21.ConvertirCarpeta(Path.Combine(raiz, "S-21"), 2026);
            Ver("S-21 con un mes en el primer apellido y los dos años en dos bloques de la página: sus dos tarjetas",
                $"{resultado.Omitidos.Count} sin leer | " + string.Join(" | ", resultado.Tarjetas.Select(t => $"{t.Nombre} {t.AnioServicio}: "
                    + string.Join(" ", t.Informe.Where(i => !(i.Horas is string h && h.Length == 0)).Select(i => $"{i.Mes[..3]}={i.Horas}")))),
                "0 sin leer | Junio Valacloche, Eulalio 2027: sep=30 oct=25 | Junio Valacloche, Eulalio 2026: sep=12 oct=13");
        }
        finally
        {
            try { Directory.Delete(raiz, true); } catch (IOException) { }
        }
    }

    // El S-13 en Excel con el formulario oficial repetido página a página: lo que se repite en la columna del número
    // (el pie del formulario, el nombre de la congregación y «Año de servicio:», con lo que haya a su lado) no son
    // territorios.
    private static void RegistroS13ExcelRotulos()
    {
        static string T(string r, string texto) => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{texto}</t></is></c>";
        static string N(string r, int n) => $"<c r=\"{r}\"><v>{n}</v></c>";
        static string F(string r, int a, int m, int d) => $"<c r=\"{r}\"><v>{new DateTime(a, m, d).ToOADate().ToString(CultureInfo.InvariantCulture)}</v></c>";
        static string Fila(int n, params string[] celdas) => $"<row r=\"{n}\">{string.Concat(celdas)}</row>";

        string ruta = Path.Combine(Path.GetTempPath(), $"s13_{Guid.NewGuid():N}.xlsx");

        try
        {
            using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
            using (var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open()))
            {
                w.Write("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
                    + Fila(1, T("C1", "REGISTRO DE ASIGNACIÓN DE TERRITORIO"))
                    + Fila(2, T("C2", "Año de servicio:"), N("E2", 2026))
                    + Fila(4, T("C4", "Núm. de Territorio"), T("D4", "Última fecha en que se completó*"), T("E4", "Asignado a"), T("G4", "Asignado a"))
                    + Fila(5, T("E5", "Fecha en que se asignó"), T("F5", "Fecha en que se completó"), T("G5", "Fecha en que se asignó"), T("H5", "Fecha en que se completó"))
                    + Fila(6, T("C6", "ALL01"), T("E6", "Eva Gil"))
                    + Fila(7, F("E7", 2026, 1, 5), F("F7", 2026, 2, 6))
                    + Fila(8, T("C8", "S-13-S 1/22"))
                    + Fila(9, T("C9", "PUBLICADORES CONGREGACIÓN ALLEPUZ"))
                    + Fila(10, T("C10", "Año de servicio:"), N("E10", 2026), T("G10", "Pablo Mora"))
                    + Fila(11, T("C11", "Núm. de Territorio"))
                    + Fila(12, T("C12", "ALL02"), T("E12", "Ana Ruiz"))
                    + Fila(13, F("E13", 2026, 3, 7))
                    + "</sheetData></worksheet>");
            }

            Ver("S-13 Excel: los rótulos que el formulario repite en cada página no son territorios",
                string.Join(" / ", ConvertidorS13.ConvertirArchivo(ruta).Select(t => $"{t.Nombre}: {t.AsignadoA} {t.FechaAsignado}-{t.FechaCompletado}")),
                "ALL01: Eva Gil 05/01/2026-06/02/2026 / ALL02: Ana Ruiz 07/03/2026-");
        }
        finally
        {
            try { File.Delete(ruta); } catch (IOException) { }
        }
    }
}
