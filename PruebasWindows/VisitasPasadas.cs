using System.Globalization;
using System.IO;
using System.IO.Compression;
using SCCosmos;
using SCCosmos.Sincro;

// El S-21 de una visita que ya pasó (ImportadorVisitaPasada) y los formatos de S-13 y S-88 que hicieron falta
// para leer los de las primeras visitas. Datos inventados.
internal static partial class Programa
{
    // El programa de la visita (el formulario en PDF), con las horas y los días como los escribe cada secretario.
    private static void ProgramaDeLaVisitaPdf()
    {
        string ruta = Path.Combine(Path.GetTempPath(), $"programa_{Guid.NewGuid():N}.pdf");
        using (var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(ruta)))
        {
            var pagina = pdf.AddNewPage();
            var formulario = iText.Forms.Fields.PdfFormCreator.GetAcroForm(pdf, true);
            int n = 0;

            foreach (var (nombre, valor) in new[]
            {
                ("HoraMartes", "19'45h"), ("MartesEntre semana", "Domigo"), ("HoraEntre semana", "12.00"), ("MartesEntre semana_2", "miécoles"), ("HoraEntre semana_2", "18h30"),
                ("HoraViernes", "10:15H"), ("HoraMiércoles mañana", ":10:00"), ("HoraMiércoles tarde", "17h"), ("HoraJueves mañana", "9'30 h."), ("HoraJueves tarde", "NO HAY SALIDA"),
                ("HoraViernes mañana", "Descanso"), ("HoraViernes tarde", "—"), ("HoraSábado mañana", "10:30"), ("HoraDomingo mañana", "Tras la reunión")
            })
            {
                formulario.AddField(new iText.Forms.Fields.TextFormFieldBuilder(pdf, nombre).SetWidgetRectangle(new iText.Kernel.Geom.Rectangle(20, 800 - 20 * n++, 200, 15)).SetPage(pagina).CreateText().SetValue(valor));
            }
        }

