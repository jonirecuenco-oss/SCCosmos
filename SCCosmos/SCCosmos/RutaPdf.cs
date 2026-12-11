using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using iText.IO.Font.Constants;
using iText.Kernel.Colors;
using iText.Kernel.Font;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Element;
using iText.Layout.Properties;

namespace SCCosmos
{
    // =========================================================
    // LA RUTA EN PDF (Calendario › Exportar PDF)
    //
    // Las semanas de los meses elegidos, agrupadas por mes como en la tabla
    // (por su lunes), con la semana, la actividad y la congregación (sin
    // tipo, acompañante, alojamiento ni acciones). Las semanas sin nada
    // salen vacías, como en el Calendario.
    // =========================================================

    public static class RutaPdf
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        /// <summary>El mes (su día 1) en el que la tabla pone una semana: el de su lunes.</summary>
        public static DateTime MesDe(SemanaCalendario semana) =>
            new DateTime(semana.FechaLunes.Year, semana.FechaLunes.Month, 1);

        /// <summary>«Diciembre de 2026».</summary>
        public static string NombreMes(DateTime mes)
        {
            string texto = mes.ToString("MMMM 'de' yyyy", Es);
            return char.ToUpper(texto[0], Es) + texto[1..];
        }

        /// <summary>
        /// Las semanas de esos meses: las guardadas (por orden, como en la tabla) y una vacía por
        /// cada semana sin nada.
        /// </summary>
        public static List<SemanaCalendario> SemanasDeLosMeses(IEnumerable<SemanaCalendario> guardadas, IEnumerable<DateTime> meses)
        {
            var porMartes = guardadas
                .GroupBy(s => s.FechaMartes.Date)
                .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Id).ToList());

            var resultado = new List<SemanaCalendario>();

            foreach (DateTime mes in meses.Distinct().OrderBy(m => m))
            {
                // Los lunes de ese mes (el martes, con el que se guarda la semana, es el día siguiente).
                DateTime lunes = mes;

                while (lunes.DayOfWeek != DayOfWeek.Monday)
                {
                    lunes = lunes.AddDays(1);
                }

                for (; lunes.Month == mes.Month; lunes = lunes.AddDays(7))
                {
                    DateTime martes = lunes.AddDays(1);

                    resultado.AddRange(porMartes.TryGetValue(martes, out List<SemanaCalendario> semanas)
                        ? semanas
                        : new List<SemanaCalendario> { new SemanaCalendario { FechaMartes = martes, Actividad = "", Congregacion = "" } });
                }
            }

            return resultado;
        }

        /// <summary>El PDF de esas semanas (SemanasDeLosMeses), con ese título.</summary>
        public static void Generar(string ruta, string titulo, List<SemanaCalendario> semanas)
        {
            PdfFont normal = PdfFontFactory.CreateFont(StandardFonts.HELVETICA);
            PdfFont negrita = PdfFontFactory.CreateFont(StandardFonts.HELVETICA_BOLD);

            using var pdf = new PdfDocument(new PdfWriter(ruta));
            using var documento = new Document(pdf, iText.Kernel.Geom.PageSize.A4);
            documento.SetMargins(36, 36, 36, 36);

            documento.Add(new Paragraph(titulo)
                .SetFont(negrita)
                .SetFontSize(16)
                .SetFontColor(new DeviceRgb(47, 84, 150))
                .SetTextAlignment(TextAlignment.CENTER)
                .SetMarginBottom(2));

            List<DateTime> meses = semanas.Select(MesDe).Distinct().OrderBy(m => m).ToList();

            if (meses.Count > 0)
            {
                documento.Add(new Paragraph(meses.Count == 1
                        ? NombreMes(meses[0])
                        : $"De {NombreMes(meses[0]).ToLower(Es)} a {NombreMes(meses[^1]).ToLower(Es)}")
                    .SetFont(normal)
                    .SetFontSize(10.5f)
                    .SetTextAlignment(TextAlignment.CENTER)
                    .SetMarginBottom(12));
            }

            var tabla = new Table(UnitValue.CreatePercentArray(new float[] { 34, 28, 38 })).UseAllAvailableWidth();

            // La cabecera se repite en cada página.
            foreach (string cabecera in new[] { "Semana", "Actividad", "Congregación" })
            {
                tabla.AddHeaderCell(new Cell()
                    .Add(new Paragraph(cabecera).SetFont(negrita).SetFontSize(9.5f))
                    .SetBackgroundColor(new DeviceRgb(0xE4, 0xE4, 0xE4))
                    .SetPadding(4));
            }

            foreach (IGrouping<DateTime, SemanaCalendario> mes in semanas.GroupBy(MesDe).OrderBy(g => g.Key))
            {
                // El mes, como los rótulos de la tabla.
                tabla.AddCell(new Cell(1, 3)
                    .Add(new Paragraph(NombreMes(mes.Key).ToUpper(Es)).SetFont(negrita).SetFontSize(9.5f))
                    .SetBackgroundColor(new DeviceRgb(0xDD, 0xE8, 0xF5))
                    .SetPadding(4));

                foreach (SemanaCalendario semana in mes.OrderBy(s => s.FechaMartes).ThenBy(s => s.Id))
                {
                    foreach (string texto in new[] { semana.RangoFechas, semana.Actividad ?? "", semana.CongregacionVisual ?? "" })
                    {
                        tabla.AddCell(new Cell()
                            .Add(new Paragraph(texto).SetFont(normal).SetFontSize(9))
                            .SetPadding(4));
                    }
                }
            }

            documento.Add(tabla);

            documento.Add(new Paragraph($"Generado el {DateTime.Now.ToString("d 'de' MMMM 'de' yyyy", Es)}")
                .SetFont(normal)
                .SetFontSize(8)
                .SetFontColor(ColorConstants.GRAY)
                .SetTextAlignment(TextAlignment.RIGHT)
                .SetMarginTop(8));
        }
    }
}
