using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Windows.Controls;
using SCCosmos;
using SCCosmos.Sincro;

// Casos de los archivos de una visita que se leían mal (datos inventados): la S-21 de una persona cuyo primer
// apellido es un mes, los rótulos que el S-13 en Excel repite en cada página y las direcciones de las listas de contactos.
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

    // El S-13 en Excel con el pueblo y, debajo, su código: un código sin número no es otro territorio y un rótulo suelto
    // tampoco. Donde los territorios no llevan código, un nombre sin nada apuntado sí es un territorio por trabajar.
    private static void RegistroS13ExcelCodigosSinNumero()
    {
        static string T(string r, string texto) => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{texto}</t></is></c>";
        static string F(string r, int a, int m, int d) => $"<c r=\"{r}\"><v>{new DateTime(a, m, d).ToOADate().ToString(CultureInfo.InvariantCulture)}</v></c>";
        static string Fila(int n, params string[] celdas) => $"<row r=\"{n}\">{string.Concat(celdas)}</row>";
        static string Leer(params string[] filas)
        {
            string ruta = Path.Combine(Path.GetTempPath(), $"s13_{Guid.NewGuid():N}.xlsx");

            try
            {
                using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
                using (var w = new StreamWriter(zip.CreateEntry("xl/worksheets/sheet1.xml").Open()))
                {
                    w.Write("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
                        + Fila(4, T("C4", "Núm. de Territorio"), T("D4", "Última fecha en que se completó*"), T("E4", "Asignado a"), T("G4", "Asignado a"))
                        + Fila(5, T("E5", "Fecha en que se asignó"), T("F5", "Fecha en que se completó"), T("G5", "Fecha en que se asignó"), T("H5", "Fecha en que se completó"))
                        + string.Concat(filas) + "</sheetData></worksheet>");
                }

                return string.Join(" / ", ConvertidorS13.ConvertirArchivo(ruta).Select(t => $"{t.Nombre}: {t.AsignadoA} {t.FechaAsignado}-{t.FechaCompletado}"));
            }
            finally
            {
                try { File.Delete(ruta); } catch (IOException) { }
            }
        }

        Ver("S-13 Excel: el código sin número de un pueblo no es otro territorio (ni sin trabajar), y un rótulo suelto tampoco",
            Leer(
                Fila(6, T("C6", "ALLEPUZ"), T("E6", "Eva Gil")), Fila(7, T("C7", "ALL01"), F("E7", 2026, 1, 5), F("F7", 2026, 2, 6)),
                Fila(8, T("C8", "ALLEPUZ"), T("E8", "Ana Ruiz")), Fila(9, T("C9", "ALL02"), F("E9", 2026, 3, 7)),
                Fila(10, T("C10", "BEZAS"), T("E10", "Pablo Mora")), Fila(11, T("C11", "BZS"), F("E11", 2026, 4, 8), F("F11", 2026, 5, 9)),
                Fila(12, T("C12", "CEDRILLAS")), Fila(13, T("C13", "CDR")),
                Fila(20, T("C20", "Campañas"))),
            "ALL01 Allepuz: Eva Gil 05/01/2026-06/02/2026 / ALL02 Allepuz: Ana Ruiz 07/03/2026- / BEZAS: Pablo Mora 08/04/2026-09/05/2026 / CEDRILLAS:  -");

        Ver("S-13 Excel: sin códigos, un territorio con nombre y sin nada apuntado sigue contando",
            Leer(Fila(6, T("C6", "1"), T("E6", "Eva Gil")), Fila(7, F("E7", 2026, 1, 5)), Fila(8, T("C8", "Polígono"))),
            "1: Eva Gil 05/01/2026- / Polígono:  -");
    }
    // Las direcciones de una lista de contactos frente a las de las fichas: lo que solo cambia la forma no es un
    // cambio; al guardar se conservan el código postal y el pueblo de la ficha si la lista no los trae, y las
    // coordenadas solo se borran si cambia la calle o el número.
    private static void DireccionesDeContactos()
    {
        const string Ficha = "Calle Peñarroya 9, 44140 Cantavieja, Teruel";
        string[] pueblos = { "Cantavieja", "Mora de Rubielos" };

        Ver("Contactos: la misma dirección escrita de otra forma no es un cambio (ni poner el tipo de vía que no estaba); con el piso o con otro número, sí",
            string.Join(" ", new[]
            {
                ConvertidorContactos.MismaDireccion("Avenida del Maestrazgo 14, 44140 Cantavieja, Teruel", "Avda. Maestrazgo, nº 14"),
                ConvertidorContactos.MismaDireccion("C. Peñarroya, 9, 44140 Cantavieja, Teruel", "C/ Peñarroya 9 - Cantavieja"),
                ConvertidorContactos.MismaDireccion("Peñarroya 9", "Calle Peñarroya, 9"),
                ConvertidorContactos.MismaDireccion("Pº de los Chopos Cabeceros 2", "Paseo Chopos Cabeceros 2"),
                ConvertidorContactos.MismaDireccion("Calle Peñarroya 9", "C/ Peñarroya 9, 2º Izq."),
                ConvertidorContactos.MismaDireccion("Calle Peñarroya 9", "Calle Peñarroya 11"),
            }),
            "True True True True False False");

        Ver("Contactos: al guardar, si la lista no trae el código postal, el pueblo de la ficha con el suyo; si acaba en otro lugar, como viene",
            string.Join(" | ", new[]
            {
                ConvertidorContactos.DireccionAlGuardar(Ficha, "C/ Peñarroya 9, 2º Izq.", pueblos),
                ConvertidorContactos.DireccionAlGuardar(Ficha, "C/ Peñarroya 9, 2º Izq. - Cantavieja", pueblos),
                ConvertidorContactos.DireccionAlGuardar(Ficha, "C/ Peñarroya 9 (Cantavieja, Teruel)", pueblos),
                ConvertidorContactos.DireccionAlGuardar(Ficha, "Calle Cantavieja 3", pueblos),
                ConvertidorContactos.DireccionAlGuardar(Ficha, "Calle Alta 3, Mora de Rubielos", pueblos),
                ConvertidorContactos.DireccionAlGuardar(Ficha, "Calle Alta 3, 44400 Mora de Rubielos", pueblos),
                ConvertidorContactos.DireccionAlGuardar("Calle Alta 3, 44400 Mora de Rubielos, Teruel", "C/ Alta 3, 1º B - Mora", pueblos),
            }),
            "C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel | C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel | C/ Peñarroya 9, 44140 Cantavieja, Teruel"
            + " | Calle Cantavieja 3, 44140 Cantavieja, Teruel | Calle Alta 3, Mora de Rubielos | Calle Alta 3, 44400 Mora de Rubielos | C/ Alta 3, 1º B, 44400 Mora de Rubielos, Teruel");

        Ver("Contactos: sin código postal en la ficha, solo se añade su último trozo si es un pueblo de la congregación",
            string.Join(" | ", new[]
            {
                ConvertidorContactos.DireccionAlGuardar("Calle Peñarroya 9, Cantavieja", "Calle Alta 3", pueblos),
                ConvertidorContactos.DireccionAlGuardar("Calle Peñarroya 9, Bajo B", "Calle Alta 3", pueblos),
                ConvertidorContactos.DireccionAlGuardar("", "Calle Alta 3", pueblos),
            }),
            "Calle Alta 3, Cantavieja | Calle Alta 3 | Calle Alta 3");

        Ver("Contactos: sigue en el mismo sitio si solo cambia el piso o se añade el pueblo; en otra calle u otro número, no",
            string.Join(" ", new[]
            {
                ConvertidorContactos.MismaUbicacion(Ficha, "C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel"),
                ConvertidorContactos.MismaUbicacion("Calle Peñarroya 9, 2º A, 44140 Cantavieja, Teruel", "C/ Peñarroya 9, 3º B, 44140 Cantavieja, Teruel"),
                ConvertidorContactos.MismaUbicacion("Calle Peñarroya 9", "Calle Peñarroya 11"),
                ConvertidorContactos.MismaUbicacion("Calle Peñarroya 9", "Calle Alta 9"),
                ConvertidorContactos.MismaUbicacion("", "Calle Alta 3"),
            }),
            "True True False False False");
        // Al guardar: con el piso de más, las coordenadas siguen; en otra calle, se borran (para buscarlas otra vez);
        // si solo cambia el teléfono, la dirección y las coordenadas no se tocan.
        Exec($"INSERT INTO Personas (Id, Nombre, CongregacionCodigo, Direccion, Latitud, Longitud) VALUES "
            + $"(990101, 'Prueba Valacloche, Ana', 'DX1', '{Ficha}', 40.5, -0.4), (990102, 'Prueba Valacloche, Lope', 'DX1', '{Ficha}', 40.5, -0.4), "
            + $"(990103, 'Prueba Valacloche, Eva', 'DX1', '{Ficha}', 40.5, -0.4)");

        try
        {
            // En la ventana: la fila enseña la dirección como quedará, no propone la que solo cambia de forma, y al
            // guardar queda la que enseña.
            string csv = Path.Combine(Path.GetTempPath(), $"contactos_{Guid.NewGuid():N}.csv");

            try
            {
                File.WriteAllText(csv, "Nombre y apellidos;Teléfono;Email;Dirección;Contacto de emergencia;Teléfono de emergencia\nAna Prueba Valacloche;;;C/ Peñarroya 9, 2º Izq. - Cantavieja;;\nEva Prueba Valacloche;;;Calle Peñarroya, nº 9;;");
                var ventana = new ContactosWindow("DX1", "Congregación inventada", csv, true);
                ventana.Cargar();
                var filas = (List<ContactosWindow.FilaContacto>)((DataGrid)ventana.FindName("GridContactos")).ItemsSource;
                string Fila(string nombre) => filas.Where(f => f.Nombre == nombre).Select(f => $"{f.DireccionEditada} · {f.Direccion.Nota} · {f.Aplicar}").Single();
                string enVentana = $"{Fila("Ana Prueba Valacloche")} | {Fila("Eva Prueba Valacloche")}";
                int guardadas = ventana.GuardarMarcadas();

                Ver("Contactos: la ventana enseña y guarda la dirección con el código postal y el pueblo de la ficha, y no propone la que solo cambia de forma",
                    $"{enVentana} || {guardadas} guardada || {Texto("SELECT Direccion || ' (' || Latitud || ')' FROM Personas WHERE Id = 990101")}",
                    $"C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel · antes: {Ficha} · True | Calle Peñarroya, nº 9, 44140 Cantavieja, Teruel · sin cambios · False"
                    + " || 1 guardada || C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel (40.5)");
                ventana.Close();
            }
            finally
            {
                File.Delete(csv);
            }

            DatabaseHelper.GuardarDatosContacto(new[]
            {
                (990101, (string)null!, (string)null!, ConvertidorContactos.DireccionAlGuardar(Ficha, "C/ Peñarroya 9, 2º Izq.", pueblos), (string)null!, (string)null!),
                (990102, (string)null!, (string)null!, "Calle Alta 3, 44140 Cantavieja, Teruel", (string)null!, (string)null!),
                (990103, "600 000 004", (string)null!, (string)null!, (string)null!, (string)null!),
            });

            Ver("Contactos: al guardar, las coordenadas solo se borran si es otro sitio",
                Texto("SELECT group_concat(Direccion || ' (' || Latitud || ', ' || Longitud || ')', ' | ') FROM (SELECT * FROM Personas WHERE Id BETWEEN 990101 AND 990103 ORDER BY Id)"),
                $"C/ Peñarroya 9, 2º Izq., 44140 Cantavieja, Teruel (40.5, -0.4) | Calle Alta 3, 44140 Cantavieja, Teruel (0.0, 0.0) | {Ficha} (40.5, -0.4)");
        }
        finally
        {
            Exec("DELETE FROM Personas WHERE Id BETWEEN 990101 AND 990103");
        }
    }
}