        Ver("Programa en PDF: las horas, siempre iguales; el día con una errata, el suyo; y donde no hay salida, nada",
            string.Join(" | ", ImportadorProgramaVisita.LeerPdf(ruta).Select(e => $"{e.DiaSemana} {e.Hora} {e.TipoActividad}")),
            "Martes 19:45 Reunión entre semana | Miércoles 10:00 Predicación | Miércoles 17:00 Predicación | Miércoles 18:30 Reunión de A/SM | Jueves 9:30 Predicación"
            + " | Viernes 10:15 Predicación | Sábado 10:30 Predicación | Domingo 12:00 Reunión fin de semana | Domingo Tras la reunión Predicación");
        File.Delete(ruta);
    }

    // La lista de contactos de NWS en Word: una tabla por persona y los contactos de emergencia, línea a línea, en una celda.
    private static void ContactosNwsWord()
    {
        static string Celda(string texto) => "<w:tc><w:p><w:r>" + string.Join("<w:br/>", texto.Split('\n').Select(l => $"<w:t>{l}</w:t>")) + "</w:r></w:p></w:tc>";
        static string Ficha(string nombre, string direccion, string movil, string emergencia) =>
            $"<w:tbl><w:tr>{Celda(nombre)}</w:tr><w:tr>{Celda("Dirección:")}{Celda(direccion)}{Celda("Grupo:")}{Celda("Grupo 1")}</w:tr><w:tr>{Celda("Teléfono móvil:")}{Celda(movil)}{Celda("Contactos de emergencia:")}{Celda(emergencia)}</w:tr></w:tbl>";

        string ruta = Path.Combine(Path.GetTempPath(), $"contactos_{Guid.NewGuid():N}.docx");
        using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
        using (var escritor = new StreamWriter(zip.CreateEntry("word/document.xml").Open()))
        {
            escritor.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                + Ficha("CEBRIÁN, Adán", "C/ Mayor 3", "600 000 001", "Eva Cebrián Ruiz\n(cel)	600 000 011\n924 000 011\neva@correo.invalid\nC/ Mayor 3\nMora, Teruel, 44400, España\nHija")
                + Ficha("MORA, Abel", "C/ Baja 5", "600 000 002", "Ada Mora\n600 000 012\nC/ Baja 5\nMora, Teruel, 44400, España\n\n\nNoé Mora\n(cel)	600 000 022\nC/ Alta 7\nMora, Teruel, 44400, España\nHermano carnal\n")
                + Ficha("TORO, Sara", "C/ Alta 7", "600 000 003", "")
                + "</w:body></w:document>");
        }

        Ver("Contactos de NWS en Word: de cada contacto de emergencia, el nombre, el parentesco y sus teléfonos (ni el correo ni la dirección)",
            string.Join(" | ", ConvertidorContactos.Leer(ruta).Select(t => ConvertidorContactos.Analizar(t)).SelectMany(ConvertidorContactos.Contactos).Select(c => $"{c.Nombre}: {c.Telefono}; {c.Direccion}; {c.ContactoEmergencia}; {c.TelefonoEmergencia}")),
            "CEBRIÁN, Adán: 600 000 001; C/ Mayor 3; Eva Cebrián Ruiz (Hija); 600 000 011 / 924 000 011"
            + " | MORA, Abel: 600 000 002; C/ Baja 5; Ada Mora · Noé Mora (Hermano carnal); 600 000 012 / 600 000 022 | TORO, Sara: 600 000 003; C/ Alta 7; ; ");
        File.Delete(ruta);
    }

    private static void VisitaPasada()
    {
        static TarjetaS21 T(string nombre, int grupo, string anio, string servicio = "", string nacimiento = "", string sexo = "", params (string Mes, int Horas)[] meses) => new()
        {
            Nombre = nombre, Grupo = grupo, AnioServicio = anio, Servicio = servicio, FechaNacimiento = nacimiento, Sexo = sexo,
            Informe = meses.Select(m => new InformeS21 { Mes = m.Mes, Participacion = true, Horas = m.Horas > 0 ? m.Horas.ToString(CultureInfo.InvariantCulture) : "" }).ToList()
        };

        // La última visita (diciembre), importada como siempre; Adán es ahora precursor, del grupo 3.
        long adan = Ficha("VP1", "Cebrián Ruiz, Adán", hub: "Adán Cebrián", servicio: "Precursor regular");
        long abel = Ficha("VP1", "Mora Gil, Abel");
        Exec($"UPDATE Personas SET Grupo = 3 WHERE Id = {adan}");
        Guardar("VP1", "2026-12", Tarjeta("Cebrián Ruiz, Adán", horas: "50"), Tarjeta("Mora Gil, Abel"));
        Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, Horas) VALUES ({adan}, 'abril', '2026', 1, 70)");
        string Visita(string mes) => string.Join(" / ", DatabaseHelper.ObtenerPersonasHistoricasPorMes("VP1", mes).Where(p => string.IsNullOrEmpty(p.FechaEliminacion)).OrderBy(p => p.Nombre, StringComparer.Ordinal).Select(p => $"{p.Nombre} {p.Grupo} {p.Servicio}".Trim()));
        string diciembre = Visita("2026-12");

        var tarjetas = new[]
        {
            // La ficha, aunque el nombre no sea igual (la fecha de nacimiento no estaba). Mayo y junio, marcados por adelantado.
            T("CEBRIAN RUIZ ADAN", 1, "2026", nacimiento: "05/03/1980", sexo: "Hombre", meses: new[] { ("marzo", 0), ("abril", 12), ("mayo", 0), ("junio", 0) }),
            T("CEBRIAN RUIZ ADAN", 1, "2025", meses: new[] { ("agosto", 30) }),
            // Dos gemelas que ya no están.
            T("Toro Lanza, Eva", 2, "2026", "Precursor regular", "07/07/1990", "Mujer", ("abril", 51)),
            T("Toro Lanza, Ada", 2, "2026", "", "07/07/1990", "Mujer", ("abril", 0))
        };
        ImportadorVisitaPasada.Resultado Importar()
        {
            using var c = new Microsoft.Data.Sqlite.SqliteConnection(_cadena);
            c.Open();
            using var tx = c.BeginTransaction();
            var r = ImportadorVisitaPasada.Importar(c, tx, "VP1", "2026-05", tarjetas);
            tx.Commit();
            return r;
        }

        Ver("Visita pasada: hay una posterior importada", $"{DatabaseHelper.HayVisitaPosterior("VP1", "2026-05")} {DatabaseHelper.HayVisitaPosterior("VP1", "2026-12")}", "True False");
        var primera = Importar();
        Ver("Visita pasada: las personas de las tarjetas (las gemelas, dos), las fichas que faltaban y los meses que no estaban", primera.ToString(), "Resultado { Personas = 3, FichasNuevas = 2, Meses = 4 }");
        Ver("Visita pasada: enseña a quienes traían tarjeta, con su grupo y su servicio de entonces", Visita("2026-05"), "CEBRIAN RUIZ ADAN 1 / Toro Lanza, Ada 2 / Toro Lanza, Eva 2 Precursor regular");
        Ver("Visita pasada: la última visita y la ficha no cambian; la fecha de nacimiento, que faltaba, sí se pone",
            $"{Visita("2026-12") == diciembre} {Campo(adan, "Nombre")} {Campo(adan, "Grupo")} {Campo(adan, "Servicio")} {Campo(adan, "FechaNacimiento")}", "True Cebrián Ruiz, Adán 3 Precursor regular 05/03/1980");
        Ver("Visita pasada: solo los meses que faltan, y no los que venían después",
            Texto($"SELECT group_concat(AnioServicio || ' ' || Mes || ' ' || Horas, ', ') FROM (SELECT * FROM ActividadPersonas WHERE PersonaId = {adan} ORDER BY AnioServicio, Mes)"), "2025 agosto 30, 2026 abril 70, 2026 marzo 0, 2026 septiembre 50");
        Ver("Visita pasada: quien ya no está, de baja desde el mes siguiente y fuera de las visitas de después",
            Texto("SELECT group_concat(DISTINCT FechaEliminacion) FROM Personas WHERE CongregacionCodigo = 'VP1' AND Nombre LIKE 'Toro%' AND MesHistorico IS NULL") + " " + Visita("2026-12").Contains("Toro"), "01/06/2026 False");

        // Una visita posterior de la que no se importó nada no enseña a los de la cerrada ni a los de ahora.
        Exec("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('VP1', 'Pasada Inventada')");
        foreach (string martes in new[] { "2026-05-12", "2026-08-11", "2026-12-08" }) Exec($"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo) VALUES ('{martes} 00:00:00', 'Visita', 'Pasada Inventada', 'Visita SC')");
        Ver("Visita pasada: publicadores, solo en las visitas importadas",
            string.Join(" ", VisitasDe("Pasada Inventada").Select(v => $"{v.Mes}:{((v.Partes & PartesVisita.Publicadores) != 0 ? "sí" : "no")}")), "2026-05:sí 2026-08:no 2026-12:sí");
        Exec("DELETE FROM Semanas WHERE Congregacion = 'Pasada Inventada'; DELETE FROM Congregaciones WHERE Codigo = 'VP1';");

        // Otra vez lo mismo, e importar después una visita nueva: la de mayo queda como estaba.
        var segunda = Importar();
        string mayo = Visita("2026-05");
        Guardar("VP1", "2027-04", Tarjeta("Cebrián Ruiz, Adán", horas: "50"));
        Ver("Visita pasada: repetirla no duplica nada, y las importaciones siguientes no la cambian",
            $"{segunda} {Visita("2026-05") == mayo} {Texto("SELECT COUNT(*) FROM Personas WHERE CongregacionCodigo = 'VP1' AND MesHistorico IS NULL")}", "Resultado { Personas = 3, FichasNuevas = 0, Meses = 0 } True 4");
        Ver("Visita pasada: lo que se pregunta y lo que se dice",
            $"{ImportadorVisitaPasada.Pregunta("Aliaga", "2026-05").Split('\n')[0]} | {ImportadorVisitaPasada.Resumen(primera, "2026-05")} | {ImportadorVisitaPasada.Resumen(new(1, 1, 1), "2025-10")}",
            "Ya se ha importado una visita posterior de Aliaga. | Guardada la visita de mayo de 2026: 3 personas. Se han añadido 4 meses de actividad que faltaban. 2 personas que ya no están tienen ahora una ficha, de baja."
            + " | Guardada la visita de octubre de 2025: 1 persona. Se ha añadido 1 mes de actividad que faltaba. 1 persona que ya no está tiene ahora una ficha, de baja.");
        Exec($"DELETE FROM ActividadPersonas WHERE PersonaId IN (SELECT Id FROM Personas WHERE CongregacionCodigo = 'VP1'); DELETE FROM Personas WHERE CongregacionCodigo = 'VP1'; DELETE FROM Configuracion WHERE Clave LIKE '%VP1%';");
    }


    // El S-13 en Word: la zona en un párrafo, cada asignación unida sobre sus dos fechas, una tabla que sigue en otra
    // página sin cabecera (y con un territorio partido), las dos fechas en una celda, «Marzo 26» y un número cortado.
    private static void RegistroS13Word()
    {
        static string Celda(string texto, int ancho = 1) => $"<w:tc><w:tcPr>{(ancho > 1 ? $"<w:gridSpan w:val=\"{ancho}\"/>" : "")}</w:tcPr><w:p><w:r><w:t>{texto}</w:t></w:r></w:p></w:tc>";
        static string Fila(params string[] celdas) => $"<w:tr>{string.Concat(celdas)}</w:tr>";
        static string Tabla(params string[] filas) => $"<w:tbl>{string.Concat(filas)}</w:tbl>";
        static string Parrafo(string texto) => $"<w:p><w:r><w:t>{texto}</w:t></w:r></w:p>";
        static string Nombres(string numero, string ultima, string uno = "", string dos = "") => Fila(Celda(numero), Celda(ultima), Celda(uno, 2), Celda(dos, 2));
        static string Fechas(string a = "", string b = "", string c = "", string d = "") => Fila(Celda(""), Celda(""), Celda(a), Celda(b), Celda(c), Celda(d));
        string cabecera = Fila(Celda("Núm. de terr."), Celda("Última fecha en que se completó*"), Celda("Asignado a", 2), Celda("Asignado a", 2))
            + Fila(Celda(""), Celda(""), Celda("Fecha en que se asignó"), Celda("Fecha en que se completó"), Celda("Fecha en que se asignó"), Celda("Fecha en que se completó"));
        string anio = Tabla(Fila(Celda("Año de servicio:"), Celda("2025/26")));

        string ruta = Path.Combine(Path.GetTempPath(), $"S-13 {Guid.NewGuid():N}.docx");
        try
        {
            using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
            {
                using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
                w.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                    + Parrafo("REGISTRO DE ASIGNACIÓN DE TERRITORIO") + anio + Parrafo("CEDRILLAS")
                    + Tabla(cabecera,
                        Nombres("1", "24/3/25", "Ana Ruiz", "Lope Pérez"), Fechas("1/10/25", "5/11/25", "10/1/26"),
                        Nombres("2", "Marzo 25"), Fechas(),
                        Nombres("3", "", "Eva"))
                    + Parrafo("*Cuando comience una nueva página, anote en esta columna la última fecha")
                    + Tabla(Nombres("", "", "Gil"), Fechas("2/2/26"), Nombres("4", "", "Pablo Mora"), Fechas("3/2/26 4/3/26"))
                    + Parrafo("ALIAGA") + Tabla(cabecera, Nombres("1", "", "Eva Gil"), Fechas("7/7/26"),
                        Nombres("TIENDAS-1-…", "", "Ana Ruiz"), Fechas("1/5/26"), Nombres("TIENDAS-1-…", "", "Ana Ruiz"), Fechas("2/5/26"))
                    + "</w:body></w:document>");
            }

            Ver("S-13 Word: zonas, asignaciones con sus fechas, la tabla que sigue en otra página, el territorio partido y los números cortados",
                string.Join(" / ", ConvertidorS13.ConvertirArchivo(ruta).Select(t => $"{t.Nombre} {t.AsignadoA} {t.FechaAsignado}-{t.FechaCompletado} {t.UltimaFechaCompletado}".Trim())),
                "1 Cedrillas Ana Ruiz 01/10/2025-05/11/2025 24/03/2025 / 1 Cedrillas Lope Pérez 10/01/2026- 24/03/2025 / 2 Cedrillas  - 03/2025 / 3 Cedrillas Eva Gil 02/02/2026- / 4 Cedrillas Pablo Mora 03/02/2026-04/03/2026"
                + " / 1 Aliaga Eva Gil 07/07/2026- / TIENDAS-1-… Ana Ruiz 01/05/2026- / TIENDAS-1-… (2) Ana Ruiz 02/05/2026-");
            Ver("S-13 Word: se reconoce por su nombre (el aviso de que Word lo tiene abierto, no)",
                $"{ConvertidorS13.EsArchivoDeTerritorios(ruta)} {ConvertidorS13.EsArchivoDeTerritorios("~$S-13.docx")} {ConvertidorS13.EsArchivoDeTerritorios("Programa.docx")}", "True False False");
        }
        finally { try { File.Delete(ruta); } catch (IOException) { } }
    }


    // El S-13 en PDF con códigos («Ced-3», «T-1-ALIA…» y el pueblo aparte), con la zona encima del título y con el
    // nombre del formulario al pie, que no es un territorio.
    private static void RegistroS13PdfCodigos()
    {
        string ruta = Path.Combine(Path.GetTempPath(), $"S-13 {Guid.NewGuid():N}.pdf");
        try
        {
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(ruta)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA, iText.IO.Font.PdfEncodings.WINANSI);
                void Pagina(string zona, params (string Numero, string Debajo, string Nombre, string Asignado)[] filas)
                {
                    var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                    void Letras(float x, float y, string t) => lienzo.BeginText().SetFontAndSize(letra, 9).MoveText(x, 842 - y).ShowText(t).EndText();
                    if (zona.Length > 0) Letras(200, 40, zona);
                    Letras(145, 60, "REGISTRO DE ASIGNACIÓN DE TERRITORIO");
                    Letras(34, 80, "Año de servicio:"); Letras(120, 80, "2026");
                    Letras(115, 100, "Última fecha");
                    foreach (float x in new[] { 200f, 296f, 393f, 489f }) Letras(x, 100, "Asignado a");
                    Letras(43, 106, "Núm.");
                    float y = 140;
                    foreach (var f in filas) { Letras(41, y, f.Numero); if (f.Debajo.Length > 0) Letras(41, y + 11, f.Debajo); Letras(124, y + 4, "11/09/2025"); Letras(201, y - 3, f.Nombre); Letras(183, y + 12, f.Asignado); y += 40; }
                    Letras(41, 800, "S-13-S");
                }
                Pagina("", ("Ced-1", "Cedrillas", "Ana Ruiz", "01/02/2026"), ("T-1-ALIA…", "", "Lope Pérez", "03/02/2026"), ("T-1", "ALIAGA", "Eva Gil", "04/02/2026"), ("T-1", "GEA", "Pablo Mora", "05/02/2026"));
                Pagina("ALCALÁ DE LA SELVA", ("1", "", "Ana Ruiz", "01/03/2026"), ("2", "", "Eva Gil", "02/03/2026"));
            }

            Ver("S-13 PDF: códigos con su pueblo, la zona encima del título y sin el «S-13-S» del pie",
                string.Join(" / ", ConvertidorS13.ConvertirArchivo(ruta).Select(t => $"{t.Nombre}: {t.AsignadoA} {t.FechaAsignado}")),
                "Ced-1 Cedrillas: Ana Ruiz 01/02/2026 / T-1-ALIA…: Lope Pérez 03/02/2026 / T-1 ALIAGA: Eva Gil 04/02/2026 / T-1 GEA: Pablo Mora 05/02/2026 / 1 Alcalá de la Selva: Ana Ruiz 01/03/2026 / 2 Alcalá de la Selva: Eva Gil 02/03/2026");
        }
        finally { try { File.Delete(ruta); } catch (IOException) { } }
    }


    // El S-13 en Excel: el tablero repartido en varias hojas (una por pueblo) y, en el formulario, el pueblo con su
    // código debajo y los números guardados como «1.0».
    private static void RegistroS13ExcelHojas()
    {
        static string T(string r, string texto) => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{texto}</t></is></c>";
        static string F(string r, int a, int m, int d) => $"<c r=\"{r}\"><v>{new DateTime(a, m, d).ToOADate().ToString(CultureInfo.InvariantCulture)}</v></c>";
        static string Fila(int n, params string[] celdas) => $"<row r=\"{n}\">{string.Concat(celdas)}</row>";
        static string Hoja(params string[] filas) => "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>" + string.Concat(filas) + "</sheetData></worksheet>";
        static string Leer(params string[] hojas)
        {
            string ruta = Path.Combine(Path.GetTempPath(), $"s13_{Guid.NewGuid():N}.xlsx");
            try
            {
                using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
                    for (int i = 0; i < hojas.Length; i++) { using var w = new StreamWriter(zip.CreateEntry($"xl/worksheets/sheet{i + 1}.xml").Open()); w.Write(hojas[i]); }
                return string.Join(" / ", ConvertidorS13.ConvertirArchivo(ruta).Select(t => $"{t.Nombre}: {t.AsignadoA} {t.FechaAsignado}-{t.FechaCompletado}"));
            }
            finally { try { File.Delete(ruta); } catch (IOException) { } }
        }
        static string Tablero(string pueblo, string publicador) => Hoja(
            Fila(1, T("B1", "Pueblo"), T("C1", pueblo)),
            Fila(2, T("B2", "Nº Territorio"), "<c r=\"C2\"><v>1</v></c>", "<c r=\"E2\"><v>2</v></c>"),
            Fila(3, T("B3", "Publicador"), T("C3", publicador), T("E3", "Eva Gil")),
            Fila(4, T("B4", "Entregado/Devuelto"), F("C4", 2026, 1, 5), F("D4", 2026, 2, 6), F("E4", 2026, 3, 7)));

        Ver("S-13 Excel: un tablero por pueblo, cada territorio con el suyo",
            Leer(Tablero("Cedrillas", "Ana Ruiz"), Tablero("ALIAGA", "Lope Pérez")),
            "1 Cedrillas: Ana Ruiz 05/01/2026-06/02/2026 / 1 Aliaga: Lope Pérez 05/01/2026-06/02/2026 / 2 Cedrillas: Eva Gil 07/03/2026- / 2 Aliaga: Eva Gil 07/03/2026-");
        Ver("S-13 Excel: el formulario con «NÚMERO», los números como «1.0» y el pueblo con su código debajo",
            Leer(Hoja(
                Fila(4, T("A4", "NÚMERO"), T("B4", "Última fecha en que se completó"), T("C4", "Asignado a")),
                Fila(5, T("C5", "Fecha en que se asignó"), T("D5", "Fecha en que se completó")),
                Fila(6, T("A6", "1.0"), T("C6", "Ana Ruiz")),
                Fila(7, F("C7", 2026, 1, 5), F("D7", 2026, 2, 6)),
                Fila(8, T("A8", "GEA"), T("C8", "Eva Gil")),
                Fila(9, T("A9", "GEA02"), F("C9", 2026, 3, 7)))),
            "1: Ana Ruiz 05/01/2026-06/02/2026 / GEA02 Gea: Eva Gil 07/03/2026-");
    }


    // La S-88 en tarjeta: cada reunión en una cara, hasta tres años lado a lado y los meses abreviados.
    private static void AsistenciaS88Tarjeta()
    {
        string ruta = Path.Combine(Path.GetTempPath(), $"s88_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(ruta)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                void Cara(string titulo, string[] primero, string[] segundo)
                {
                    var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(new iText.Kernel.Geom.PageSize(431, 289)));
                    void Letras(float x, float y, string t) => lienzo.BeginText().SetFontAndSize(letra, 7).MoveText(x, y).ShowText(t).EndText();
                    Letras(52, 266, "REGISTRO DE ASISTENCIA A LAS REUNIONES DE CONGREGACIÓN");
                    Letras(17, 249, titulo);
                    Letras(24, 226, "Año"); Letras(22, 219, "24/25"); Letras(159, 226, "Año"); Letras(158, 219, "25/26");
                    string[] meses = { "Sept.", "Oct.", "Nov.", "Dic.", "En.", "Feb.", "Mzo.", "Abr.", "Mayo", "Jun.", "Jul.", "Ag." };
                    for (int m = 0; m < 12; m++)
                    {
                        float y = 205 - m * 14;
                        foreach (float x in new[] { 20f, 156f, 286f }) Letras(x, y, meses[m]);
                        foreach (var (x, dato) in new[] { (0f, primero.ElementAtOrDefault(m)), (136f, segundo.ElementAtOrDefault(m)) })
                        {
                            if (dato is null) continue;
                            string[] cifras = dato.Split(' ');
                            Letras(52 + x, y, cifras[0]); Letras(84 + x, y, cifras[1]); Letras(128 + x, y, cifras[2]);
                        }
                    }
                }
                Cara("Reunión de entre semana", new[] { "3 88 29", "5 178 36" }, new[] { "4 141 35" });
                Cara("Reunión del fin de semana", new[] { "5 162 32" }, Array.Empty<string>());
            }

            Ver("S-88 en tarjeta: las dos caras, los años lado a lado y los meses abreviados",
                string.Join(" · ", ConvertidorS88.Leer(ruta).OrderBy(d => d.Mes).ThenBy(d => d.Tipo).Select(d => $"{d.Mes} {d.Tipo} {d.Reuniones}/{d.Asistencia}")),
                "2024-09 EntreSemana 3/88 · 2024-09 FinDeSemana 5/162 · 2024-10 EntreSemana 5/178 · 2025-09 EntreSemana 4/141");
        }
        finally { try { File.Delete(ruta); } catch (IOException) { } }
    }
}
