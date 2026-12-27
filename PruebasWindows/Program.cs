using System.Reflection;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using SCCosmos;
using SCCosmos.Sincro;

// Reglas de la app de Windows: código real sobre una base temporal con datos
// inventados. Nunca toca la base de la app ni arranca la sincronización.
internal static partial class Programa
{
    private static string _cadena = "";
    private static int _total, _fallos;

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string carpeta = Path.Combine(Path.GetTempPath(), "PruebasWindows_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        string ruta = Path.Combine(carpeta, "pruebas.db");
        try
        {
            DatabaseHelper.RutaParaPruebas = ruta;
            _cadena = $"Data Source={ruta};Pooling=False";
            if (!string.Equals(DatabaseHelper.RutaBaseDatos, ruta, StringComparison.OrdinalIgnoreCase)) return 3;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Dark });
            app.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/SCCosmos;component/Recursos/Tema.xaml") });
            DatabaseHelper.InicializarDatabase();
            new SincroAlmacen(ruta, "pruebas").Asegurar();
            Visitas();
            Importar();
            Ventana();
            TarjetasDeLaMismaPersona();
            Formulario();
            Fusion();
            GuardarFicha();
            ActividadInicio();
            RegistroS13Excel();
            RegistroS13Pdf();
            RegistroS13PdfZonas();
            RegistroS13PdfNumeroArriba();
            RegistroS13PdfCodigos();
            RegistroS13Word();
            RegistroS13ExcelHojas();
        RegistroS13ExcelRotulos();
        RegistroS13ExcelCodigosSinNumero();
        DireccionesDeContactos();
            AsistenciaS88Tarjeta();
            VisitaPasada();
            ProgramaDeLaVisitaPdf();
            ContactosNwsWord();
            DatosDeContacto();
            ContactosOfficeAntiguo();
            AsistenciaS88();
            CuentasS30S26();
            PasoDatosDeContacto();
            VariosArchivosDeContacto();
            TiempoHorasPasadas();
            TiempoTercerDia();
            PueblosDelTerritorio();
            DesignacionesYFechasJwHub();
            AplicarTodosJwHub();
            DesplazarSemanasCalendario();
            RutaEnPdf();
            InicioLdcInstructoresSolicitudes();
            BajasDesdeJwHub();
            NavegadoresParaJwOrg();
            EsquemaDeUnPcNuevo();
            BotonesDeVisitas();
            CadaVisitaConLoSuyo();
            TerritoriosDeCadaVisita();
            S303EnVisitasPasadas();
            NotasSinCrearlas();
            SemanaConVariasActividades();
            HorariosDeJwHub();
            AgendaEnLaBase();
            ArchivoDelCircuito();
            ResumenDeDescargas();
            ContactosDeFichaNws();
            RegistroS13ConTipo();
            TerritorioSinAsignar();
            NombresDelPrograma();
            ConfiguracionSoloLoCambiado();
            FormularioMaximosYNumero();
            RequisitoDeHoras();
            AjustesDeAvisos();
            ProgramaWebRecibido();
            FormularioEntreVarios();
            ArchivosDeOtroPcConContrasena();
            DireccionesGoogle();
            TarjetaS21CasillasDeTexto();
            TarjetaS21Wingdings();
            TarjetaS21DosAnios();
            TarjetaS21ConUnMesEnElNombre();
            AniosDeLasS21Subidas();
            TareasDeCircuito();
            ContactoFrenteAJwHub();
            DireccionesDePersonas();
            CupoDeGoogle(carpeta);
            Ver("Tailscale: qué hacer según su estado (conectado, desconectado, sin sesión, sin servicio)",
                string.Join("|", new[] { "{\"BackendState\":\"Running\"}", "{\"BackendState\":\"Stopped\"}", "{\"BackendState\":\"NeedsLogin\"}", "failed to connect to local tailscaled" }
                    .Select(s => TailscalePc.Interpretar(s).Accion)),
                "Nada|Conectar|Avisar|Avisar");
            Ver("sin motor de sincronización", SincronizacionRed.Config is null, true);
            string log = Path.Combine(carpeta, "errores.log");
            Ver("sin errores anotados", File.Exists(log) ? File.ReadLines(log).First() : "", "");
        }
        catch (Exception ex) { Console.WriteLine($"[FALLO] {ex}"); _fallos++; }
        finally { SqliteConnection.ClearAllPools(); try { Directory.Delete(carpeta, true); } catch (IOException) { } }
        Console.WriteLine($"{_total - _fallos}/{_total} comprobaciones superadas.");
        return _fallos == 0 ? 0 : 1;
    }

    private static void Visitas()
    {
        long uno = Ficha("A1", "Uno Inventado Prueba");
        Guardar("A1", "2026-10", Tarjeta("Uno Inventado Prueba"));
        Exec($"UPDATE Personas SET Servicio = 'Precursor regular' WHERE Id = {uno}");
        Ver("la última visita muestra la ficha", Fila("A1", "2026-10", uno).Servicio, "Precursor regular");
        Guardar("A1", "2026-12", Tarjeta("Uno Inventado Prueba"));
        Exec($"UPDATE Personas SET Servicio = 'Misionero', FechaEliminacion = '15/11/2026' WHERE Id = {uno}");
        Ver("la anterior queda como se veía", Fila("A1", "2026-10", uno).Servicio, "Precursor regular");
        Ver("la nueva última, la ficha", Fila("A1", "2026-12", uno).Servicio, "Misionero");
        Ver("en su visita no consta la baja", Fila("A1", "2026-10", uno).FechaEliminacion ?? "", "");
        Ver("arrastrada a un mes posterior, sí", Fila("A1", "2026-11", uno).FechaEliminacion, "15/11/2026");
        long dos = Ficha("A2", "Dos Inventado Prueba", servicio: "Precursor regular");
        Guardar("A2", "2026-10", Tarjeta("Dos Inventado Prueba"));
        Exec($"UPDATE Personas SET CongregacionCodigo = 'A3', Servicio = 'Misionero' WHERE Id = {dos}");
        Ver("trasladada: sigue en su visita con lo que tenía", Fila("A2", "2026-10", dos).Servicio, "Precursor regular");
        Ver("pero no en los meses siguientes", DatabaseHelper.ObtenerPersonasHistoricasPorMes("A2", "2026-11").Count, 0);
    }

    private static void Importar()
    {
        long ana = Ficha("B1", "Ana Inventada Uno", hub: "Ana Inventada Uno", servicio: "Precursor regular", nacimiento: "01/01/1970");
        long zoilo = Ficha("B1", "Zoilo Ñáñez Inventado", hub: "Zoilo Ñáñez Inventado");
        long padre = Ficha("B1", "Ciro Inventado Mora", hub: "Ciro Inventado Mora", nacimiento: "01/01/1965");
        long eloy = Ficha("B1", "Eloy Inventado Ruiz", hub: "Eloy Inventado Ruiz", nombramiento: "Anciano");
        var sinTocar = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Ruiz Inventado, Eloy" };
        var tarjetas = new List<PersonaJson> { Tarjeta("Ana Inventada Uno", nacimiento: "13/09/1969", horas: "30"), Tarjeta("Nañez Inventado, Zoilo", horas: "12"), Tarjeta("Mora Inventado, Ciro", nacimiento: "13/09/1999"), Tarjeta("Ruiz Inventado, Eloy", nombramiento: "Siervo ministerial", horas: "9") };
        DatabaseHelper.GuardarVersionHistoricaJSON("B1", "2026-10", tarjetas, null, sinTocar);
        Ver("la tarjeta vacía no borra el servicio", Campo(ana, "Servicio"), "Precursor regular");
        Ver("la fecha exacta sustituye a la aproximada", Campo(ana, "FechaNacimiento"), "13/09/1969");
        Ver("otro orden y sin acentos: la misma ficha", Texto($"SELECT Horas FROM ActividadPersonas WHERE PersonaId = {zoilo}"), "12");
        Ver("padre e hijo no se unen", Campo(padre, "FechaNacimiento"), "01/01/1965");
        Ver("el hijo tiene ficha e instantánea", Texto("SELECT COUNT(*) FROM Personas s JOIN Personas r ON r.Id = s.PersonaRaizId WHERE r.Nombre = 'Mora Inventado, Ciro' AND s.MesHistorico = '2026-10'"), "1");
        Ver("lo decidido no cambia", Campo(eloy, "Nombramiento"), "Anciano");
        Ver("pero guarda su actividad", Texto($"SELECT Horas FROM ActividadPersonas WHERE PersonaId = {eloy}"), "9");
        string marca = Marca();
        DatabaseHelper.GuardarVersionHistoricaJSON("B1", "2026-10", tarjetas, null, sinTocar);
        Ver("repetir no reescribe la actividad", Cambios(marca), "0");
    }

    private static void Ventana()
    {
        Ficha("V1", "Hub Inventado Uno", hub: "Hub Inventado Uno");
        Ver("con cuenta de Hub, un servicio nuevo se pregunta", Conflictos("V1", Tarjeta("Hub Inventado Uno", servicio: "Precursor regular")), "1");
        Ficha("V2", "Sin Cuenta Inventada");
        Ver("sin cuenta, se rellena", Conflictos("V2", Tarjeta("Sin Cuenta Inventada", servicio: "Precursor regular")), "0");
        Ficha("V3", "Fecha Inventada Uno", hub: "Fecha Inventada Uno", nacimiento: "01/01/1970");
        Ver("la fecha aproximada que encaja no es conflicto", Conflictos("V3", Tarjeta("Fecha Inventada Uno", nacimiento: "13/09/1969")), "0");
        Ficha("V4", "Fecha Inventada Dos", hub: "Fecha Inventada Dos", nacimiento: "13/09/1969");
        Ver("dos fechas exactas distintas, sí", Conflictos("V4", Tarjeta("Fecha Inventada Dos", nacimiento: "14/09/1969")), "1");
    }

    // El S-21 escribe a veces el nombre de otra forma de un año a otro: la misma persona (una
    // fila y una ficha, con la actividad de todas sus tarjetas). Datos inventados.
    private static void TarjetasDeLaMismaPersona()
    {
        Ver("nombres: puntuación, espacios y «Mª» son lo mismo; una letra distinta, no (pero se pregunta); palabras cortas, nunca",
            string.Join(" ", new[]
            {
                NombresPersona.Equivalentes("( INVENTADA . )  ANA", "( INVENTADA )   ANA"),
                NombresPersona.Equivalentes("( FICTICIA )  Mª LUZ", "( FICTICIA )   MARIA  LUZ"),
                NombresPersona.Equivalentes("( FICTICIA ) M.ª LUZ", "Luz María Ficticia"),
                NombresPersona.Equivalentes("PRUEBA-EJEMPLO.  LOPE", "PRUEBA - EJEMPLO .   LOPE"),
                NombresPersona.Equivalentes("( FICTICIA )  MIRIAN", "( FICTICIA )   MIRIAM"),
                NombresPersona.UnaLetraDistinta("( FICTICIA )  MIRIAN", "( FICTICIA )   MIRIAM"),
                NombresPersona.UnaLetraDistinta("( FICTICIO ) LUCI0", "( FICTICIO ) LUCIO"),
                NombresPersona.UnaLetraDistinta("Ana Ficticia", "Eva Ficticia"),
                NombresPersona.UnaLetraDistinta("Luz Ficticia", "Luz Ficticia"),
            }),
            "True True True True False True True False False");

        PersonaJson T(string nombre, string anio, string nacimiento = "02/03/1980", string horas = "")
        {
            var t = Tarjeta(nombre, nacimiento: nacimiento, horas: horas);
            t.AnioServicio = anio;
            t.Sexo = "Mujer";
            return t;
        }

        var ventana = new SyncJsonWindow("U1", new List<PersonaJson>
        {
            T("( INVENTADA . )  ANA", "2026"), T("( INVENTADA )   ANA", "2027"),
            T("( FICTICIA )  Mª LUZ", "2026"), T("( FICTICIA )   MARIA  LUZ", "2027"),
            T("PRUEBA-EJEMPLO.  LOPE", "2026"), T("PRUEBA - EJEMPLO .   LOPE", "2027"),
            T("( FICTICIA )  MIRIAN", "2026"), T("( FICTICIA )   MIRIAM", "2027"),
            T("Pérez Ficticio, Rosa", "2027", "01/01/1950"), T("Rosa Ficticio Pérez", "2027", "01/01/1990"),
        }, null, "2026-12");
        var nuevos = ((DataGrid)ventana.FindName("GridNuevos")).ItemsSource.Cast<SyncJsonWindow.SyncItem>().ToList();
        string Filas() => string.Join(" | ", nuevos.Select(n => $"{n.NombreVisual} [{n.Tarjetas.Count}]{(n.Sugerencia != null ? " ?" : "")}"));
        Ver("ventana: las variantes, una fila (con el nombre de la más reciente); una letra distinta, dos; del mismo año, dos (y sin nadie en la base, no se propone unir)",
            Filas(),
            "( INVENTADA )   ANA [2] | ( FICTICIA )   MARIA  LUZ [2] | PRUEBA - EJEMPLO .   LOPE [2] | ( FICTICIA )   MIRIAM [1] | Pérez Ficticio, Rosa [1] | Rosa Ficticio Pérez [1] | ( FICTICIA )  MIRIAN [1]");

        // «Unir con…»: solo quien ya está en la base (con tarjeta o sin ella), con su porcentaje y de más
        // a menos; las otras nuevas, no. Un matrimonio comparte apellidos: el sexo y las fechas lo bajan.
        void Guardada(string nombre, string sexo, string nacimiento) =>
            Exec($"UPDATE Personas SET Sexo = '{sexo}', FechaNacimiento = '{nacimiento}' WHERE Id = {Ficha("U1B", nombre)}");
        Guardada("( FICTICIA )   MIRIAM", "Mujer", "02/03/1980");
        Guardada("Ficticia Inventado, Pedro", "Hombre", "05/06/1978");
        Guardada("Sánchez Distinta, Olga", "Mujer", "01/01/1960");
        var enBase = new SyncJsonWindow("U1B", new List<PersonaJson>
        {
            T("( FICTICIA )   MIRIAM", "2027"), T("( FICTICIA )  MIRIAN", "2026"),
            T("Ficticia Inventado, Petra", "2027", "07/08/1979"),
        }, null, "2026-12");
        List<SyncJsonWindow.SyncItem> Rejilla(SyncJsonWindow v, string cual) => ((DataGrid)v.FindName(cual)).ItemsSource.Cast<SyncJsonWindow.SyncItem>().ToList();
        string Lista(SyncJsonWindow.SyncItem de) => string.Join(" | ", enBase.Candidatos(de).Select(x => $"{x.TextoSimilitud} {x.Texto}"));
        var miriam = Rejilla(enBase, "GridNuevos").First(n => n.NombreVisual.EndsWith("MIRIAN", StringComparison.Ordinal));
        var petra = Rejilla(enBase, "GridNuevos").First(n => n.NombreVisual.EndsWith("Petra", StringComparison.Ordinal));
        Ver("«Unir con…»: solo quien ya está en la base, con el porcentaje, de más a menos (otro sexo u otras fechas, menos)",
            $"{ventana.Candidatos(nuevos[0]).Count} / {Lista(miriam)} / {Lista(petra)} / propone: {miriam.Sugerencia?.Nombre ?? "nadie"}, {petra.Sugerencia?.Nombre ?? "nadie"}",
            "0 / 85 % ( FICTICIA )   MIRIAM   (con ficha) | 33 % Ficticia Inventado, Pedro   (ficha sin tarjeta en este S-21; otro sexo) | 0 % Sánchez Distinta, Olga   (ficha sin tarjeta en este S-21; otras fechas)"
            + " / 50 % Ficticia Inventado, Pedro   (ficha sin tarjeta en este S-21; otro sexo) | 33 % ( FICTICIA )   MIRIAM   (con ficha; otras fechas) | 0 % Sánchez Distinta, Olga   (ficha sin tarjeta en este S-21; otras fechas)"
            + " / propone: ( FICTICIA )   MIRIAM, nadie");
        enBase.Unir(miriam, miriam.Sugerencia);
        Ver("ventana: «Unir» las deja en una fila, con sus dos tarjetas (la más reciente, primero)",
            $"{Rejilla(enBase, "GridNuevos").Count} {Rejilla(enBase, "GridConflictos").Concat(Rejilla(enBase, "GridIguales")).First(n => n.NombreVisual.Contains("MIRIA", StringComparison.Ordinal)).Detalle.Split('\n')[0]}",
            "1 2 tarjetas: «( FICTICIA )   MIRIAM» (2027) y «( FICTICIA )  MIRIAN» (2026)");

        var principal = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["( FICTICIA )  MIRIAN"] = "( FICTICIA )   MIRIAM", ["( FICTICIA )   MIRIAM"] = "( FICTICIA )   MIRIAM" };
        DatabaseHelper.GuardarVersionHistoricaJSON("U2", "2026-12",
            new List<PersonaJson> { T("( FICTICIA )   MIRIAM", "2027", horas: "7"), T("( FICTICIA )  MIRIAN", "2026", horas: "5") },
            null, null, principal);
        Ver("al finalizar, las tarjetas unidas: una ficha, con su nombre más reciente y la actividad de los dos años",
            Texto("SELECT count(*) || ' ' || max(Nombre) || ' ' || (SELECT group_concat(a.AnioServicio || ':' || a.Horas, ',') FROM (SELECT * FROM ActividadPersonas WHERE PersonaId IN (SELECT Id FROM Personas WHERE CongregacionCodigo = 'U2' AND MesHistorico IS NULL) ORDER BY AnioServicio) a) FROM Personas WHERE CongregacionCodigo = 'U2' AND MesHistorico IS NULL"),
            "1 ( FICTICIA )   MIRIAM 2026:5,2027:7");

        // Unir: la actividad de las dos se junta; en un mes que las dos tienen distinto se queda la
        // de la otra (se avisa) y un mes vacío no borra el de la otra.
        PersonaJson ConMeses(string nombre, string anio, params (string Mes, string Horas)[] meses)
        {
            var t = T(nombre, anio);
            t.Informe = meses.Select(m => new InformeJson { Mes = m.Mes, Participacion = m.Horas.Length > 0, CursosBiblicos = "", Horas = m.Horas, Notas = "" }).ToList();
            return t;
        }
        string Actividad(string congre) => Texto($"SELECT group_concat(Mes || ':' || COALESCE(Horas, ''), ',') FROM (SELECT * FROM ActividadPersonas WHERE PersonaId IN (SELECT Id FROM Personas WHERE CongregacionCodigo = '{congre}' AND MesHistorico IS NULL) ORDER BY Id)");

        var a = ConMeses("( FICTICIA ) NURIA", "2027", ("septiembre", "10"), ("octubre", ""), ("noviembre", "7"));
        var b = ConMeses("( FICTICIA ) NURIO", "2027", ("septiembre", "12"), ("octubre", "5"));
        long nurio = Ficha("U3", b.Nombre); // ya añadida
        var dosNuevas = new SyncJsonWindow("U3", new List<PersonaJson> { a, b }, null, "2026-12");
        var filas = ((DataGrid)dosNuevas.FindName("GridNuevos")).ItemsSource.Cast<SyncJsonWindow.SyncItem>().ToList();
        var filaA = filas.First(f => f.NombreVisual.EndsWith("NURIA", StringComparison.Ordinal));
        string avisoNuevas = string.Join(", ", dosNuevas.Solapamiento(filaA, filaA.Sugerencia));
        dosNuevas.Unir(filaA, filaA.Sugerencia);
        DatabaseHelper.GuardarVersionHistoricaJSON("U3", "2026-12", new List<PersonaJson> { a, b },
            new Dictionary<string, int> { [a.Nombre] = (int)nurio, [b.Nombre] = (int)nurio });

        long olga = Ficha("U4", "Prueba Distinta, Olga");
        Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, PrecursorAuxiliar, Horas, Notas) VALUES ({olga}, 'septiembre', '2027', 1, 0, 0, 3, '')");
        var c = ConMeses("( OTRA ) OLGA", "2027", ("septiembre", "9"), ("octubre", "4"), ("noviembre", ""));
        var conFicha = new SyncJsonWindow("U4", new List<PersonaJson> { c }, null, "2026-12");
        var filaC = ((DataGrid)conFicha.FindName("GridNuevos")).ItemsSource.Cast<SyncJsonWindow.SyncItem>().First();
        var laFicha = conFicha.Candidatos(filaC).First(x => x.Ficha?.Id == olga);
        string avisoFicha = string.Join(", ", conFicha.Solapamiento(filaC, laFicha));
        conFicha.Unir(filaC, laFicha);
        DatabaseHelper.GuardarVersionHistoricaJSON("U4", "2026-12", new List<PersonaJson> { c },
            new Dictionary<string, int> { [c.Nombre] = (int)olga });

        long p1 = Ficha("U5", "Solape Inventado Uno"), p2 = Ficha("U5", "Solape Inventado Dos");
        Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, PrecursorAuxiliar, Horas, Notas) VALUES ({p1}, 'octubre', '2026', 1, 0, 0, 8, ''), ({p2}, 'octubre', '2026', 1, 0, 0, 9, ''), ({p1}, 'marzo', '2026', 1, 0, 0, '', ''), ({p2}, 'marzo', '2026', 1, 0, 0, NULL, ''), ({p1}, 'enero', '2026', 0, 0, 0, '', ''), ({p2}, 'enero', '2026', 1, 0, 0, 4, '')");

        Ver("Unir: avisa de los meses distintos en las dos; en ellos se queda la de la otra, y el resto (y un mes vacío no borra) se junta",
            $"{avisoNuevas} → {Actividad("U3")} / {avisoFicha} → {Actividad("U4")} (la ficha sigue: {Texto("SELECT count(*) FROM Personas WHERE CongregacionCodigo = 'U4' AND MesHistorico IS NULL")}) / ficha: {string.Join(", ", DatabaseHelper.MesesSolapados((int)p1, (int)p2))}",
            "septiembre (2027) → noviembre:7,septiembre:12,octubre:5 / septiembre (2027) → septiembre:3,octubre:4,noviembre:0 (la ficha sigue: 1) / ficha: octubre (2026)");
    }

    private static void Formulario()
    {
        string Elegido(FormularioPersonaWindow f, string combo) => ((f.FindName(combo) as ComboBox)?.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
        var con = new FormularioPersonaWindow(new Persona { Id = (int)Ficha("F1", "Eva Inventada Uno", hub: "Eva Inventada Uno", nombramiento: "Anciano"), Nombre = "Eva Inventada Uno", NombreJWHub = "Eva Inventada Uno", Nombramiento = "Anciano", CongregacionCodigo = "F1" }, new List<Persona>());
        con.CargarConflictosDesdeJson(new Persona { Nombre = "Eva Inventada Uno", Servicio = "Precursor regular", Nombramiento = "" });
        Ver("con cuenta, propone dejar la ficha", Elegido(con, "CmbServicio"), "(Vacío)");
        Ver("la tarjeta vacía no vacía el campo", Elegido(con, "CmbNombramiento"), "Anciano");
        var sin = new FormularioPersonaWindow(new Persona { Id = (int)Ficha("F1", "Eva Inventada Dos"), Nombre = "Eva Inventada Dos", CongregacionCodigo = "F1" }, new List<Persona>());
        sin.CargarConflictosDesdeJson(new Persona { Nombre = "Eva Inventada Dos", Servicio = "Precursor regular" });
        Ver("sin cuenta, propone la tarjeta", Elegido(sin, "CmbServicio"), "Precursor regular");
    }

    private static void Fusion()
    {
        long destino = Ficha("D1", "Destino Inventado Uno", hub: "Destino Inventado Uno");
        long origen = Ficha("D1", "Origen Inventado Uno", origen: "S21");
        long conyuge = Ficha("D1", "Conyuge Inventada Uno");
        Exec($"UPDATE Personas SET ConyugeId = {origen} WHERE Id = {conyuge}");
        foreach (var (p, mes, h) in new[] { (destino, "septiembre", "10"), (origen, "septiembre", "99"), (origen, "octubre", "20") })
            Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, PrecursorAuxiliar, Horas, Notas) VALUES ({p}, '{mes}', '2026', 1, 0, 0, '{h}', '')");
        Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, PrecursorAuxiliar, Horas, Notas) VALUES ({destino}, 'noviembre', '2026', 0, 0, 0, '', ''), ({origen}, 'noviembre', '2026', 1, 2, 0, 15, 'una nota')");
        foreach (var (p, mes, s) in new[] { (origen, "2026-10", "Precursor regular"), (origen, "2026-11", "Misionero"), (destino, "2026-11", "Anciano") })
            Exec($"INSERT INTO Personas (Nombre, CongregacionCodigo, Servicio, PersonaRaizId, MesHistorico) SELECT Nombre, 'D1', '{s}', {p}, '{mes}' FROM Personas WHERE Id = {p}");
        DatabaseHelper.FusionarYBorrarDefinitivo(DatabaseHelper.ObtenerPersonaPorId((int)destino), (int)origen);
        Ver("el mes repetido se queda el de la que queda", Texto($"SELECT Horas FROM ActividadPersonas WHERE PersonaId = {destino} AND Mes = 'septiembre'"), "10");
        Ver("el que no tenía pasa a ella", Texto($"SELECT Horas FROM ActividadPersonas WHERE PersonaId = {destino} AND Mes = 'octubre'"), "20");
        Ver("el mes repetido vacío en la que queda: se queda el que tiene datos", Texto($"SELECT Participacion || '|' || Horas || '|' || CursosBiblicos || '|' || Notas FROM ActividadPersonas WHERE PersonaId = {destino} AND Mes = 'noviembre'"), "1|15|2|una nota");
        Ver("la instantánea que no tenía pasa a ella", Texto($"SELECT Servicio FROM Personas WHERE PersonaRaizId = {destino} AND MesHistorico = '2026-10'"), "Precursor regular");
        Ver("la que tenía no cambia", Texto($"SELECT group_concat(Servicio) FROM Personas WHERE PersonaRaizId = {destino} AND MesHistorico = '2026-11'"), "Anciano");
        Ver("no queda nada de la otra", Texto($"SELECT COUNT(*) FROM Personas WHERE Id = {origen} OR PersonaRaizId = {origen}"), "0");
        Ver("el cónyuge apunta a la que queda", Campo(conyuge, "ConyugeId"), destino.ToString(CultureInfo.InvariantCulture));
    }

    private static void GuardarFicha()
    {
        long p = Ficha("G1", "Gala Inventada Uno");
        Exec($"INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, PrecursorAuxiliar, Horas, Notas, Cursos) VALUES ({p}, 'septiembre', '2026', 1, 0, 0, '', NULL, ''), ({p}, 'octubre', '2026', 1, 2, 1, '12', 'una nota', '2'), ({p}, 'noviembre', '2026', 0, 0, 0, NULL, '', NULL)");
        string marca = Marca();
        List<ActividadMensual> leida = DatabaseHelper.ObtenerActividadPersona((int)p);
        DatabaseHelper.ReemplazarActividadPersona((int)p, leida);
        Ver("guardar sin tocar nada no cambia ninguna fila", Cambios(marca), "0");
        marca = Marca();
        leida.First(m => m.Mes == "octubre").Horas = "33";
        DatabaseHelper.ReemplazarActividadPersona((int)p, leida);
        Ver("tocar un mes cambia solo ese", Cambios(marca), "1");
        leida.First(m => m.Mes == "octubre").CursosBiblicos = "5";
        DatabaseHelper.ReemplazarActividadPersona((int)p, leida);
        Ver("los cursos se guardan", Texto($"SELECT Cursos || '|' || CursosBiblicos FROM ActividadPersonas WHERE PersonaId = {p} AND Mes = 'octubre'"), "5|5");
    }

    // Inicio: cursos bíblicos y media de auxiliares con la regla común de Windows y
    // Android. Las filas preparadas de los meses sin informar y el mes que acaba de
    // empezar a llegar no cuentan.
    private static void ActividadInicio()
    {
        var filas = new List<ResumenActividadInicio.Fila>();
        DateTime agosto = new(2026, 8, 1), septiembre = new(2026, 9, 1), octubre = new(2026, 10, 1);
        for (int p = 1; p <= 10; p++)
        {
            filas.Add(new(p, agosto, true, 2, p == 1));
            filas.Add(new(p, septiembre, p <= 8, p <= 8 ? 1 : 0, p <= 3));
            filas.Add(new(p, octubre, p == 1, p == 1 ? 5 : 0, false));
            for (DateTime mes = new(2026, 11, 1); mes <= new DateTime(2027, 8, 1); mes = mes.AddMonths(1))
                filas.Add(new(p, mes, false, 0, p <= 2));
        }
        var r = ResumenActividadInicio.Calcular(filas, new DateTime(2026, 11, 8));
        Ver("actividad: mes de los cursos", r.MesReferencia, (DateTime?)septiembre);
        Ver("actividad: cursos del mes", r.CursosBiblicos, 8);
        Ver("actividad: media de auxiliares", r.MediaAuxiliares, 2.0);
        Ver("actividad: meses de la media", r.MesesMediaAuxiliares, 2);
        Ver("actividad: mes del año de servicio", ResumenActividadInicio.MesCalendario("Septiembre", "2027"), (DateTime?)septiembre);
    }

    // S-13 en PDF: dos formularios en la misma página (uno debajo de otro), números por zonas
    // («4-1»), territorios sin asignar, un número que parece fecha («4-20») y un formulario sin
    // la zona escrita (la cabecera de la tabla no es la zona).
    private static void RegistroS13Pdf()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "s13pdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            string pdf = Path.Combine(carpeta, "S-13.pdf");
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdf)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                iText.Kernel.Pdf.Canvas.PdfCanvas? lienzo = null;
                float alto = 0;
                void Pagina(float altura)
                {
                    lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(new iText.Kernel.Geom.PageSize(813, altura)));
                    alto = altura;
                }
                void Texto(float x, float y, string t) => lienzo!.BeginText().SetFontAndSize(letra, 9).MoveText(x, alto - y).ShowText(t).EndText();
                void Formulario(float arriba, string zona, (string Num, string Ultima, string Nombre, string Asignado, string Completado)[] filas)
                {
                    Texto(276, arriba + 95, "REGISTRO DE ASIGNACIÓN DE TERRITORIO");
                    if (zona.Length > 0) Texto(357, arriba + 118, zona);
                    Texto(79, arriba + 165, "Año de servicio:");
                    Texto(224, arriba + 165, "2026-2027");
                    Texto(124, arriba + 188, "Última fecha");
                    foreach (float x in new[] { 223f, 359f, 501f, 643f }) Texto(x, arriba + 188, "Asignado a");
                    Texto(87, arriba + 206, "Núm.");
                    float y = arriba + 242;
                    foreach (var f in filas)
                    {
                        Texto(89, y, f.Num);
                        Texto(138, y, f.Ultima);
                        if (f.Nombre.Length > 0) Texto(232, y - 8, f.Nombre);
                        if (f.Asignado.Length > 0) Texto(186, y + 11, f.Asignado);
                        if (f.Completado.Length > 0) Texto(245, y + 11, f.Completado);
                        y += 40;
                    }
                    Texto(79, arriba + 870, "S-13-S 1/22");
                }

                Pagina(1981);
                Formulario(0, "PASEO FLUVIAL - AV. PERÚ", new[]
                {
                    ("4-1", "5/26", "Ana Ruiz", "29/8/2026", "20/10/2026"),
                    ("4-2", "4/25", "", "", ""),
                    ("4-20", "9/25", "Lope Pérez", "2/7/2026", "")
                });
                Formulario(938, "LAS MORERAS - LA CAÑADA", new[] { ("10-1", "2/26", "Eva Gil", "29/8/2026", "") });
                Pagina(1043);
                Formulario(0, "", new[] { ("AH1", "3/26", "Pablo Mora", "1/9/2026", ""), ("AH2", "2/26", "", "", "") });
            }

            var deCarpeta = ConvertidorS13.ConvertirCarpeta(carpeta).Territorios;
            var deArchivo = ConvertidorS13.ConvertirArchivo(pdf);
            string Datos(string nombre) =>
                deCarpeta.FirstOrDefault(t => t.Nombre == nombre) is { } t
                    ? $"{t.AsignadoA}|{t.FechaAsignado}|{t.FechaCompletado}|{t.UltimaFechaCompletado}"
                    : "no está";

            Ver("S-13 PDF: cada formulario de la página, los números por zonas y los sin asignar; la zona una vez",
                string.Join(", ", deCarpeta.Select(t => t.Nombre)),
                "4-1 Paseo Fluvial - Av. Perú, 4-2 Paseo Fluvial - Av. Perú, 4-20 Paseo Fluvial - Av. Perú, 10-1 Las Moreras - La Cañada, AH1, AH2");
            Ver("S-13 PDF: por archivo, los mismos nombres",
                string.Join(", ", deArchivo.Select(t => t.Nombre)) == string.Join(", ", deCarpeta.Select(t => t.Nombre)),
                true);
            Ver("S-13 PDF: asignado, fechas y última fecha (el número «4-20» no es una fecha; sin asignar, solo la última)",
                string.Join(" / ", new[] { "4-1 Paseo Fluvial - Av. Perú", "4-2 Paseo Fluvial - Av. Perú", "4-20 Paseo Fluvial - Av. Perú", "10-1 Las Moreras - La Cañada", "AH1", "AH2" }.Select(Datos)),
                "Ana Ruiz|29/08/2026|20/10/2026|05/2026 / |||04/2025 / Lope Pérez|02/07/2026||09/2025 / Eva Gil|29/08/2026||02/2026 / Pablo Mora|01/09/2026||03/2026 / |||02/2026");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }
    }

    // S-13 en PDF hecho en Word: varias zonas en la página, cada una con su línea
    // «Año de servicio: 26/27 ZONA» y un solo título; una sin encabezado de tabla; otra con la línea
    // en una sola palabra (los espacios escritos) y un guion en la zona; el pie «S-13-S 1/22» pegado
    // a la última fila. Datos inventados.
    private static void RegistroS13PdfZonas()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "s13zonas_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            string pdf = Path.Combine(carpeta, "S-13.pdf");
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdf)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                void Texto(float x, float y, string t) => lienzo.BeginText().SetFontAndSize(letra, 9).MoveText(x, 842 - y).ShowText(t).EndText();
                void Encabezado(float y)
                {
                    Texto(70, y, "Última fecha");
                    foreach (float x in new[] { 143f, 248f, 351f, 455f }) Texto(x, y, "Asignado a");
                    Texto(35, y + 6, "Núm.");
                }
                void Fila(float y, string num, string ultima, string nombre, string asignado, string completado)
                {
                    Texto(45, y, num);
                    Texto(80, y, ultima);
                    if (nombre.Length > 0) Texto(150, y - 8, nombre);
                    if (asignado.Length > 0) Texto(133, y + 8, asignado);
                    if (completado.Length > 0) Texto(185, y + 8, completado);
                }

                Texto(145, 40, "REGISTRO DE ASIGNACIÓN DE TERRITORIO");
                Texto(34, 71, "Año de servicio:");
                Texto(146, 71, "26/27");
                Texto(191, 69, "ALIAGA");
                Encabezado(94);
                Fila(140, "1", "24/1/26", "", "", "");
                Fila(172, "2", "3/2/26", "Ana Ruiz", "5/3/26", "9/4/26");

                Texto(34, 240, "Año de servicio:");
                Texto(146, 240, "26/27");
                Texto(191, 241, "CEDRILLAS");
                Fila(275, "1", "21/10/25", "Eva Gil", "11/6/26", "1/10/26");

                Texto(34, 330, "Año  de servicio:      26/27          SANTA EULALIA");
                Encabezado(353);
                Fila(399, "1", "4/4/26", "Lope Pérez", "25/7/26", "");
                Fila(431, "2", "1/1/26", "", "", "");
                Texto(33, 451, "S-13-S 1/22");
            }

            var lista = ConvertidorS13.ConvertirArchivo(pdf);

            Ver("S-13 PDF por zonas (Word): cada zona de la página, la sin encabezado y la escrita en una sola palabra",
                string.Join(", ", lista.Select(t => t.Nombre)),
                "1 Aliaga, 2 Aliaga, 1 Cedrillas, 1 Santa Eulalia, 2 Santa Eulalia");
            Ver("S-13 PDF por zonas (Word): asignado, fechas y última fecha (el pie «1/22» no es la última fecha)",
                string.Join(" / ", lista.Select(t => $"{t.AsignadoA}|{t.FechaAsignado}|{t.FechaCompletado}|{t.UltimaFechaCompletado}")),
                "|||24/01/2026 / Ana Ruiz|05/03/2026|09/04/2026|03/02/2026 / Eva Gil|11/06/2026|01/10/2026|21/10/2025 / Lope Pérez|25/07/2026||04/04/2026 / |||01/01/2026");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }
    }

    // S-13 en PDF hecho con una hoja de cálculo: el número arriba de su casilla y, debajo, el
    // pueblo en dos renglones, la última fecha, el nombre y sus fechas; las casillas, de alto distinto, y un
    // código con un espacio antes del guion. Antes, la segunda línea del pueblo y las fechas
    // pasaban al territorio siguiente. Dos años de servicio, cada uno en su página: todas las
    // asignaciones de las dos, por fecha y sin repetir. Datos inventados.
    private static void RegistroS13PdfNumeroArriba()
    {
        string pdf = Path.Combine(Path.GetTempPath(), $"s13arriba_{Guid.NewGuid():N}.pdf");
        try
        {
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdf)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                iText.Kernel.Pdf.Canvas.PdfCanvas? lienzo = null;
                void Texto(float x, float y, string t) => lienzo!.BeginText().SetFontAndSize(letra, 7).MoveText(x, 842 - y).ShowText(t).EndText();
                void Pagina(string anio, string pie)
                {
                    lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                    Texto(150, 24, "REGISTRO DE ASIGNACIÓN DE TERRITORIO");
                    Texto(36, 57, "Año de Servicio:");
                    Texto(133, 57, anio);
                    foreach (float x in new[] { 200f, 296f, 393f, 489f }) Texto(x, 81, "Asignado a");
                    Texto(108, 87, "Última fecha en que se");
                    Texto(43, 90, "Núm. de terr.");
                    Texto(124, 96, "completó*");
                    foreach (float x in new[] { 180f, 276f, 373f, 469f }) { Texto(x, 96, "Fecha en que"); Texto(x + 5, 102, "se asignó"); }
                    foreach (float x in new[] { 228f, 325f, 421f, 518f }) { Texto(x, 96, "Fecha que se"); Texto(x + 5, 102, "completó"); }
                    Texto(36, 780, "*Cuando comience una nueva página, anote en esta columna la última fecha en que los territorios se completaron.");
                    Texto(36, 801, "S-13-S");
                    Texto(543, 801, pie);
                }

                Pagina("2027", "1/10");
                Texto(68, 114, "1");
                Texto(48, 123, "Villaprueba");
                Texto(124, 126, "30/08/2026");
                Texto(62, 135, "De…");

                Texto(68, 147, "2");
                Texto(199, 150, "Ana Ruiz");
                Texto(296, 150, "Eva Gil");
                Texto(48, 156, "Villaprueba");
                Texto(124, 159, "03/12/2026");
                Texto(62, 168, "De…");
                Texto(183, 168, "20/09/2026");
                Texto(231, 168, "19/10/2026");
                Texto(280, 168, "17/10/2026");

                Texto(65, 180, "3");
                Texto(199, 183, "Lope Pérez");
                Texto(47, 189, "Montefalso de");
                Texto(124, 192, "16/10/2025");
                Texto(64, 198, "la…");
                Texto(183, 201, "23/10/2026");
                Texto(231, 201, "15/12/2026");

                Texto(65, 219, "4");
                Texto(124, 225, "23/07/2026");
                Texto(41, 228, "Pradofalso De la …");

                Texto(57, 252, "Sol -9");
                Texto(124, 257, "01/03/2026");
                Texto(47, 261, "Solaprueba");

                // El año anterior; en el 3, la de Lope Pérez copiada también aquí.
                Pagina("2026", "6/10");
                Texto(68, 114, "2");
                Texto(199, 117, "Lope Pérez");
                Texto(48, 123, "Villaprueba");
                Texto(124, 126, "01/09/2025");
                Texto(183, 132, "05/01/2026");
                Texto(231, 132, "20/02/2026");
                Texto(62, 135, "De…");

                Texto(65, 147, "3");
                Texto(199, 150, "Eva Gil");
                Texto(296, 150, "Lope Pérez");
                Texto(47, 156, "Montefalso de");
                Texto(124, 159, "10/10/2025");
                Texto(64, 165, "la…");
                Texto(183, 168, "01/02/2026");
                Texto(231, 168, "15/03/2026");
                Texto(280, 168, "23/10/2026");
                Texto(328, 168, "15/12/2026");
            }

            Ver("S-13 PDF con el número arriba de su casilla: el pueblo entero y cada asignación de los dos años, por fecha, con la última fecha de su página",
                string.Join(" / ", ConvertidorS13.ConvertirArchivo(pdf).Select(t => $"{t.Nombre}|{t.AsignadoA}|{t.FechaAsignado}|{t.FechaCompletado}|{t.UltimaFechaCompletado}")),
                "1 Villaprueba De…||||30/08/2026"
                + " / 2 Villaprueba De…|Lope Pérez|05/01/2026|20/02/2026|01/09/2025 / 2 Villaprueba De…|Ana Ruiz|20/09/2026|19/10/2026|03/12/2026 / 2 Villaprueba De…|Eva Gil|17/10/2026||03/12/2026"
                + " / 3 Montefalso de la…|Eva Gil|01/02/2026|15/03/2026|10/10/2025 / 3 Montefalso de la…|Lope Pérez|23/10/2026|15/12/2026|16/10/2025"
                + " / 4 Pradofalso De la …||||23/07/2026 / Sol-9 Solaprueba||||01/03/2026");
        }
        finally { File.Delete(pdf); }
    }

    // S-13 en Excel con el formulario oficial: dos hojas (años de servicio), lo
    // mismo en las dos, una asignación que pasa de una hoja a otra, otra devuelta
    // sin completar y columnas propias a la derecha que no cuentan.
    private static void RegistroS13Excel()
    {
        static string T(string r, string texto) => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{texto}</t></is></c>";
        static string F(string r, int a, int m, int d) => $"<c r=\"{r}\"><v>{new DateTime(a, m, d).ToOADate().ToString(CultureInfo.InvariantCulture)}</v></c>";
        static string Fila(int n, params string[] celdas) => $"<row r=\"{n}\">{string.Concat(celdas)}</row>";
        static string Hoja(int anio, params string[] filas) =>
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>"
            + Fila(4, T("B4", "Año de servicio:"), $"<c r=\"C4\"><v>{anio}</v></c>")
            + Fila(6, T("B6", "Núm. de terr."), T("C6", "Última fecha en que se completó"), T("D6", "Asignado a"), T("F6", "Asignado a"), T("H6", "Meses totales"))
            + Fila(7, T("D7", "Fecha en que se asignó"), T("E7", "Fecha en que se completó"), T("F7", "Fecha en que se asignó"), T("G7", "Fecha en que se completó"), T("H7", "Asignado a"))
            + string.Concat(filas) + "</sheetData></worksheet>";

        string ruta = Path.Combine(Path.GetTempPath(), $"s13_{Guid.NewGuid():N}.xlsx");
        try
        {
            using (var zip = ZipFile.Open(ruta, ZipArchiveMode.Create))
            {
                void Entrada(string nombre, string xml) { using var w = new StreamWriter(zip.CreateEntry(nombre).Open()); w.Write(xml); }
                Entrada("xl/worksheets/sheet1.xml", Hoja(2026,
                    Fila(8, T("B8", "T 1"), F("C8", 2025, 11, 1), T("D8", "Ana Ruiz"), T("F8", "Lope Pérez"), T("H8", "Lope Pérez")),
                    Fila(9, F("D9", 2025, 10, 1), F("E9", 2025, 11, 1), F("F9", 2026, 1, 10), "<c r=\"H9\"><v>3</v></c>"),
                    Fila(10, T("B10", "T 2"), T("D10", "Eva Gil")),
                    Fila(11, F("D11", 2025, 9, 5), F("E11", 2026, 2, 1)),
                    Fila(12, T("B12", "T 3"), F("C12", 2024, 5, 1))));
                Entrada("xl/worksheets/sheet2.xml", Hoja(2025,
                    Fila(8, T("B8", "T 1"), T("D8", "Ana Ruiz")),
                    Fila(9, F("D9", 2025, 10, 1), F("E9", 2025, 11, 1)),
                    Fila(10, T("B10", "T 2"), T("D10", "Pablo Sanz"), T("F10", "Eva Gil")),
                    Fila(11, F("D11", 2025, 3, 1), F("F11", 2025, 8, 1))));
            }

            var lista = ConvertidorS13.ConvertirArchivo(ruta);
            string Vueltas(string nombre) => string.Join(" / ", lista.Where(t => t.Nombre == nombre).Select(t => $"{t.AsignadoA} {t.FechaAsignado}-{t.FechaCompletado}"));

            Ver("S-13 Excel: filas (sin las columnas propias)", lista.Count, 4);
            Ver("S-13 Excel: lo de las dos hojas, una vez", Vueltas("T 1"), "Ana Ruiz 01/10/2025-01/11/2025 / Lope Pérez 10/01/2026-");
            Ver("S-13 Excel: pasa de una hoja a otra", Vueltas("T 2"), "Eva Gil 01/08/2025-01/02/2026");
            Ver("S-13 Excel: territorio sin asignaciones", lista.Where(t => t.Nombre == "T 3").Select(t => t.AsignadoA + "|" + t.UltimaFechaCompletado).FirstOrDefault(), "|01/05/2024");
        }
        finally { try { File.Delete(ruta); } catch (IOException) { } }
    }

    // Las listas de contacto de las congregaciones, cada una con su formato (datos inventados).
    private static void DatosDeContacto()
    {
        static string Fila(ConvertidorContactos.Contacto c) => $"{c.Nombre}|{c.Telefono}|{c.Email}|{c.Direccion}|{c.ContactoEmergencia}|{c.TelefonoEmergencia}";
        static string Contactos(string ruta) => string.Join(" / ", ConvertidorContactos.SinRepetir(
            ConvertidorContactos.Leer(ruta).Select(t => ConvertidorContactos.Analizar(t)).SelectMany(ConvertidorContactos.Contactos)).Select(Fila));

        Ver("Contactos: qué es cada columna por su título",
            string.Join(",", new[] { "Teléfono móvil:", "E-mail", "Nombre y apellidos", "APELLIDOS", "Persona de contacto", "Tlf. emergencia", "Domicilio", "C.P.", "Parentesco", "Grupo", "Calle Mayor 5", "ana@correo.es" }
                .Select(ConvertidorContactos.CampoDeTitulo)),
            "Telefono,Email,NombreCompleto,Apellidos,ContactoEmergencia,TelefonoEmergencia,Direccion,CodigoPostal,Parentesco,Ignorar,Ignorar,Ignorar");

        string carpeta = Path.Combine(Path.GetTempPath(), "contactos_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            string csv = Path.Combine(carpeta, "lista.csv");
            File.WriteAllText(csv, string.Join("\r\n",
                "LISTA DE CONTACTOS · CONGREGACIÓN DE PRUEBA",
                "Nombre;Apellidos;Teléfono;Email;Dirección;C.P.;Localidad;Contacto de emergencia",
                "Ana;Ruiz Gil;600 111 222;ana@correo.es;C/ Mayor, 5;3800;Alcoy;María (madre) 600 123 456",
                "Nombre;Apellidos;Teléfono;Email;Dirección;C.P.;Localidad;Contacto de emergencia",
                "Lope;Pérez Sanz;;;;;;",
                "Eva;Gil Toro;965 000 111;;\"Plaza Sol; 3\";03800;Alcoy;"), new System.Text.UTF8Encoding(true));
            var tablaCsv = ConvertidorContactos.Leer(csv).Single();
            Ver("Contactos CSV: fila de títulos (tras el rótulo) y sin la marca del principio",
                $"{ConvertidorContactos.Analizar(tablaCsv).FilaTitulos} {tablaCsv.Filas[0][0][..5]}", "1 LISTA");
            Ver("Contactos CSV: datos de cada fila (sin títulos repetidos ni filas sin datos)",
                string.Join(" / ", ConvertidorContactos.Contactos(ConvertidorContactos.Analizar(tablaCsv)).Select(c => Fila(c) + "|" + c.Fila)),
                "Ana Ruiz Gil|600 111 222|ana@correo.es|C/ Mayor, 5, 03800 Alcoy|María (madre)|600 123 456|3 / Eva Gil Toro|965 000 111||Plaza Sol; 3, 03800 Alcoy|||6");

            string latin = Path.Combine(carpeta, "latin.csv");
            File.WriteAllBytes(latin, System.Text.Encoding.Latin1.GetBytes("Nombre,Teléfono\r\nJosé Gómez,600 222 333\r\n"));
            Ver("Contactos CSV en Latin-1 y con comas", Contactos(latin), "José Gómez|600 222 333||||");

            string sinTitulos = Path.Combine(carpeta, "sin_titulos.csv");
            File.WriteAllText(sinTitulos, string.Join("\n",
                "1;Ana Ruiz Gil;C/ Mayor 5;03800 Alcoy;600 111 222;ana@correo.es;María Gil 611 222 333",
                "2;Lope Pérez Sanz;Avda. Sol 3;03800 Alcoy;965 000 111;;Juan Pérez 622 333 444",
                "3;Eva Gil Toro;Plaza Luna 7;03800 Alcoy;633 444 555;eva@correo.es;Rosa Toro 644 555 666"));
            var analisisSinTitulos = ConvertidorContactos.Analizar(ConvertidorContactos.Leer(sinTitulos).Single());
            Ver("Contactos sin títulos: qué es cada columna por lo que contiene",
                string.Join(",", analisisSinTitulos.Columnas), "Ignorar,NombreCompleto,Direccion,Localidad,Telefono,Email,ContactoEmergencia");
            Ver("Contactos sin títulos: el contacto de emergencia y su teléfono, aparte",
                Fila(ConvertidorContactos.Contactos(analisisSinTitulos)[1]), "Lope Pérez Sanz|965 000 111||Avda. Sol 3, 03800 Alcoy|Juan Pérez|622 333 444");

            const string H = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
            static string T(string r, string texto) => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{texto}</t></is></c>";
            static string S(string r, int indice) => $"<c r=\"{r}\" t=\"s\"><v>{indice}</v></c>";
            static string N(string r, string valor) => $"<c r=\"{r}\"><v>{valor}</v></c>";
            static string R(int n, params string[] celdas) => $"<row r=\"{n}\">{string.Concat(celdas)}</row>";
            string xlsx = Path.Combine(carpeta, "grupos.xlsx");
            using (var zip = ZipFile.Open(xlsx, ZipArchiveMode.Create))
            {
                void Entrada(string nombre, string xml) { using var w = new StreamWriter(zip.CreateEntry(nombre).Open()); w.Write(xml); }
                Entrada("xl/workbook.xml", $"<workbook xmlns=\"{H}\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>"
                    + "<sheet name=\"Grupo 2\" sheetId=\"2\" r:id=\"rId2\"/><sheet name=\"Grupo 1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
                Entrada("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                    + "<Relationship Id=\"rId1\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Target=\"/xl/worksheets/sheet2.xml\"/></Relationships>");
                Entrada("xl/sharedStrings.xml", $"<sst xmlns=\"{H}\"><si><t>Nombre</t></si><si><r><t>Telé</t></r><r><t>fono</t></r></si></sst>");
                Entrada("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{H}\"><sheetData>"
                    + R(1, T("A1", "Grupo 1"))
                    + R(2, S("A2", 0), S("B2", 1), T("C2", "C.P."), S("D2", 0), S("E2", 1), T("F2", "C.P."))
                    + R(3, T("A3", "Ana Ruiz"), N("B3", "6.00111222E8"), N("C3", "3800"), T("D3", "Lope Pérez"), T("E3", "965 000 111"))
                    + "</sheetData></worksheet>");
                Entrada("xl/worksheets/sheet2.xml", $"<worksheet xmlns=\"{H}\"><sheetData>"
                    + R(1, T("A1", "Nombre y apellidos"), T("B1", "Email"))
                    + R(2, T("A2", "Eva Gil"), T("B2", "eva@correo.es"))
                    + R(3, T("A3", "Ana Ruiz"), T("B3", "ana@correo.es"))
                    + "</sheetData></worksheet>");
            }
            Ver("Contactos Excel: las hojas en su orden y las listas una al lado de otra, separadas",
                string.Join(", ", ConvertidorContactos.Leer(xlsx).Select(t => t.Nombre)), "Grupo 2, Grupo 1 (1), Grupo 1 (2)");
            Ver("Contactos Excel: teléfono y código postal guardados como número; la misma persona en dos hojas, una vez",
                Contactos(xlsx), "Eva Gil||eva@correo.es||| / Ana Ruiz|600111222|ana@correo.es|03800|| / Lope Pérez|965 000 111||||");

            const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            static string P(string texto) => "<w:p>" + string.Concat(texto.Split('\t').Select((t, i) =>
                (i > 0 ? "<w:r><w:tab/></w:r>" : "") + (t.Length > 0 ? $"<w:r><w:t xml:space=\"preserve\">{t}</w:t></w:r>" : ""))) + "</w:p>";
            static string C(string texto, int ancho = 1) => "<w:tc>" + (ancho > 1 ? $"<w:tcPr><w:gridSpan w:val=\"{ancho}\"/></w:tcPr>" : "") + P(texto) + "</w:tc>";
            static string F(params string[] celdas) => "<w:tr>" + string.Concat(celdas) + "</w:tr>";
            static string Tbl(params string[] filas) => "<w:tbl>" + string.Concat(filas) + "</w:tbl>";
            string Docx(string nombre, params string[] cuerpo)
            {
                string ruta = Path.Combine(carpeta, nombre);
                using var zip = ZipFile.Open(ruta, ZipArchiveMode.Create);
                using var w = new StreamWriter(zip.CreateEntry("word/document.xml").Open());
                w.Write($"<w:document xmlns:w=\"{W}\"><w:body>" + string.Concat(cuerpo) + "</w:body></w:document>");
                return ruta;
            }

            string tabla = Docx("tabla.docx", Tbl(
                F(C("LISTA DEL GRUPO", 3)),
                F(C("Nombre"), C("Teléfono"), C("Persona de contacto")),
                F(C("Ana Ruiz"), C("600 111 222"), C("María (madre) 600 123 456")),
                F(C("Lope Pérez Sanz", 2), C("Eva (esposa)"))));
            Ver("Contactos Word: tabla con celdas unidas", Contactos(tabla),
                "Ana Ruiz|600 111 222|||María (madre)|600 123 456 / Lope Pérez Sanz||||Eva (esposa)|");

            string fichas = Docx("fichas.docx",
                Tbl(F(C("Ana Ruiz Gil", 2)), F(C("Teléfono:"), C("600 111 222")), F(C("Email"), C("ana@correo.es"))),
                P(""),
                Tbl(F(C("Lope Pérez", 2)), F(C("Teléfono"), C("965 000 111")), F(C("Dirección:"), C("C/ Sol, 3"))),
                Tbl(F(C("Eva Gil", 2)), F(C("Teléfono: 611 222 333", 2)), F(C("Persona de contacto"), C("Juan (hijo)"))));
            Ver("Contactos Word: una ficha (tabla) por persona", Contactos(fichas),
                "Ana Ruiz Gil|600 111 222|ana@correo.es||| / Lope Pérez|965 000 111||C/ Sol, 3|| / Eva Gil|611 222 333|||Juan (hijo)|");

            string texto = Docx("texto.docx", P("Nombre\tTeléfono\t\tEmail"), P("Ana Ruiz\t\t600 111 222\tana@correo.es"), P(""), P("Lope Pérez Sanz\t965 000 111"));
            Ver("Contactos Word: lista escrita con tabulaciones", Contactos(texto),
                "Ana Ruiz|600 111 222|ana@correo.es||| / Lope Pérez Sanz|965 000 111||||");

            string emergencias = Path.Combine(carpeta, "emergencias.csv");
            File.WriteAllText(emergencias, string.Join("\n",
                "Nombre;Contacto;Parentesco;Teléfono pariente",
                "Lope Ruiz Gil;Ana Luna Ruiz;hija;600 111 222",
                "Eva Sanz Toro;Juan Sanz Gil;padre;611 222 333"));
            var analisisEmergencias = ConvertidorContactos.Analizar(ConvertidorContactos.Leer(emergencias).Single());
            Ver("Contactos: «Contacto» con nombres y «Teléfono pariente» son de emergencia (no el teléfono de la persona)",
                string.Join(",", analisisEmergencias.Columnas) + " " + Fila(ConvertidorContactos.Contactos(analisisEmergencias)[0]),
                "Nombre,ContactoEmergencia,Parentesco,TelefonoEmergencia Lope Ruiz Gil||||Ana Luna Ruiz (hija)|600 111 222");

            // PDF: una tabla de 45 personas en dos páginas (la segunda sin títulos), con un
            // rótulo encima y una dirección en dos líneas.
            string[] nombres = { "Ana", "Lope", "Eva", "Juan", "María", "José", "Rosa", "Pedro", "Carmen" };
            string[] apellidos = { "Ruiz", "Gil", "Pérez", "Sanz", "Toro" };
            string[] segundos = { "López", "Martín", "Díaz", "Romero", "Navarro" };
            string pdfTabla = Path.Combine(carpeta, "tabla.pdf");
            using (var documento = new iText.Layout.Document(new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdfTabla)), iText.Kernel.Geom.PageSize.A4.Rotate()))
            {
                documento.Add(new iText.Layout.Element.Paragraph("LISTA DE CONTACTOS DE LA CONGREGACIÓN"));
                var tablaPdf = new iText.Layout.Element.Table(new float[] { 3, 4, 2, 3 }).UseAllAvailableWidth();
                foreach (string titulo in new[] { "Nombre y apellidos", "Dirección", "Teléfono", "Email" })
                    tablaPdf.AddCell(titulo);
                for (int i = 0; i < 45; i++)
                {
                    tablaPdf.AddCell($"{nombres[i % 9]} {apellidos[i / 9]} {segundos[(i / 9 + 1 + i % 4) % 5]}");
                    tablaPdf.AddCell(i == 2 ? "Calle de la Constitución Española, número 15, piso 3º izquierda, 03800 Alcoy" : $"Calle {apellidos[i / 9]} {i}");
                    tablaPdf.AddCell($"600 {i:000} {i:000}");
                    tablaPdf.AddCell($"p{i}@correo.es");
                }
                documento.Add(tablaPdf);
            }
            var tablasPdf = ConvertidorContactos.Leer(pdfTabla);
            var contactosPdf = ConvertidorContactos.SinRepetir(tablasPdf.Select(t => ConvertidorContactos.Analizar(t)).SelectMany(ConvertidorContactos.Contactos));
            string FilaPdf(int n) => n < contactosPdf.Count ? Fila(contactosPdf[n]) : "(no está)";
            Ver("Contactos PDF: una tabla en tres páginas (las siguientes sin títulos), sin el rótulo de encima",
                $"{string.Join(", ", tablasPdf.Select(t => t.Nombre))} · {contactosPdf.Count}", "Páginas 1-3 · 45");
            Ver("Contactos PDF: la dirección en dos líneas, entera, y los datos de la última fila",
                FilaPdf(2) + " / " + FilaPdf(44),
                "Eva Ruiz Romero|600 002 002|p2@correo.es|Calle de la Constitución Española, número 15, piso 3º izquierda, 03800 Alcoy|| / "
                + "Carmen Toro López|600 044 044|p44@correo.es|Calle Toro 44||");

            // PDF: una ficha por página, con rótulos con y sin dos puntos y la emergencia en líneas sueltas.
            string pdfFichas = Path.Combine(carpeta, "fichas.pdf");
            using (var documento = new iText.Layout.Document(new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdfFichas))))
            {
                string[][] personas =
                {
                    new[] { "Ana Ruiz Gil", "Calle Mayor 5", "600 111 222", "ana@correo.es", "María Gil (madre)", "611 000 111" },
                    new[] { "Lope Pérez Sanz", "Plaza Sol 3", "622 333 444", "lope@correo.es", "Rosa Sanz (esposa)", "633 444 555" },
                    new[] { "Eva Toro López", "Avenida Luna 7", "644 555 666", "eva@correo.es", "Juan Toro (padre)", "655 666 777" }
                };
                for (int i = 0; i < personas.Length; i++)
                {
                    if (i > 0) documento.Add(new iText.Layout.Element.AreaBreak());
                    string[] p = personas[i];
                    foreach (string linea in new[] { "Ficha de la persona", "Nombre " + p[0], "Dirección " + p[1], "Teléfono móvil: " + p[2], "Correo " + p[3], "Contactos de emergencia", p[4], p[5] })
                        documento.Add(new iText.Layout.Element.Paragraph(linea));
                }
            }
            Ver("Contactos PDF: una ficha por página (rótulos con y sin dos puntos; la emergencia en líneas sueltas)",
                Contactos(pdfFichas),
                "Ana Ruiz Gil|600 111 222|ana@correo.es|Calle Mayor 5|María Gil (madre)|611 000 111 / "
                + "Lope Pérez Sanz|622 333 444|lope@correo.es|Plaza Sol 3|Rosa Sanz (esposa)|633 444 555 / "
                + "Eva Toro López|644 555 666|eva@correo.es|Avenida Luna 7|Juan Toro (padre)|655 666 777");

            // PDF con las celdas centradas en vertical, como el de Puente Real: en una fila de varias
            // líneas, arriba y abajo lo que ocupa dos (también un nombre, un email partido y el título
            // «Teléfono de contacto») y en medio lo de una; abajo, un pie con texto y el número de página.
            string pdfCentrado = Path.Combine(carpeta, "centrado.pdf");
            using (var documento = new iText.Layout.Document(new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdfCentrado)), iText.Kernel.Geom.PageSize.A4.Rotate()))
            {
                var tablaCentrada = new iText.Layout.Element.Table(new float[] { 4, 3, 4, 5, 3, 3 }).UseAllAvailableWidth();
                void Celda(string texto) => tablaCentrada.AddCell(new iText.Layout.Element.Cell()
                    .Add(new iText.Layout.Element.Paragraph(texto))
                    .SetVerticalAlignment(iText.Layout.Properties.VerticalAlignment.MIDDLE));
                foreach (string contenido in new[]
                {
                    "Apellidos, nombre", "Teléfono", "Correo electrónico", "Dirección", "Persona de contacto", "Teléfono de\ncontacto",
                    "Ejemplo Luna, Ana", "600 111 222 / 611\n222 333", "ana.garate@gmail.co\nm", "Calle Mayor 5, 2º B,\n03800 Alcoy", "Lope García", "622 333 444",
                    "(SC) de la Fuente Martín,\nMaría José", "633 444 555", "", "Plaza de España 1", "Rosa Martín", "644 555 666",
                    "Ruiz Gil, Pedro", "655 666 777", "pedro@correo.es", "Calle Sol 3", "", ""
                })
                {
                    Celda(contenido);
                }
                documento.Add(tablaCentrada);
                documento.Add(new iText.Layout.Element.Paragraph("Lista de contactos de la congregación · preparada por el secretario · 1 / 1").SetFixedPosition(1, 36, 30, 700));
            }
            var tablasCentrado = ConvertidorContactos.Leer(pdfCentrado);
            Ver("Contactos PDF: celdas centradas en vertical (cada persona en su fila aunque ocupe varias líneas, el email entero y sin el pie)",
                $"{tablasCentrado.Count} tabla · {tablasCentrado[0].Filas.Count} filas · {Contactos(pdfCentrado)}",
                "1 tabla · 4 filas · Ejemplo Luna, Ana|600 111 222 / 611 222 333|ana.garate@gmail.com|Calle Mayor 5, 2º B, 03800 Alcoy|Lope García|622 333 444 / "
                + "(SC) de la Fuente Martín, María José|633 444 555||Plaza de España 1|Rosa Martín|644 555 666 / "
                + "Ruiz Gil, Pedro|655 666 777|pedro@correo.es|Calle Sol 3||");

            // PDF con bordes y el texto arriba en cada celda, como los hechos en Word: un
            // nombre o una dirección en dos o tres líneas, tan juntas como las filas. Cada persona,
            // lo que hay entre dos rayas.
            string pdfBordes = Path.Combine(carpeta, "bordes.pdf");
            using (var documento = new iText.Layout.Document(new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdfBordes)), iText.Kernel.Geom.PageSize.A4))
            {
                var tablaBordes = new iText.Layout.Element.Table(new float[] { 4, 4, 4, 4, 4, 4 }).UseAllAvailableWidth();
                foreach (string contenido in new[]
                {
                    "Nombre", "Dirección", "Localidad", "Teléfono", "Contacto de\nEmergencia", "Tel.\nEmergencia",
                    "Lope Prueba\n( Sup )", "Av.\nEjemplo 9", "C. del Ejemplo", "600111222", "Paco M.", "611222333",
                    "Ana de\nPrueba", "Av.\nEjemplo 9", "C. del Ejemplo", "600333444", "Paco M.", "611222333",
                    "Eva Ficticia", "C/Mayor 48", "Ejemplo", "600555666", "Rosa", "611444555",
                    "A.D. Ficticio", "Cnt de la\nFuente 32\nPuerta 2 -2ª", "Ejemplo", "600777888", "Elena", "611666777"
                })
                {
                    tablaBordes.AddCell(new iText.Layout.Element.Cell().SetPadding(0.5f)
                        .Add(new iText.Layout.Element.Paragraph(contenido).SetMargin(0).SetFontSize(10)));
                }
                documento.Add(tablaBordes);
            }
            Ver("Contactos PDF: tabla con bordes (cada persona, lo de entre dos rayas, aunque ocupe dos o tres líneas)",
                Contactos(pdfBordes),
                "Lope Prueba ( Sup )|600111222||Av. Ejemplo 9, C. del Ejemplo|Paco M.|611222333 / Ana de Prueba|600333444||Av. Ejemplo 9, C. del Ejemplo|Paco M.|611222333 / "
                + "Eva Ficticia|600555666||C/Mayor 48, Ejemplo|Rosa|611444555 / A.D. Ficticio|600777888||Cnt de la Fuente 32 Puerta 2 -2ª, Ejemplo|Elena|611666777");

            string pdfEscaneado = Path.Combine(carpeta, "escaneado.pdf");
            using (var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdfEscaneado)))
            {
                pdf.AddNewPage();
            }
            string escaneado;
            try { ConvertidorContactos.Leer(pdfEscaneado); escaneado = "se leyó"; }
            catch (NotSupportedException ex) { escaneado = ex.Message[..24]; }
            Ver("Contactos PDF: uno escaneado (sin texto) se avisa", escaneado, "Es un PDF escaneado (una");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }

        Ver("Contactos: parecido de nombres (orden, tildes, tratamientos, una letra, otra persona, una sola palabra)",
            string.Join(" ", ConvertidorContactos.Parecido("EJEMPLO PRUEBA, Juan", "Juan Ejemplo Prueba"), ConvertidorContactos.Parecido("Juan Ejemplo", "Juan Ejemplo Prueba"),
                ConvertidorContactos.Parecido("Hno. Juan Ejemplo Prueba (anciano)", "Ejemplo Prueba, Juan"), ConvertidorContactos.Parecido("María Ejemplo Prueba", "Marta Ejemplo Prueba"),
                ConvertidorContactos.Parecido("Ana Luna", "Juan Prueba"), ConvertidorContactos.Parecido("Juan", "Juan Ejemplo")),
            "100 90 100 88 0 60");

        var vinculos = ConvertidorContactos.Vincular(ConvertidorContactos.Parecidos(
            new[] { "Juan Ejemplo", "Marta Ejemplo Prueba", "Pedro Sanz", "J. Ruiz" },
            new[] { new[] { "Ejemplo Prueba, Juan", "Juan Ejemplo" }, new[] { "Ejemplo Prueba, María" }, new[] { "Ejemplo Luna, Juan" }, new[] { "Ruiz Gil, José" }, new[] { "Ruiz Gil, Jaime" } }));
        Ver("Contactos: vínculo con la persona más parecida, sin repetir, y «dudoso» si hay otra casi igual",
            string.Join(" ", vinculos.Select(x => x.Persona < 0 ? "-" : x.Persona + (x.Dudoso ? "?" : ""))) + " " + vinculos[1].Porcentaje,
            "0 1 - 3? 88");

        var tablaMapeo = new ConvertidorContactos.Tabla
        {
            Nombre = "T",
            Filas = new() { new[] { "Nombre", "Tlf. casa", "Otro" }, new[] { "Ana Ruiz", "965 000 111", "600 111 222" } }
        };
        var mapeo = ConvertidorContactos.Analizar(tablaMapeo);
        mapeo.Columnas[2] = ConvertidorContactos.Campo.Telefono;
        var recordado = ConvertidorContactos.ColumnasDe(ConvertidorContactos.ColumnasJson(new[] { mapeo }, "{\"movil\":\"Telefono\"}"));
        var otraVez = ConvertidorContactos.Analizar(tablaMapeo, recordado);
        Ver("Contactos: lo elegido para cada título se recuerda (sumado a lo de antes)",
            $"{recordado.Count} {string.Join(",", otraVez.Columnas)} {ConvertidorContactos.Contactos(otraVez).Single().Telefono}",
            "4 Nombre,Telefono,Telefono 965 000 111 / 600 111 222");
    }

    // Los Excel (.xls) y Word (.doc) de Office 97-2003, hechos aquí byte a byte (datos inventados).
    private static void ContactosOfficeAntiguo()
    {
        static byte[] U16(int v) => BitConverter.GetBytes((ushort)v);
        static byte[] U32(int v) => BitConverter.GetBytes(v);
        static byte[] Latin(string s) => System.Text.Encoding.Latin1.GetBytes(s);
        static byte[] Registro(int tipo, params byte[][] partes)
        {
            byte[] datos = partes.SelectMany(p => p).ToArray();
            return U16(tipo).Concat(U16(datos.Length)).Concat(datos).ToArray();
        }
        static byte[] TextoXls(string s) => U16(s.Length).Concat(new byte[] { 0 }).Concat(Latin(s)).ToArray();
        static byte[] Rk(int entero) => U32((entero << 2) | 0x02);
        static string Probar(Func<string> prueba)
        {
            try { return prueba(); }
            catch (Exception ex) { return $"ERROR {ex.GetType().Name}: {ex.Message}"; }
        }

        string carpeta = Path.Combine(Path.GetTempPath(), "antiguos_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            // Excel: la tabla de textos sigue en un CONTINUE a mitad de «José Gómez», que pasa
            // de un byte a dos por letra.
            byte[] textos = Registro(0x00FC, U32(8), U32(6),
                TextoXls("Hermanos"), TextoXls("C.P."), TextoXls("Nombre y apellidos"), TextoXls("Teléfono"), TextoXls("Ana Ruiz Gil"),
                U16(10), new byte[] { 0 }, Latin("Jo"));
            byte[] sigue = Registro(0x003C, new byte[] { 1 }, System.Text.Encoding.Unicode.GetBytes("sé Gómez"));
            byte[] Hoja(int posicion) => Registro(0x0085, U32(posicion), new byte[] { 0, 0, 5, 0 }, Latin("Hoja1"));
            int inicioHoja = Registro(0x0809, new byte[16]).Length + Hoja(0).Length + textos.Length + sigue.Length + Registro(0x000A).Length;
            byte[] libro = new[]
            {
                Registro(0x0809, U16(0x0600), U16(0x0005), new byte[12]), Hoja(inicioHoja), textos, sigue, Registro(0x000A),
                Registro(0x0809, U16(0x0600), U16(0x0010), new byte[12]),
                Registro(0x00FD, U16(0), U16(0), U16(0), U32(0)), Registro(0x00FD, U16(0), U16(1), U16(0), U32(1)),
                Registro(0x00FD, U16(0), U16(2), U16(0), U32(2)), Registro(0x00FD, U16(0), U16(3), U16(0), U32(3)),
                Registro(0x027E, U16(1), U16(0), U16(0), Rk(1)), Registro(0x027E, U16(1), U16(1), U16(0), Rk(3800)),
                Registro(0x00FD, U16(1), U16(2), U16(0), U32(4)), Registro(0x0203, U16(1), U16(3), U16(0), BitConverter.GetBytes(600111222.0)),
                Registro(0x027E, U16(2), U16(0), U16(0), Rk(2)), Registro(0x00FD, U16(2), U16(2), U16(0), U32(5)),
                Registro(0x0006, U16(2), U16(3), U16(0), new byte[] { 0, 0, 0, 0, 0, 0, 0xFF, 0xFF }, U16(0), U32(0), U16(0)),
                Registro(0x0207, TextoXls("965 000 111")),
                Registro(0x00BD, U16(3), U16(0), U16(0), Rk(3), U16(0), Rk(3800), U16(1)),
                Registro(0x0204, U16(3), U16(2), U16(0), TextoXls("Eva Gil Toro")), Registro(0x0203, U16(3), U16(3), U16(0), BitConverter.GetBytes(611222333.0)),
                Registro(0x000A)
            }.SelectMany(r => r).ToArray();
            string xls = Path.Combine(carpeta, "lista.xls");
            File.WriteAllBytes(xls, Compuesto(("Workbook", libro)));
            Ver("Contactos .xls: hoja, textos partidos, números, fórmula; y «Hermanos» con solo números no es el nombre",
                Probar(() =>
                {
                    var tablas = ConvertidorContactos.Leer(xls);
                    var analisis = ConvertidorContactos.Analizar(tablas.Single());
                    return $"{tablas.Single().Nombre} [{string.Join(",", analisis.Columnas)}] "
                        + string.Join(" / ", ConvertidorContactos.Contactos(analisis).Select(c => $"{c.Nombre}|{c.Telefono}|{c.Direccion}"));
                }),
                "Hoja1 [Ignorar,CodigoPostal,NombreCompleto,Telefono] Ana Ruiz Gil|600111222|03800 / José Gómez|965 000 111| / Eva Gil Toro|611222333|03800");

            // Word: un párrafo, una tabla (con una celda vacía y un campo) y otro párrafo.
            string texto = "Lista de prueba\r" + "Nombre\x07Teléfono\x07\x07" + "Ana Ruiz Gil\x07\x07\x07"
                + "José Gómez\x07\x13 HYPERLINK \"tel:600111222\" \x14" + "600 111 222\x15\x07\x07" + "Fin\r";
            // Qué es cada párrafo: 0 nada, 1 de tabla, 2 fin de fila.
            int[] tipos = { 0, 1, 1, 2, 1, 1, 2, 1, 1, 2, 0 };
            var marcas = texto.Select((c, i) => (c, i)).Where(x => x.c is '\r' or '\x07').Select(x => x.i).ToList();
            var documento = new byte[2048];
            void Poner(byte[] destino, int donde, byte[] bytes) => bytes.CopyTo(destino, donde);
            Poner(documento, 0, U16(0xA5EC));
            Poner(documento, 2, U16(0x00C1));
            Poner(documento, 0x0A, U16(0x0200));     // la tabla es «1Table»
            Poner(documento, 32, U16(14));           // csw
            Poner(documento, 62, U16(22));           // cslw
            Poner(documento, 64 + 3 * 4, U32(texto.Length));
            Poner(documento, 152, U16(93));          // cbRgFcLcb
            Poner(documento, 154 + 13 * 8, U32(32).Concat(U32(12)).ToArray());   // PlcfBtePapx
            Poner(documento, 154 + 33 * 8, U32(0).Concat(U32(21)).ToArray());    // Clx
            Poner(documento, 1024, Latin(texto));
            Poner(documento, 1536, U32(1024));
            for (int k = 0; k < marcas.Count; k++)
            {
                Poner(documento, 1536 + (k + 1) * 4, U32(1024 + marcas[k] + 1));
                documento[1536 + (marcas.Count + 1) * 4 + k * 13] = (byte)(tipos[k] == 0 ? 0 : tipos[k] == 1 ? 200 : 210);
            }
            Poner(documento, 1536 + 400, new byte[] { 3, 0, 0, 0x16, 0x24, 1 });
            Poner(documento, 1536 + 420, new byte[] { 0, 4, 0, 0, 0x16, 0x24, 1, 0x17, 0x24, 1 });
            documento[1536 + 511] = (byte)marcas.Count;
            byte[] tabla = new byte[64];
            Poner(tabla, 0, new byte[] { 2 }.Concat(U32(16)).Concat(U32(0)).Concat(U32(texto.Length)).Concat(U16(0)).Concat(U32((1024 * 2) | 0x40000000)).Concat(U16(0)).ToArray());
            Poner(tabla, 32, U32(1024).Concat(U32(1024 + texto.Length)).Concat(U32(3)).ToArray());
            string doc = Path.Combine(carpeta, "lista.doc");
            File.WriteAllBytes(doc, Compuesto(("WordDocument", documento), ("1Table", tabla)));
            Ver("Contactos .doc: la tabla (con su celda vacía y sin el código del campo), sin los párrafos de fuera",
                Probar(() => string.Join(" / ", ConvertidorContactos.Leer(doc).Single().Filas.Select(f => string.Join("|", f)))),
                "Nombre|Teléfono / Ana Ruiz Gil| / José Gómez|600 111 222");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }
    }

    // La S-88 (asistencia a las reuniones): el formulario, impresa a PDF y lo que se guarda.
    private static void AsistenciaS88()
    {
        static string Lista(IEnumerable<ConvertidorS88.Dato> datos) =>
            string.Join(" · ", datos.OrderBy(d => d.Mes).ThenBy(d => d.Tipo).Select(d => $"{d.Mes} {d.Tipo} {d.Reuniones}/{d.Asistencia}"));

        Ver("S-88: el año de servicio, escrito de varias formas",
            string.Join(" ", new[] { "2025", "2.025", "2024-2025", "2024/25", "24-25", "24.25", "2024.2025", "95.25" }.Select(a => ConvertidorS88.Anio(a)?.ToString() ?? "no")),
            "2025 2025 2025 2025 2025 2025 2025 no");

        Ver("S-88 formulario: bloques, meses (el 1 es septiembre), año del bloque gemelo, asistencia desde el promedio y miles",
            Lista(ConvertidorS88.DeCampos(new Dictionary<string, string>
            {
                ["Service Year_1"] = "2024", ["Service Year_2"] = "2.025", ["Service Year_3"] = "", ["Service Year_4"] = "2024-2025",
                ["1-Meeting_1"] = "4", ["1-Attendance_1"] = "260",
                ["3-Meeting_1"] = "4", ["3-Attendance_1"] = "", ["3-Average_1"] = "69.75",
                ["2-Meeting_12"] = "4", ["2-Attendance_12"] = "294",
                ["4-Meeting_5"] = "5", ["4-Attendance_5"] = "1.234"
            })),
            "2023-09 EntreSemana 4/260 · 2023-09 FinDeSemana 4/279 · 2025-01 FinDeSemana 5/1234 · 2025-08 EntreSemana 4/294");

        Ver("S-88 formulario: el mismo año en los dos lados, la izquierda es el anterior",
            Lista(ConvertidorS88.DeCampos(new Dictionary<string, string>
            {
                ["Service Year_1"] = "2025", ["Service Year_2"] = "2025",
                ["1-Meeting_1"] = "4", ["1-Attendance_1"] = "200", ["2-Meeting_1"] = "4", ["2-Attendance_1"] = "210"
            })),
            "2023-09 EntreSemana 4/200 · 2024-09 EntreSemana 4/210");

        Ver("S-88 formulario: los años al revés (el más reciente a la izquierda), cada bloque con el suyo",
            Lista(ConvertidorS88.DeCampos(new Dictionary<string, string>
            {
                ["Service Year_1"] = "2027", ["Service Year_2"] = "2026", ["Service Year_3"] = "2027", ["Service Year_4"] = "2026",
                ["1-Meeting_1"] = "4", ["1-Attendance_1"] = "136", ["2-Meeting_1"] = "4", ["2-Attendance_1"] = "120",
                ["3-Meeting_2"] = "4", ["3-Attendance_2"] = "141"
            })),
            "2025-09 EntreSemana 4/120 · 2026-09 EntreSemana 4/136 · 2026-10 FinDeSemana 4/141");

        string carpeta = Path.Combine(Path.GetTempPath(), "s88_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            // Impresa a PDF, con «Cantidad de reuniones» y el año abreviado tras el mes («septiembre 24»).
            string pdf = Path.Combine(carpeta, "s88.pdf");
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdf)))
            {
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                void Texto(float x, float y, string texto) => lienzo.BeginText().SetFontAndSize(letra, 9).MoveText(x, y).ShowText(texto).EndText();
                void Parte(float y, string titulo, (string Mes, string[] Izquierda, string[] Derecha)[] filas)
                {
                    Texto(24, y, titulo);
                    Texto(28, y - 24, "Año de servicio");
                    Texto(304, y - 24, "Año de servicio");
                    foreach (float x in new[] { 0f, 276f })
                    {
                        Texto(106 + x, y - 24, "Cantidad de");
                        Texto(112 + x, y - 35, "reuniones");
                        Texto(177 + x, y - 24, "Asistencia");
                        Texto(189 + x, y - 35, "total");
                        Texto(238 + x, y - 24, "Promedio de");
                        Texto(247 + x, y - 49, "semanal");
                    }
                    Texto(49, y - 49, "2025");
                    Texto(326, y - 49, "2026");
                    float fila = y - 69;
                    foreach (var (mes, izquierda, derecha) in filas)
                    {
                        Texto(24, fila, mes);
                        Texto(75, fila, "24");
                        for (int k = 0; k < izquierda.Length; k++) if (izquierda[k].Length > 0) Texto(new[] { 130f, 190f, 255f }[k], fila, izquierda[k]);
                        Texto(301, fila, mes);
                        for (int k = 0; k < derecha.Length; k++) if (derecha[k].Length > 0) Texto(new[] { 406f, 467f, 531f }[k], fila, derecha[k]);
                        fila -= 20;
                    }
                }
                Parte(779, "Reunión de entre semana", new[]
                {
                    ("septiembre", new[] { "4", "310", "77,5" }, new[] { "4", "265", "66,3" }),
                    ("octubre", new[] { "5", "", "73,4" }, Array.Empty<string>())
                });
                Parte(446, "Reunión del fin de semana", new[]
                {
                    ("septiembre", new[] { "5", "372", "74,4" }, new[] { "4", "287", "71,8" })
                });
            }
            Ver("S-88 impresa a PDF: las dos partes, los dos años, sin el «24» del mes y la asistencia desde el promedio",
                Lista(ConvertidorS88.Leer(pdf)),
                "2024-09 EntreSemana 4/310 · 2024-09 FinDeSemana 5/372 · 2024-10 EntreSemana 5/367 · 2025-09 EntreSemana 4/265 · 2025-09 FinDeSemana 4/287");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }

        DatabaseHelper.GuardarAsistencia("A1", new[]
        {
            new DatabaseHelper.AsistenciaMes { MesReferencia = "2026-09", Tipo = ConvertidorS88.EntreSemana, Reuniones = 4, Asistencia = 280 },
            new DatabaseHelper.AsistenciaMes { MesReferencia = "2026-10", Tipo = ConvertidorS88.FinDeSemana, Reuniones = 5, Asistencia = 372 }
        });
        DatabaseHelper.GuardarAsistencia("A1", new[]
        {
            new DatabaseHelper.AsistenciaMes { MesReferencia = "2026-09", Tipo = ConvertidorS88.EntreSemana, Reuniones = 4, Asistencia = 300 },
            new DatabaseHelper.AsistenciaMes { MesReferencia = "2026-10", Tipo = ConvertidorS88.FinDeSemana }
        });
        Ver("Asistencia: se guarda, se cambia y un mes que se vacía se quita",
            string.Join(" / ", DatabaseHelper.ObtenerAsistencia("A1", "2026-09", "2027-08").Select(a => $"{a.MesReferencia} {a.Tipo} {a.Reuniones}/{a.Asistencia}")),
            "2026-09 EntreSemana 4/300");

        // La revisión antes de guardar: lo que la S-88 trae vacío no borra lo que había.
        static string Celda(AsistenciaWindow.CeldaAsistencia c) => $"{c.Reuniones}/{c.Asistencia} {(c.Cambia ? "cambia" : "igual")} «{c.Nota}»";
        Ver("S-88 revisión: nuevo, distinto, sin cambios, lo vacío no borra y lo que no viene se queda",
            string.Join(" | ", new[]
            {
                new AsistenciaWindow.CeldaAsistencia(null, null, 4, 310, true),
                new AsistenciaWindow.CeldaAsistencia(4, 300, 4, 310, true),
                new AsistenciaWindow.CeldaAsistencia(4, 300, 4, 300, true),
                new AsistenciaWindow.CeldaAsistencia(4, 300, 5, null, true),
                new AsistenciaWindow.CeldaAsistencia(4, 300, null, null, false)
            }.Select(Celda)),
            "4/310 cambia «nuevo» | 4/310 cambia «antes: 4 reuniones · 300 en total · 75 de promedio» | 4/300 igual «sin cambios» | 5/300 cambia «antes: 4 reuniones · 300 en total · 75 de promedio» | 4/300 igual «no viene en la S-88»");

        // Varias S-88 a la vez, de la más antigua a la más reciente.
        var vieja = new List<ConvertidorS88.Dato>
        {
            new("2025-09", ConvertidorS88.EntreSemana, 4, 300),
            new("2025-10", ConvertidorS88.EntreSemana, 5, null)
        };
        var nueva = new List<ConvertidorS88.Dato>
        {
            new("2025-10", ConvertidorS88.EntreSemana, null, 355),
            new("2025-09", ConvertidorS88.EntreSemana, 4, 310),
            new("2025-11", ConvertidorS88.FinDeSemana, 4, 280)
        };
        Ver("Varias S-88: el mismo mes, el de la más reciente (y lo que esa no trae, de la otra)",
            Lista(AsistenciaWindow.Juntar(new[] { vieja, nueva })),
            "2025-09 EntreSemana 4/310 · 2025-10 EntreSemana 5/355 · 2025-11 FinDeSemana 4/280");
    }

    // Las cuentas de la congregación: la S-30 y la conciliación de la S-26, lo que se guarda y la revisión.
    private static void CuentasS30S26()
    {
        static string Cifra(decimal? c) => c?.ToString(CultureInfo.InvariantCulture) ?? "—";
        static string Informe(ConvertidorCuentas.InformeMes? i) => i is null ? "nada" :
            $"{i.Mes} ({i.Congregacion ?? "—"}) recibido {Cifra(i.Recibido)} · mant. {Cifra(i.Mantenimiento)} · obra {Cifra(i.ObraMundial)} · resol. {Cifra(i.Resolucion)} · saldo {Cifra(i.Saldo)}";
        static string Conciliacion(ConvertidorCuentas.ConciliacionMes? c) => c is null ? "nada" :
            $"{c.Mes} {(c.Cuadra is null ? "¿?" : c.Cuadra.Value ? "cuadra" : "no cuadra")}: {c.Motivo}";
        static string Lineas(params string[] l) => string.Join("\n", l);

        Ver("S-30: las cifras de la página de las cuentas (el mantenimiento y la obra mundial, de los desembolsos)",
            Informe(ConvertidorCuentas.DeTextoS30(Lineas(
                "INFORME MENSUAL DE LAS CUENTAS DE LA CONGREGACIÓN",
                "Nombre de la congregación: Ejemplo (1234) Mes: junio de 2025",
                "Fondos al principio del mes 1676,93",
                "INGRESOS", "RECIBIDO PARA LA CONGREGACIÓN",
                "Donaciones para la congregación (cajas) 80,00",
                "Mantenimiento del Salón 0,00",
                "Total recibido para la congregación 620,00",
                "OTROS INGRESOS", "Obra mundial 70,00",
                "DESEMBOLSOS", "GASTOS DE LA CONGREGACIÓN",
                "Obra mundial (resolución) 300,00",
                "Comité de mantenimiento 150,00",
                "Luz 20/02/25 34,71",
                "Total de gastos de la congregación 484,71",
                "OTROS DESEMBOLSOS", "Obra mundial 70,00",
                "Total de desembolsos 554,71",
                "FONDOS DE LA CONGREGACIÓN DISPONIBLES AL FINAL DEL MES 1.742,22"))),
            "2025-06 (1234) recibido 620.00 · mant. 150.00 · obra 70.00 · resol. 300.00 · saldo 1742.22");

        Ver("S-30 del otro diseño: referencias entre el rótulo y la cifra, y sin resolución",
            Informe(ConvertidorCuentas.DeTextoS30(Lineas(
                "Mes: junio de 2022",
                "Total recibido para la congregación 765,00",
                "DESEMBOLSOS", "GASTOS DE LA CONGREGACIÓN",
                "Total enviado a otras cuentas (f) 280,00",
                "OTROS DESEMBOLSOS", "Obra mundial (OM) 325,00",
                "FONDOS DE LA CONGREGACIÓN DISPONIBLES AL FINAL DEL MES ([e] – [g]) 1.766,90"))),
            "2022-06 (—) recibido 765.00 · mant. — · obra 325.00 · resol. — · saldo 1766.90");

        Ver("S-26: la conciliación (con el total, con la cuenta bancaria, vacía, distinta y del diseño anterior)",
            string.Join(" | ", new[]
            {
                Lineas("CUENTA BANCARIA PARA EL MES QUE TERMINA EL: 31 DE", "CUENTA BANCARIA MAYO DE 2025",
                    "TOTAL DE FONDOS AL FINAL DEL 1668,71", "MES", "9. Saldo bancario conciliado (reste",
                    "a la línea 4 las líneas 6 a 8): 1.668,71€", "(La cantidad de la línea 9 debe coincidir con 1668,71 €, la cantidad de"),
                Lineas("PARA EL MES QUE TERMINA EL: 30 DE JUNIO", "DE 2025", "TOTAL DE FONDOS AL FINAL DEL 950,00", "MES",
                    "a la línea 4 las líneas 6 a 8): 900,00€", "(La cantidad de la línea 9 debe coincidir con 900,00 €, la cantidad de"),
                Lineas("PARA EL MES QUE TERMINA EL: 31 DE JULIO", "DE 2025", "TOTAL DE FONDOS AL FINAL DEL 686,06", "MES",
                    "a la línea 4 las líneas 6 a 8):", "(La cantidad de la línea 9 debe coincidir con 686,06 €, la cantidad de"),
                Lineas("PARA EL MES QUE TERMINA EL: 31 DE AGOSTO", "DE 2025", "TOTAL DE FONDOS AL FINAL DEL 950,00", "MES",
                    "a la línea 4 las líneas 6 a 8): 900,00€", "(La cantidad de la línea 9 debe coincidir con 950,00 €, la cantidad de"),
                Lineas("30/06/2022 Saldo final de la Hoja de cuentas (línea 9) 1.766,90", "Para el mes que termina el: jueves 30 de junio de 2022",
                    "TOTAL DE FONDOS", "AL FINAL DEL MES 1.766,90")
            }.Select(t => Conciliacion(ConvertidorCuentas.DeTextoS26(t)))),
            "2025-05 cuadra: el punto 9 coincide con el total de fondos"
            + " | 2025-06 cuadra: el punto 9 coincide con la cuenta bancaria (queda efectivo sin ingresar)"
            + " | 2025-07 no cuadra: el punto 9 está vacío"
            + " | 2025-08 no cuadra: el punto 9 (900,00 €) no coincide con el total de fondos (950,00 €)"
            + " | 2022-06 cuadra: el punto 9 coincide con el total de fondos");

        Ver("Cuentas: cantidades escritas a la española",
            string.Join(" ", new[] { "1.668,71 €", "70", "1.234", "-12,50", "" }.Select(t => Cifra(ConvertidorCuentas.Cifra(t)))),
            "1668.71 70 1234 -12.50 —");

        string carpeta = Path.Combine(Path.GetTempPath(), "cuentas_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            // Un PDF con la página de datos de la S-30 y la de la conciliación de la S-26.
            string pdf = Path.Combine(carpeta, "cuentas.pdf");
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(pdf)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                void Pagina(params string[] lineas)
                {
                    var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                    float y = 800;
                    foreach (string linea in lineas)
                    {
                        lienzo.BeginText().SetFontAndSize(letra, 10).MoveText(40, y).ShowText(linea).EndText();
                        y -= 18;
                    }
                }
                Pagina("INFORME MENSUAL DE LAS CUENTAS DE LA CONGREGACION", "Congregacion: Ejemplo (1234) Mes: mayo de 2025",
                    "Total recibido para la congregacion 500,00", "DESEMBOLSOS", "Obra mundial (resolucion) 250,00", "Obra mundial 40,00",
                    "FONDOS DE LA CONGREGACION DISPONIBLES AL FINAL DEL MES 1.200,00");
                Pagina("PARA EL MES QUE TERMINA EL: 31 DE MAYO DE 2025", "TOTAL DE FONDOS AL FINAL DEL MES 1.200,00",
                    "a la linea 4 las lineas 6 a 8): 1.200,00", "(La cantidad de la linea 9 debe coincidir con 1.200,00 EUR");
            }
            var lectura = ConvertidorCuentas.Leer(pdf);
            Ver("Cuentas en PDF: cada página por separado (una S-30 y una S-26 en el mismo archivo)",
                string.Join(" | ", lectura.Informes.Select(Informe).Concat(lectura.Conciliaciones.Select(Conciliacion))) + " | aviso " + (lectura.Aviso ?? "ninguno"),
                "2025-05 (1234) recibido 500.00 · mant. — · obra 40.00 · resol. 250.00 · saldo 1200.00 | 2025-05 cuadra: el punto 9 coincide con el total de fondos | aviso ninguno");

            // Todas las cuentas de varios meses en un archivo: de cada
            // mes, la hoja de cuentas, su conciliación, la S-30, su anuncio y el TO-62.
            string juntas = Path.Combine(carpeta, "Cuentas Congregacion.pdf");
            using (var documento = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfWriter(juntas)))
            {
                var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
                void Pagina(params string[] lineas)
                {
                    var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                    float y = 800;
                    foreach (string linea in lineas)
                    {
                        lienzo.BeginText().SetFontAndSize(letra, 10).MoveText(40, y).ShowText(linea).EndText();
                        y -= 18;
                    }
                }
                foreach (var (mes, siguiente, recibido, obra, saldo) in new[] { ("mayo", "junio", "850,00", "340,00", "3082,68"), ("junio", "julio", "670,00", "40,00", "3176,52") })
                {
                    Pagina("HOJA DE CUENTAS (S-26)", "Resolucion mensual (200,00) G", $"Ejemplo (1234) {mes} de 2026", "Donaciones 120,00");
                    Pagina("HOJA DE CUENTAS (S-26)", "CONCILIACION DE LA CUENTA PRINCIPAL RESUMEN DE LA HOJA DE CUENTAS", $"Fecha en la que se hizo 5 de {siguiente} de 2026",
                        $"PARA EL MES QUE TERMINA EL: 31 DE {mes.ToUpperInvariant()} DE 2026", $"TOTAL DE FONDOS AL FINAL DEL MES {saldo}", $"a la linea 4 las lineas 6 a 8): {saldo}");
                    Pagina("REGISTRO DE TRASPASO DE FONDOS (TO-62)", $"5 de {siguiente} de 2026 181846", "Obra mundial 340,00");
                    Pagina("INFORME MENSUAL DE LAS CUENTAS DE LA CONGREGACION (S-30)", $"Ejemplo (1234) {mes} de 2026", $"Total recibido para la congregacion {recibido}",
                        "DESEMBOLSOS", "Resolucion de donaciones mensuales 200,00", "Movistar 16,96", $"Obra mundial {obra}",
                        $"FONDOS DE LA CONGREGACION DISPONIBLES AL FINAL DEL MES {saldo}");
                    Pagina("ANUNCIO MENSUAL DE LAS CUENTAS DE LA CONGREGACION (S-30)", $"Una copia del Informe mensual de las cuentas de la congregacion de {mes} de 2026 se colocara en");
                }
            }
            var deJuntas = ConvertidorCuentas.Leer(juntas);
            Ver("Cuentas en PDF: un archivo con varios meses (hoja de cuentas, conciliación, S-30, anuncio y TO-62 de cada uno)",
                string.Join(" | ", deJuntas.Informes.Select(Informe).Concat(deJuntas.Conciliaciones.Select(Conciliacion))) + " | aviso " + (deJuntas.Aviso ?? "ninguno"),
                "2026-05 (1234) recibido 850.00 · mant. — · obra 340.00 · resol. 200.00 · saldo 3082.68 | 2026-06 (1234) recibido 670.00 · mant. — · obra 40.00 · resol. 200.00 · saldo 3176.52"
                + " | 2026-05 cuadra: el punto 9 coincide con el total de fondos | 2026-06 cuadra: el punto 9 coincide con el total de fondos | aviso ninguno");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }

        Exec("INSERT INTO ContabilidadMes (CongreCodigo, MesReferencia, Gastos, SaldoMaximo) VALUES ('C1', '2026-09', 10, 500);");
        DatabaseHelper.GuardarContabilidad("C1", "2026-09", new DatabaseHelper.ContabilidadMes { Gastos = 620, Saldo = 1686.06, Conciliacion = true });
        DatabaseHelper.GuardarContabilidad("C1", "2026-10", new DatabaseHelper.ContabilidadMes { Gastos = 680, Conciliacion = false });
        DatabaseHelper.GuardarContabilidad("C1", "2026-11", new DatabaseHelper.ContabilidadMes { Gastos = 1 });
        static string Guardada(string mes) => DatabaseHelper.ObtenerContabilidad("C1", mes).Conciliacion switch { true => "sí", false => "no", null => "sin dato" };
        Ver("Contabilidad: la conciliación se guarda (sí, no o sin dato) y el saldo máximo que había no se toca",
            $"{Guardada("2026-09")} · {Guardada("2026-10")} · {Guardada("2026-11")} · saldo máximo {Texto("SELECT SaldoMaximo FROM ContabilidadMes WHERE CongreCodigo = 'C1' AND MesReferencia = '2026-09'")}",
            "sí · no · sin dato · saldo máximo 500");

        // La revisión antes de guardar: lo que no traen los archivos no borra lo que había.
        static string Cuenta(CuentasWindow.CeldaCuenta c) => $"{c.Nuevo} ({(c.Cambia ? "cambia" : "igual")}; {c.Nota})";
        Ver("Cuentas revisión: nuevo, distinto, igual y lo que no viene se queda",
            string.Join(" | ", new[]
            {
                new CuentasWindow.CeldaCuenta(0, 620m),
                new CuentasWindow.CeldaCuenta(600, 620m),
                new CuentasWindow.CeldaCuenta(620, 620.00m),
                new CuentasWindow.CeldaCuenta(600, null)
            }.Select(Cuenta)),
            "620,00 € (cambia; nuevo) | 620,00 € (cambia; antes: 600,00 €) | 620,00 € (igual; sin cambios) | 600,00 € (igual; no viene)");

        static string Conc(CuentasWindow.CeldaConciliacion c) => $"{c.Nuevo} ({(c.Cambia ? "cambia" : "igual")}; {c.Nota})";
        var cuadra = new ConvertidorCuentas.ConciliacionMes("2025-05", true, "el punto 9 coincide con el total de fondos");
        var sinSaber = new ConvertidorCuentas.ConciliacionMes("2025-05", null, "no se encuentra el total de fondos");
        Ver("Cuentas revisión: la conciliación (la de la S-26 o, si no se puede saber, la que había)",
            string.Join(" | ", new[]
            {
                new CuentasWindow.CeldaConciliacion(null, cuadra),
                new CuentasWindow.CeldaConciliacion(false, cuadra),
                new CuentasWindow.CeldaConciliacion(true, cuadra),
                new CuentasWindow.CeldaConciliacion(true, sinSaber),
                new CuentasWindow.CeldaConciliacion(false, null)
            }.Select(Conc)),
            "☑ cuadra (cambia; el punto 9 coincide con el total de fondos)"
            + " | ☑ cuadra (cambia; antes: no cuadraba; el punto 9 coincide con el total de fondos)"
            + " | ☑ cuadra (igual; sin cambios: el punto 9 coincide con el total de fondos)"
            + " | ☑ cuadra (igual; no se encuentra el total de fondos (se deja como estaba))"
            + " | ☐ no cuadra (igual; no viene)");
    }

    // Un archivo compuesto de Office 97-2003 mínimo: sectores de 512 bytes, la FAT en el 0,
    // el directorio en el 1 y los flujos seguidos (de 4096 bytes o más, sin miniflujo).
    private static byte[] Compuesto(params (string Nombre, byte[] Datos)[] flujos)
    {
        const uint Fin = 0xFFFFFFFE, Libre = 0xFFFFFFFF;
        var datos = flujos.Select(f => (f.Nombre, Datos: f.Datos.Length >= 4096 ? f.Datos : f.Datos.Concat(new byte[4096 - f.Datos.Length]).ToArray())).ToList();
        var fat = Enumerable.Repeat(Libre, 128).ToArray();
        fat[0] = 0xFFFFFFFD;
        fat[1] = Fin;
        var directorio = new byte[512];

        void Entrada(int i, string nombre, byte tipo, uint derecho, uint hijo, uint inicio, uint tamano)
        {
            byte[] n = System.Text.Encoding.Unicode.GetBytes(nombre + "\0");
            n.CopyTo(directorio, i * 128);
            BitConverter.GetBytes((ushort)n.Length).CopyTo(directorio, i * 128 + 0x40);
            directorio[i * 128 + 0x42] = tipo;
            BitConverter.GetBytes(Libre).CopyTo(directorio, i * 128 + 0x44);
            BitConverter.GetBytes(derecho).CopyTo(directorio, i * 128 + 0x48);
            BitConverter.GetBytes(hijo).CopyTo(directorio, i * 128 + 0x4C);
            BitConverter.GetBytes(inicio).CopyTo(directorio, i * 128 + 0x74);
            BitConverter.GetBytes(tamano).CopyTo(directorio, i * 128 + 0x78);
        }

        Entrada(0, "Root Entry", 5, Libre, 1, Fin, 0);
        uint sector = 2;

        for (int i = 0; i < datos.Count; i++)
        {
            int sectores = (datos[i].Datos.Length + 511) / 512;

            for (int s = 0; s < sectores; s++)
            {
                fat[sector + s] = s == sectores - 1 ? Fin : (uint)(sector + s + 1);
            }

            Entrada(i + 1, datos[i].Nombre, 2, i + 1 < datos.Count ? (uint)(i + 2) : Libre, Libre, sector, (uint)datos[i].Datos.Length);
            sector += (uint)sectores;
        }

        var cabecera = new byte[512];
        BitConverter.GetBytes(0xE11AB1A1E011CFD0).CopyTo(cabecera, 0);
        BitConverter.GetBytes((ushort)0x003E).CopyTo(cabecera, 0x18);
        BitConverter.GetBytes((ushort)3).CopyTo(cabecera, 0x1A);
        BitConverter.GetBytes((ushort)0xFFFE).CopyTo(cabecera, 0x1C);
        BitConverter.GetBytes((ushort)9).CopyTo(cabecera, 0x1E);
        BitConverter.GetBytes((ushort)6).CopyTo(cabecera, 0x20);
        BitConverter.GetBytes(1).CopyTo(cabecera, 0x2C);
        BitConverter.GetBytes(1u).CopyTo(cabecera, 0x30);
        BitConverter.GetBytes(4096u).CopyTo(cabecera, 0x38);
        BitConverter.GetBytes(Fin).CopyTo(cabecera, 0x3C);
        BitConverter.GetBytes(Fin).CopyTo(cabecera, 0x44);

        for (int i = 0; i < 109; i++)
        {
            BitConverter.GetBytes(i == 0 ? 0u : Libre).CopyTo(cabecera, 0x4C + i * 4);
        }

        var salida = new List<byte>(cabecera);
        salida.AddRange(fat.SelectMany(f => BitConverter.GetBytes(f)));
        salida.AddRange(directorio);

        foreach (var flujo in datos)
        {
            salida.AddRange(flujo.Datos);
            salida.AddRange(new byte[(512 - flujo.Datos.Length % 512) % 512]);
        }

        return salida.ToArray();
    }

    // El paso 2 de «Importar actividad»: vínculos, revisión y lo que se guarda (datos inventados).
    private static void PasoDatosDeContacto()
    {
        long ana = Ficha("K7", "Ruiz Gil, Ana");
        long lope = Ficha("K7", "Pérez Sanz, Lope");
        long eva = Ficha("K7", "Gómez Toro, Eva");
        long jose = Ficha("K7", "Sanz Ruiz, José Antonio");
        long baja = Ficha("K7", "Ruiz Baja, Pedro");
        Exec($"UPDATE Personas SET Telefono = '965 000 000', Direccion = 'Calle Mayor, 5, 03800 Alcoy, Alicante' WHERE Id = {ana}");
        Exec($"UPDATE Personas SET Telefono = '600 222 333' WHERE Id = {lope}");
        Exec($"UPDATE Personas SET FechaEliminacion = '2026-01-01' WHERE Id = {baja}");
        Exec($"INSERT INTO Personas (Nombre, CongregacionCodigo, PersonaRaizId, MesHistorico) VALUES ('Ruiz Gil, Ana', 'K7', {ana}, '2026-10')");
        long versionAna = long.Parse(Texto("SELECT MAX(Id) FROM Personas"), CultureInfo.InvariantCulture);

        string csv = Path.Combine(Path.GetTempPath(), $"contactos_{Guid.NewGuid():N}.csv");
        try
        {
            File.WriteAllText(csv, string.Join("\n",
                "Nombre y apellidos;Teléfono;Email;Dirección;Contacto de emergencia;Teléfono de emergencia",
                "Ana Ruiz Gil;600 111 222;ana@correo.es;C/ Mayor 5;María Gil (madre);611 000 111",
                "Lope Pérez;600 222 333;;;;",
                "Eva Gómez Toro;;;Plaza Sol 3;;",
                "Pepe Sanz;600 444 555;;;;",
                "Pedro Ruiz Baja;600 999 999;;;;"));

            var ventana = new ContactosWindow("K7", "Congregación inventada", csv, true);
            ventana.Cargar();
            var filas = (List<ContactosWindow.FilaContacto>)((DataGrid)ventana.FindName("GridContactos")).ItemsSource;
            string Fila(string nombre) => filas.Where(f => f.Nombre == nombre).Select(f => $"{f.Seleccion.Nombre}|{f.Aplicar}|{f.TextoParecido}").Single();

            Ver("Contactos, paso 2: vínculos y marcas (solas, las seguras con algo nuevo; sin las bajas)",
                string.Join(" / ", Fila("Ana Ruiz Gil"), Fila("Lope Pérez"), Fila("Eva Gómez Toro"), Fila("Pepe Sanz"), Fila("Pedro Ruiz Baja")),
                "Ruiz Gil, Ana|True|100 % · segura / Pérez Sanz, Lope|False|90 % · segura / Gómez Toro, Eva|True|100 % · segura / |False|sin persona / |False|sin persona");

            var filaAna = filas.Single(f => f.Nombre == "Ana Ruiz Gil");
            Ver("Contactos, paso 2: lo de ahora y lo nuevo de cada campo",
                $"{filaAna.Telefono.Nota} | {filaAna.Email.Nota} | {filaAna.Direccion.Nota} | {filaAna.Emergencia.Nuevo} · {filaAna.Emergencia.Nota}",
                "antes: 965 000 000 | nuevo (no tenía) | sin cambios | María Gil (madre) · 611 000 111 · nuevo (no tenía)");

            var filaPepe = filas.Single(f => f.Nombre == "Pepe Sanz");
            filaPepe.Seleccion = filaPepe.Opciones.Single(o => o.Persona?.Id == jose);
            Ver("Contactos, paso 2: elegida a mano, se marca", $"{filaPepe.Aplicar} {filaPepe.TextoParecido.EndsWith("· elegida a mano", StringComparison.Ordinal)}", "True True");
            Ver("Contactos, paso 2: el resumen", ((TextBlock)ventana.FindName("TxtResumen")).Text,
                "5 en la lista · 4 con persona (3 seguras) · 1 sin persona · 3 para guardar");

            // De cada persona, qué datos: Ana, sin el email (lo demás suyo, sí); Eva, sin su único
            // dato nuevo se desmarca, y al volver a marcarlo, se marca otra vez.
            filaAna.Email.Guardar = false;
            var filaEva = filas.Single(f => f.Nombre == "Eva Gómez Toro");
            filaEva.Direccion.Guardar = false;
            string evaSinDato = $"{filaEva.Aplicar}";
            filaEva.Direccion.Guardar = true;
            Ver("Contactos, paso 2: de cada persona, qué datos (Ana sin el email; Eva sin su único dato y otra vez con él)",
                $"{filaAna.Aplicar} {filaAna.HayElegidos} {filaAna.Cambios().Email ?? "-"} {filaAna.Cambios().Telefono} / {evaSinDato} {filaEva.Aplicar}",
                "True True - 600 111 222 / False True");

            Ver("Contactos, paso 2: guarda las marcadas", ventana.GuardarMarcadas(), 3);
            Ver("Contactos, paso 2: en la base, solo lo nuevo y marcado (la emergencia en la raíz) y sin borrar nada",
                string.Join(" / ",
                    Texto($"SELECT Telefono || '|' || COALESCE(NULLIF(Email, ''), '-') || '|' || Direccion || '|' || ContactoEmergencia || '|' || TelefonoEmergencia FROM Personas WHERE Id = {ana}"),
                    Texto($"SELECT COALESCE(ContactoEmergencia, '-') FROM Personas WHERE Id = {versionAna}"),
                    Texto($"SELECT Telefono FROM Personas WHERE Id = {lope}"),
                    Texto($"SELECT COALESCE(Telefono, '-') || '|' || Direccion FROM Personas WHERE Id = {eva}"),
                    Texto($"SELECT Telefono FROM Personas WHERE Id = {jose}"),
                    Texto($"SELECT COALESCE(Telefono, '-') FROM Personas WHERE Id = {baja}")),
                "600 111 222|-|Calle Mayor, 5, 03800 Alcoy, Alicante|María Gil (madre)|611 000 111 / - / 600 222 333 / -|Plaza Sol 3 / 600 444 555 / -");

            List<ContactosWindow.ColumnaContacto> Columnas(ContactosWindow v) =>
                ((List<ContactosWindow.TablaContacto>)((ItemsControl)v.FindName("ListaTablas")).ItemsSource).SelectMany(t => t.Columnas).ToList();
            var segunda = new ContactosWindow("K7", "Congregación inventada", csv, false);
            segunda.Cargar();
            Columnas(segunda).Single(c => c.Titulo == "Email").Eleccion = ContactosWindow.OpcionCampo.De(ConvertidorContactos.Campo.Ignorar);
            int otraVez = segunda.GuardarMarcadas();
            var tercera = new ContactosWindow("K7", "Congregación inventada", csv, false);
            tercera.Cargar();
            Ver("Contactos, paso 2: ya al día no hay nada que guardar, y lo elegido a mano en una columna se recuerda",
                $"{otraVez} {DatabaseHelper.ObtenerConfiguracion(ConvertidorContactos.ClaveColumnas("K7"), "")} {Columnas(tercera).Single(c => c.Titulo == "Email").Eleccion.Texto}",
                "0 {\"email\":\"Ignorar\"} No usar");
        }
        finally { try { File.Delete(csv); } catch (IOException) { } }
    }

    // Varios archivos de datos de contacto a la vez: uno por grupo, los teléfonos en uno y las
    // emergencias en otro… Quien sale en varios, una sola vez (datos inventados).
    private static void VariosArchivosDeContacto()
    {
        long ana = Ficha("K8", "Ruiz Gil, Ana");
        long lope = Ficha("K8", "Pérez Sanz, Lope");
        Ficha("K8", "Gómez Toro, Eva");
        string carpeta = Path.Combine(Path.GetTempPath(), $"contactos_{Guid.NewGuid():N}");
        Directory.CreateDirectory(carpeta);

        string Archivo(string nombre, int dia, params string[] lineas)
        {
            string ruta = Path.Combine(carpeta, nombre);
            File.WriteAllText(ruta, string.Join("\n", lineas));
            File.SetLastWriteTimeUtc(ruta, new DateTime(2026, 12, dia, 10, 0, 0, DateTimeKind.Utc));
            return ruta;
        }

        try
        {
            string[] rutas =
            {
                Archivo("grupo 1.csv", 1, "Nombre y apellidos;Teléfono;Email", "Ana Ruiz Gil;600 111 222;ana@correo.es", "Lope Pérez Sanz;600 222 333;"),
                Archivo("emergencias.csv", 9, "Nombre y apellidos;Teléfono;Contacto de emergencia;Teléfono de emergencia", "Ruiz, Ana;600 999 888;María Gil;611 000 111", "Lope Pérez Sanz;+34 600222333;;"),
                Archivo("grupo 2.csv", 2, "Nombre y apellidos;Teléfono;Email", "Eva Gómez Toro;600 333 444;"),
                Archivo("roto.xlsx", 3, "esto no es un Excel")
            };

            var ventana = new ContactosWindow("K8", "Congregación inventada", rutas, false);
            ventana.Cargar();
            var filas = (List<ContactosWindow.FilaContacto>)((DataGrid)ventana.FindName("GridContactos")).ItemsSource;
            Ver("Contactos, varios archivos: cada persona una sola vez, con lo del más reciente y lo que le falte de los demás",
                string.Join(" / ", filas.Select(f => $"{f.Seleccion.Nombre}|{f.Contacto.Telefono}|{f.Contacto.Email}|{f.Contacto.ContactoEmergencia}|{f.Segura}")),
                "Ruiz Gil, Ana|600 999 888|ana@correo.es|María Gil|True / Pérez Sanz, Lope|+34 600222333|||True / Gómez Toro, Eva|600 333 444|||True");
            Ver("Contactos, varios archivos: si dicen cosas distintas, se avisa (el mismo teléfono escrito de otra forma, no)",
                $"{filas[0].Telefono.Nota} | {filas[1].Telefono.Nota}", "nuevo (no tenía) · ⚠ en otra lista: 600 111 222 | nuevo (no tenía)");

            string subtitulo = ((TextBlock)ventana.FindName("TxtSubtitulo")).Text;
            Ver("Contactos, varios archivos: dice cuáles son, de cuál es cada fila y cuál no se ha podido leer",
                $"{subtitulo.Contains("4 archivos: emergencias.csv, roto.xlsx, grupo 2.csv, grupo 1.csv")} {subtitulo.Contains("⚠ No se ha podido leer roto.xlsx:")} {filas[2].Origen}", "True True grupo 2.csv · fila 2");
            Ver("Contactos, varios archivos: se guardan todos de una vez",
                $"{ventana.GuardarMarcadas()} {Texto($"SELECT Telefono || '|' || Email || '|' || ContactoEmergencia FROM Personas WHERE Id = {ana}")} {Texto($"SELECT Telefono FROM Personas WHERE Id = {lope}")}",
                "3 600 999 888|ana@correo.es|María Gil +34 600222333");

            // En «Importar actividad»: cuántos archivos, cuántas personas y lo que no se puede leer.
            var importar = new ImportarArchivosActividad("K8", "Congregación inventada", false, "2026-12");
            typeof(ImportarArchivosActividad).GetMethod("ElegirContactos", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(importar, new object?[] { rutas, true, new[] { "foto.jpg" } });
            Ver("Importar actividad: varios archivos de contactos", ((TextBlock)importar.FindName("TxtContactos")).Text,
                "3 archivos: grupo 1.csv, emergencias.csv, grupo 2.csv (las subieron los ancianos) · 4 personas con datos · no se puede leer: foto.jpg, roto.xlsx");
        }
        finally { try { Directory.Delete(carpeta, true); } catch (IOException) { } }
    }

    // AEMET quita de hoy los tramos pasados: se conservan los de la previsión anterior.
    private static void TiempoHorasPasadas()
    {
        static string Dia(string fecha, int desde, int hasta, string cielo) =>
            $"<dia fecha=\"{fecha}\">"
            + string.Concat(Enumerable.Range(desde, hasta - desde + 1).Select(h => $"<estado_cielo periodo=\"{h:00}\" descripcion=\"\">{cielo}</estado_cielo><temperatura periodo=\"{h:00}\">{h}</temperatura>"))
            + "</dia>";
        static XDocument Prevision(params string[] dias) => XDocument.Parse("<root><prediccion>" + string.Concat(dias) + "</prediccion></root>");

        // La de anoche traía hoy entero; la de esta tarde, hoy desde las 07h.
        var anterior = Prevision(Dia("2026-11-10", 0, 23, "11"), Dia("2026-11-11", 0, 18, "11"));
        var nueva = Prevision(Dia("2026-11-10", 7, 23, "15"), Dia("2026-11-11", 0, 23, "15"), Dia("2026-11-12", 0, 6, "15"));
        XElement DiaDe(string fecha) => nueva.Descendants("dia").First(d => (string?)d.Attribute("fecha") == fecha);
        string Periodos(string fecha, string dato) => string.Join(",", DiaDe(fecha).Elements(dato).Select(e => (string?)e.Attribute("periodo")).Order());
        string Cielo(string fecha, string hora) => DiaDe(fecha).Elements("estado_cielo").Single(e => (string?)e.Attribute("periodo") == hora).Value;

        Ver("Tiempo: añade lo que AEMET ha quitado", TiempoAemet.ConservarHorasPasadas(nueva, anterior), true);
        Ver("Tiempo: hoy, desde las 00h", Periodos("2026-11-10", "estado_cielo"), string.Join(",", Enumerable.Range(0, 24).Select(h => h.ToString("00"))));
        Ver("Tiempo: hoy, temperaturas desde las 00h", Periodos("2026-11-10", "temperatura").Split(',').Length, 24);
        Ver("Tiempo: lo nuevo manda", Cielo("2026-11-10", "06") + "/" + Cielo("2026-11-10", "07") + "/" + Cielo("2026-11-11", "05"), "11/15/15");
        Ver("Tiempo: otra descarga igual no añade nada", TiempoAemet.ConservarHorasPasadas(nueva, anterior), false);
    }

    // El tercer día por horas solo llega a las 06h: el resto, con los tramos del diario.
    // Sin red: una caché aparte con archivos inventados.
    private static void TiempoTercerDia()
    {
        string anterior = TiempoAemet.CarpetaCache;
        string carpeta = Path.Combine(Path.GetTempPath(), "PruebasTiempo_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        try
        {
            TiempoAemet.CarpetaCache = carpeta;
            string horas = string.Concat(Enumerable.Range(0, 7).Select(h => $"<estado_cielo periodo=\"{h:00}\" descripcion=\"Despejado\">11n</estado_cielo><temperatura periodo=\"{h:00}\">{h}</temperatura>"));
            File.WriteAllText(Path.Combine(carpeta, "aemet_h_99999.xml"), $"<root><prediccion><dia fecha=\"2026-11-12\">{horas}</dia></prediccion></root>", System.Text.Encoding.Latin1);
            File.WriteAllText(Path.Combine(carpeta, "aemet_d_99999.xml"),
                "<root><prediccion><dia fecha=\"2026-11-12\">"
                + "<prob_precipitacion periodo=\"00-24\">40</prob_precipitacion><prob_precipitacion periodo=\"00-12\">10</prob_precipitacion><prob_precipitacion periodo=\"12-24\">40</prob_precipitacion>"
                + "<estado_cielo periodo=\"00-24\" descripcion=\"Nuboso\">14</estado_cielo><estado_cielo periodo=\"00-12\" descripcion=\"Poco nuboso\">12</estado_cielo><estado_cielo periodo=\"12-24\" descripcion=\"Nuboso con lluvia\">25</estado_cielo>"
                + "<temperatura><maxima>18</maxima><minima>6</minima></temperatura></dia></prediccion></root>", System.Text.Encoding.Latin1);

            TiempoDia tiempo = Task.Run(() => TiempoAemet.ObtenerAsync(new LugarTiempo("99999", "Prueba", "prueba", 0, 0), new DateTime(2026, 11, 12), true, default)).GetAwaiter().GetResult();

            Ver("Tiempo: tercer día, horas y luego tramos", string.Join(" ", tiempo.Horas.Select(h => h.Etiqueta)), "00h 01h 02h 03h 04h 05h 06h 7–12 h 12–24 h");
            Ver("Tiempo: el tramo empezado conserva sus datos", tiempo.Horas[7].Cielo + "/" + tiempo.Horas[7].ProbLluvia + "/" + tiempo.Horas[8].Cielo + "/" + tiempo.Horas[8].ProbLluvia, "12/10/25/40");
            Ver("Tiempo: el tramo empezado va de 07 a 12", $"{tiempo.Horas[7].Desde:HH}-{tiempo.Horas[7].Hasta:HH}", "07-12");
        }
        finally
        {
            TiempoAemet.CarpetaCache = anterior;
            try { Directory.Delete(carpeta, true); } catch (IOException) { }
        }
    }

    // Los pueblos del territorio: su formato en Configuracion, las sugerencias por
    // las direcciones (de la provincia del salón y sin el suyo) y la búsqueda.
    private static void PueblosDelTerritorio()
    {
        // El pueblo de cada casa se guarda en la carpeta del tiempo: una de la prueba.
        string cacheAnterior = TiempoAemet.CarpetaCache;
        TiempoAemet.CarpetaCache = Path.Combine(Path.GetTempPath(), "PruebasWindows_pueblos_" + Guid.NewGuid().ToString("N"));

        string guardado = "44059|40.5248|-0.4051;44149|40.58|-0.34;44059|1|1";
        Ver("Pueblos: se leen sin repetir", string.Join(",", PueblosTerritorio.Leer(guardado).Select(p => p.Nombre)), "Cantavieja,Mirambel");
        Ver("Pueblos: se escriben igual", PueblosTerritorio.Escribir(PueblosTerritorio.Leer(guardado)), "44059|40.5248|-0.4051;44149|40.58|-0.34");
        Ver("Pueblos: clave en Configuracion", PueblosTerritorio.Clave(" 1234 "), "Tiempo_Pueblos_1234");

        string[] direcciones =
        {
            "Calle Mayor 1, 44559 Villarluengo",
            "Calle Real 2, 44140 CANTAVIEJA",
            "C/ Luna 3, 44140 - Cantavieja (Teruel)",
            "Avenida 4, 44141 Mirambel",
            "Calle Sol 5, 12300 Morella",
            "Sin código postal"
        };
        // (De otra provincia también: hay congregaciones en el límite. Lo lejano lo quita DondeViven con las coordenadas.)
        Ver("Pueblos: sugeridos por las direcciones", string.Join(", ", PueblosTerritorio.Sugerencias(direcciones, "44260").Select(s => $"{s.Nombre} ({s.Personas})")), "Cantavieja (2), Mirambel (1), Morella (1)");

        // Como se escriben de verdad: sin código postal, abreviados, cortados, con la provincia y el país detrás.
        string elDelSalon = TiempoAemet.BuscarIne("Alcalá de la Selva", "Teruel") ?? "";
        string Municipio(string direccion) => PueblosTerritorio.MunicipioDeDireccion(direccion, elDelSalon) is string ine ? TiempoAemet.NombreMunicipio(ine, ine) : "-";
        Ver("Pueblos: el de cada dirección, aunque no lleve código postal ni el nombre entero (una pedanía, ninguno)",
            string.Join(" | ", new[]
            {
                "Calle Inventada 3, V. de los Pinares", "Calle Inventada 1, A. de la Selva", "Calle Inventada 2, Linares",
                "Plaza Inventada 4, Morella", "Calle Inventada 5, Cantavieja, Teruel, España", "Calle Inventada 6, Escriche",
                "Via Inventata 1, 61122 Pesaro PU", "Calle Real 7, Zaragoza", "Calle Inventada 8, 44412 Linares de Mora"
            }.Select(Municipio)),
            "Villarroya de los Pinares | Alcalá de la Selva | Linares de Mora | Morella | Cantavieja | - | - | Zaragoza | Linares de Mora");

        // El salón en Alcalá de la Selva; dos casas en Villarroya de los Pinares (a unos 20 km), una en Zaragoza (a unos 140).
        var domicilios = new[]
        {
            ("Calle Inventada 1, V. de los Pinares", 40.5280, -0.6670),
            ("Calle Inventada 2, Villarroya de los Pinares, Teruel", 40.5300, -0.6690),
            ("Calle Inventada 3, A. de la Selva", 40.3710, -0.7210),
            ("Calle Inventada 4, 50001 Zaragoza", 41.6560, -0.8770)
        };
        Ver("Pueblos: donde viven sus publicadores, con las coordenadas de sus casas, sin el del salón ni lo que queda lejos",
            string.Join(" | ", PueblosTerritorio.DondeViven(domicilios, elDelSalon, 40.3730, -0.7190).Select(x => $"{x.Pueblo.Nombre} ({x.Personas}) {x.Pueblo.Latitud.ToString("0.000", CultureInfo.InvariantCulture)}")),
            "Villarroya de los Pinares (2) 40.529");
        // 999: «no se encontró en el mapa». Sin coordenadas creíbles, por su dirección; el pueblo, con las de su capital.
        var sinSituar = new[]
        {
            ("Calle Inventada 1, Rubielos de Mora", 999.0, 999.0),
            ("Calle Inventada 2, Barcelona", 999.0, 999.0),
            ("Calle Inventada 3, Cantavieja", 0.0, 0.0)
        };
        Ver("Pueblos: sin coordenadas creíbles (0 o 999), por su dirección, con las coordenadas de su capital (Barcelona, lejos)",
            string.Join(" | ", PueblosTerritorio.DondeViven(sinSituar, elDelSalon, 40.3730, -0.7190).Select(x => $"{x.Pueblo.Nombre} {x.Pueblo.Latitud != 0}")),
            "Cantavieja True | Rubielos de Mora True");

        // Por las coordenadas: el municipio de la capital más cercana (IGN); fuera de España, ninguno.
        string Cercano(double latitud, double longitud) => TiempoAemet.MunicipioMasCercano(latitud, longitud) is string ine ? TiempoAemet.NombreMunicipio(ine, ine) : "-";
        Ver("Pueblos: el de unas coordenadas, el de la capital más cercana; fuera de España, ninguno",
            $"{Cercano(40.5280, -0.6670)} | {Cercano(40.3710, -0.7210)} | {Cercano(-12.05, -77.04)} | {Cercano(999, 999)}",
            "Villarroya de los Pinares | Alcalá de la Selva | - | -");

        // Lo de cada casa queda guardado (una vez por casa), con una huella: ni direcciones ni coordenadas.
        string archivoCasas = Path.Combine(TiempoAemet.CarpetaCache, "pueblos_de_las_casas.txt");
        string[] lineasCasas = File.Exists(archivoCasas) ? File.ReadAllLines(archivoCasas) : Array.Empty<string>();
        int antes = lineasCasas.Length;
        PueblosTerritorio.DondeViven(domicilios, elDelSalon, 40.3730, -0.7190);
        Ver("Pueblos: el de cada casa se guarda una vez, sin su dirección ni sus coordenadas",
            $"{antes > 0} {File.ReadAllLines(archivoCasas).Length == antes} {lineasCasas.Any(l => l.Contains("Inventada") || l.Contains("40.52"))}",
            "True True False");
        try { Directory.Delete(TiempoAemet.CarpetaCache, true); } catch { }
        TiempoAemet.CarpetaCache = cacheAnterior;
        Ver("Pueblos: los del territorio, los suyos primero y detrás donde viven (sin repetir)",
            string.Join(", ", PueblosTerritorio.DelTerritorio(PueblosTerritorio.Leer("44244|40.39|-0.61"), domicilios, elDelSalon, 40.3730, -0.7190).Select(p => p.Nombre)),
            TiempoAemet.NombreMunicipio("44244", "44244") + ", Villarroya de los Pinares");

        Ver("Pueblos: buscar, primero los de su provincia", TiempoAemet.BuscarMunicipios("canta", "44", 3).FirstOrDefault().Ine, "44059");
        Ver("Pueblos: provincia de un municipio", TiempoAemet.ProvinciaDe("44059"), "Teruel");

        var ventana = new PueblosTerritorioWindow(new Congregacion { Codigo = "1234", Nombre = "Cedrillas", Municipio = "Cedrillas", Provincia = "Teruel" });
        Ver("Pueblos: la ventana dice el del salón", ((TextBlock)ventana.FindName("TxtSalon")).Text, "El del salón: Cedrillas.");

        // La ubicación elegida para el tiempo (UbicacionTiempo): solo esa semana, y qué sitio sale cada día.
        var salon = new LugarTiempo("44059", "Cantavieja", "Visita a Cantavieja", 40.52, -0.41);
        var aqui = new LugarTiempo("50297", "Zaragoza", "Tu ubicación", 41.66, -0.88);
        var mirambel = new LugarTiempo("44149", "Mirambel", "Visita a Cantavieja", 40.59, -0.34);
        var miercoles = new DateTime(2026, 12, 9);
        string eleccion = UbicacionTiempo.Escribir(miercoles, new UbicacionTiempo.Opcion(UbicacionTiempo.Pueblo, "Mirambel", mirambel));
        string Lugar(string? e, DateTime dia, LugarTiempo? actividad) => UbicacionTiempo.LugarParaDia(e, dia, () => actividad, () => aqui)?.Nombre ?? "nada";
        Ver("Tiempo: el pueblo elegido vale para su semana (de lunes a domingo, como el Calendario); la siguiente, lo de siempre (su lunes, donde estoy)",
            string.Join(" | ", Lugar(eleccion, new DateTime(2026, 12, 8), salon), Lugar(eleccion, new DateTime(2026, 12, 13), salon),
                Lugar(eleccion, new DateTime(2026, 12, 14), salon), Lugar(eleccion, new DateTime(2026, 12, 16), salon), Lugar(null, miercoles, salon), Lugar(null, miercoles, null)),
            "Mirambel | Mirambel | Zaragoza | Cantavieja | Cantavieja | Zaragoza");
        var lunes = new DateTime(2026, 12, 7);
        string puebloLunes = UbicacionTiempo.Escribir(lunes, new UbicacionTiempo.Opcion(UbicacionTiempo.Pueblo, "Mirambel", mirambel));
        string visitaLunes = UbicacionTiempo.Escribir(lunes, new UbicacionTiempo.Opcion(UbicacionTiempo.Actividad, "Visita", salon));
        Ver("Tiempo: el lunes se puede elegir la visita que empieza el martes y sus pueblos (sin elegir, donde estoy; sin saberlo, la visita)",
            string.Join(" | ", Lugar(puebloLunes, lunes, salon), Lugar(puebloLunes, miercoles, salon), Lugar(visitaLunes, lunes, salon), Lugar(null, lunes, salon),
                UbicacionTiempo.LugarParaDia(null, lunes, () => salon, () => null)?.Nombre ?? "nada", UbicacionTiempo.Martes(lunes).ToString("dd/MM")),
            "Mirambel | Mirambel | Cantavieja | Zaragoza | Cantavieja | 08/12");
        string dondeEstoy = UbicacionTiempo.Escribir(miercoles, new UbicacionTiempo.Opcion(UbicacionTiempo.DondeEstoy, "Donde estoy", null));
        Ver("Tiempo: «donde estoy» en la semana de la visita; sin saber dónde, el salón",
            Lugar(dondeEstoy, miercoles, salon) + " | " + (UbicacionTiempo.LugarParaDia(dondeEstoy, miercoles, () => salon, () => null)?.Nombre ?? "nada"),
            "Zaragoza | Cantavieja");
        var opciones = UbicacionTiempo.Opciones("Donde estoy", aqui, salon, new[] { mirambel, salon, mirambel });
        Ver("Tiempo: las opciones (sin repetir ni el salón entre los pueblos) y cuál está puesta",
            string.Join(" · ", opciones.Select(o => o.Texto)) + " | " + UbicacionTiempo.Elegida(opciones, eleccion, miercoles)
                + " " + UbicacionTiempo.Elegida(opciones, null, miercoles) + " " + UbicacionTiempo.Elegida(opciones, dondeEstoy, miercoles)
                + " " + UbicacionTiempo.Elegida(opciones, null, lunes) + " " + UbicacionTiempo.Elegida(opciones, visitaLunes, lunes)
                + " " + UbicacionTiempo.Elegida(UbicacionTiempo.Opciones("Donde estoy", null, salon, new[] { mirambel }), null, lunes)
                + " | " + UbicacionTiempo.Opciones("Donde estoy", null, null, Array.Empty<LugarTiempo>()).Count,
            "Donde estoy (Zaragoza) · Visita a Cantavieja: Cantavieja (salón) · Mirambel | 2 1 0 0 1 1 | 1");
        Ver("Tiempo: lo guardado de un pueblo se lee igual",
            UbicacionTiempo.Leer(eleccion, miercoles)?.Lugar?.ToString() ?? "nada",
            mirambel.ToString());
    }

    // JW Hub: las fechas exactas del «Estado», las designaciones (sin las de precursor), dónde se
    // guardan y «Betel» de Inicio.
    private static void DesignacionesYFechasJwHub()
    {
        Ver("JW Hub: fechas del «Estado» («22 de febrero de 2005 (21.8)»); lo que no es una fecha completa, nada",
            string.Join(" | ", new[] { "22 de febrero de 2005 (21.8)", " 1 de septiembre de 1990​ (36,2) ", "2005", "", "febrero de 2005" }.Select(EstadoJwHub.Fecha)),
            "22/02/2005 | 01/09/1990 |  |  | ");
        Ver("JW Hub: designaciones sin las de precursor, sin repetir y una por línea",
            DesignacionesPersona.Filtrar(new[] { "Precursor regular", "Asesor de Betel", "  Voluntario   a distancia ", "asesor de betel", "", "precursor especial" }).Replace("\n", " / "),
            "Asesor de Betel / Voluntario a distancia");

        using var conexion = new SqliteConnection("Data Source=:memory:");
        conexion.Open();
        using (var crear = conexion.CreateCommand())
        {
            crear.CommandText = """
                CREATE TABLE Personas (Id INTEGER PRIMARY KEY, NombreJWHub TEXT, MesHistorico TEXT, FechaEliminacion TEXT, Designaciones TEXT);
                INSERT INTO Personas VALUES (1, 'Ejemplo, Ana', NULL, NULL, 'Vieja');
                INSERT INTO Personas VALUES (2, 'Ejemplo, Ana', '2026-11', NULL, 'Vieja');
                INSERT INTO Personas VALUES (3, 'Repetido, Lope', NULL, NULL, NULL);
                INSERT INTO Personas VALUES (4, 'Repetido, Lope', NULL, NULL, NULL);
                INSERT INTO Personas VALUES (5, 'Leida, Sin', NULL, NULL, 'Asesor de Betel');
                INSERT INTO Personas VALUES (6, 'Baja, Eva', NULL, '2026-01-01', 'Asesor de Betel');
                """;
            crear.ExecuteNonQuery();
        }

        int cambiadas = DesignacionesPersona.Guardar(conexion, new (string?, string?)[]
        {
            ("Ejemplo, Ana", "Voluntario a distancia"), ("Repetido, Lope", "Asesor de Betel"), ("Leida, Sin", null), ("Nadie, Nadie", "Asesor de Betel")
        });
        string Designaciones()
        {
            using var leer = conexion.CreateCommand();
            leer.CommandText = "SELECT group_concat(Id || '=' || COALESCE(Designaciones, '-'), ' ') FROM Personas;";
            return (string)leer.ExecuteScalar()!;
        }
        Ver("JW Hub: se guardan en la ficha actual con ese nombre (no en su histórico, ni con dos fichas así, ni si no se leyeron)",
            $"{cambiadas} | {Designaciones()}",
            "1 | 1=Voluntario a distancia 2=Vieja 3=- 4=- 5=Asesor de Betel 6=Asesor de Betel");
        Ver("Inicio: «Betel», por las designaciones de las fichas actuales (sin bajas)",
            ResumenActividadInicio.ContarBetel(conexion).ToString(),
            "2");
    }

    // «Aplicar todos los cambios» (revisión de JW Hub, PC): cada conflicto como «Resolver» y guardar sin
    // tocar nada. Las fechas exactas de JW Hub sustituyen a las aproximadas, no a las de la S-21; el nombre
    // completo, el grupo y el teléfono (JW Hub no lo trae) se quedan.
    private static void AplicarTodosJwHub()
    {
        Persona Aplicar(Persona ficha, Persona hub)
        {
            var formulario = new FormularioPersonaWindow(ficha, new List<Persona>());
            formulario.CargarConflictosDesdeHub(hub);
            formulario.AceptarPropuestaSinMostrarAsync().GetAwaiter().GetResult();
            formulario.Close();
            return formulario.PersonaActualizada;
        }

        Persona aproximadas = Aplicar(
            new Persona { Id = (int)Ficha("AT", "Ana Inventada Aprox", hub: "Inventada, Ana"), Nombre = "Ana Inventada Aprox", NombreJWHub = "Inventada, Ana", CongregacionCodigo = "AT", OrigenRegistro = "JWHub", FechaNacimiento = "01/01/1980", FechaBautismo = "01/01/1995", Grupo = 3, Telefono = "600111222" },
            new Persona { Nombre = "Inventada, Ana", NombreJWHub = "Inventada, Ana", CongregacionCodigo = "AT", FechaNacimiento = "22/02/1980", FechaBautismo = "05/06/1995" });
        Persona deS21 = Aplicar(
            new Persona { Id = (int)Ficha("AT", "Lope Inventado S21", hub: "Inventado, Lope", origen: "S21"), Nombre = "Lope Inventado S21", NombreJWHub = "Inventado, Lope", CongregacionCodigo = "AT", OrigenRegistro = "S21", FechaNacimiento = "14/03/1979" },
            new Persona { Nombre = "Inventado, Lope", NombreJWHub = "Inventado, Lope", CongregacionCodigo = "AT", FechaNacimiento = "22/02/1980" });

        Ver("Aplicar todos (JW Hub, PC): las fechas exactas en vez de las aproximadas; el nombre, el grupo y el teléfono se quedan",
            $"{aproximadas.FechaNacimiento} {aproximadas.FechaBautismo} | {aproximadas.Nombre} | {aproximadas.Grupo} | {aproximadas.Telefono}",
            "22/02/1980 05/06/1995 | Ana Inventada Aprox | 3 | 600111222");
        Ver("Aplicar todos (JW Hub, PC): la fecha de la S-21 se queda", deS21.FechaNacimiento, "14/03/1979");
    }

    // Calendario: desplazar semanas (desde una, hasta otra o hasta el final; una más tarde o una antes).
    private static void DesplazarSemanasCalendario()
    {
        Exec("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('DS1', 'Congregación Desplazada')");
        long Semana(string fecha, string actividad, string congregacion = "", string tipo = "", string fechaAsamblea = "", int s302 = 0)
        {
            Exec($"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo, FechaAsamblea, S302Enviado) VALUES ('{fecha} 00:00:00', '{actividad}', '{congregacion}', '{tipo}', '{fechaAsamblea}', {s302})");
            return long.Parse(Texto("SELECT max(Id) FROM Semanas"));
        }
        Semana("2032-01-13", "Asamblea de circuito", fechaAsamblea: "Sábado 17 de enero");
        long domingo = Semana("2032-01-13", "Asamblea de circuito", fechaAsamblea: "Domingo 18 de enero");
        Semana("2032-01-20", "Vacaciones");
        Semana("2032-01-27", "Visita", "Congregación Desplazada", "Visita SC", s302: 1);
        Semana("2032-02-03", "");
        Semana("2032-02-10", "Conmemoración");
        // Lo de la visita que va por congregación y mes: programa, formulario de los ancianos y fichas.
        Exec("INSERT INTO ProgramaVisitaV2 (CongreCodigo, MesReferencia, DiaSemana, Turno, Responsable) VALUES ('DS1', '2032-01', 'Martes', 'Mañana', 'SC')");
        Exec("INSERT INTO Configuracion (Clave, Valor) VALUES ('ProgramaWeb_Codigo_DS1_2032-01', 'codigo-inventado')");
        Exec("INSERT INTO Configuracion (Clave, Valor) VALUES ('Visita_Cerrada_DS1_2032-01', '1')");
        Exec("INSERT INTO Personas (Nombre, CongregacionCodigo, MesHistorico) VALUES ('Persona Desplazada', 'DS1', '2032-01')");

        string Calendario() => Texto("SELECT group_concat(substr(FechaMartes, 6, 5) || ' ' || COALESCE(NULLIF(Actividad, ''), '-') || CASE WHEN COALESCE(FechaAsamblea, '') <> '' THEN ' (' || FechaAsamblea || ')' ELSE '' END, ' | ') FROM (SELECT * FROM Semanas WHERE FechaMartes LIKE '2032-%' ORDER BY FechaMartes, Id)");
        string DeLaVisita() => Texto("SELECT (SELECT group_concat(MesReferencia) FROM ProgramaVisitaV2 WHERE CongreCodigo = 'DS1') || ' ' || (SELECT group_concat(Clave) FROM Configuracion WHERE Clave LIKE 'ProgramaWeb_Codigo_DS1_%' OR Clave LIKE 'Visita_Cerrada_DS1_%') || ' ' || (SELECT group_concat(MesHistorico) FROM Personas WHERE CongregacionCodigo = 'DS1')");

        using var conexion = new SqliteConnection(_cadena);
        conexion.Open();
        AnotacionesSemana.Guardar(conexion, domingo, AnotacionesSemana.PerfilSC, "Llevar las tarjetas");
        DateTime hoy = new DateTime(2032, 1, 7);
        string inicial = Calendario();

        var simulado = DesplazarSemanas.Simular(conexion, new DateTime(2032, 1, 13), new DateTime(2032, 1, 27), 1, hoy);
        Ver("Desplazar (simulado): de la asamblea a la visita, una semana más tarde; avisa de lo enviado y de lo que cambia de mes; no toca nada",
            $"{simulado.Posible} {simulado.Actividades} {simulado.Avisos.Count} | {Calendario() == inicial}",
            "True 4 2 | True");

        // Desde un miércoles: cuenta su semana.
        var hecho = DesplazarSemanas.Aplicar(conexion, new DateTime(2032, 1, 14), new DateTime(2032, 1, 27), 1, hoy);
        string desplazado = Calendario();
        Ver("Desplazar: el bloque, una semana más tarde (la semana libre de después se quita y lo de después se queda), con el día de la asamblea, su anotación y lo de la visita, que cambia de mes",
            $"{hecho.Posible} | {desplazado} | {AnotacionesSemana.Leer(conexion, domingo, AnotacionesSemana.PerfilSC)} | {DeLaVisita()}",
            "True | 01-20 Asamblea de circuito (Sábado 24 de enero) | 01-20 Asamblea de circuito (Domingo 25 de enero) | 01-27 Vacaciones | 02-03 Visita | 02-10 Conmemoración"
            + " | Llevar las tarjetas | 2032-02 ProgramaWeb_Codigo_DS1_2032-02,Visita_Cerrada_DS1_2032-02 2032-02");

        var ocupada = DesplazarSemanas.Simular(conexion, new DateTime(2032, 2, 10), null, -1, hoy);
        var pasada = DesplazarSemanas.Simular(conexion, new DateTime(2031, 12, 30), null, 1, hoy);
        Exec("INSERT INTO ProgramaVisitaV2 (CongreCodigo, MesReferencia, DiaSemana, Turno, Responsable) VALUES ('DS1', '2032-01', 'Jueves', 'Tarde', 'SC')");
        var choque = DesplazarSemanas.Aplicar(conexion, new DateTime(2032, 1, 20), new DateTime(2032, 2, 3), -1, hoy);
        Ver("Desplazar: no hacia una semana con actividad, ni semanas pasadas, ni una visita a un mes en el que su congregación ya tiene programa (y entonces no se toca nada)",
            $"{ocupada.Posible} {ocupada.Motivo.Contains("tiene «Visita SC · Congregación Desplazada»")} | {pasada.Posible} | {choque.Posible} {choque.Motivo.Contains("ya tiene el programa de la visita")} {Calendario() == desplazado}",
            "False True | False | False True True");

        Exec("DELETE FROM ProgramaVisitaV2 WHERE CongreCodigo = 'DS1' AND Turno = 'Tarde'");
        var vuelta = DesplazarSemanas.Aplicar(conexion, new DateTime(2032, 1, 20), new DateTime(2032, 2, 3), -1, hoy);
        Ver("Desplazar: una semana antes, y todo vuelve a su sitio (menos la fila vacía, que ya no hace falta)",
            $"{vuelta.Posible} | {Calendario()} | {DeLaVisita()}",
            "True | 01-13 Asamblea de circuito (Sábado 17 de enero) | 01-13 Asamblea de circuito (Domingo 18 de enero) | 01-20 Vacaciones | 01-27 Visita | 02-10 Conmemoración"
            + " | 2032-01 ProgramaWeb_Codigo_DS1_2032-01,Visita_Cerrada_DS1_2032-01 2032-01");

        // Lo inventado no se queda para las demás pruebas (las de los enlaces cuentan todos).
        Exec("DELETE FROM Configuracion WHERE Clave LIKE 'ProgramaWeb_%DS1%' OR Clave LIKE 'Visita_Cerrada_DS1%'");
        Exec("DELETE FROM ProgramaVisitaV2 WHERE CongreCodigo = 'DS1'");
        Exec("DELETE FROM Personas WHERE CongregacionCodigo = 'DS1'");
        Exec("DELETE FROM Semanas WHERE FechaMartes LIKE '2032-%'");
        Exec("DELETE FROM Congregaciones WHERE Codigo = 'DS1'");
    }

    // Calendario › PDF: qué meses salen marcados, qué semanas lleva cada mes y qué columnas.
    private static void RutaEnPdf()
    {
        DateTime mesActual = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        // El martes de la segunda semana de ese mes (su lunes, dentro del mes).
        DateTime Martes(DateTime mes) { DateTime d = mes.AddDays(7); while (d.DayOfWeek != DayOfWeek.Tuesday) d = d.AddDays(1); return d; }
        SemanaCalendario Visita(DateTime martes, int id) => new SemanaCalendario { Id = id, FechaMartes = martes, Actividad = "Visita", Congregacion = "Congregación Inventada", Tipo = "Visita SC", Acompanante = "Acompañante inventado", Alojamiento = "Casa inventada" };
        var guardadas = new List<SemanaCalendario>
        {
            Visita(Martes(mesActual.AddMonths(-2)), 1),
            Visita(Martes(mesActual), 2),
            // El mes siguiente, solo una semana vacía guardada; el otro, con actividad.
            new SemanaCalendario { Id = 3, FechaMartes = Martes(mesActual.AddMonths(1)), Actividad = "" },
            Visita(Martes(mesActual.AddMonths(2)), 4)
        };

        var ventana = new ExportarRutaWindow(guardadas);
        string marcados = string.Join(" ", ((StackPanel)ventana.FindName("ListaMeses")).Children.OfType<CheckBox>().Select(c => c.IsChecked == true ? "sí" : "no"));
        ventana.Close();
        Ver("Ruta en PDF: los meses pasados sin marcar; desde este, marcados los que tienen actividad",
            marcados, "no no sí no sí");

        // Febrero de 2031: lunes 3, 10, 17 y 24; la del 10, con dos actividades (la asamblea).
        var febrero = new List<SemanaCalendario>
        {
            new SemanaCalendario { Id = 11, FechaMartes = new DateTime(2031, 2, 11), Actividad = "Asamblea de circuito", SeccionAsamblea = "A", FechaAsamblea = "Sábado 15 de febrero" },
            new SemanaCalendario { Id = 12, FechaMartes = new DateTime(2031, 2, 11), Actividad = "Asamblea de circuito", SeccionAsamblea = "B", FechaAsamblea = "Domingo 16 de febrero" },
            Visita(new DateTime(2031, 2, 25), 13),
            Visita(new DateTime(2031, 3, 4), 14)
        };
        List<SemanaCalendario> semanas = RutaPdf.SemanasDeLosMeses(febrero, new[] { new DateTime(2031, 2, 1) });
        Ver("Ruta en PDF: cada semana del mes (por su lunes), las vacías también y las dos actividades de una semana",
            string.Join(" | ", semanas.Select(s => $"{s.FechaMartes:dd} {(string.IsNullOrEmpty(s.Actividad) ? "-" : s.CongregacionVisual)}")),
            "04 - | 11 Sección A | 11 Sección B | 18 - | 25 Congregación Inventada");

        string pdf = Path.Combine(Path.GetTempPath(), "PruebasWindows_ruta_" + Guid.NewGuid().ToString("N") + ".pdf");
        try
        {
            RutaPdf.Generar(pdf, "Ruta del circuito XX", semanas);
            string texto;
            using (var leido = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(pdf)))
            {
                texto = iText.Kernel.Pdf.Canvas.Parser.PdfTextExtractor.GetTextFromPage(leido.GetPage(1));
            }
            Ver("Ruta en PDF: semana, actividad y congregación; ni tipo, ni acompañante, ni alojamiento",
                $"{texto.Contains("FEBRERO DE 2031")} {texto.Contains("Sección B")} {texto.Contains("Congregación Inventada")} | "
                + $"{texto.Contains("Visita SC")} {texto.Contains("Acompañante inventado")} {texto.Contains("Casa inventada")}",
                "True True True | False False False");
        }
        finally
        {
            File.Delete(pdf);
        }
    }

    // Inicio: «LDC» (privilegio o designaciones), «Instructores» (privilegios) y el total de solicitudes.
    private static void InicioLdcInstructoresSolicitudes()
    {
        Ver("Inicio: LDC por su privilegio o por una designación de construcción (no por las de Betel)",
            $"{ResumenActividadInicio.EsDeLdc("Coordinador\nPersona que pertenece a una entidad del LDC", "")} "
            + $"{ResumenActividadInicio.EsDeLdc("", "Asesor de Betel\nSiervo de Salón de Asambleas expatriado")} "
            + $"{ResumenActividadInicio.EsDeLdc("Coordinador", "Asesor de Betel")} {ResumenActividadInicio.EsDeLdc(null, null)}",
            "True True False False");
        Ver("Inicio: instructores (los cuatro privilegios, que ahora se toman de JW Hub) y solicitudes de cada persona",
            $"{ResumenActividadInicio.EsInstructor("Instructor de idioma")} {ResumenActividadInicio.EsInstructor("Secretario\nInstructor de la EER")} "
            + $"{ResumenActividadInicio.EsInstructor("Coordinador")} | "
            + $"{ResumenActividadInicio.PrivilegiosInstructores.All(p => PrivilegiosJwHub.Permitidos.Contains(p))} | "
            + $"{ResumenActividadInicio.NumeroSolicitudes("A-2, A-19")} {ResumenActividadInicio.NumeroSolicitudes(" A-8 ")} {ResumenActividadInicio.NumeroSolicitudes("")}",
            "True True False | True | 2 1 0");

        string Contar(bool conDesignaciones)
        {
            using var conexion = new SqliteConnection("Data Source=:memory:");
            conexion.Open();
            using (var crear = conexion.CreateCommand())
            {
                crear.CommandText = conDesignaciones
                    ? """
                      CREATE TABLE Personas (Id INTEGER PRIMARY KEY, Privilegios TEXT, Designaciones TEXT, MesHistorico TEXT, FechaEliminacion TEXT);
                      INSERT INTO Personas VALUES (1, 'Persona que pertenece a una entidad del LDC', NULL, NULL, NULL);
                      INSERT INTO Personas VALUES (2, '', 'Voluntario de construcción', NULL, NULL);
                      INSERT INTO Personas VALUES (3, '', 'Voluntario de construcción', '2026-11', NULL);
                      INSERT INTO Personas VALUES (4, '', 'Siervo de construcción', NULL, '2026-01-01');
                      INSERT INTO Personas VALUES (5, 'Coordinador', 'Asesor de Betel', NULL, NULL);
                      """
                    : """
                      CREATE TABLE Personas (Id INTEGER PRIMARY KEY, Privilegios TEXT, MesHistorico TEXT, FechaEliminacion TEXT);
                      INSERT INTO Personas VALUES (1, 'Persona que pertenece a una entidad del LDC', NULL, NULL);
                      INSERT INTO Personas VALUES (5, 'Coordinador', NULL, NULL);
                      """;
                crear.ExecuteNonQuery();
            }
            return ResumenActividadInicio.ContarLdc(conexion).ToString();
        }
        Ver("Inicio: «LDC» cuenta las fichas actuales (sin históricos ni bajas); sin la columna Designaciones, por el privilegio",
            $"{Contar(true)} {Contar(false)}", "2 1");
    }

    // JW Hub: quién puede salir como posible baja y qué hace confirmarla (solo la ficha actual; sus
    // instantáneas de cada visita, como eran).
    private static void BajasDesdeJwHub()
    {
        Ver("Bajas de JW Hub: puede salir quien tiene origen JW Hub o nombre de JW Hub; no quien solo vino de la S-21",
            $"{BajasJwHub.EstuvoEnJwHub("S21+JWHub", "")} {BajasJwHub.EstuvoEnJwHub("DESCONOCIDO", "Inventada, Baja")} "
            + $"{BajasJwHub.EstuvoEnJwHub("S21", "")} {BajasJwHub.EstuvoEnJwHub(null, null)}",
            "True True False False");

        long raiz = Ficha("BJ1", "Baja Inventada Uno", hub: "Inventada, Baja", nombramiento: "Anciano", origen: "DESCONOCIDO");
        Exec($"INSERT INTO Personas (Nombre, CongregacionCodigo, MesHistorico, PersonaRaizId, Nombramiento) VALUES ('Baja Inventada Uno', 'BJ1', '2026-06', {raiz}, 'Anciano')");
        Exec($"INSERT INTO Personas (Nombre, CongregacionCodigo, MesHistorico, PersonaRaizId, Nombramiento) VALUES ('Baja Inventada Uno', 'BJ1', '2026-11', {raiz}, 'Anciano')");

        DatabaseHelper.ConfirmarBajaJwHub((int)raiz);
        string fecha = Campo(raiz, "FechaEliminacion");
        // La segunda vez no cambia nada.
        DatabaseHelper.ConfirmarBajaJwHub((int)raiz);

        Ver("Bajas de JW Hub: la fecha de hoy solo en la ficha actual (ni en sus instantáneas ni en sus datos) y sigue en la visita de junio",
            $"{fecha == DateTime.Today.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} {Campo(raiz, "FechaEliminacion") == fecha} {Campo(raiz, "Nombramiento")} | "
            + $"{Texto($"SELECT count(*) FROM Personas WHERE PersonaRaizId = {raiz} AND trim(COALESCE(FechaEliminacion, '')) <> ''")} | "
            + $"{DatabaseHelper.ObtenerPersonasHistoricasPorMes("BJ1", "2026-06").Count(p => p.Id == raiz || p.PersonaRaizId == raiz)} | "
            + $"{DatabaseHelper.ObtenerPersonas().Any(p => p.Id == raiz && string.IsNullOrWhiteSpace(p.FechaEliminacion))}",
            "True True Anciano | 0 | 1 | False");

        Exec("DELETE FROM Personas WHERE CongregacionCodigo = 'BJ1'");
    }

    // El navegador para jw.org (NavegadorAutomatico): con qué driver va cada uno, que Firefox conserva su
    // perfil de siempre, la elección de cada equipo y la copia del perfil sin cachés ni bloqueos.
    private static void NavegadoresParaJwOrg()
    {
        Ver("Navegador: familia según el programa",
            string.Join(" ", new[] { @"C:\a\firefox.exe", @"C:\a\LibreWolf.exe", @"C:\a\msedge.exe", @"C:\a\chrome.exe", @"C:\a\brave.exe", @"C:\a\vivaldi.exe" }
                .Select(r => NavegadorAutomatico.FamiliaDe(r))),
            "Firefox Firefox Edge Chromium Chromium Chromium");

        var firefox = new NavegadorInstalado("Mozilla Firefox", @"C:\Program Files\Mozilla Firefox\firefox.exe", FamiliaNavegador.Firefox);
        var chrome = new NavegadorInstalado("Google Chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", FamiliaNavegador.Chromium);
        Ver("Navegador: Firefox sigue con su perfil de siempre; los demás, uno propio",
            $"{Path.GetFileName(NavegadorAutomatico.CarpetaPerfil(firefox))} {Path.GetFileName(NavegadorAutomatico.CarpetaPerfil(chrome))}",
            "PerfilFirefoxCorreo PerfilNavegador_chrome");

        // Uno que ya no está instalado no se usa: vuelve a automático.
        NavegadorAutomatico.Elegir(@"C:\no\existe\brave.exe");
        bool sinElegido = NavegadorAutomatico.Elegido == null;
        string clave = NavegadorAutomatico.ClaveConfiguracion;
        NavegadorAutomatico.Elegir(null);
        Ver("Navegador: la elección es de cada equipo y la de uno desinstalado no cuenta",
            $"{clave == "Navegador_" + Environment.MachineName} {sinElegido} {NavegadorAutomatico.Elegido == null}",
            "True True True");

        string original = Path.Combine(Path.GetTempPath(), "sccosmos_prueba_perfil_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(original, "Default", "Cache"));
        Directory.CreateDirectory(Path.Combine(original, "cache2"));
        File.WriteAllText(Path.Combine(original, "Default", "Cookies"), "x");
        File.WriteAllText(Path.Combine(original, "Default", "Cache", "data_0"), "x");
        File.WriteAllText(Path.Combine(original, "parent.lock"), "x");
        File.WriteAllText(Path.Combine(original, "SingletonLock"), "x");
        File.WriteAllText(Path.Combine(original, "prefs.js"), "x");

        string copia = NavegadorAutomatico.ClonarPerfil(original, "_TempPrueba");
        string resultado = $"{File.Exists(Path.Combine(copia, "Default", "Cookies"))} {File.Exists(Path.Combine(copia, "prefs.js"))} | "
            + $"{Directory.Exists(Path.Combine(copia, "Default", "Cache"))} {Directory.Exists(Path.Combine(copia, "cache2"))} "
            + $"{File.Exists(Path.Combine(copia, "parent.lock"))} {File.Exists(Path.Combine(copia, "SingletonLock"))}";
        NavegadorAutomatico.BorrarCopia(copia);
        bool borrada = !Directory.Exists(copia);
        Directory.Delete(original, true);

        Ver("Navegador: la copia del perfil lleva la sesión, no las cachés ni los bloqueos, y se borra",
            resultado + $" | {borrada}", "True True | False False False False | True");
    }

    // Un PC recién instalado tiene todas las tablas antes de sincronizar (lo que llega para una que no
    // existe se descarta y no se vuelve a enviar), con disparadores y sin tocar lo que ya hubiera.
    private static void EsquemaDeUnPcNuevo()
    {
        string disparadores = Texto("SELECT COUNT(*) FROM sqlite_master WHERE type = 'trigger' AND tbl_name IN ('Donaciones', 'RecomendacionesNombramientos')");
        using var conexion = new SqliteConnection(_cadena);
        conexion.Open();
        bool otraVez = EsquemaBase.CompletarEsquema(conexion);
        Exec("CREATE TABLE IF NOT EXISTS PruebaDeEsquema (Id INTEGER); ALTER TABLE Tareas RENAME TO TareasGuardadas; CREATE TABLE Tareas (Id INTEGER PRIMARY KEY AUTOINCREMENT, Titulo TEXT); INSERT INTO Tareas (Titulo) VALUES ('Tarea inventada');");
        bool completada = EsquemaBase.CompletarEsquema(conexion);
        string fila = Texto("SELECT Titulo || ' ' || (SELECT COUNT(*) FROM pragma_table_info('Tareas')) = 'Tarea inventada ' || (SELECT COUNT(*) FROM pragma_table_info('TareasGuardadas')) FROM Tareas");
        Exec("DROP TABLE Tareas; ALTER TABLE TareasGuardadas RENAME TO Tareas; DROP TABLE PruebaDeEsquema;");
        Ver("PC nuevo: todas las tablas antes de sincronizar (Donaciones, recomendaciones…) y, si falta algo, se completa sin perder nada",
            $"{disparadores} {otraVez} {completada} {fila}", "6 False True 1");
    }

    // S-13 con la columna «Tipo» (una hoja de cálculo impresa): dos renglones por territorio, varias
    // asignaciones a lo ancho y las que no caben, en otras páginas. Inventado, de dos hojas de alto por dos de ancho.
    private static void RegistroS13ConTipo()
    {
        string carpeta = Path.Combine(Path.GetTempPath(), "sccosmos_s13_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(carpeta);
        string ruta = Path.Combine(carpeta, "S-13 inventado.pdf");

        using (var escritor = new iText.Kernel.Pdf.PdfWriter(ruta))
        using (var documento = new iText.Kernel.Pdf.PdfDocument(escritor))
        {
            var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
            float[] anchos = { 149, 296, 439 };

            void Hoja(bool conCodigos, params (string Codigo, string Zona, (string Nombre, string Asignado, string Completado, string Tipo)[] Asignaciones)[] territorios)
            {
                var pagina = documento.AddNewPage(iText.Kernel.Geom.PageSize.A4);
                float alto = pagina.GetPageSize().GetHeight();
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(pagina);
                void Texto(float x, float y, string texto, float tamano = 6) => lienzo.BeginText().SetFontAndSize(letra, tamano).MoveText(x, alto - y).ShowText(texto).EndText();
                void Centrado(float x0, float x1, float y, string texto) => Texto((x0 + x1 - letra.GetWidth(texto, 7)) / 2, y, texto, 7);

                float[] columnas = conCodigos ? anchos : new float[] { 28 };

                if (conCodigos)
                {
                    Texto(239, 42, "REGISTRO DE ASIGNACIÓN DE TERRITORIO", 9);
                    Texto(66, 60, "Año de servicio: 2025/6"); Texto(477, 60, "CONGREGACIÓN: INVENTADA");
                    Texto(96, 78, "Última fecha"); Texto(101, 87, "en que se"); Texto(58, 93, "Territorio"); Texto(101, 99, "completo*");
                }

                foreach (float c in columnas)
                {
                    Texto(c + 51, 78, "Asignado a"); Texto(c, 93, "Fecha en que"); Texto(c + 50, 93, "Fecha en que"); Texto(c + 113, 96, "Tipo");
                    Texto(c + 6, 102, "se asignó"); Texto(c + 52, 102, "se completó");
                }

                for (int i = 0; i < territorios.Length; i++)
                {
                    float y = 129 + i * 33;
                    if (conCodigos) { Texto(56, y - 14, territorios[i].Zona, 7); Texto(59, y, territorios[i].Codigo, 7); }

                    for (int a = 0; a < territorios[i].Asignaciones.Length; a++)
                    {
                        var (nombre, asignado, completado, tipo) = territorios[i].Asignaciones[a];
                        Centrado(columnas[a], columnas[a] + 143, y - 13, nombre);
                        // Las fechas y el tipo, algo más arriba o más abajo que el código.
                        Texto(columnas[a] + 4, y + (a == 1 ? 3 : 0), asignado, 7); Texto(columnas[a] + 53, y + (a == 1 ? 3 : 0), completado, 7); Texto(columnas[a] + 106, y - 1, tipo, 7);
                    }
                }

                if (conCodigos) { Texto(58, 738, "* Cuando comience una nueva página, anote en esta columna la última fecha en que los territorios se completaron"); Texto(58, 756, "S-13-1 1/22"); }
            }

            Hoja(true, ("INV01", "CANTAVIEJA", new[] { ("CAMPAÑA", "9/3/2026", "4/4/2026", "Mañana"), ("Ana de Prueba", "28/4/2026", "8/5/2926", "Finde"), ("Lope Ejemplo Sol", "14/11/2026", "", "") }),
                       ("INV02", "CANTAVIEJA", new[] { ("Ana de Prueba", "13/12/2025", "17/4/2026", "Tarde") }));
            Hoja(true, ("MOR01", "MORA DE RUBIELOS", Array.Empty<(string, string, string, string)>()));
            Hoja(false, ("", "", new[] { ("Eva Inventada", "1/12/2026", "", "General") }), ("", "", Array.Empty<(string, string, string, string)>()));
            Hoja(false);
        }

        string Todos(IEnumerable<TerritorioS13> lista) => string.Join(" / ", lista.Select(t => $"{t.Nombre}|{t.AsignadoA}|{t.FechaAsignado}|{t.FechaCompletado}"));
        const string esperado = "INV01 Cantavieja|CAMPAÑA|09/03/2026|04/04/2026 / INV01 Cantavieja|Ana de Prueba|28/04/2026|08/05/2026 / INV01 Cantavieja|Lope Ejemplo Sol|14/11/2026| / INV01 Cantavieja|Eva Inventada|01/12/2026|"
            + " / INV02 Cantavieja|Ana de Prueba|13/12/2025|17/04/2026 / MOR01 Mora de Rubielos|||";
        Ver("S-13 con «Tipo»: cada territorio con todas sus asignaciones (también las de las páginas que siguen a lo ancho), sin el tipo pegado al nombre",
            Todos(ConvertidorS13.ConvertirArchivo(ruta)), esperado);
        Ver("S-13 con «Tipo»: igual por la carpeta", Todos(ConvertidorS13.ConvertirCarpeta(carpeta).Territorios), esperado);
        try { Directory.Delete(carpeta, true); } catch (IOException) { }
    }

    // «Sin asignar» en un registro de territorio: se queda, aunque haya alguien con un nombre parecido.
    private static void TerritorioSinAsignar()
    {
        Ver("Territorios: qué es una campaña (y quien se apellida así, no)",
            string.Join(" ", new[] { "CAMPAÑA", "campaña de la Conmemoración", "Campaña 2", "Campaña, José", "Ana Campaña", "Campaña Ruiz, Ana", "", null }.Select(VinculoTerritorio.EsCampana)),
            "True True True False False False False False");

        Exec("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('T1', 'Territorios Inventados')");
        long ana = Ficha("T1", "Prueba Sol, Ana");
        Ficha("T1", "Campana Luna, Eva");
        void Importar() => DatabaseHelper.GuardarTerritoriosImportados("T1", new List<TerritorioJSON>
        {
            new() { Nombre = "1 Centro", AsignadoA = "CAMPAÑA", FechaAsignado = "09/10/2026", FechaCompletado = "04/11/2026" },
            new() { Nombre = "1 Centro", AsignadoA = "Ana Prueba Sol", FechaAsignado = "05/11/2026" },
            new() { Nombre = "2 Centro", AsignadoA = "Ana Prueba Sol", FechaAsignado = "06/11/2026" }
        }, "2026-12");
        string Vinculos() => Texto("SELECT group_concat(CASE COALESCE(NombreVinculado, '') WHEN '' THEN '(nada)' ELSE NombreVinculado END, ' | ') FROM (SELECT NombreVinculado FROM TerritoriosVisitaV3 WHERE CongregacionCodigo = 'T1' ORDER BY Id)");
        Importar();
        Ver("Territorios: al importar, una campaña queda sin asignar", Vinculos(), "-- Sin Asignar -- | (nada) | (nada)");

        List<VisitasPage.FilaTablaTerritorio> Abrir()
        {
            VisitasPage.CodigoPendiente = "T1"; VisitasPage.NombrePendiente = "Territorios Inventados"; VisitasPage.MesPendiente = "2026-12";
            var pagina = new VisitasPage();
            const BindingFlags privado = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(VisitasPage).GetField("_congreCodigo", privado)!.SetValue(pagina, "T1");
            foreach (string campo in new[] { "_mesTerritorios", "_mesMinisterio" }) typeof(VisitasPage).GetField(campo, privado)!.SetValue(pagina, new DateTime(2026, 12, 1));
            ((TabControl)pagina.FindName("TabsVisita")).SelectedItem = pagina.FindName("TabTerritorios");
            typeof(VisitasPage).GetMethod("ActualizarUI_MesTerritorios", privado)!.Invoke(pagina, null);
            return (List<VisitasPage.FilaTablaTerritorio>)typeof(VisitasPage).GetField("_territoriosGlobal", privado)!.GetValue(pagina)!;
        }
        string Personas(List<VisitasPage.FilaTablaTerritorio> filas) => string.Join(" | ", filas.SelectMany(f => f.RegistrosAnioServicio)
            .Select(c => c.ListaPersonasS21.FirstOrDefault(p => p.NombreS21 == c.NombreS21)?.TextoMostrar ?? "(nada)"));

        var filas = Abrir();
        Ver("Territorios: la persona que más se parece se propone sola; la campaña, sin asignar", Personas(filas), "Sin asignar | Prueba Sol, Ana — 100% | Prueba Sol, Ana — 100%");
        Ver("Territorios: debajo del selector, el nombre del registro", filas[0].RegistrosAnioServicio[1].TextoNombreS13, "Ana Prueba Sol");

        DatabaseHelper.ActualizarVinculacionTerritorio(filas[0].RegistrosAnioServicio[1].RegistroId, VinculoTerritorio.SinAsignar);
        Ver("Territorios: «Sin asignar» se queda al volver a abrir (solo en ese registro)", Personas(Abrir()), "Sin asignar | Sin asignar | Prueba Sol, Ana — 100%");
        Importar();
        Ver("Territorios: y al volver a importar el mismo S-13", Personas(Abrir()), "Sin asignar | Sin asignar | Prueba Sol, Ana — 100%");
        Ver("Territorios: el de la RSC, el que sigue siendo suyo", DatabaseHelper.ObtenerTerritoriosPorPersona("T1").GetValueOrDefault((int)ana, "-"), "2 Centro");
    }

    // Datos de contacto en la ficha «Información de Persona detallada» de NWS: una página por persona, sin tabla. Inventado.
    private static void ContactosDeFichaNws()
    {
        string ruta = Path.Combine(Path.GetTempPath(), "sccosmos_nws_" + Guid.NewGuid().ToString("N") + ".pdf");

        using (var escritor = new iText.Kernel.Pdf.PdfWriter(ruta))
        using (var documento = new iText.Kernel.Pdf.PdfDocument(escritor))
        {
            var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA, "Cp1252");

            // Cada texto, en su sitio: los de la ficha y los de esa persona.
            void Ficha(params (float X, float Y, string Texto)[] datos)
            {
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(documento.AddNewPage(iText.Kernel.Geom.PageSize.A4));
                void Texto(float x, float y, string texto, float tamano = 8) => lienzo.BeginText().SetFontAndSize(letra, tamano).MoveText(x, y).ShowText(texto).EndText();
                void Rotulo(float hasta, float y, string texto) => Texto(hasta - letra.GetWidth(texto, 8), y, texto);

                Texto(17, 816, "Información de Persona detallada", 12); Texto(519, 816, "Inventada", 12); Texto(21, 788, "Información", 10);
                Rotulo(105, 768, "Nombre"); Rotulo(391, 768, "Familia"); Rotulo(105, 748, "Dirección"); Rotulo(391, 748, "Teléfono");
                Rotulo(105, 718, "Correo"); Rotulo(105, 705, "electrónico"); Rotulo(391, 718, "Fecha de nacimiento"); Texto(395, 718, "1.2.1980");
                Rotulo(105, 688, "Género"); Texto(109, 688, "Mujer"); Rotulo(391, 688, "Otro"); Rotulo(105, 669, "Notas"); Texto(109, 669, "Tiene firmado el S290");
                Texto(21, 637, "Miembros de la familia que son testigos", 10); Texto(27, 620, "Ajeno, Familiar"); Texto(27, 606, "(cel) 699000000");
                Texto(21, 590, "Contactos de emergencia", 10); Texto(21, 506, "Datos Espirituales", 10);
                Rotulo(127, 486, "Grupo"); Texto(130, 486, "GRUPO 1 (Centro)"); Rotulo(400, 486, "Activo"); Texto(403, 486, "Activo - Regular");
                Texto(436, 11, "Impreso por NWS Desktop 14.12.2026", 6);

                foreach (var (x, y, texto) in datos)
                {
                    Texto(x, y, texto);
                }
            }

            Ficha((109, 768, "ANA PRUEBA"), (395, 768, "PRUEBA (Juan) (Cabeza de"), (395, 756, "Familia)"), (109, 748, "Calle Mayor 3, 2ºA"), (109, 734, "Cantavieja"), (395, 748, "Inicio: 978000111"), (395, 734, "Móvil: 600 000 111"),
                (109, 718, "ana.prueba@example.com"), (25, 570, "*Juan Prueba Sol (marido)"), (25, 556, "(cel) 600000222"), (212, 570, "*Eva Ejemplo"), (212, 556, "(casa) +34 978 000 333"), (212, 543, "eva@example.com"),
                (25, 528, "Última comprobación o actualización"), (25, 516, "3.4.2026"));
            Ficha((109, 768, "LOPE EJEMPLO"), (395, 768, "EJEMPLO (Lope)"), (109, 748, "Avenida de la Constitución"), (109, 734, "12"), (395, 748, "Móvil: 600000444"));
            Ficha((109, 768, "EVA INVENTADA"), (395, 768, "INVENTADA (Eva)"), (109, 748, "Plaza del Sol 5"), (109, 734, "44140 Mora de Rubielos"), (25, 570, "* Rosa Inventada"), (25, 558, "de la Sierra"), (25, 545, "(cel) 600000555"));
            Ficha((109, 768, "PEDRO SINDATOS"), (395, 768, "SINDATOS (Pedro)"));
        }

        var tablas = ConvertidorContactos.Leer(ruta);
        Ver("Contactos (ficha de NWS): una fila por persona, cada dato en su sitio",
            string.Join(" / ", ConvertidorContactos.SinRepetir(tablas.Select(t => ConvertidorContactos.Analizar(t)).SelectMany(ConvertidorContactos.Contactos))
                .Select(c => $"{c.Nombre}|{c.Telefono}|{c.Email}|{c.Direccion}|{c.ContactoEmergencia}|{c.TelefonoEmergencia}")),
            "ANA PRUEBA|600 000 111 / 978000111|ana.prueba@example.com|Calle Mayor 3, 2ºA, Cantavieja|Juan Prueba Sol (marido) · Eva Ejemplo|600000222 / +34 978 000 333"
            + " / LOPE EJEMPLO|600000444||Avenida de la Constitución 12||"
            + " / EVA INVENTADA|||Plaza del Sol 5, 44140 Mora de Rubielos|Rosa Inventada de la Sierra|600000555");
        Ver("Contactos (ficha de NWS): todas las personas, aunque alguna no tenga datos", $"{tablas.Count} tabla, {tablas[0].Filas.Count - 1} personas", "1 tabla, 4 personas");
        File.Delete(ruta);
    }

    // El aviso del final de las descargas.
    private static void ResumenDeDescargas() =>
        Ver("Descargas: al terminar, lo nuevo por idioma y lo que no se ha podido",
            DescargadorStreamJW.TextoResumen(new Dictionary<string, int> { ["es"] = 3, ["val"] = 5 }, new[] { "JW Stream no se ha abierto." })
            + " / " + DescargadorStreamJW.TextoResumen(new Dictionary<string, int>(), Array.Empty<string>()),
            "8 archivos nuevos: 5 en «val», 3 en «es».\n\n⚠ JW Stream no se ha abierto. / No había archivos nuevos.");

    // El Archivo del circuito, en la base: secciones, carpetas, archivos y el S-303 de cada visita.
    private static void ArchivoDelCircuito()
    {
        using var c = new SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=False");
        c.Open();
        byte[] Datos(string texto) => System.Text.Encoding.UTF8.GetBytes(texto);
        string Arbol(string seccion, string desde = null) { var a = ArchivoCircuitoDatos.Leer(c); string Rama(string id, int nivel) => string.Concat(a.Carpetas.Where(x => x.SeccionId == seccion && x.ParentId == id).OrderBy(x => x.Orden).ThenBy(x => x.Nombre)
            .Select(x => $"[{x.Nombre}{(x.Fija ? "" : "*")}: {string.Join(", ", a.Archivos.Where(z => z.CarpetaId == x.Id).Select(z => z.NombreOriginal))}{Rama(x.Id, nivel + 1)}]")); return Rama(desde, 0); }

        Exec("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('A1', 'Archivo Inventado')");
        foreach (var (fecha, actividad, tipo) in new[] { ("2025-09-09", "Visita", "Visita SC"), ("2026-03-03", "Visita", "Visita de SCS"), ("2026-08-01", "Visita", ""), ("2026-10-27", "", "Visita SC") })
            Exec($"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo) VALUES ('{fecha} 00:00:00', '{actividad}', 'Archivo Inventado', '{tipo}')");
        Exec("INSERT INTO Documentos (Categoria, NombreArchivo) VALUES ('S-303', 'S-303_A1_2026-08.pdf')");

        Ver("Archivo: las secciones de siempre, sin guardar nada", $"{ArchivoCircuitoDatos.Leer(c).Secciones.Count} · {ArchivoCircuitoDatos.Leer(c).Secciones[0].NombreLimpio} · {Texto("SELECT count(*) FROM Configuracion WHERE Clave LIKE 'Archivo\\_%' ESCAPE '\\'")}", "15 · S-303 Y S-2 · 0");
        Ver("Archivo: en «S-303 y S-2», cada visita del calendario (lo que no es de un martes, no) y «Entre visitas»", Arbol("s1", "cA1"),
            "[Entre visitas: ][Visita 1 · septiembre de 2025: ][Visita 2 · marzo de 2026 (SCS): ][Visita 3 · octubre de 2026: ]");

        ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("A1", "2026-10"), "S-303 - Inventado.pdf", Datos("informe"));
        ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("A1", "2026-10"), "Carta de nombramientos.pdf", Datos("carta"));
        ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaEntreVisitas("A1"), "Carta de baja.pdf", Datos("baja"));
        ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("A1", "2025-01"), "Carta antigua.pdf", Datos("antigua"));
        Ver("Archivo: cada uno en su visita, también si la visita ya no está en el calendario", Arbol("s1", "cA1"),
            "[Entre visitas: Carta de baja.pdf][Visita 1 · septiembre de 2025: ][Visita 2 · marzo de 2026 (SCS): ][Visita 3 · octubre de 2026: S-303 - Archivo Inventado.pdf, Carta de nombramientos.pdf][enero de 2025 (sin visita en el calendario): Carta antigua.pdf]");

        ArchivoDocumento s303 = DatabaseHelper.ObtenerS303("A1", "2026-10");
        Ver("Archivo: el S-303 subido ahí es el de Visitas › S-303", $"{s303?.NombreArchivo} · {File.ReadAllText(s303!.RutaLocal)} · {DatabaseHelper.ObtenerS303("A1", "2026-08")?.NombreArchivo ?? "el vacío no cuenta"}", "S-303_A1_2026-10.pdf · informe · el vacío no cuenta");

        VisitasPage.CodigoPendiente = "A1"; VisitasPage.NombrePendiente = "Archivo Inventado"; VisitasPage.MesPendiente = "2026-10";
        var visita = new VisitasPage();
        typeof(VisitasPage).GetField("_congreCodigo", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(visita, "A1");
        typeof(VisitasPage).GetField("_mesS303", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(visita, new DateTime(2026, 10, 1));
        typeof(VisitasPage).GetMethod("CargarS303yS2", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(visita, null);
        var enVisita = ((ItemsControl)visita.FindName("ListaS303")).Items.Cast<VisitasPage.DocumentoS303UI>().Single();
        Ver("Visitas › S-303: sale el de esa visita, para abrirlo y editarlo", $"{enVisita.DocumentoOriginal.Id == s303.Id} · {enVisita.EsPlantilla} · {enVisita.TextoBoton}", "True · False · ✏️ Abrir / Editar");

        // Editado en otro programa: se guarda cada vez, no solo la primera.
        DocumentosAbiertos.Vigilar(s303.Id, s303.RutaLocal);
        string EnBase() => System.Text.Encoding.UTF8.GetString(ArchivoCircuitoDatos.LeerArchivo(c, s303.Id));
        File.WriteAllText(s303.RutaLocal, "informe a medias"); DocumentosAbiertos.GuardarCambios(); string aMedias = EnBase(); DocumentosAbiertos.GuardarCambios(); string primero = EnBase();
        File.WriteAllText(s303.RutaLocal, "informe terminado"); bool sinGuardar = DocumentosAbiertos.TieneCambios(s303.Id); DatabaseHelper.ObtenerS303("A1", "2026-10"); string copia = File.ReadAllText(s303.RutaLocal);
        int guardados = DocumentosAbiertos.GuardarCambios(ya: true);
        Ver("S-303 abierto: espera a que se termine de escribir, no se pisa lo que aún no está guardado y se guarda cada vez", $"{aMedias} / {primero} / {sinGuardar} / {copia} / {guardados} / {EnBase()} / {DocumentosAbiertos.GuardarCambios(ya: true)}",
            "informe / informe a medias / True / informe terminado / 1 / informe terminado / 0");
        Exec($"UPDATE Documentos SET ContenidoArchivo = CAST('informe de otro PC' AS BLOB) WHERE Id = {s303.Id}");
        Ver("S-303 abierto: lo que llega de otro dispositivo, sí se ve", File.ReadAllText(DatabaseHelper.ObtenerS303("A1", "2026-10").RutaLocal), "informe de otro PC");
        ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("A1", "2026-10"), "El S-303 bueno.pdf", Datos("sustituto"));
        Ver("Archivo: otro S-303 de la misma visita sustituye al que había", $"{EnBase()} · {Texto("SELECT count(*) FROM Documentos WHERE NombreArchivo = 'S-303_A1_2026-10.pdf'")}", "sustituto · 1");

        string seccion = ArchivoCircuitoDatos.CrearSeccion(c, "MÍA"), carpeta = ArchivoCircuitoDatos.CrearCarpeta(c, seccion, null, "Uno"), dentro = ArchivoCircuitoDatos.CrearCarpeta(c, seccion, carpeta, "Dos");
        int suyo = ArchivoCircuitoDatos.GuardarArchivo(c, dentro, "a.txt", Datos("a")); ArchivoCircuitoDatos.GuardarArchivo(c, seccion, "suelto.txt", Datos("b"));
        ArchivoCircuitoDatos.RenombrarArchivo(c, suyo, "b.txt"); ArchivoCircuitoDatos.RenombrarCarpeta(c, ArchivoCircuitoDatos.Leer(c).Carpetas.Single(x => x.Id == carpeta), "Primera");
        Ver("Archivo: secciones y carpetas propias", $"{ArchivoCircuitoDatos.Leer(c).Secciones[^1].NombreLimpio} {Arbol(seccion)} {ArchivoCircuitoDatos.Leer(c).Archivos.Single(x => x.SeccionId == seccion && x.CarpetaId == null).NombreOriginal}", "MÍA [Primera*: [Dos*: b.txt]] suelto.txt");
        ArchivoCircuitoDatos.EliminarCarpeta(c, ArchivoCircuitoDatos.Leer(c).Carpetas.Single(x => x.Id == carpeta));
        string sinCarpeta = Arbol(seccion) + Texto($"SELECT count(*) FROM Documentos WHERE Id = {suyo}"); ArchivoCircuitoDatos.EliminarSeccion(c, ArchivoCircuitoDatos.Leer(c).Secciones[^1]);
        ArchivoCircuitoDatos.EliminarSeccion(c, ArchivoCircuitoDatos.Leer(c).Secciones.Single(s => s.IdEspecial == 15)); string s303fija; try { ArchivoCircuitoDatos.EliminarSeccion(c, ArchivoCircuitoDatos.Leer(c).Secciones[0]); s303fija = "se borró"; } catch (InvalidOperationException) { s303fija = "no se puede"; }
        Ver("Archivo: al borrar, con todo lo suyo; la de los S-303, no", $"{sinCarpeta} · {ArchivoCircuitoDatos.Leer(c).Secciones.Count} · {s303fija} · {Texto("SELECT count(*) FROM Documentos WHERE NombreArchivo = 'suelto.txt'")}", "0 · 14 · no se puede · 0");
        string grande; try { ArchivoCircuitoDatos.GuardarArchivo(c, "s3", "enorme.pdf", new byte[ArchivoCircuitoDatos.MaxBytes + 1]); grande = "se guardó"; } catch (InvalidOperationException e) { grande = e.Message; }
        Ver("Archivo: uno demasiado grande, que no podría sincronizarse, no se guarda y se dice", grande, "«enorme.pdf» ocupa 20 MB y el máximo por archivo es 20 MB.");

        var problema = new FilaProblema("p1", "Archivo Inventado", "uno"); ArchivoCircuitoDatos.GuardarProblema(c, problema); ArchivoCircuitoDatos.GuardarProblema(c, new FilaProblema("p2", "", "dos")); ArchivoCircuitoDatos.GuardarProblema(c, problema with { Descripcion = "uno, cambiado" });
        ArchivoCircuitoDatos.GuardarPotencial(c, new FilaPotencial("h1", 7, "bueno")); string potencial = string.Join(",", ArchivoCircuitoDatos.LeerPotencial(c)); ArchivoCircuitoDatos.EliminarPotencial(c, "h1");
        Ver("Archivo: problemas pendientes y hermanos con potencial, en la base y en su orden", $"{string.Join(" / ", ArchivoCircuitoDatos.LeerProblemas(c).Select(p => p.Descripcion))} · {potencial} · {ArchivoCircuitoDatos.LeerPotencial(c).Count}", "uno, cambiado / dos · FilaPotencial { Id = h1, PersonaId = 7, Descripcion = bueno } · 0");

        // Lo de antes: listas JSON y archivos sueltos en una carpeta.
        string vieja = Path.Combine(Path.GetTempPath(), "sccosmos_arch_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(vieja, "ArchivosGuardados"));
        File.WriteAllText(Path.Combine(vieja, "Archivo_SeccionesVFS.json"), """[{"Id":"A","NombreLimpio":"S-303 Y S-2","IdEspecial":1},{"Id":"B","NombreLimpio":"JUDICIALES","IdEspecial":3},{"Id":"C","NombreLimpio":"OTRA","IdEspecial":0}]""");
        File.WriteAllText(Path.Combine(vieja, "Archivo_CarpetasVFS.json"), """[{"Id":"1","SeccionId":"A","ParentId":null,"Nombre":"Archivo Inventado"},{"Id":"2","SeccionId":"A","ParentId":"1","Nombre":"Visita 1"},{"Id":"3","SeccionId":"A","ParentId":"1","Nombre":"Visita 6"},{"Id":"4","SeccionId":"C","ParentId":null,"Nombre":"Propia"}]""");
        File.WriteAllText(Path.Combine(vieja, "Archivo_FicherosVFS.json"), """[{"Id":"x","SeccionId":"A","CarpetaId":"2","NombreOriginal":"Carta vieja.pdf","NombreFisico":"x.pdf"},{"Id":"y","SeccionId":"C","CarpetaId":"4","NombreOriginal":"propio.txt","NombreFisico":"y.txt"},{"Id":"z","SeccionId":"B","CarpetaId":null,"NombreOriginal":"perdido.txt","NombreFisico":"z.txt"}]""");
        File.WriteAllText(Path.Combine(vieja, "Archivo_ProblemasPendientes.json"), """[{"Id":"p9","Congregacion":"X","Descripcion":"viejo"}]""");
        File.WriteAllText(Path.Combine(vieja, "ArchivosGuardados", "x.pdf"), "x"); File.WriteAllText(Path.Combine(vieja, "ArchivosGuardados", "y.txt"), "y");
        var pasado = ArchivoCircuitoPage.PasarCarpetaAntigua(vieja); string listas = string.Join(",", Directory.GetFiles(vieja).Select(Path.GetExtension).Distinct());
        foreach (string ruta in Directory.GetFiles(vieja)) File.Move(ruta, ruta.Replace(".pasado", "")); var otraVez = ArchivoCircuitoPage.PasarCarpetaAntigua(vieja);
        Ver("Archivo: lo que había en la carpeta de antes pasa a la base una sola vez, aunque se repita", $"{pasado} {listas} {otraVez} · {Arbol("s1", "cA1").Split("][")[1]} · {Arbol("s-C")} · {ArchivoCircuitoDatos.Leer(c).Secciones.Single(s => s.IdEspecial == 3).NombreLimpio} · {ArchivoCircuitoDatos.LeerProblemas(c).Count}",
            "(2, 1) .pasado (0, 1) · Visita 1 · septiembre de 2025: Carta vieja.pdf · [Propia*: propio.txt] · JUDICIALES · 3");
        Directory.Delete(vieja, true);

        // Muchos archivos seguidos: en varios lotes, sin pasar de lo que admite un mensaje, y sin dejarse ninguno.
        var almacen = new SincroAlmacen(DatabaseHelper.RutaBaseDatos, "pruebas"); almacen.Asegurar(); long desde = almacen.ObtenerUltimoSeq(); var azar = new Random(1);
        for (int i = 0; i < 9; i++) { var b = new byte[3 * 1024 * 1024]; azar.NextBytes(b); ArchivoCircuitoDatos.GuardarArchivo(c, "s5", $"grande{i}.bin", b); }
        var lotes = new List<int>(); int mayor = 0; for (var l = almacen.ObtenerPendientes(desde); l.Count > 0; l = almacen.ObtenerPendientes(l[^1].Seq)) { lotes.Add(l.Count); mayor = Math.Max(mayor, SincroMensajes.Lote(l).Length); }
        Ver("Sincronización: 27 MB en archivos salen en varios lotes pequeños", $"{lotes.Sum()} en {lotes.Count}; el mayor, menos de 12 MB: {mayor < 12 * 1024 * 1024}", "9 en 5; el mayor, menos de 12 MB: True");
        Exec("DELETE FROM Documentos WHERE NombreArchivo LIKE 'grande%'");
    }

    // ---- Cada visita con lo suyo (VisitasGuardadas, EnviosS303, TerritoriosImportados…) ----

    private const BindingFlags Privado = BindingFlags.NonPublic | BindingFlags.Instance;

    // El martes de esta semana, más esas semanas: las visitas pasadas y la de ahora, sin depender del día en que se prueba.
    private static DateTime Martes(int semanas) => DesplazarSemanas.MartesDe(DateTime.Today).AddDays(7 * semanas);

    private static string MesDe(DateTime martes) => martes.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    private static void ConBase(Action<SqliteConnection> hacer) { using var c = new SqliteConnection(_cadena); c.Open(); hacer(c); }

    private static void Congregacion(string codigo, string nombre, params DateTime[] martes)
    {
        Exec($"INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('{codigo}', '{nombre}')");
        foreach (DateTime dia in martes) Exec($"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo) VALUES ('{dia:yyyy-MM-dd} 00:00:00', 'Visita', '{nombre}', 'Visita SC')");
    }

    private static List<VisitaGuardada> VisitasDe(string nombre) => DatabaseHelper.ObtenerVisitasGuardadas().GetValueOrDefault(nombre) ?? new();

    // La página Visitas, abierta en una visita (como Page_Loaded, sin mostrarla).
    private static VisitasPage PaginaVisita(string codigo, string nombre, string mes)
    {
        VisitasPage.CodigoPendiente = codigo; VisitasPage.NombrePendiente = nombre; VisitasPage.MesPendiente = mes;
        var pagina = new VisitasPage();
        typeof(VisitasPage).GetField("_congreCodigo", Privado)!.SetValue(pagina, codigo);
        typeof(VisitasPage).GetField("_congreNombre", Privado)!.SetValue(pagina, nombre);
        Llamar(pagina, "CargarVisita");
        return pagina;
    }

    private static object Llamar(object objeto, string metodo, params object[] argumentos) => objeto.GetType().GetMethod(metodo, Privado)!.Invoke(objeto, argumentos);

    private static T Control<T>(VisitasPage pagina, string nombre) where T : class => (T)pagina.FindName(nombre);

    private static string Pestanas(VisitasPage pagina) => string.Join(" ", Control<TabControl>(pagina, "TabsVisita").Items.Cast<TabItem>()
        .Select(p => ReferenceEquals(p, Control<TabControl>(pagina, "TabsVisita").SelectedItem) ? $"[{p.Header}]" : p.IsEnabled ? $"{p.Header}" : $"({p.Header})"));

    private static string BotonesEnPagina(VisitasPage pagina) => string.Join(" ", Control<ItemsControl>(pagina, "BotonesVisitas").Items.Cast<BotonVisita>().Select(b => b.Elegida ? $"[{b.Texto}]" : b.ConDatos ? b.Texto : $"({b.Texto})"));

    private static void PulsarVisita(VisitasPage pagina, int i) => Llamar(pagina, "BtnVisita_Click", new Button { DataContext = Control<ItemsControl>(pagina, "BotonesVisitas").Items[i] }, new RoutedEventArgs());

    // Los botones de las visitas y los enlaces de Calendario y Circuito.
    private static void BotonesDeVisitas()
    {
        var hoy = new DateTime(2026, 12, 16);
        VisitaGuardada Visita(int numero, DateTime martes, bool conDatos = true, bool sustituto = false) => new("X", numero, new VisitaCalendario(numero, MesDe(martes), martes, sustituto, false), PartesVisita.Nada, conDatos);
        var visitas = new List<VisitaGuardada> { Visita(1, new(2025, 10, 21)), Visita(2, new(2026, 5, 19), false, true), Visita(3, new(2026, 12, 15)), Visita(4, new(2027, 6, 8), false) };
        string Ver1(string mes, DateTime dia) => string.Join(" ", VisitasGuardadas.Botones(visitas, mes, dia).Select(b => b.Elegida ? $"[{b.Texto}]" : b.ConDatos ? b.Texto : $"({b.Texto})"));
        Ver("Visitas: un botón por cada visita hecha, con la que se está viendo resaltada y en gris la que no tiene nada", Ver1("2026-12", hoy), "Visita 1 (Visita 2) [Visita 3]");
        Ver("Visitas: las que vienen, solo si ya tienen algo", Ver1("2025-10", new DateTime(2026, 5, 18)), "[Visita 1] Visita 3");
        Ver("Visitas: las fechas, al pasar el ratón", string.Join(" / ", VisitasGuardadas.Botones(visitas, "2026-12", hoy).Skip(1).Select(b => b.Detalle)), "Del 19 de mayo al 24 de mayo de 2026 · la hizo el sustituto (SCS) · no hay nada guardado de esta visita / Del 15 de diciembre al 20 de diciembre de 2026");
        Ver("Circuito: entra en la última hecha con algo; si no, en la primera que venga con algo; sin ninguna, no hay enlace",
            string.Join(" ", new[] { VisitasGuardadas.Ultima(visitas, hoy), VisitasGuardadas.Ultima(visitas, new DateTime(2026, 6, 1)), VisitasGuardadas.Ultima(visitas, new DateTime(2025, 1, 1)), VisitasGuardadas.Ultima(visitas.Where(v => !v.ConDatos), hoy) }.Select(v => v?.Mes ?? "ninguna")), "2026-12 2025-10 2025-10 ninguna");
        Ver("Calendario: la congregación es un enlace solo en las visitas con algo guardado",
            string.Join(" ", new SemanaCalendario[] { new() { Actividad = "Visita", Congregacion = "X", ConDatos = true }, new() { Actividad = "Visita", Congregacion = "X" }, new() { Actividad = "Visita", Congregacion = "", ConDatos = true }, new() { Actividad = "Asamblea de circuito", SeccionAsamblea = "A" }, new() { Actividad = "Vacaciones" } }.Select(s => $"{s.EsEnlaceVisita}/{s.VisibilidadTextoCongregacion}")),
            "True/Collapsed False/Visible False/Visible False/Visible False/Visible");
        Ver("Visitas: es pasada una semana después de su domingo", string.Join(" ", new[] { "2026-12-20", "2026-12-27", "2026-12-28" }.Select(d => visitas[2].Pasada(DateTime.Parse(d, CultureInfo.InvariantCulture)))), "False False True");

        // De una visita a otra en la página: cambian los datos, se guarda lo anotado y se sigue en la misma pestaña.
        Congregacion("V1", "Visitas Inventadas", Martes(-60), Martes(-30));
        foreach (int semana in new[] { -60, -30 }) ConBase(c => ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("V1", MesDe(Martes(semana))), semana == -60 ? "S-303.pdf" : "Carta.pdf", new byte[] { 1 }));
        var pagina = PaginaVisita("V1", "Visitas Inventadas", MesDe(Martes(-30)));
        var pestanas = Control<TabControl>(pagina, "TabsVisita"); var anotaciones = Control<TextBox>(pagina, "TxtAnotaciones"); pestanas.SelectedItem = pagina.FindName("TabAnotaciones");
        string Estado() => $"{BotonesEnPagina(pagina)} · S-303 {(Control<ItemsControl>(pagina, "ListaS303").Items.Cast<VisitasPage.DocumentoS303UI>().FirstOrDefault()?.EsPlantilla == false ? "sí" : "no")} · «{anotaciones.Text}»";
        anotaciones.Text = "de marzo"; string segunda = Estado(); PulsarVisita(pagina, 0); string primera = Estado(); PulsarVisita(pagina, 1);
        Ver("Visitas: al pulsar otra visita cambia todo a ella, y lo anotado se queda en la suya", $"{segunda} → {primera} → {Estado()}",
            "Visita 1 [Visita 2] · S-303 no · «de marzo» → [Visita 1] Visita 2 · S-303 sí · «» → Visita 1 [Visita 2] · S-303 no · «de marzo»");
        Ver("Visitas: sin salir de la pestaña en la que se estaba", ReferenceEquals(pestanas.SelectedItem, pagina.FindName("TabAnotaciones")).ToString(), "True");

        // Con la página abierta sin tocar nada, no se pisa lo que se anota mientras tanto en otro dispositivo.
        string EnLaBase() => Texto($"SELECT Texto FROM AnotacionesSemana a JOIN Semanas s ON s.Id = a.Semana WHERE s.Congregacion = 'Visitas Inventadas' AND s.FechaMartes LIKE '{MesDe(Martes(-30))}%'");
        Exec("UPDATE AnotacionesSemana SET Texto = 'desde el móvil' WHERE Texto = 'de marzo'"); Llamar(pagina, "GuardarAnotaciones"); string ajeno = EnLaBase(); anotaciones.Text = "cambiado aquí"; Llamar(pagina, "GuardarAnotaciones");
        Ver("Visitas: las anotaciones solo se guardan si se han cambiado aquí", $"{ajeno} / {EnLaBase()}", "desde el móvil / cambiado aquí");
    }

    // Qué hay guardado de cada visita: con qué se puede entrar y qué pestañas se ven.
    private static void CadaVisitaConLoSuyo()
    {
        // La 6.ª, la semana pasada (la de esta, un lunes, aún no ha llegado y no tendría botón).
        DateTime[] martes = { Martes(-70), Martes(-56), Martes(-40), Martes(-26), Martes(-10), Martes(-1), Martes(26), Martes(52) };
        Congregacion("G9", "Guardadas Inventadas", martes);
        string M(int i) => MesDe(martes[i]);
        string Resumen() => string.Join(" | ", VisitasDe("Guardadas Inventadas").Select(v => $"{(v.ConDatos ? "" : "gris ")}{(v.Partes == PartesVisita.Nada ? "nada" : v.Partes.ToString())}"));
        Ver("Cada visita: sin nada guardado, todas en gris", VisitasDe("Guardadas Inventadas").Count(v => v.ConDatos), 0);

        // 2.ª: solo el S-303. 3.ª: una anotación. 4.ª: importada (personas y territorios). 5.ª: solo el programa. 7.ª: los ancianos están rellenando.
        ConBase(c => ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("G9", M(1)), "S-303.pdf", new byte[] { 1 }));
        string tercera = Texto($"SELECT Id FROM Semanas WHERE Congregacion = 'Guardadas Inventadas' AND FechaMartes LIKE '{M(2)}%'");
        ConBase(c => AnotacionesSemana.Guardar(c, long.Parse(tercera), AnotacionesSemana.PerfilSC, "inventado"));
        Ficha("G9", "Prueba Uno, Ana"); Guardar("G9", M(3), Tarjeta("Prueba Uno, Ana"));
        DatabaseHelper.GuardarTerritoriosImportados("G9", new List<TerritorioJSON> { new() { Nombre = "1", AsignadoA = "Ana" } }, M(3));
        Exec($"INSERT INTO ProgramaVisitaV2 (CongreCodigo, MesReferencia, DiaSemana, Turno, Responsable) VALUES ('G9', '{M(4)}', 'Martes', 'General', 'SC')");
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveRecibido("G9", M(6)), "{\"datos\":1}");
        Exec($"INSERT INTO ContabilidadMes (CongreCodigo, MesReferencia, Gastos) VALUES ('G9', '{MesDe(martes[3].AddMonths(-2))}', 12)");
        Ver("Cada visita: lo suyo; las personas, desde la primera importada; las cuentas, si hay en los doce meses de antes", Resumen(),
            "gris nada | S303 | Anotaciones | Publicadores, Cuentas, Territorios | Publicadores, Programa, Cuentas | gris Publicadores, Cuentas | Publicadores, Programa, Agenda | gris Publicadores");
        string limitado = "", suyas = "";
        ConBase(c =>
        {
            limitado = string.Join(" ", VisitasGuardadas.Leer(c, "Guardadas Inventadas", false, AnotacionesSemana.PerfilEsposa).Select(v => v.ConDatos ? "sí" : "no"));
            AnotacionesSemana.Guardar(c, long.Parse(tercera), AnotacionesSemana.PerfilEsposa, "suya");
            suyas = string.Join(" ", VisitasGuardadas.Leer(c, " guardadas inventadas ", false, AnotacionesSemana.PerfilEsposa).Select(v => v.ConDatos ? "sí" : "no"));
        });
        Ver("Cada visita: con acceso limitado, solo cuenta lo que puede ver (y sus anotaciones, no las del otro)", $"{limitado} / {suyas}", "no no no sí sí no sí no / no no sí sí sí no sí no");

        var pagina = PaginaVisita("G9", "Guardadas Inventadas", M(1));
        Ver("Visita pasada con solo el S-303: lo demás en gris, y se abre por él", $"{BotonesEnPagina(pagina)} · {Pestanas(pagina)}",
            "(Visita 1) [Visita 2] Visita 3 Visita 4 Visita 5 (Visita 6) Visita 7 · (Ministerio) (Mapa) (Programa) (Reuniones) Notas Anotaciones (Información) (Territorios) (Contabilidad) (Agenda) [S-303]");
        Ver("Visita pasada: al pasar por una pestaña en gris, por qué", Control<TabItem>(pagina, "TabTerritorios").ToolTip, "De esta visita no hay territorios");
        Control<TabControl>(pagina, "TabsVisita").SelectedItem = pagina.FindName("TabAnotaciones"); PulsarVisita(pagina, 0);
        Ver("Visitas: una en gris no se abre", BotonesEnPagina(pagina).Contains("[Visita 2]"), true);
        PulsarVisita(pagina, 3);
        Ver("Visita importada: sus personas, sus territorios y sus cuentas", Pestanas(pagina), "Ministerio Mapa (Programa) (Reuniones) Notas [Anotaciones] Información Territorios Contabilidad (Agenda) S-303");
        List<string> cuentas = Control<DataGrid>(pagina, "TablaContabilidad").Items.Cast<VisitasPage.FilaContabilidad>().Select(f => f.MesReferencia).ToList();
        Ver("Visita pasada: las cuentas, por el año de servicio que tiene y sin pasar de su mes", $"{cuentas.Contains(MesDe(martes[3].AddMonths(-2)))} {cuentas.All(m => string.CompareOrdinal(m, M(3)) <= 0)}", "True True");
        Ver("La visita de esta semana: todo abierto, aunque aún no haya nada", Pestanas(PaginaVisita("G9", "Guardadas Inventadas", M(5))), "[Ministerio] Mapa Programa Reuniones Notas Anotaciones Información Territorios Contabilidad Agenda S-303");

        // Quien llegó después no sale en las visitas de antes (aunque no tenga cuenta de JW Hub).
        Ficha("G9", "Prueba Dos, Eva"); Exec($"UPDATE Personas SET FechaCreacion = '{martes[5]:dd/MM/yyyy}' WHERE Nombre = 'Prueba Dos, Eva'");
        string Personas(int visita) => string.Join("/", DatabaseHelper.ObtenerPersonasHistoricasPorMes("G9", M(visita)).Select(p => p.Nombre));
        string antes = Personas(3); Guardar("G9", M(5), Tarjeta("Prueba Uno, Ana"), Tarjeta("Prueba Dos, Eva"));
        Ver("Visita anterior: quien llegó después de ella no sale al importar la siguiente", $"{antes} → {Personas(3)} → {Personas(5)}", "Prueba Dos, Eva/Prueba Uno, Ana → Prueba Uno, Ana → Prueba Dos, Eva/Prueba Uno, Ana");
    }

    // El registro de territorios (S-13) de cada visita.
    private static void TerritoriosDeCadaVisita()
    {
        DateTime[] martes = { Martes(-56), Martes(-30), Martes(0) };
        Congregacion("R1", "Registros Inventados", martes);
        string M(int i) => MesDe(martes[i]);
        Ficha("R1", "Prueba Sol, Ana");
        string Dia(int i, int dias) => martes[i].AddDays(dias).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        void Importar(int visita, params string[] nombres) => DatabaseHelper.GuardarTerritoriosImportados("R1", nombres.Select(n => new TerritorioJSON { Nombre = n, AsignadoA = "Ana Prueba Sol", FechaAsignado = Dia(visita, -60), FechaCompletado = Dia(visita, -20) }).ToList(), M(visita));
        string De(int visita, bool pasada = true) { var (registros, soloLectura) = DatabaseHelper.ObtenerTerritoriosDeVisita("R1", M(visita), pasada); return registros.Count == 0 ? "nada" : string.Join(",", registros.Select(t => t.Nombre)) + (soloLectura ? " fijo" : ""); }

        // Lo importado con una versión anterior no dice de qué visita es: de la última importada.
        Guardar("R1", M(1), Tarjeta("Prueba Sol, Ana")); Importar(1, "1", "2");
        Exec($"DELETE FROM Configuracion WHERE Clave = '{TerritoriosImportados.ClaveVisita("R1")}'");
        Exec("UPDATE TerritoriosVisitaV3 SET NombreVinculado = 'Prueba Sol, Ana' WHERE CongregacionCodigo = 'R1' AND Nombre = '1'");
        Ver("Territorios de cada visita: los que había son de la última importada; en la de esta semana, los que hay hasta que se importen los suyos", $"{De(0)} / {De(1)} / {De(2)} / {De(2, false)}", "nada / 1,2 / nada / 1,2");

        // Primero las personas de la visita nueva y después sus territorios, como en la ventana de importar.
        Guardar("R1", M(2), Tarjeta("Prueba Sol, Ana")); string entreMedias = $"{De(1)} / {De(2)}"; Importar(2, "1", "3", "4");
        Ver("Territorios de cada visita: al importar los de otra posterior, los de antes se quedan en la suya", $"{entreMedias} → {De(1)} / {De(2)}", "1,2 / nada → 1,2 fijo / 1,3,4");
        Importar(0, "7"); Importar(1, "1", "2", "9");
        Ver("Territorios de cada visita: los de una anterior no tocan los de la última", $"{De(0)} / {De(1)} / {De(2)}", "7 fijo / 1,2,9 fijo / 1,3,4");
        Ver("Territorios de cada visita: con la persona que tenía cada uno", DatabaseHelper.ObtenerTerritoriosDeVisita("R1", M(1), true).Registros.First().NombreVinculado, "Prueba Sol, Ana");

        // En la página: los de la visita anterior, solo para verlos, y contados a su fecha.
        Exec("UPDATE TerritoriosVisitaV3 SET NombreVinculado = '' WHERE CongregacionCodigo = 'R1'");
        var pagina = PaginaVisita("R1", "Registros Inventados", M(1));
        Control<TabControl>(pagina, "TabsVisita").SelectedItem = pagina.FindName("TabTerritorios"); Llamar(pagina, "ActualizarUI_MesTerritorios");
        var filas = (List<VisitasPage.FilaTablaTerritorio>)typeof(VisitasPage).GetField("_territoriosGlobal", Privado)!.GetValue(pagina)!;
        var celda = filas.SelectMany(f => f.RegistrosAnioServicio).FirstOrDefault();
        Ver("Territorios de una visita anterior: la persona en texto, sin selector ni botones", $"{filas.Count} · {celda?.NombreS21} · {celda?.VerEdicion}/{celda?.VerSoloLectura} · {Control<DataGridColumn>(pagina, "ColumnaAccionesTerritorios").Visibility} · {Control<TextBlock>(pagina, "TxtTerritoriosGuardados").Visibility} · 6 meses: {Control<TextBlock>(pagina, "TxtTerritoriosTrabajados").Text}",
            "3 · Prueba Sol, Ana · Collapsed/Visible · Collapsed · Visible · 6 meses: 3");
        Ver("Territorios de una visita anterior: verlos no cambia los de ahora", Texto("SELECT group_concat(COALESCE(NombreVinculado, ''), '|') FROM TerritoriosVisitaV3 WHERE CongregacionCodigo = 'R1'"), "||");
        Exec("DELETE FROM TerritoriosVisitaV3 WHERE CongregacionCodigo = 'R1'"); string borrados = $"{De(1)} / {De(2)}"; Importar(1, "5");
        Ver("Territorios: si se borran los de la última visita y se vuelven a importar los de la anterior, son los de ahora", $"{borrados} → {De(0)} / {De(1)} / {De(2)}", "1,2,9 fijo / nada → 7 fijo / 5 / nada");
    }

    // La pestaña S-303: en una visita pasada no hay mensaje que enviar ni pendientes; sí lo que se tramitó y lo enviado.
    private static void S303EnVisitasPasadas()
    {
        DateTime[] martes = { Martes(-56), Martes(-30), Martes(0), Martes(26) };
        Congregacion("S1", "Enviadas Inventadas", martes);
        string M(int i) => MesDe(martes[i]); var es = new CultureInfo("es-ES");
        ConBase(c => { for (int i = 0; i < 3; i++) ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("S1", M(i)), "S-303.pdf", new byte[] { 1 }); });
        foreach (var (hermano, dia) in new[] { ("Adán Deahora", martes[2]), ("Juan Delasiguiente", martes[3]), ("Lope Deotrodia", martes[2].AddDays(40)) })
            Exec($"INSERT INTO RecomendacionesNombramientos (Hermano, Tipo, Congregacion, Fecha, UrlDetalle, RecomendadoComo) VALUES ('{hermano}', 'Nombramiento', 'Enviadas Inventadas (S1)', '{dia.ToString("d 'de' MMMM 'de' yyyy", es)}', 'https://x/{hermano.Length}', 'Anciano')");
        string Visto(VisitasPage p)
        {
            bool V(string nombre) => Control<FrameworkElement>(p, nombre).Visibility == Visibility.Visible;
            return $"pendientes {(V("PanelPendientesS303") ? string.Join(",", Control<DataGrid>(p, "TablaS2").Items.Cast<VisitasPage.RecomendacionS2UI>().Select(r => r.Hermano.Split(' ')[0])) : "no")}"
                + $" · tramitados {(V("PanelTramitadosS303") ? string.Join(",", Control<DataGrid>(p, "TablaTramitadosS303").Items.Cast<DecisionS2>().Select(d => $"{d.Hermano.Split(' ')[0]} {d.Resultado}")) + (V("TxtSinTramitadosS303") ? Control<TextBlock>(p, "TxtSinTramitadosS303").Text[..18] : "") : "no")}"
                + $" · cartas {(V("PanelTramitadosS303") && V("PanelCartasS303") ? string.Join(",", Control<ItemsControl>(p, "ListaCartasS303").Items.Cast<VisitasPage.CartaS303UI>().Select(x => x.Nombre)) : "no")}"
                + $" · mensaje {(V("PanelMensajeS303") ? Control<Wpf.Ui.Controls.TextBox>(p, "TxtAsuntoEnvio").Text + (Control<Wpf.Ui.Controls.TextBox>(p, "TxtAsuntoEnvio").IsReadOnly ? " fijo" : " editable") : "no")}"
                + $" · enviar {(V("PanelControlesEnvio") ? "sí" : V("PanelMensajeS303") && V("BtnEnviarOtraVezS303") ? "otra vez" : "no")}";
        }
        var pagina = PaginaVisita("S1", "Enviadas Inventadas", M(2));
        Ver("S-303 de la visita de ahora: sus pendientes (los de la siguiente, no) y el mensaje para enviarlo", Visto(pagina), "pendientes Adán,Lope · tramitados no · cartas no · mensaje Informe S-303 editable · enviar sí");
        PulsarVisita(pagina, 1);
        Ver("S-303 de una visita pasada: ni pendientes ni mensaje", Visto(pagina), "pendientes no · tramitados De esta visita no  · cartas no · mensaje no · enviar no");
        ConBase(c => ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("S1", M(0)), "Carta de Pedro.pdf", new byte[] { 2 })); PulsarVisita(pagina, 0);
        Ver("S-303 de una visita pasada sin más datos: la carta que haya en el Archivo del circuito", Visto(pagina), "pendientes no · tramitados No consta qué se a · cartas Carta de Pedro.pdf · mensaje no · enviar no");

        // Lo que se anota al enviarlo.
        var cuando = new DateTime(2026, 12, 20, 19, 5, 0); EnvioS303 leido = null;
        ConBase(c =>
        {
            for (int i = 1; i <= 2; i++)
            {
                EnviosS303.AnotarDecision(c, "S1", M(i), new DecisionS2("Adán Deahora", "Nombramiento", "Anciano", true, cuando));
                EnviosS303.GuardarCarta(c, "S1", M(i), new byte[] { 3 }); EnviosS303.GuardarCarta(c, "S1", M(i), new byte[] { 4 });
                EnviosS303.AnotarMensaje(c, "S1", M(i), cuando, "inventada@example.com", "S-303 de «prueba»", "<b>Queridos hermanos:</b>", new[] { "S-303.pdf", "Carta de nombramientos.pdf" });
                EnviosS303.AnotarDecision(c, "S1", M(i), new DecisionS2("Pedro Ejemplo", "Baja", "", false, cuando));
            }
            leido = EnviosS303.Leer(c, "S1", M(1));
        });
        Ver("S-303 enviado: se guarda entero, y las decisiones se suman", $"{leido.Enviado:dd/MM/yyyy HH:mm} · {leido.Para} · {leido.Asunto} · {leido.Cuerpo} · {string.Join("+", leido.Adjuntos)} · {string.Join(", ", leido.Decisiones.Select(d => $"{d.Hermano}/{d.Tipo}/{d.RecomendadoComo}/{d.Resultado}/{d.Fecha:HH:mm}"))}",
            "20/12/2026 19:05 · inventada@example.com · S-303 de «prueba» · <b>Queridos hermanos:</b> · S-303.pdf+Carta de nombramientos.pdf · Adán Deahora/Nombramiento/Anciano/Aprobado/19:05, Pedro Ejemplo/Baja//Cancelado/19:05");
        PulsarVisita(pagina, 1);
        Ver("S-303 de una visita pasada enviado: se ve, sin poder cambiarlo ni enviarlo", Visto(pagina) + " · " + Control<TextBlock>(pagina, "TxtDatosEnvioS303").Text.Replace("\n", " | "),
            "pendientes no · tramitados Adán Aprobado,Pedro Cancelado · cartas Carta de nombramientos.pdf · mensaje S-303 de «prueba» fijo · enviar no · Enviado el 20 de diciembre de 2026 a las 19:05 a inventada@example.com | Con: S-303.pdf, Carta de nombramientos.pdf");
        PulsarVisita(pagina, 2); string enviada = Visto(pagina); Llamar(pagina, "BtnEnviarOtraVezS303_Click", null, null);
        Ver("S-303 de la visita de ahora ya enviado: se ve y, si hace falta, se puede enviar otra vez", $"{enviada} → {Visto(pagina)}",
            "pendientes Adán,Lope · tramitados Adán Aprobado,Pedro Cancelado · cartas Carta de nombramientos.pdf · mensaje S-303 de «prueba» fijo · enviar otra vez → pendientes Adán,Lope · tramitados Adán Aprobado,Pedro Cancelado · cartas Carta de nombramientos.pdf · mensaje Informe S-303 editable · enviar sí");
        Ver("Agenda: las recomendaciones de la visita, con lo que ya se ha decidido", string.Join(" ", Control<StackPanel>(pagina, "ListaAgendaRecomendaciones").Children.Cast<TextBlock>().Select(t => t.Text)),
            "• Adán Deahora: Nombramiento (Anciano) • Lope Deotrodia: Nombramiento (Anciano) • Adán Deahora: Nombramiento (Anciano) — aprobado • Pedro Ejemplo: Baja — cancelado");
        Exec("DELETE FROM RecomendacionesNombramientos WHERE Congregacion LIKE 'Enviadas%'");
        Llamar(pagina, "RefrescarTablaRecomendacionesS2");
        Ver("S-303: sin pendientes, la tabla queda vacía (al enviar otra vez no se tramita de nuevo lo ya tramitado)", Control<DataGrid>(pagina, "TablaS2").Items.Count, 0);

        // Si JW Hub se para a medias o el correo no llega a salir, al enviarlo después la carta lleva lo que quedó pendiente de enviar.
        string pasos = "";
        ConBase(c =>
        {
            void Aprobar(string hermano, int minuto) => EnviosS303.AnotarDecision(c, "S4", "2026-12", new DecisionS2(hermano, "Entre visitas", "Anciano", true, cuando.AddMinutes(minuto)));
            void Anota(string paso) => pasos += $"{paso}: {EnviosS303.Leer(c, "S4", "2026-12").AprobadasSinEnviar.Count} sin enviar, {(EnviosS303.CartaHecha(c, "S4", "2026-12") is { } carta ? $"{carta.Nombre}={ArchivoCircuitoDatos.LeerArchivo(c, carta.Id)[0]}" : "hacerla")} · ";
            ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("S4", "2026-12"), EnviosS303.NombreCarta, new byte[] { 1 });
            Aprobar("Adán", 0); Anota("Hub a medias");
            Aprobar("Lope", 1); EnviosS303.GuardarCarta(c, "S4", "2026-12", new byte[] { 2 }); Anota("sin correo");
            Aprobar("Juan", 2); Anota("otro más"); EnviosS303.GuardarCarta(c, "S4", "2026-12", new byte[] { 3 }); Anota("rehecha");
            EnviosS303.AnotarMensaje(c, "S4", "2026-12", cuando.AddMinutes(5), "x", "x", "x", new[] { "S-303.pdf", "Carta de nombramientos (2).pdf" }); Anota("enviada");
            Aprobar("José", 9); string nueva = EnviosS303.GuardarCarta(c, "S4", "2026-12", new byte[] { 4 }); Anota("otro después");
            pasos += string.Join(", ", EnviosS303.Cartas(c, "S4", "2026-12").Select(x => $"{x.Nombre}={ArchivoCircuitoDatos.LeerArchivo(c, x.Id)[0]}"));
        });
        Ver("S-303: la carta que va con el mensaje, si se para a medias, si no sale el correo o al enviarlo otra vez", pasos,
            "Hub a medias: 1 sin enviar, hacerla · sin correo: 2 sin enviar, Carta de nombramientos (2).pdf=2 · otro más: 3 sin enviar, hacerla · rehecha: 3 sin enviar, Carta de nombramientos (2).pdf=3"
            + " · enviada: 0 sin enviar, Carta de nombramientos (2).pdf=3 · otro después: 1 sin enviar, Carta de nombramientos (3).pdf=4 · Carta de nombramientos.pdf=1, Carta de nombramientos (2).pdf=3, Carta de nombramientos (3).pdf=4");
        pagina = PaginaVisita("S1", "Enviadas Inventadas", M(2)); ConBase(c => EnviosS303.AnotarDecision(c, "S1", M(2), new DecisionS2("Adán Deahora", "Nombramiento", "Anciano", true, cuando.AddMinutes(3))));
        var pendiente = new VisitasPage.RecomendacionS2UI { Original = new RecomendacionHub { Hermano = "Lope Deotrodia", Tipo = "Nombramiento", RecomendadoComo = "Anciano", UrlDetalle = "https://x/1" }, Decision = "Sí" };
        var yaAprobado = new VisitasPage.RecomendacionS2UI { Original = new RecomendacionHub { Hermano = "Adán Deahora", Tipo = "Nombramiento", RecomendadoComo = "Anciano", UrlDetalle = "https://x/2" }, Decision = "Sí" };
        string Firma(params VisitasPage.RecomendacionS2UI[] filas) => (string)Llamar(pagina, "FirmaSeleccionCarta", filas.ToList()); string antesDeHub = Firma(yaAprobado, pendiente);
        Llamar(pagina, "RefrescarTablaRecomendacionesS2");
        Ver("Carta de nombramientos: al reintentar lleva también lo ya aprobado, y es la misma (no se pierde lo que se cambió en ella)",
            $"{string.Join(", ", ((List<RecomendacionHub>)Llamar(pagina, "AprobadasParaCarta", new List<VisitasPage.RecomendacionS2UI> { pendiente })).Select(r => r.Hermano))} {Firma(pendiente) == antesDeHub}", "Adán Deahora, Lope Deotrodia True");

        // Si la visita cambia de mes al desplazar las semanas, todo lo suyo va con ella.
        DateTime nueva = Martes(60); while (MesDe(nueva.AddDays(7)) == MesDe(nueva)) nueva = nueva.AddDays(7);
        Congregacion("S2", "Desplazada Inventada", nueva); string de = MesDe(nueva), a = MesDe(nueva.AddDays(7)), movido = "";
        ConBase(c =>
        {
            ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("S2", de), "S-303.pdf", new byte[] { 1 }); ArchivoCircuitoDatos.GuardarArchivo(c, ArchivoCircuitoDatos.CarpetaVisita("S2", de), "Carta.pdf", new byte[] { 2 });
            AgendasVisita.Guardar(c, "S2", de, "Agenda.docx", new byte[] { 3 }); EnviosS303.AnotarDecision(c, "S2", de, new DecisionS2("Adán", "Baja", "", true, cuando));
        });
        DatabaseHelper.GuardarTerritoriosImportados("S2", new List<TerritorioJSON> { new() { Nombre = "1" } }, de); string partesAntes = VisitasDe("Desplazada Inventada")[0].Partes.ToString();
        ConBase(c => { var r = DesplazarSemanas.Aplicar(c, nueva, nueva, 1, DateTime.Today); movido = r.Posible ? $"{EnviosS303.Leer(c, "S2", de) is null} {VisitasGuardadas.Leer(c, "Desplazada Inventada")[0].Mes == a} {EnviosS303.Leer(c, "S2", a)?.Decisiones.Count} {EnviosS303.Cartas(c, "S2", a).Count}" : r.Motivo; });
        Ver("Desplazar semanas: si la visita cambia de mes, su S-303, sus archivos, su agenda y sus territorios van con ella", $"{movido} · {partesAntes == VisitasDe("Desplazada Inventada")[0].Partes.ToString()} · {partesAntes}", "True True 1 1 · True · Territorios, Agenda, S303");
        Exec("DELETE FROM Semanas WHERE Congregacion = 'Desplazada Inventada'");
    }

    // Las notas de la visita: verlas no crea sus preguntas en blanco.
    private static void NotasSinCrearlas()
    {
        Congregacion("N1", "Notas Inventadas", Martes(0)); int semana = int.Parse(Texto("SELECT Id FROM Semanas WHERE Congregacion = 'Notas Inventadas'"));
        string Guardadas() => Texto($"SELECT COUNT(*) || '/' || SUM(CASE WHEN COALESCE(Respuesta, '') <> '' THEN 1 ELSE 0 END) FROM NotasVisita WHERE SemanaId = {semana}");
        List<NotaVisita> notas = DatabaseHelper.ObtenerNotasVisita(semana); DatabaseHelper.ActualizarNotaVisitaUnica(notas[3]);
        Ver("Notas: verlas, o entrar y salir de un cuadro, no guarda nada", $"{notas.Count} {Texto($"SELECT COUNT(*) FROM NotasVisita WHERE SemanaId = {semana}")}", "112 0");
        notas[3].Respuesta = "uno"; DatabaseHelper.ActualizarNotaVisitaUnica(notas[3]); string primera = Guardadas(); notas[7].Respuesta = "dos"; notas[7].EsAlerta = true; DatabaseHelper.ActualizarNotaVisitaUnica(notas[7]);
        List<NotaVisita> otraVez = DatabaseHelper.ObtenerNotasVisita(semana);
        Ver("Notas: al escribir la primera se guardan todas, en su orden, y las demás van a la suya", $"{primera} {Guardadas()} · {otraVez[3].Respuesta} {otraVez[7].Respuesta} {otraVez[7].EsAlerta} · {otraVez.Select(n => n.Pregunta).SequenceEqual(notas.Select(n => n.Pregunta))} {otraVez[3].Id == notas[3].Id}", "112/1 112/2 · uno dos True · True True");
        notas[3].Respuesta = ""; DatabaseHelper.ActualizarNotaVisitaUnica(notas[3]);
        Ver("Notas: también se puede borrar lo escrito", Guardadas(), "112/1");
        PaginaVisita("N1", "Notas Inventadas", "2020-01");
        Ver("Notas: abrir un mes sin visita no crea una semana en el Calendario", Texto("SELECT COUNT(*) FROM Semanas WHERE Congregacion = 'Notas Inventadas'"), "1");
    }

    // La agenda de cada visita, en la base.
    private static void AgendaEnLaBase()
    {
        Congregacion("D1", "Agendas Inventadas", Martes(-40), Martes(0)); string pasada = MesDe(Martes(-40)), ahora = MesDe(Martes(0)); var es = new CultureInfo("es-ES");
        string carpeta = Path.Combine(Path.GetTempPath(), "sccosmos_agendas_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(carpeta);
        File.WriteAllText(Path.Combine(carpeta, $"Agenda - Agendas Inventadas - {Martes(-40).ToString("MMMM yyyy", es)}.docx"), "antigua"); File.WriteAllText(Path.Combine(carpeta, "Agenda - Desconocida - enero 2026.docx"), "otra");
        int pasadas = VisitasPage.PasarAgendasAntiguas(carpeta), otraVez = VisitasPage.PasarAgendasAntiguas(carpeta); string guardada = "";
        ConBase(c => guardada = System.Text.Encoding.UTF8.GetString(ArchivoCircuitoDatos.LeerArchivo(c, AgendasVisita.Buscar(c, "D1", pasada)!.Value.Id)));
        Ver("Agenda: las de antes (archivos del PC) pasan a la base una vez, y el archivo se conserva", $"{pasadas} {otraVez} {guardada} {string.Join(",", Directory.GetFiles(carpeta).Select(Path.GetExtension).OrderBy(x => x))}", "1 0 antigua .docx,.pasado");
        Directory.Delete(carpeta, true);

        string plantilla = Path.Combine(Path.GetTempPath(), "sccosmos_plantilla_" + Guid.NewGuid().ToString("N") + ".docx");
        using (var word = Xceed.Words.NET.DocX.Create(plantilla)) { word.InsertParagraph("Reunión en $_CONGREGACION ($_CODIGO)"); word.Save(); }
        DatabaseHelper.InsertarDocumento("Agenda", "Plantilla.docx", plantilla); File.Delete(plantilla);
        var pagina = PaginaVisita("D1", "Agendas Inventadas", ahora); var hecha = ((int Id, string Nombre))Llamar(pagina, "HacerAgenda"); string texto = "";
        ConBase(c => { using var memoria = new MemoryStream(ArchivoCircuitoDatos.LeerArchivo(c, hecha.Id)); using var word = Xceed.Words.NET.DocX.Load(memoria); texto = word.Text.Trim(); });
        var repetida = ((int Id, string Nombre))Llamar(pagina, "HacerAgenda");
        Ver("Agenda: con los datos de la visita, en la base; rehacerla no deja dos", $"{texto} · {hecha.Nombre == $"Agenda - Agendas Inventadas - {Martes(0).ToString("MMMM yyyy", es)}.docx"} · {hecha == repetida}", "Reunión en Agendas Inventadas (D1) · True · True");
        string Botones(VisitasPage p) => $"{Control<FrameworkElement>(p, "BtnAbrirAgenda").Visibility}/{Control<FrameworkElement>(p, "BtnRegenerarAgenda").Visibility}";
        string deAhora = Botones(pagina); PulsarVisita(pagina, 0);
        Ver("Agenda de una visita pasada: se puede ver, no rehacer", $"{deAhora} → {Botones(pagina)} {Control<TextBlock>(pagina, "TxtAgendaDatos").Text}", "Visible/Visible → Visible/Collapsed La que se hizo para esta visita.");
        Exec("DELETE FROM Documentos WHERE Categoria = 'Agenda'");

        string Puntos() { string puntos = ""; ConBase(c => puntos = string.Join("+", AgendasVisita.Puntos(c, "D1", ahora))); return puntos.Length == 0 ? "ninguno" : puntos; }
        string sinNada = Puntos(); DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveRecibido("D1", ahora), "{\"recibido\":\"2026-12-01T10:00:00\",\"completo\":true,\"datos\":{\"asuntos\":[\"Limpieza\",\"Acomodadores\"]}}"); string suyos = Puntos();
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveAgendaPuntos("D1", ahora), "[\"Limpieza\",\"Visitas de pastoreo\"]");
        Ver("Agenda (móvil): los puntos de los ancianos o, si se han cambiado, los cambiados", $"{sinNada} / {suyos} / {Puntos()}", "ninguno / Limpieza+Acomodadores / Limpieza+Visitas de pastoreo");
    }

    // Programa de la visita: en pantalla, los nombres de Configuración; en la base, «SC», «Esposa» o «Ambos».
    private static void NombresDelPrograma()
    {
        string[] casos = { "SC", "esposa", "Joni", "Rebe", "Ambos", "Eva", "", null, "Comida", "Juan Inventado" };
        Ver("Programa: los nombres en vez de «SC» y «Esposa» (también los antiguos)",
            string.Join("|", casos.Select(r => ResponsablePrograma.Nombre(r, "Adán", " Eva "))), "Adán|Eva|Adán|Eva|Ambos|Eva|||Comida|Juan Inventado");
        Ver("Programa: sin los nombres puestos, nada (ni «SC» ni «Esposa»)",
            string.Join("|", casos.Select(r => ResponsablePrograma.Nombre(r, "", null))), "||||Ambos|Eva|||Comida|Juan Inventado");
        Ver("Programa: al elegir se ven los nombres y se guarda lo de siempre",
            string.Join(" ", ResponsablePrograma.Opciones("Adán", "Eva").Select(o => $"{o.Valor}={o.Texto}")), "SC=Adán Esposa=Eva Ambos=Ambos");

        DatabaseHelper.GuardarConfiguracion("NombreSC", "Adán");
        DatabaseHelper.GuardarConfiguracion("NombreEsposaSC", "Eva");
        string Responsables(string de)
        {
            var combo = (ComboBox)new ProgramarActividadWindow(de, "General", "Martes", "X9", "2026-12").FindName("CmbResponsable");
            return string.Join(",", combo.Items.Cast<ComboBoxItem>().Select(i => i.Content)) + $" → {((ComboBoxItem)combo.SelectedItem)?.Tag}";
        }
        Ver("Programa: la ventana de añadir una actividad, con los nombres", $"{Responsables("Esposa")} / {Responsables("SC")}", "Adán,Eva,Ambos → Esposa / Adán,Eva,Ambos → SC");
        DatabaseHelper.GuardarConfiguracion("NombreSC", "");
        DatabaseHelper.GuardarConfiguracion("NombreEsposaSC", "");

        string html = ProgramaWebPc.LeerPagina();
        Ver("Formulario: los máximos no se anuncian; se avisa si intentan pasarse",
            $"{html.Contains("con cada uno de nosotros")} {html.Contains("no puede participar más veces en esta faceta")}", "False True");
        Ver("Formulario: no pone «el superintendente» ni «su esposa» aunque falten los nombres",
            $"{html.Contains("el superintendente\"", StringComparison.OrdinalIgnoreCase)} {html.Contains("su esposa", StringComparison.OrdinalIgnoreCase)}", "False False");
    }

    // Configuración: los datos del circuito se guardan solos al salir de un campo; solo los cambiados
    // a mano (en un PC recién instalado, guardarlos vacíos borraba los de los otros dispositivos).
    private static void ConfiguracionSoloLoCambiado()
    {
        var guardado = new Dictionary<string, string>();
        var escritos = new List<string>();
        var campos = new CamposConfiguracion(c => guardado.GetValueOrDefault(c, ""), (c, v) => { guardado[c] = v; escritos.Add($"{c}={v}"); });

        campos.Leer("NombreSC"); campos.Leer("NombreEsposaSC"); // PC nuevo: aún no hay nada
        guardado["NombreEsposaSC"] = "Eva"; // y llega por la sincronización con la página abierta
        campos.Guardar("NombreSC", ""); campos.Guardar("NombreEsposaSC", ""); campos.Guardar("SinLeer", " ");
        Ver("Configuración: sin cambiar nada a mano no se guarda nada (ni lo vacío pisa lo que ha llegado)", $"{escritos.Count} {guardado["NombreEsposaSC"]}", "0 Eva");

        campos.Guardar("NombreSC", " Prueba "); campos.Guardar("NombreSC", "Prueba"); campos.Guardar("NombreEsposaSC", "");
        campos.Leer("NombreEsposaSC"); campos.Guardar("NombreEsposaSC", "");
        Ver("Configuración: se guarda lo escrito (una vez) y lo borrado a mano", string.Join(" ", escritos), "NombreSC=Prueba NombreEsposaSC=");
    }

    // Formulario de los ancianos: «Otra» (antes «Cartas / Teléfono», con la misma clave), el máximo de
    // salidas con cada actividad (Configuración) y cuándo a lo elegido en el buscador le falta el número.
    private static void FormularioMaximosYNumero()
    {
        Ver("Formulario: las actividades y la clave de su máximo",
            $"{string.Join("|", ProgramaWeb.Facetas)} {ProgramaWeb.ClaveMaximoFaceta("Otra")} {ProgramaWeb.ClaveMaximoFaceta("Curso bíblico")}",
            "Territorio|Curso bíblico|Exhibidores|Otra ProgramaWeb_MaxFaceta_CartasTelefono ProgramaWeb_MaxFaceta_Cursobiblico");

        Ver("Formulario: lo guardado como «Cartas / Teléfono» es «Otra»",
            string.Join("|", new[] { "Cartas / Teléfono", "Otra", "exhibidores", "Inventada", "" }.Select(ProgramaWeb.Faceta)), "Otra|Otra|Exhibidores||");

        Ver("Formulario: el máximo guardado (0, sin límite; fuera de 1–7, sin límite)",
            string.Join(" ", new[] { "2", "7", "0", "8", "", null, "dos" }.Select(ProgramaWeb.MaximoFaceta)),
            "2 7 0 0 0 0 0");

        Dictionary<string, int> maximos = ProgramaWeb.MaximosFacetas(c =>
            c == "ProgramaWeb_MaxFaceta_CartasTelefono" ? "2"
            : c == ProgramaWeb.ClaveMaximoFaceta("Territorio") ? "0"
            : c == ProgramaWeb.ClaveMaximoFaceta("Curso bíblico") ? "3" : "");
        Ver("Formulario: solo van las actividades con máximo",
            string.Join(" ", maximos.Select(m => m.Key + "=" + m.Value)), "Curso bíblico=3 Otra=2");

        static bool SinNumero(string json) => LugaresGoogle.LugarSinNumero(System.Text.Json.Nodes.JsonNode.Parse(json));
        Ver("Formulario: en Google, sin número no vale nada (ni un edificio, ni un local, ni un cruce)",
            $"{SinNumero("{\"types\":[\"route\"],\"addressComponents\":[{\"types\":[\"route\"]},{\"types\":[\"locality\"]}]}")} "
            + $"{SinNumero("{\"types\":[\"street_address\"],\"addressComponents\":[{\"types\":[\"street_number\"]},{\"types\":[\"route\"]}]}")} "
            + $"{SinNumero("{\"types\":[\"premise\"],\"addressComponents\":[{\"types\":[\"route\"]}]}")} "
            + $"{SinNumero("{\"types\":[\"establishment\",\"point_of_interest\"],\"addressComponents\":[{\"types\":[\"route\"]}]}")} "
            + $"{SinNumero("{\"types\":[\"intersection\"]}")}",
            "True False True True True");

        var calle = new GoogleFalso(200,
            """
            {"results":[{"type":"Street","address":{"streetName":"Calle Mayor","freeformAddress":"Calle Mayor, 44140 Cantavieja"},"position":{"lat":40.56,"lon":-0.48}},
            {"type":"Point Address","address":{"streetName":"Calle Mayor","streetNumber":"12","freeformAddress":"Calle Mayor 12, 44140 Cantavieja"},"position":{"lat":40.57,"lon":-0.49}},
            {"type":"POI","poi":{"name":"Bar Inventado"},"address":{"streetName":"Calle Mayor","freeformAddress":"Calle Mayor, 44140 Cantavieja"},"position":{"lat":40.58,"lon":-0.5}}]}
            """);
        Ver("Formulario: en TomTom, lo que no lleva número va marcado (y si es un sitio concreto, para el mapa)",
            LugaresTomTom.SugerenciasAsync(new System.Net.Http.HttpClient(calle), "CLAVE", "calle mayor", null, CancellationToken.None).Result,
            """[{"texto":"Calle Mayor, 44140 Cantavieja","lat":40.56,"lon":-0.48,"sinNumero":true},{"texto":"Calle Mayor 12, 44140 Cantavieja","lat":40.57,"lon":-0.49},{"texto":"Bar Inventado, Calle Mayor, 44140 Cantavieja","lat":40.58,"lon":-0.5,"sinNumero":true,"sitio":true}]""");
    }

    // El requisito de horas (50; 40 la esposa de 40 años o más) y si se va con atraso en el mes.
    private static void RequisitoDeHoras()
    {
        var nov = new DateTime(2026, 11, 1);
        Ver("Horas: requisito del SC", RequisitoHoras.Mensual(false, new DateTime(1970, 1, 1), nov), 50);
        Ver("Horas: esposa sin fecha", RequisitoHoras.Mensual(true, null, nov), 50);
        Ver("Horas: esposa de 36", RequisitoHoras.Mensual(true, new DateTime(1990, 1, 1), nov), 50);
        Ver("Horas: esposa que cumple 40 ese mes", RequisitoHoras.Mensual(true, new DateTime(1986, 11, 20), nov), 40);
        Ver("Horas: esposa que los cumple el mes siguiente", RequisitoHoras.Mensual(true, new DateTime(1986, 12, 1), nov), 50);

        // El 11 de noviembre hay 10 días terminados de 30: tocan 16,7 h.
        var hoy = new DateTime(2026, 11, 11);
        Ver("Horas: atraso", RequisitoHoras.Diferencia(15, 50, nov, hoy), ("−1,7", -1));
        Ver("Horas: adelanto", RequisitoHoras.Diferencia(20, 50, nov, hoy), ("+3,3", 1));
        Ver("Horas: el día 1, al día", RequisitoHoras.Diferencia(0, 50, nov, nov), ("±0", 0));
        Ver("Horas: mes pasado con atraso", RequisitoHoras.Diferencia(35, 50, new DateTime(2026, 10, 1), hoy), ("−15", -1));
        Ver("Horas: mes pasado con adelanto", RequisitoHoras.Diferencia(52.5, 50, new DateTime(2026, 10, 1), hoy), ("+2,5", 1));
        Ver("Horas: mes futuro, nada", RequisitoHoras.Diferencia(0, 50, new DateTime(2026, 12, 1), hoy).Texto, "");
        Ver("Horas: fecha de nacimiento, ida y vuelta", RequisitoHoras.EscribirNacimiento(RequisitoHoras.LeerNacimiento("1986-11-20")), "1986-11-20");

        // Tareas en el Calendario: los días de cada una dentro de un intervalo.
        DateTime lunes = new(2026, 11, 9), domingo = new(2026, 11, 15);
        string Dias(List<DateTime> fechas) => string.Join(",", fechas.Select(f => f.Day));
        Ver("Tareas: un día dentro", Dias(FechasTarea.EnIntervalo("2026-11-15", "", "Ninguna", lunes, domingo)), "15");
        Ver("Tareas: un día fuera", FechasTarea.EnIntervalo("2026-11-16", "", "Ninguna", lunes, domingo).Count, 0);
        Ver("Tareas: varios días, recortados", Dias(FechasTarea.EnIntervalo("2026-11-13", "2026-11-18", "Ninguna", lunes, domingo)), "13,14,15");
        Ver("Tareas: semanal que empezó antes", Dias(FechasTarea.EnIntervalo("2026-10-01", "", "Semanal", new DateTime(2026, 11, 1), new DateTime(2026, 11, 30))), "5,12,19,26");
        Ver("Tareas: mensual del 31", Dias(FechasTarea.EnIntervalo("2026-01-31", "", "Mensual", new DateTime(2026, 2, 1), new DateTime(2026, 4, 30))), "28,31,30");
        Ver("Tareas: se repite hasta la fecha fin", Dias(FechasTarea.EnIntervalo("2026-11-10", "2026-11-12", "Diaria", lunes, domingo)), "10,11,12");
        Ver("Tareas: texto de la fila", FechasTarea.Texto(false, new[] { domingo }, "17:00", "Llamar a Pedro"), "☐ dom 15 · 17:00 · Llamar a Pedro");
        Ver("Tareas: varios días, hecha", FechasTarea.Texto(true, new[] { new DateTime(2026, 11, 16), new DateTime(2026, 11, 20) }, "", "Vacaciones"), "☑ lun 16 – vie 20 · Vacaciones");
        Ver("Tareas: puntos del día", FechasTarea.Puntos(5), "•••");

        // Crédito de los precursores: lo que computa de verdad (tope de 55 con las horas).
        Ver("Crédito: recortado por el tope", RequisitoPrecursor.TextoCreditoComputable(40, 20), "(15)");
        Ver("Crédito: entero", RequisitoPrecursor.TextoCreditoComputable(30, 10), "(10)");
        Ver("Crédito: con 55 horas no computa", RequisitoPrecursor.TextoCreditoComputable(60, 5), "(0)");
        Ver("Crédito: sin crédito, nada", RequisitoPrecursor.TextoCreditoComputable(20, 0), "");

        // Programa de la visita desde la web: lo enviado → los mismos eventos que el PDF.
        string envioWeb = """
        {"version":1,
         "reuniones":{"entreSemana":{"hora":"19:00","lugar":"Salón del Reino","lat":39.9,"lon":-5.5},
                      "finDeSemana":{"dia":"Domingo","hora":"11:00","lugar":""},
                      "ancianos":{"dia":"","hora":"20:00"},
                      "predicacionViernes":{"hora":"9.30","lugar":"Plaza"}},
         "comidas":[{"dia":"Miércoles","familia":"Familia García","telefono":"600","hora":"","direccion":"Calle Mayor 1"},{"dia":"Jueves","familia":""}],
         "alojamiento":{"familia":"Familia Ruiz","telefono":"","direccion":"Calle Sol 2"},
         "predicacion":[{"franja":"Miércoles mañana","hora":"10:00","lugar":"","sc":[{"nombre":"Juan Prueba","faceta":"Curso bíblico","leccion":12,"notas":"lleva el libro"},{"nombre":"Ana Ruiz","faceta":"Territorio"},{"nombre":"Tercero","faceta":"Territorio"}],"esposa":[]},
                        {"franja":"Jueves tarde","hora":"17:00","sc":[],"esposa":[]},
                        {"franja":"Viernes tarde","hora":"","sc":[],"esposa":[]}],
         "pastoreo":[{"nombre":"Familia López","dia":"Jueves","hora":"18:00","direccion":"Calle Luna 3","descripcion":"Ánimo"},{"nombre":"","dia":"Viernes"}],
         "asuntos":["Limpieza del salón",""," Grupos "]}
        """;
        var (eventosWeb, asuntosWeb) = ProgramaWeb.AEventos(envioWeb);
        Ver("Web: reuniones (la de A/SM, siempre el viernes; la del viernes para la predicación ya no)", string.Join("|", eventosWeb.Where(e => e.TipoActividad.StartsWith("Reunión") || (e.TipoActividad == "Predicación" && e.Turno == "General")).Select(e => $"{e.DiaSemana} {e.Hora} {e.TipoActividad}")), "Martes 19:00 Reunión entre semana|Viernes 20:00 Reunión de A/SM|Domingo 11:00 Reunión fin de semana");
        Ver("Web: total de actividades", eventosWeb.Count, 15);
        Ver("Web: comida (hora por defecto)", eventosWeb.Where(e => e.TipoActividad == "Comida").Select(e => $"{e.DiaSemana} {e.Hora} {e.Notas} @ {e.Ubicacion}").FirstOrDefault(), "Miércoles 13:30 Familia García · 600 @ Calle Mayor 1");
        Ver("Web: alojamiento, todos los días", eventosWeb.Count(e => e.TipoActividad == "Alojamiento"), 6);
        Ver("Web: predicación, 2 personas como mucho", eventosWeb.First(e => e.TipoActividad == "Predicación" && e.Responsable == "SC").Notas, "Juan Prueba (Curso bíblico, lección 12) — lleva el libro; Ana Ruiz (Territorio)");
        Ver("Web: salida con hora y sin nadie, para el SC y su esposa", string.Join("|", eventosWeb.Where(e => e.TipoActividad == "Predicación" && e.Turno == "Tarde").Select(e => $"{e.Responsable} {e.Hora}")), "Esposa 17:00|SC 17:00");
        string salidasSinEsposa = "{\"version\":1,\"predicacion\":[{\"franja\":\"Jueves mañana\",\"hora\":\"10:00\",\"sc\":[],\"esposa\":[]},{\"franja\":\"Viernes tarde\",\"hora\":\"\",\"sc\":[],\"esposa\":[{\"nombre\":\"Ana\",\"faceta\":\"Territorio\"}]}]}";
        Ver("Web: cada salida programada, para los dos; sin esposa, solo el SC (con quien iba con ella)",
            string.Join("|", ProgramaWeb.AEventos(salidasSinEsposa).Eventos.Select(e => $"{e.DiaSemana[..2]}{e.Turno[0]} {e.Responsable} {e.Notas}".TrimEnd()))
            + " / " + string.Join("|", ProgramaWeb.AEventos(salidasSinEsposa, casado: false).Eventos.Select(e => $"{e.DiaSemana[..2]}{e.Turno[0]} {e.Responsable} {e.Notas}".TrimEnd())),
            "JuM Esposa|JuM SC|ViT Esposa Ana (Territorio)|ViT SC / JuM SC|ViT SC Ana (Territorio)");
        Ver("Web: pastoreo", eventosWeb.Where(e => e.TipoActividad == "Visita de pastoreo").Select(e => $"{e.DiaSemana} {e.Hora} {e.Responsable} {e.Notas}").Single(), "Jueves 18:00 SC Familia López · Ánimo");
        Ver("Web: alojamiento a las 22:00 y comida siempre a las 13:30", string.Join("|", ProgramaWeb.AEventos("{\"version\":1,\"alojamiento\":{\"familia\":\"Familia Ruiz\"},\"comidas\":[{\"dia\":\"Jueves\",\"familia\":\"Familia Gil\",\"hora\":\"14:15\"}]}").Eventos.Where(e => e.DiaSemana == "Jueves").Select(e => e.TipoActividad + " " + e.Hora)), "Comida 13:30|Alojamiento 22:00");
        Ver("Web: asuntos con quién los propone (y los de antes, solo el texto)",
            string.Join(" | ", ProgramaWeb.AEventos("{\"version\":1,\"asuntos\":[{\"texto\":\"Limpieza del salón\",\"propone\":\"Juan Pérez\"},{\"texto\":\"Grupos\",\"propone\":\"El cuerpo de ancianos\"},"
                + "{\"texto\":\" Sin quien \",\"propone\":\"\"},{\"texto\":\"\",\"propone\":\"Ana\"},\"Antiguo\"]}").Asuntos),
            "Limpieza del salón (lo propone Juan Pérez) | Grupos (lo propone el cuerpo de ancianos) | Sin quien | Antiguo");
        Ver("Web: lo que llevarán en papel (y nada, sin marcar o sin datos)",
            ProgramaWeb.TextoEnFisico("{\"fisico\":[\"territorios\",\"cuentas\",\"otro\"]}") + " | " + ProgramaWeb.TextoEnFisico("{\"fisico\":[\"mantenimiento\"]}")
                + " | " + ProgramaWeb.TextoEnFisico("{\"version\":1}") + " | " + ProgramaWeb.TextoEnFisico("no es JSON"),
            "Llevarán en físico: las cuentas de la congregación y los territorios variados para predicar. | Llevarán en físico: las cuentas del Comité de Mantenimiento. |  | ");
        Ver("Web: pastoreo con acompañante", ProgramaWeb.AEventos("{\"version\":1,\"pastoreo\":[{\"nombre\":\"Familia Sanz\",\"acompanante\":\"Juan Pérez\",\"dia\":\"Viernes\",\"hora\":\"17:00\",\"descripcion\":\"Ánimo\"}]}").Eventos.Single().Notas, "Familia Sanz · Acompañante: Juan Pérez · Ánimo");
        Ver("Web: la línea 2 de la dirección va en las notas, no en la ubicación (comida, alojamiento y pastoreo)",
            string.Join(" | ", ProgramaWeb.AEventos("{\"version\":1,"
                + "\"comidas\":[{\"dia\":\"Jueves\",\"familia\":\"Familia Gil\",\"telefono\":\"600\",\"direccion\":\"Calle Mayor 1\",\"direccion2\":\"2º B\"}],"
                + "\"alojamiento\":{\"familia\":\"Familia Ruiz\",\"direccion\":\"Calle Sol 2\",\"direccion2\":\"Bajo izquierda\"},"
                + "\"pastoreo\":[{\"nombre\":\"Familia Sanz\",\"acompanante\":\"Juan Pérez\",\"dia\":\"Viernes\",\"hora\":\"17:00\",\"direccion\":\"Calle Luna 3\",\"direccion2\":\"Esc. 2, 1º A\",\"descripcion\":\"Ánimo\"}]}")
                .Eventos.Where(e => e.TipoActividad != "Alojamiento" || e.DiaSemana == "Jueves")
                .Select(e => $"{e.TipoActividad}: {e.Notas} @ {e.Ubicacion}")),
            "Comida: Familia Gil · 600 · 2º B @ Calle Mayor 1 | Alojamiento: Familia Ruiz · Bajo izquierda @ Calle Sol 2 | Visita de pastoreo: Familia Sanz · Acompañante: Juan Pérez · Esc. 2, 1º A · Ánimo @ Calle Luna 3");
        Ver("Esposa: de una visita de pastoreo, sin la descripción (las notas de ahora y las de antes); lo demás, igual",
            string.Join(" | ",
                ProgramaWeb.NotasParaEsposa("Visita de pastoreo", "Familia Sanz · Acompañante: Juan Pérez · Esc. 2, 1º A · Ánimo"),
                ProgramaWeb.NotasParaEsposa("Visita de pastoreo", "Familia López · Ánimo, que lo están pasando mal\nsegunda línea"),
                ProgramaWeb.NotasParaEsposa("visita de pastoreo", "Familia Gil"),
                ProgramaWeb.NotasParaEsposa("Comida", "Familia Gil · 600 · 2º B")),
            "Familia Sanz · Acompañante: Juan Pérez | Familia López | Familia Gil | Familia Gil · 600 · 2º B");
        Ver("JW Hub: distinto (sin mirar si ya se avisó): con algo en JW Hub y otra cosa aquí",
            $"{ContactoJwHub.Distinto("Calle Mayor 1", "Calle  Mayor 1 ")} {ContactoJwHub.Distinto("Calle Mayor 1", "Calle Mayor, 1")} {ContactoJwHub.Distinto("", "Calle Mayor 1")} {ContactoJwHub.Distinto("Calle Mayor 1", "")}",
            "False True False True");
        Ver("Web: coordenadas", eventosWeb.First().Latitud, 39.9);
        Ver("Web: asuntos", string.Join("|", asuntosWeb), "Limpieza del salón|Grupos");
        Ver("Web: código del enlace", ProgramaWeb.CodigoValido(ProgramaWeb.NuevoCodigo()) && !ProgramaWeb.CodigoValido("../../etc/passwd"), true);
        string ochoFranjas = "{\"version\":1,\"predicacion\":[" + string.Join(",", new[] { "Miércoles mañana", "Miércoles tarde", "Jueves mañana", "Jueves tarde", "Viernes mañana", "Viernes tarde", "Sábado mañana", "Domingo mañana", "Domingo mañana" }.Select(f => "{\"franja\":\"" + f + "\",\"hora\":\"10:00\"}")) + "],\"pastoreo\":[{\"nombre\":\"Familia Gil\",\"dia\":\"Martes\",\"hora\":\"18:00\"}]}";
        Ver("Web: las 8 franjas sin repetir; pastoreo, no en martes", string.Join("|", ProgramaWeb.AEventos(ochoFranjas).Eventos.Where(e => e.Responsable == "SC").Select(e => e.DiaSemana[..2] + e.Turno[0])), "MiM|MiT|JuM|JuT|ViM|ViT|SáM|DoM");
        Ver("Web: medio día libre (sin elegir, el viernes por la mañana)", ProgramaWeb.MedioDiaLibre("") + "|" + ProgramaWeb.MedioDiaLibre("jueves tarde") + "|" + ProgramaWeb.MedioDiaLibre("Sábado mañana"), "Viernes mañana|Jueves tarde|Viernes mañana");
        Ver("Web: precursores, solo el miércoles o el sábado", string.Join("|", new[] { "Miércoles", "Jueves", "Sábado" }.Select(d => ProgramaWeb.AEventos("{\"version\":1,\"reuniones\":{\"precursores\":{\"dia\":\"" + d + "\",\"hora\":\"10:00\"}}}").Eventos.Count)), "1|0|1");
        Ver("Web: comidas, solo los días con la congregación", string.Join("|", ProgramaWeb.AEventos("{\"version\":1,\"comidas\":[{\"dia\":\"Jueves\",\"familia\":\"A\"},{\"dia\":\"Sábado\",\"familia\":\"B\"}]}", "", new[] { "Sábado" }).Eventos.Select(e => e.DiaSemana)), "Sábado");
        Ver("Archivos: nombres seguros", string.Join("|", ArchivosProgramaWeb.NombreSeguro("CON.pdf"), ArchivosProgramaWeb.NombreSeguro("a<b>:c.PDF"), ArchivosProgramaWeb.NombreSeguro("virus.exe") ?? "no", ArchivosProgramaWeb.NombreSeguro("C:\\x\\..\\S-21 G1.zip")), "archivo.pdf|a_b__c.pdf|no|S-21 G1.zip");
        Ver("Archivos: carpetas por tipo", string.Join("|", ArchivosProgramaWeb.Carpeta("s21-g3"), ArchivosProgramaWeb.Carpeta("s21-g03") ?? "no", ArchivosProgramaWeb.Carpeta("../x") ?? "no", ArchivosProgramaWeb.Carpeta("s88")), System.IO.Path.Combine("S-21", "G3") + "|no|no|S-88");
        Ver("Archivos: la S-61 es un tipo más", ArchivosProgramaWeb.Carpeta("s61") + " | " + ArchivosProgramaWeb.Resumen(new (string, string, long)[] { ("s21-g1", "a.pdf", 1), ("s21-g2", "b.pdf", 1), ("s61", "S-61.pdf", 1) }), "S-61 | S-21: 2 (2 grupos) · S-61: 1");
        Ver("Archivos: grupos de predicación", ArchivosProgramaWeb.Carpeta("grupos") + " | " + ArchivosProgramaWeb.Resumen(new (string, string, long)[] { ("grupos", "Grupos.pdf", 1), ("s61", "S-61.pdf", 1) }), "Grupos de predicación | S-61: 1 · Grupos de predicación: 1");
        string origenArchivos = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sccosmos_copiar_" + Guid.NewGuid().ToString("N"));
        string destinoArchivos = origenArchivos + "_destino";
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(origenArchivos, "S-21", "G1"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(origenArchivos, "S-61"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(origenArchivos, "S-21", "G1", "a.pdf"), "aaa");
        System.IO.File.WriteAllText(System.IO.Path.Combine(origenArchivos, "S-61", "S-61.pdf"), "s61");
        System.IO.File.WriteAllText(System.IO.Path.Combine(origenArchivos, "S-61", "llegando.subiendo"), "a medias");
        var primeraDescarga = ArchivosProgramaWeb.Copiar(origenArchivos, destinoArchivos);
        var segundaDescarga = ArchivosProgramaWeb.Copiar(origenArchivos, destinoArchivos);
        System.IO.File.WriteAllText(System.IO.Path.Combine(origenArchivos, "S-61", "S-61.pdf"), "otra versión");
        var terceraDescarga = ArchivosProgramaWeb.Copiar(origenArchivos, destinoArchivos);
        string descargados = string.Join(",", System.IO.Directory.GetFiles(destinoArchivos, "*", System.IO.SearchOption.AllDirectories)
            .Select(f => System.IO.Path.GetRelativePath(destinoArchivos, f)).OrderBy(f => f, StringComparer.Ordinal));
        System.IO.Directory.Delete(origenArchivos, true);
        System.IO.Directory.Delete(destinoArchivos, true);
        Ver("Archivos: descargar (con sus carpetas, sin lo que se está subiendo ni repetir lo igual)",
            $"{primeraDescarga} {segundaDescarga} {terceraDescarga} {descargados}",
            "(2, 0) (0, 2) (1, 1) " + string.Join(",", System.IO.Path.Combine("S-21", "G1", "a.pdf"), System.IO.Path.Combine("S-61", "S-61 (2).pdf"), System.IO.Path.Combine("S-61", "S-61.pdf")));
        Ver("Tareas: quién las ve y para quién son",
            string.Join("|",
                TareasConyuge.Visible(false, "Esposa", "SC"), TareasConyuge.Visible(true, "Esposa", "SC"), TareasConyuge.Visible(false, "", "Esposa"),
                TareasConyuge.ParaDe(false, "Esposa", "SC"), TareasConyuge.ParaDe(true, "SC", "SC"),
                TareasConyuge.Aplicar(TareasConyuge.Para.Conyuge, "SC", "SC"), TareasConyuge.Aplicar(TareasConyuge.Para.LosDos, "SC", "Esposa"), TareasConyuge.Aplicar(TareasConyuge.Para.Mi, "Esposa", "SC"),
                TareasConyuge.ClavePermiso("Esposa"), TareasConyuge.Permite(""), TareasConyuge.Permite("1")),
            "False|True|True|Conyuge|LosDos|(Esposa, False)|(Esposa, True)|(Esposa, False)|TareasVisiblesConyuge_Esposa|False|True");
        Ver("Tareas: aviso personalizado",
            string.Join("|",
                AvisosTarea.Texto(45), AvisosTarea.Texto(30240), AvisosTarea.Texto(1), AvisosTarea.Texto(4320), AvisosTarea.Texto(1440), AvisosTarea.Texto(-5),
                AvisosTarea.MinutosDe(3, 2), AvisosTarea.MinutosDe(0, 1), AvisosTarea.MinutosDe(53, 3), AvisosTarea.MinutosDe(52, 3),
                AvisosTarea.Descomponer(4320), AvisosTarea.Descomponer(90), AvisosTarea.EsDeLaLista(60), AvisosTarea.EsDeLaLista(45)),
            "45 minutos antes|3 semanas antes|1 minuto antes|3 días antes|1 día antes|Sin aviso|4320|-1|-1|524160|(3, 2)|(90, 0)|True|False");
        long raizEmergencia = Ficha("E1", "Persona de prueba de emergencia");
        Exec($"INSERT INTO Personas (Nombre, CongregacionCodigo, PersonaRaizId, MesHistorico) VALUES ('Persona de prueba de emergencia', 'E1', {raizEmergencia}, '2026-10')");
        int versionEmergencia = int.Parse(Texto("SELECT MAX(Id) FROM Personas"), CultureInfo.InvariantCulture);
        DatabaseHelper.GuardarEmergenciaPersona(versionEmergencia, " Ana (hija) ", " 600 111 222 ");
        Ver("Personas: contacto de emergencia en el registro raíz (también desde una versión del mes)",
            $"{DatabaseHelper.ObtenerEmergenciaPersona((int)raizEmergencia)} {DatabaseHelper.ObtenerEmergenciaPersona(versionEmergencia)} "
            + Texto($"SELECT COALESCE(ContactoEmergencia, '-') FROM Personas WHERE Id = {versionEmergencia}"),
            "(Ana (hija), 600 111 222) (Ana (hija), 600 111 222) -");
        DatabaseHelper.GuardarDireccion2Persona(versionEmergencia, " 2º B, escalera 1 ");
        Ver("Personas: la línea 2 de la dirección en el registro raíz (también desde una versión del mes; la dirección no cambia)",
            $"{DatabaseHelper.ObtenerDireccion2Persona((int)raizEmergencia)} | {DatabaseHelper.ObtenerDireccion2Persona(versionEmergencia)} | "
            + Texto($"SELECT COALESCE(Direccion2, '-') || ' ' || COALESCE(Direccion, '') FROM Personas WHERE Id = {versionEmergencia}"),
            "2º B, escalera 1 | 2º B, escalera 1 | - ");
        using (var conexionAnotaciones = new SqliteConnection(_cadena))
        {
            conexionAnotaciones.Open();
            const string sc = AnotacionesSemana.PerfilSC, esposa = AnotacionesSemana.PerfilEsposa;
            // Una semana con dos actividades (la asamblea del sábado y la del domingoAsamblea) y otra con una.
            long Actividad(string fecha, string actividad, string fechaAsamblea = "")
            {
                using var cmd = conexionAnotaciones.CreateCommand();
                cmd.CommandText = "INSERT INTO Semanas (FechaMartes, Actividad, FechaAsamblea) VALUES ($f, $a, $d); SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("$f", DateTime.Parse(fecha));
                cmd.Parameters.AddWithValue("$a", actividad);
                cmd.Parameters.AddWithValue("$d", fechaAsamblea);
                return (long)cmd.ExecuteScalar()!;
            }
            long sabadoAsamblea = Actividad("2031-03-04", "Asamblea de circuito", "Sábado 8 de marzo"), domingoAsamblea = Actividad("2031-03-04", "Asamblea de circuito", "Domingo 9 de marzo");
            long sola = Actividad("2031-03-11", "Vacaciones");
            // Las de antes (por la fecha del martes): la de la semana con dos, un archivo suyo, y la de una semana sin actividades.
            Exec("INSERT INTO AnotacionesSemana VALUES ('2031-03-04', 'SC', 'Compartida', '2026-12-01 10:00:00'), ('2031-03-18', 'SC', 'Sin semana', '2026-12-01 10:00:00')");
            Exec("INSERT INTO Documentos (Categoria, NombreArchivo) VALUES ('Anotaciones de la semana|2031-03-04|SC', 'mapa.pdf')");
            int pasadas = AnotacionesSemana.Migrar(conexionAnotaciones);
            Ver("Anotaciones de antes (por semana): pasan a cada actividad de su semana y su archivo, a la primera; la de una semana sin actividades espera",
                $"{pasadas} | {AnotacionesSemana.Leer(conexionAnotaciones, sabadoAsamblea, sc)} | {AnotacionesSemana.Leer(conexionAnotaciones, domingoAsamblea, sc)} | "
                + Texto("SELECT group_concat(Semana, ',') FROM AnotacionesSemana WHERE Semana LIKE '2031-%'") + " | "
                + (Texto("SELECT Categoria FROM Documentos WHERE NombreArchivo = 'mapa.pdf'") == AnotacionesSemana.CategoriaArchivos(sabadoAsamblea, sc)),
                "1 | Compartida | Compartida | 2031-03-18 | True");
            AnotacionesSemana.Guardar(conexionAnotaciones, sabadoAsamblea, sc, "  Llamar a los ancianos\nPreparar el discurso  ");
            AnotacionesSemana.Guardar(conexionAnotaciones, domingoAsamblea, sc, "");
            AnotacionesSemana.Guardar(conexionAnotaciones, sabadoAsamblea, esposa, "Visitar a la hermana");
            Ver("Anotaciones: cada actividad de la semana, las suyas (la del sábado no es la del domingoAsamblea), y por perfil",
                $"{AnotacionesSemana.Leer(conexionAnotaciones, sabadoAsamblea, sc)}|{AnotacionesSemana.Leer(conexionAnotaciones, domingoAsamblea, sc)}|{AnotacionesSemana.Leer(conexionAnotaciones, sabadoAsamblea, esposa)}|"
                + $"{AnotacionesSemana.Leer(conexionAnotaciones, domingoAsamblea, esposa)}|{AnotacionesSemana.Leer(conexionAnotaciones, sola, sc)}",
                "Llamar a los ancianos\nPreparar el discurso||Visitar a la hermana||");
            // De un dispositivo sin actualizar (por fecha) después de pasarlas: no pisa una más reciente; una posterior, sí.
            AnotacionesSemana.Guardar(conexionAnotaciones, sola, sc, "Vieja");
            Exec("INSERT INTO AnotacionesSemana VALUES ('2031-03-04', 'Esposa', 'Antigua', '2000-01-01 00:00:00'), ('2031-03-11', 'SC', 'De un móvil sin actualizar', '2099-01-01 00:00:00')");
            AnotacionesSemana.Migrar(conexionAnotaciones);
            Ver("Anotaciones de antes que llegan después: no pisan una más reciente (sí la ponen donde no hay); una posterior, sí",
                $"{AnotacionesSemana.Leer(conexionAnotaciones, sabadoAsamblea, esposa)} | {AnotacionesSemana.Leer(conexionAnotaciones, domingoAsamblea, esposa)} | {AnotacionesSemana.Leer(conexionAnotaciones, sola, sc)}",
                "Visitar a la hermana | Antigua | De un móvil sin actualizar");
            long vacia = AnotacionesSemana.ActividadParaAnotar(conexionAnotaciones, new DateTime(2031, 3, 25));
            Ver("Anotaciones: en una semana sin nada guardado se crea su fila (una sola vez); en otra, la primera actividad; sus nombres",
                $"{vacia == AnotacionesSemana.ActividadParaAnotar(conexionAnotaciones, new DateTime(2031, 3, 25))} {AnotacionesSemana.ActividadParaAnotar(conexionAnotaciones, new DateTime(2031, 3, 4)) == sabadoAsamblea} | "
                + string.Join(" / ", AnotacionesSemana.ActividadesDeLaSemana(conexionAnotaciones, new DateTime(2031, 3, 4)).Select(a => a.Nombre)) + " | "
                + AnotacionesSemana.NombreActividad("Visita", "Congregación Inventada", "Visita de SCS", ""),
                "True True | Asamblea de circuito · Sábado 8 de marzo / Asamblea de circuito · Domingo 9 de marzo | Visita de SCS · Congregación Inventada");
        }
        using (var conexionJw = new SqliteConnection(_cadena))
        {
            conexionJw.Open();
            Ver("JW Hub: sin estadísticas, Inicio sigue con los informes de SCCosmos",
                ResumenActividadInicio.Calcular(conexionJw, new DateTime(2026, 12, 3)).DeJwHub, false);

            EstadisticasJwHub.Mes Mes(string codigo, string mes, int publicadores, int aux, int cursos) =>
                new(codigo, mes, publicadores, 101.5, publicadores - 10, cursos, aux, aux * 15.0, 1, 12, 600, 3);

            var leidos = new[]
            {
                Mes("1001", "2026-10", 80, 3, 10), Mes("1002", "2026-10", 50, 1, 5),
                Mes("1001", "2026-09", 79, 5, 9), Mes("1002", "2026-09", 50, 2, 5),
                Mes("1001", "2026-08", 78, 0, 8)
            };
            int primera = EstadisticasJwHub.Guardar(conexionJw, leidos);
            int segunda = EstadisticasJwHub.Guardar(conexionJw, leidos);
            var resumen = ResumenActividadInicio.Calcular(conexionJw, new DateTime(2026, 12, 3));
            Ver("JW Hub: se guarda cada mes una vez (lo mismo, no) y en Inicio salen las del circuito: publicadores y cursos del último mes, media de auxiliares",
                string.Create(CultureInfo.InvariantCulture,
                    $"{primera} {segunda} | {resumen.DeJwHub} {resumen.MesReferencia:yyyy-MM} {resumen.Publicadores} {resumen.CursosBiblicos} {resumen.MediaAuxiliares:0.00} {resumen.MesesMediaAuxiliares} | "
                    + $"{EstadisticasJwHub.Leer(conexionJw, "1002").Count} {EstadisticasJwHub.Leer(conexionJw, "1001")[0].MesReferencia}"),
                "5 0 | True 2026-10 130 23 3.67 3 | 2 2026-10");
            var conNoviembre = EstadisticasJwHub.ResumenCircuito(leidos.Append(Mes("1001", "2026-11", 81, 9, 11)))!;
            Ver("JW Hub: un mes que solo tiene una congregación (las demás aún no han informado) no cuenta: el último completo",
                string.Create(CultureInfo.InvariantCulture,
                    $"{conNoviembre.Mes:yyyy-MM} {conNoviembre.Publicadores} {conNoviembre.CursosBiblicos} {conNoviembre.MediaAuxiliares:0.00} {conNoviembre.MesesMediaAuxiliares}"),
                "2026-10 130 23 3.67 3");
            using (var borrar = conexionJw.CreateCommand())
            {
                borrar.CommandText = "DELETE FROM EstadisticasJwHub";
                borrar.ExecuteNonQuery();
            }

            // La tarjeta de octubre de 2026 de una congregación, como la lee el móvil de JW Hub.
            EstadisticasJwHub.Dato D(string rotulo, double? valor) => new(rotulo, valor);
            var tarjeta = EstadisticasJwHub.DesdeTarjeta("1001", "Octubre de 2026",
                new[] { D("All Active Publishers", 68), D("Average Weekend Meeting Attendance", 68) },
                new[]
                {
                    new EstadisticasJwHub.Grupo("Publishers", new[] { D("Number of Reports", 50), D("Bible Studies", 4) }),
                    new EstadisticasJwHub.Grupo("Auxiliary Pioneers", new[] { D("Number of Reports", 3), D("Hours", 107), D("Bible Studies", 1) }),
                    new EstadisticasJwHub.Grupo("Regular Pioneers", new[] { D("Number of Reports", 14), D("Hours", 721), D("Bible Studies", 12) })
                });
            var enEspanol = EstadisticasJwHub.DesdeTarjeta("1001", "September 2026",
                new[] { D("Asistencia media del fin de semana", 66), D("Todos los publicadores activos", 69) },
                new[]
                {
                    new EstadisticasJwHub.Grupo("Precursores regulares", new[] { D("Informes", 14), D("Horas", 757), D("Cursos bíblicos", 10) }),
                    new EstadisticasJwHub.Grupo("Publicadores", new[] { D("Informes", 33), D("Cursos bíblicos", 2) }),
                    new EstadisticasJwHub.Grupo("Precursores auxiliares", new[] { D("Informes", 20), D("Horas", 405), D("Cursos bíblicos", 3) })
                });
            var porOrden = EstadisticasJwHub.DesdeTarjeta("1001", "agosto de 2026",
                new[] { D("?", 68), D("?", 59) },
                new[]
                {
                    new EstadisticasJwHub.Grupo("A", new[] { D("?", 52), D("?", 6) }),
                    new EstadisticasJwHub.Grupo("B", new[] { D("?", 2), D("?", 44), D("?", null) }),
                    new EstadisticasJwHub.Grupo("C", new[] { D("?", 13), D("?", 204.5), D("?", 7) })
                });
            Ver("JW Hub: la tarjeta de un mes, por sus rótulos (en inglés o en español, en cualquier orden) o, si no, por su orden",
                string.Join(" | ", new[] { tarjeta, enEspanol, porOrden }.Select(m => m is null ? "null" : string.Create(CultureInfo.InvariantCulture,
                    $"{m.MesReferencia} {m.Publicadores} {m.AsistenciaFinSemana} {m.PublicadoresInformes}/{m.PublicadoresCursos} {m.AuxiliaresInformes}/{m.AuxiliaresHoras}/{m.AuxiliaresCursos?.ToString() ?? "-"} {m.RegularesInformes}/{m.RegularesHoras}/{m.RegularesCursos} = {m.CursosBiblicos}")))
                + " | " + (EstadisticasJwHub.DesdeTarjeta("1001", "Resumen", Array.Empty<EstadisticasJwHub.Dato>(), Array.Empty<EstadisticasJwHub.Grupo>()) is null),
                "2026-10 68 68 50/4 3/107/1 14/721/12 = 17 | 2026-09 69 66 33/2 20/405/3 14/757/10 = 15 | 2026-08 68 59 52/6 2/44/- 13/204.5/7 = 13 | True");
        }
        long conMapa = Ficha("E1", "Persona de prueba con chincheta");
        long sinCambio = Ficha("E1", "Persona de prueba con la misma dirección");
        Exec($"UPDATE Personas SET Direccion = 'Calle Vieja 1', Latitud = 38.5, Longitud = -6.5 WHERE Id IN ({conMapa}, {sinCambio})");
        DatabaseHelper.GuardarDatosContacto(new[]
        {
            ((int)conMapa, (string)null, (string)null, "Calle Nueva 2", (string)null, (string)null),
            ((int)sinCambio, "600 000 000", (string)null, "Calle Vieja 1", (string)null, (string)null)
        });
        Ver("Contactos: con otra dirección, la chincheta se vuelve a buscar (coordenadas a 0); con la misma, no",
            Texto($"SELECT group_concat(Direccion || ' ' || Latitud || ' ' || Longitud, ' | ') FROM (SELECT * FROM Personas WHERE Id IN ({conMapa}, {sinCambio}) ORDER BY Id)"),
            "Calle Nueva 2 0.0 0.0 | Calle Vieja 1 38.5 -6.5");
        var t0 = new DateTime(2026, 11, 24, 16, 0, 0);
        var (cocheL1, cocheB1) = SCCosmos.Sincro.Coche.Aplicar(t0.AddMinutes(2), "SC", 64, 36344, null, null, new SCCosmos.Sincro.Coche.KmPuestos(187500, t0));
        var (cocheL2, cocheB2) = SCCosmos.Sincro.Coche.Aplicar(t0.AddMinutes(30), "SC", 60, 36400, cocheL1, cocheB1, new SCCosmos.Sincro.Coche.KmPuestos(187500, t0));
        var (cocheL3, cocheB3) = SCCosmos.Sincro.Coche.Aplicar(t0.AddDays(1), "Esposa", 58, 12, cocheL2, cocheB2, new SCCosmos.Sincro.Coche.KmPuestos(187500, t0));
        var (cocheL4, _) = SCCosmos.Sincro.Coche.Aplicar(t0.AddDays(2), "SC", null, 20, cocheL3, cocheB3, new SCCosmos.Sincro.Coche.KmPuestos(190000, t0.AddDays(1).AddHours(5)));
        var (cocheSinKm, _) = SCCosmos.Sincro.Coche.Aplicar(t0, "SC", 50, 100, null, null, null);
        Ver("Coche: km con el contador (puestos, avanza, averías borradas, puestos otra vez; sin km) y datos de las respuestas",
            $"{cocheL1.Km} {cocheL2.Km} {cocheL3.Km} {cocheL4.Km} {cocheL4.Combustible} {cocheSinKm.Km?.ToString() ?? "-"} "
            + $"{SCCosmos.Sincro.Coche.ContadorDe("7E8 04 41 31 8D F8")} {SCCosmos.Sincro.Coche.CombustibleDe("7E8 03 41 2F A4\r\r>")} {SCCosmos.Sincro.Coche.ContadorDe("NO DATA")?.ToString() ?? "-"}",
            "187500 187556 187568 190000 58 - 36344 64 -");
        // El otro móvil: tiene la última lectura (sincronizada) pero no la base, o ni siquiera la
        // lectura (sin km): sigue contando desde esa lectura, sin volver a los km puestos a mano.
        var cocheConfig = new Dictionary<string, string>
        {
            [SCCosmos.Sincro.Coche.ClaveLectura] = SCCosmos.Sincro.Coche.Json(cocheL2 with { Km = null, Cuando = t0.AddHours(2) }),
            [SCCosmos.Sincro.Coche.ClaveBase] = SCCosmos.Sincro.Coche.Json(cocheB2!)
        };
        Ver("Coche: el otro móvil sigue desde la última lectura (sin la base) y una lectura sin km se completa con la base",
            $"{SCCosmos.Sincro.Coche.Aplicar(t0.AddMinutes(40), "Esposa", 59, 36420, cocheL2, null, new SCCosmos.Sincro.Coche.KmPuestos(187500, t0)).Lectura.Km} "
            + $"{SCCosmos.Sincro.Coche.Aplicar(t0.AddMinutes(40), "Esposa", 59, 36420, cocheL2, null, null).Lectura.Km} "
            + $"{SCCosmos.Sincro.Coche.Aplicar(t0.AddMinutes(40), "Esposa", 59, 36420, cocheL2, cocheB2, null).Lectura.Km} "
            + $"{SCCosmos.Sincro.Coche.Ultima(clave => cocheConfig.TryGetValue(clave, out string? valor) ? valor : "")?.Km}",
            "187576 187576 187576 187556");
        var ajustesCoche = AjustesAvisos.Leer(clave => clave == "Avisos_Combustible" ? "0|20" : "");
        Ver("Coche: reserva (por debajo del mínimo de Avisos) y sus ajustes",
            string.Join("|",
                SCCosmos.Sincro.Coche.EnReserva(cocheL2, 61), SCCosmos.Sincro.Coche.EnReserva(cocheL2, 60),
                SCCosmos.Sincro.Coche.TextoWidget(cocheL2, t0.AddHours(3), 61).Datos,
                SCCosmos.Sincro.Coche.Texto(cocheL2, t0.AddHours(3), "Adán", "Eva", 61).Datos,
                $"{ajustesCoche.CombustibleActivo} {ajustesCoche.CombustibleMinimo}",
                $"{new AjustesAvisos().CombustibleActivo} {new AjustesAvisos().CombustibleMinimo}",
                ajustesCoche.Valores().First(v => v.Clave == "Avisos_Combustible").Valor),
            "True|False|60 % (reserva) · 187.556 km|60 % de combustible (reserva) · 187.556 km|False 20|True 15|0|20");
        Ver("Coche: en Configuración (JSON) y el texto de Inicio",
            string.Join("|",
                SCCosmos.Sincro.Coche.LecturaDe(SCCosmos.Sincro.Coche.Json(cocheL2)) == cocheL2,
                SCCosmos.Sincro.Coche.BaseDe(SCCosmos.Sincro.Coche.Json(cocheB3!)) == cocheB3,
                SCCosmos.Sincro.Coche.KmPuestosDe("{\"km\":190000,\"cuando\":\"2026-11-25T21:00:00\"}") == new SCCosmos.Sincro.Coche.KmPuestos(190000, t0.AddDays(1).AddHours(5)),
                SCCosmos.Sincro.Coche.LecturaDe("basura") is null,
                SCCosmos.Sincro.Coche.Texto(cocheL2, t0.AddHours(3), "Adán", "Eva"),
                SCCosmos.Sincro.Coche.Texto(cocheL3, t0.AddDays(2), "Adán", "Eva"),
                SCCosmos.Sincro.Coche.Texto(cocheSinKm with { Contador = 65535 }, t0, "Adán", ""),
                SCCosmos.Sincro.Coche.TextoWidget(cocheL2, t0.AddHours(3)),
                SCCosmos.Sincro.Coche.TextoWidget(cocheSinKm with { Cuando = t0.AddHours(-7) }, t0.AddDays(5))),
            "True|True|True|True|(60 % de combustible · 187.556 km, Leído hoy a las 16:30 (Adán))|(58 % de combustible · 187.568 km, Leído ayer a las 16:00 (Eva))"
            + "|(50 % de combustible · faltan los km del cuentakilómetros (el contador del coche ha llegado a su tope: vuelve a poner los km), Leído hoy a las 16:00 (Adán))"
            + "|(60 % · 187.556 km, hoy, 16:30)|(50 % · faltan los km, 24/11, 9:00)");
        string Coche(string peticion, string recibido) =>
            PruebaCoche.Leer(PruebaCoche.Ordenes.First(o => o.Peticion == peticion), recibido).Texto;
        Ver("Coche: lo que responde por el OBDLink",
            string.Join("|",
                Coche("012F", "7E8 03 41 2F 9E \r\r>"), Coche("01A6", "SEARCHING...\r7E8 06 41 A6 00 12 D6 87\r\r>"),
                Coche("2203BC", "7E8 07 62 03 BC 07 5B CD 15"), Coche("22043B", "7E8 05 62 04 3B 00 7D"), Coche("22040F", "7E8 05 62 04 0F 00 3E"),
                Coche("220227", "7E8 03 7F 22 31"), Coche("22F4A6", "NO DATA\r\r>"), Coche("012F", "UNABLE TO CONNECT\r\r>"), Coche("01A6", "7E8 03 41 A6 00"),
                Coche("012F", "7E9 03 7F 01 12\r7E8 03 41 2F FF"), Coche("012F", "41 2F 80"), Coche("012F", "18 DA F1 10 03 41 2F 9E"),
                PruebaCoche.TextoPids(PruebaCoche.PidsSoportados("0120", "7E8 06 41 20 80 02 00 01")), PruebaCoche.Protocolo("A6\r\r>"),
                PruebaCoche.Linea(PruebaCoche.Ordenes[0], "7E8 03 41 2F 9E\r7E9 03 7F 01 12")),
            "62 %|123.456,7 km|123.456,8 km|1.648 km|35,3 l|no lo tiene|nadie responde|error de comunicación (UNABLE TO CONNECT)|respuesta corta|100 %|50 %|62 %|21 2F|A6 (CAN 11 bits a 500 kbit/s)|✓ Estándar (01 2F): 62 % [7E8 03 41 2F 9E | 7E9 03 7F 01 12]");
        Ver("Enlace: dirección, código y versión para el correo", ProgramaWeb.Enlace("https://pc.ts.net/", "abc") + " " + ProgramaWeb.EnlaceHtml("https://pc.ts.net/programa/abc"), "https://pc.ts.net/programa/abc <a href=\"https://pc.ts.net/programa/abc\">https://pc.ts.net/programa/abc</a>");
        Ver("Web: días de comida guardados", string.Join("|", ProgramaWeb.DiasComida("").Length, ProgramaWeb.DiasComida("Ninguno").Length, ProgramaWeb.TextoDiasComida(ProgramaWeb.DiasComida("sabado, Jueves"))), "5|0|Jueves,Sábado");
        Ver("Web: en el medio día libre no va nadie con ellos", string.Join("|", ProgramaWeb.AEventos(envioWeb, "Miércoles mañana").Eventos.Where(e => e.DiaSemana == "Miércoles" && e.TipoActividad == "Predicación").Select(e => $"{e.Hora} [{e.Responsable}] {e.Notas}")), "10:00 [] Medio día libre");
        Ver("Web: hora y día de la congregación", ProgramaWeb.Hora("19:30h") + " " + ProgramaWeb.Dia("sabado"), "19:30 Sábado");
        Ver("Comidas: resumen para la tabla de Circuito",
            string.Join("|", new[] { "", "Ninguno", "sabado,Jueves" }.Select(g => ProgramaWeb.ResumenDiasComida(ProgramaWeb.DiasComida(g)))),
            "Todos|Ninguno|Jue, Sáb");
        Ver("Comidas: las de la congregación o, sin elegir, las de Configuración",
            string.Join("|",
                string.Join(",", ProgramaWeb.DiasComidaDe("C1", c => c == ProgramaWeb.ClaveDiasComida ? "Jueves" : "")),
                string.Join(",", ProgramaWeb.DiasComidaDe("C1", c => c == ProgramaWeb.ClaveDiasComida ? "Jueves" : c == ProgramaWeb.ClaveDiasComidaCongregacion("C1") ? "Viernes,Domingo" : "")),
                ProgramaWeb.DiasComidaDe("C1", c => c == ProgramaWeb.ClaveDiasComida ? "Jueves" : "Ninguno").Length),
            "Jueves|Viernes,Domingo|0");

        // Aviso en el móvil al pulsar «Enviar»: cuándo y con cuántos archivos; el texto de la notificación.
        Ver("Enviado: ida y vuelta (y lo que no se entiende)",
            $"{ProgramaWeb.LeerEnviado(ProgramaWeb.TextoEnviado(new DateTime(2026, 11, 18, 10, 30, 5), 5))} {ProgramaWeb.LeerEnviado("2026-11-18T10:30:05")?.Archivos} {ProgramaWeb.LeerEnviado("") is null} {ProgramaWeb.LeerEnviado("ayer|3") is null}",
            $"{(new DateTime(2026, 11, 18, 10, 30, 5), 5)} 0 True True");
        Ver("Enviado: la notificación",
            string.Join(" / ",
                ProgramaWeb.AvisoEnviado("Navalmoral", "2026-12", 5, false).Titulo,
                ProgramaWeb.AvisoEnviado("Navalmoral", "2026-12", 5, false).Texto,
                ProgramaWeb.AvisoEnviado("Navalmoral", "2027-01", 1, true).Texto,
                ProgramaWeb.AvisoEnviado("Navalmoral", "2027-01", 0, false).Texto),
            "Programa recibido: Navalmoral / Los ancianos han enviado el programa de la visita de diciembre de 2026, con 5 archivos."
            + " / Los ancianos han vuelto a enviar el programa de la visita de enero de 2027, con 1 archivo."
            + " / Los ancianos han enviado el programa de la visita de enero de 2027.");

        // Enlaces enviados con la dirección de un servidor anterior: a la página del servidor elegido.
        Ver("Redirección: solo lo que llega por otra dirección, nunca en el propio servidor ni sin servidor elegido",
            string.Join("|",
                ProgramaWeb.DestinoRedireccion("pc-viejo.tail.ts.net", "https://pc-nuevo.tail.ts.net", "https://pc-viejo.tail.ts.net") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("PC-NUEVO.tail.ts.net:443", "https://pc-nuevo.tail.ts.net", "") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("localhost:47320", "https://pc-nuevo.tail.ts.net", "") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("127.0.0.1:47320", "https://pc-nuevo.tail.ts.net", "") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("pc-viejo.tail.ts.net", "", "") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("otro.dominio.es", "https://pc-nuevo.tail.ts.net", "https://pc-nuevo.tail.ts.net") ?? "aquí",
                ProgramaWeb.DestinoRedireccion("", "https://pc-nuevo.tail.ts.net", "") ?? "aquí"),
            "https://pc-nuevo.tail.ts.net|aquí|aquí|aquí|aquí|aquí|aquí");

        // El servidor del formulario: solo /programa/{código}, y solo con un código que exista.
        string codigoPrueba = ProgramaWeb.NuevoCodigo();
        string recibidoPrueba = "";
        string carpetaPrueba = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sccosmos_archivos_" + Guid.NewGuid().ToString("N"));
        using (var servidor = new ServidorProgramaWeb(
                   47399,
                   c => c == codigoPrueba ? "{\"codigo\":\"x\"}" : null,
                   (c, json) => { recibidoPrueba = json; return true; },
                   "<html><script>window.VISITA = /*VISITA*/null;</script></html>",
                   c => c == codigoPrueba ? carpetaPrueba : null))
        {
            servidor.Redireccion = host => ProgramaWeb.DestinoRedireccion(host, "https://pc-nuevo.tail.ts.net", "");
            servidor.Estado = c => c == codigoPrueba ? "{\"enviado\":\"2026-11-18T10:30:00|2\"}" : null;
            servidor.Lugares = (c, q, s, _) => Task.FromResult<string?>(c == codigoPrueba && q != "nada" ? $"[{{\"id\":\"x\",\"texto\":\"{q}|{s}\"}}]" : null);
            servidor.Lugar = (c, id, s, _) => Task.FromResult<string?>(c == codigoPrueba ? $"{{\"lat\":1,\"lon\":2,\"direccion\":\"{id}|{s}\"}}" : null);
            servidor.Iniciar();
            using var http = new System.Net.Http.HttpClient { BaseAddress = new Uri("http://127.0.0.1:47399") };

            using var sinSeguir = new System.Net.Http.HttpClient(new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri("http://127.0.0.1:47399") };
            using var antigua = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, "/programa/" + codigoPrueba);
            antigua.Headers.Host = "pc-viejo.tail.ts.net";
            var redirigida = sinSeguir.SendAsync(antigua).Result;
            Ver("Servidor: enlace con la dirección antigua, al servidor elegido",
                $"{(int)redirigida.StatusCode} {redirigida.Headers.Location} {redirigida.Headers.CacheControl?.NoStore}",
                $"302 https://pc-nuevo.tail.ts.net/programa/{codigoPrueba} True");
            var pagina = http.GetAsync("/programa/" + codigoPrueba).Result;
            Ver("Servidor: la página, con los datos de la visita", (int)pagina.StatusCode + " " + pagina.Content.ReadAsStringAsync().Result.Contains("window.VISITA = {\"codigo\":\"x\"};"), "200 True");
            Ver("Servidor: código que no existe", (int)http.GetAsync("/programa/" + ProgramaWeb.NuevoCodigo()).Result.StatusCode, 404);
            Ver("Servidor: direcciones con Google a través del PC (lo escrito y la sesión, decodificados)",
                $"{http.GetStringAsync("/programa/" + codigoPrueba + "/lugares?q=" + Uri.EscapeDataString("calle la fuente 4") + "&s=sesion-1234").Result} "
                + $"{http.GetStringAsync("/programa/" + codigoPrueba + "/lugar?id=ChIJ_abc&s=sesion-1234").Result}",
                "[{\"id\":\"x\",\"texto\":\"calle la fuente 4|sesion-1234\"}] {\"lat\":1,\"lon\":2,\"direccion\":\"ChIJ_abc|sesion-1234\"}");
            Ver("Servidor: sin respuesta de Google, 503 (la página sigue con OpenStreetMap)",
                $"{(int)http.GetAsync("/programa/" + codigoPrueba + "/lugares?q=nada&s=sesion-1234").Result.StatusCode} {(int)http.GetAsync("/programa/" + ProgramaWeb.NuevoCodigo() + "/lugar?id=ChIJ_abc&s=sesion-1234").Result.StatusCode}",
                "503 503");
            var estadoEnvio = http.GetAsync("/programa/" + codigoPrueba + "/estado").Result;
            Ver("Servidor: cuándo se envió, para el móvil (y nada con otro código)",
                $"{(int)estadoEnvio.StatusCode} {estadoEnvio.Content.ReadAsStringAsync().Result} {(int)http.GetAsync("/programa/" + ProgramaWeb.NuevoCodigo() + "/estado").Result.StatusCode}",
                "200 {\"enviado\":\"2026-11-18T10:30:00|2\"} 404");
            Ver("Servidor: otra ruta", (int)http.GetAsync("/admin").Result.StatusCode, 404);
            var envio = http.PostAsync("/programa/" + codigoPrueba, new System.Net.Http.StringContent("{\"version\":1}", System.Text.Encoding.UTF8, "application/json")).Result;
            Ver("Servidor: envío guardado", (int)envio.StatusCode + " " + recibidoPrueba, "200 {\"version\":1}");
            var seguido = http.PostAsync("/programa/" + codigoPrueba, new System.Net.Http.StringContent("{\"version\":1}", System.Text.Encoding.UTF8, "application/json")).Result;
            Ver("Servidor: otro envío seguido, a esperar", (int)seguido.StatusCode, 429);

            // Archivos: cada tipo a su carpeta (la S-21, por grupos), solo documentos y sin salir de la carpeta.
            string baseArchivos = "/programa/" + codigoPrueba + "/archivos/";
            string tarjeta = System.IO.Path.Combine(carpetaPrueba, "S-21", "G2", "Tarjeta Pérez.pdf");
            var subida = http.PutAsync(baseArchivos + "s21-g2/" + Uri.EscapeDataString("Tarjeta Pérez.pdf"), new System.Net.Http.ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 prueba"))).Result;
            Ver("Servidor: archivo subido a su grupo", (int)subida.StatusCode + " " + System.IO.File.Exists(tarjeta), "200 True");
            http.PutAsync(baseArchivos + "s21-g2/" + Uri.EscapeDataString("Tarjeta Pérez.pdf"), new System.Net.Http.ByteArrayContent(new byte[] { 37, 80 })).Wait();
            Ver("Servidor: mismo nombre, no se pisa", System.IO.File.Exists(System.IO.Path.Combine(carpetaPrueba, "S-21", "G2", "Tarjeta Pérez (2).pdf")), true);
            string listaSubidos = http.GetStringAsync(baseArchivos.TrimEnd('/')).Result;
            Ver("Servidor: lista de lo subido", listaSubidos.Contains("\"tipo\":\"s21-g2\"") && listaSubidos.Contains("(2).pdf"), true);
            Ver("Servidor: tipo de archivo no admitido", (int)http.PutAsync(baseArchivos + "otros/virus.exe", new System.Net.Http.ByteArrayContent(new byte[] { 1 })).Result.StatusCode, 415);
            var fuera = http.PutAsync(baseArchivos + "otros/" + Uri.EscapeDataString("../../fuera.pdf"), new System.Net.Http.ByteArrayContent(new byte[] { 1 })).Result;
            Ver("Servidor: nombre con ruta, dentro de su carpeta", (int)fuera.StatusCode + " " + System.IO.File.Exists(System.IO.Path.Combine(carpetaPrueba, "Otros", "fuera.pdf")), "200 True");
            Ver("Servidor: tipo inventado", (int)http.PutAsync(baseArchivos + "s21-g99/x.pdf", new System.Net.Http.ByteArrayContent(new byte[] { 1 })).Result.StatusCode, 404);
            var quitada = http.DeleteAsync(baseArchivos + "s21-g2/" + Uri.EscapeDataString("Tarjeta Pérez.pdf")).Result;
            Ver("Servidor: quitar un archivo", (int)quitada.StatusCode + " " + System.IO.File.Exists(tarjeta), "200 False");
            Ver("Servidor: archivos de un código que no existe", (int)http.GetAsync("/programa/" + ProgramaWeb.NuevoCodigo() + "/archivos").Result.StatusCode, 404);

            // Desde el formulario (sin firma): los ancianos descargan lo que han subido; basta el
            // código del enlace, como para subirlo. Llega con su nombre.
            servidor.ClaveDescarga = () => "clave-de-sincronizacion";
            var sinFirma = http.GetAsync(baseArchivos + "otros/fuera.pdf").Result;
            Ver("Servidor: descargar desde el formulario (sin firma), con su nombre",
                $"{(int)sinFirma.StatusCode} {sinFirma.Content.Headers.ContentDisposition?.FileNameStar} {sinFirma.Content.ReadAsByteArrayAsync().Result.Length}",
                "200 fuera.pdf 1");

            // Desde otro PC del usuario: firmada con la clave de sincronización (una firma mala, no).
            var firmaMala = http.GetAsync(baseArchivos + "otros/fuera.pdf?h=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() + "&f=mala").Result;
            string destinoDescarga = carpetaPrueba + "_descarga";
            var primeraDeOtroPc = ArchivosProgramaWeb.DescargarAsync(http, "http://127.0.0.1:47399", codigoPrueba, "clave-de-sincronizacion", destinoDescarga, CancellationToken.None).Result;
            var segundaDeOtroPc = ArchivosProgramaWeb.DescargarAsync(http, "http://127.0.0.1:47399", codigoPrueba, "clave-de-sincronizacion", destinoDescarga, CancellationToken.None).Result;
            string conOtraClave;
            try
            {
                ArchivosProgramaWeb.DescargarAsync(http, "http://127.0.0.1:47399", codigoPrueba, "otra-clave", carpetaPrueba + "_mala", CancellationToken.None).Wait();
                conOtraClave = "descargó";
            }
            catch (AggregateException ex)
            {
                conOtraClave = ex.InnerException?.GetType().Name ?? "?";
            }
            long haceDiezMinutos = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
            var caducada = http.GetAsync(baseArchivos + "otros/fuera.pdf?h=" + haceDiezMinutos + "&f="
                + ArchivosProgramaWeb.FirmaDescarga("clave-de-sincronizacion", codigoPrueba, "otros", "fuera.pdf", haceDiezMinutos)).Result;
            Ver("Servidor: descargar desde otro PC (firma mala, con la clave, otra vez, con otra clave y caducada)",
                $"{(int)firmaMala.StatusCode} {primeraDeOtroPc} {segundaDeOtroPc} {conOtraClave} {(int)caducada.StatusCode} "
                + $"{System.IO.File.Exists(System.IO.Path.Combine(destinoDescarga, "Otros", "fuera.pdf"))} {System.IO.File.Exists(System.IO.Path.Combine(destinoDescarga, "S-21", "G2", "Tarjeta Pérez (2).pdf"))}",
                "403 (2, 0) (0, 2) UnauthorizedAccessException 403 True True");
            try { System.IO.Directory.Delete(destinoDescarga, true); } catch { }
        }

        try { System.IO.Directory.Delete(carpetaPrueba, true); } catch { }
    }

    // El formulario con contraseña y entre varios (datos inventados): sin ella no se ve ni se guarda
    // nada; con ella, cada página manda solo lo cambiado y las demás lo reciben en cuanto llega.
    private static void FormularioEntreVarios()
    {
        Ver("Cambios por dato: una comida que no estaba se crea; un elemento por su «_id» se cambia, se quita o no se repite; «version» no se toca",
            string.Concat(new[]
            {
                "{\"version\":1,\"pastoreo\":[{\"_id\":\"a1\",\"nombre\":\"Uno\"},{\"_id\":\"a2\",\"nombre\":\"Dos\"}]}"
            }.Select(json =>
            {
                var datos = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(json)!;
                var cambios = (System.Text.Json.Nodes.JsonArray)System.Text.Json.Nodes.JsonNode.Parse(
                    "[{\"poner\":[\"comidas\",{\"k\":\"dia\",\"v\":\"Viernes\"},\"familia\"],\"valor\":\"Familia Ficticia\"}," +
                    "{\"poner\":[\"pastoreo\",{\"k\":\"_id\",\"v\":\"a1\"},\"hora\"],\"valor\":\"18:00\"}," +
                    "{\"quitar\":[\"pastoreo\"],\"k\":\"_id\",\"v\":\"a2\"}," +
                    "{\"anadir\":[\"pastoreo\"],\"valor\":{\"_id\":\"a1\",\"nombre\":\"Uno bis\",\"hora\":\"19:00\"}}," +
                    "{\"poner\":[\"pastoreo\",{\"k\":\"_id\",\"v\":\"zz\"},\"hora\"],\"valor\":\"10:00\"}," +
                    "{\"poner\":[\"version\"],\"valor\":7}]")!;
                int aplicados = ProgramaWebCambios.Aplicar(datos, cambios);
                return $"{aplicados} {datos.ToJsonString()}";
            })),
            "4 {\"version\":1,\"pastoreo\":[{\"_id\":\"a1\",\"nombre\":\"Uno bis\",\"hora\":\"19:00\"}],\"comidas\":[{\"dia\":\"Viernes\",\"familia\":\"Familia Ficticia\"}]}");
        Ver("Contraseña: seis cifras; se acepta con espacios; la marca depende del código y de la contraseña",
            $"{ProgramaWebCambios.ContrasenaValida(ProgramaWebCambios.NuevaContrasena())} {ProgramaWebCambios.ContrasenaCorrecta("123 456", "123456")} {ProgramaWebCambios.ContrasenaCorrecta("123457", "123456")} "
            + $"{ProgramaWebCambios.MarcaAcceso("codigo-a", "123456") == ProgramaWebCambios.MarcaAcceso("codigo-a", "123456")} {ProgramaWebCambios.MarcaAcceso("codigo-a", "123456") == ProgramaWebCambios.MarcaAcceso("codigo-b", "123456")}",
            "True True False True False");

        string codigo = ProgramaWeb.NuevoCodigo();
        string carpeta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sccosmos_varios_" + Guid.NewGuid().ToString("N"));
        var envios = new List<string>();
        using var servidor = new ServidorProgramaWeb(
            47398,
            c => c == codigo ? "{\"codigo\":\"x\"}" : null,
            (c, json) => { lock (envios) envios.Add(json); return true; },
            "<html><script>window.VISITA = /*VISITA*/null; window.BORRADOR = /*BORRADOR*/null;</script></html>",
            c => c == codigo ? carpeta : null)
        {
            Contrasena = c => c == codigo ? "123456" : null,
            Borrador = c => c == codigo ? "{\"version\":1,\"comidas\":[{\"dia\":\"Jueves\",\"familia\":\"Familia Inventada\"}],\"pastoreo\":[{\"nombre\":\"Ana Ficticia\"}]}" : null
        };
        servidor.Iniciar();
        using var http = new System.Net.Http.HttpClient { BaseAddress = new Uri("http://127.0.0.1:47398"), Timeout = TimeSpan.FromSeconds(30) };
        string raiz = "/programa/" + codigo;
        System.Net.Http.StringContent Json(string texto) => new(texto, System.Text.Encoding.UTF8, "application/json");

        string sinMarca = http.GetStringAsync(raiz).Result;
        Ver("Contraseña: sin ella, la página solo la pide (nada de la visita) y no se lee ni se guarda nada",
            $"{sinMarca.Contains("{\"bloqueado\":true}")} {sinMarca.Contains("\"codigo\":\"x\"")} "
            + $"{(int)http.GetAsync(raiz + "/cambios?v=&c=a").Result.StatusCode} {(int)http.PostAsync(raiz + "/cambios", Json("{\"cambios\":[]}")).Result.StatusCode} "
            + $"{(int)http.GetAsync(raiz + "/archivos").Result.StatusCode} {(int)http.PostAsync(raiz, Json("{\"version\":1}")).Result.StatusCode}",
            "True False 403 403 403 403");

        var mala = http.PostAsync(raiz + "/entrar", Json("{\"contrasena\":\"111111\"}")).Result;
        var buena = http.PostAsync(raiz + "/entrar", Json("{\"contrasena\":\"123 456\"}")).Result;
        string cookie = buena.Headers.TryGetValues("Set-Cookie", out var valores) ? valores.First() : "";
        Ver("Contraseña: mal, no; bien, deja la marca solo para este enlace (90 días, solo para el servidor)",
            $"{(int)mala.StatusCode} {(int)buena.StatusCode} {cookie.Contains("Path=" + raiz + ";")} {cookie.Contains("HttpOnly")} {cookie.Contains("Max-Age=7776000")}",
            "403 200 True True True");

        using var conMarca = new System.Net.Http.HttpClient { BaseAddress = new Uri("http://127.0.0.1:47398"), Timeout = TimeSpan.FromSeconds(30) };
        conMarca.DefaultRequestHeaders.Add("Cookie", cookie.Split(';')[0]);
        string pagina = conMarca.GetStringAsync(raiz).Result;
        var primera = System.Text.Json.Nodes.JsonNode.Parse(conMarca.GetStringAsync(raiz + "/cambios?v=&c=pagina-a").Result)!;
        string version = primera["v"]!.GetValue<string>();
        Ver("Con la contraseña: la página con la visita y lo guardado; lo de antes, con su «_id»",
            $"{pagina.Contains("window.VISITA = {\"codigo\":\"x\"}")} {pagina.Contains("window.BORRADOR = {\"v\":")} {primera["datos"]!["pastoreo"]![0]!["_id"]!.GetValue<string>().Length}",
            "True True 12");

        // Una página espera; otra cambia un teléfono y añade un asunto: la primera lo recibe enseguida.
        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var espera = conMarca.GetStringAsync(raiz + "/cambios?v=" + Uri.EscapeDataString(version) + "&c=pagina-a");
        Thread.Sleep(400);
        var cambio = conMarca.PostAsync(raiz + "/cambios", Json(
            "{\"c\":\"pagina-b\",\"n\":\"Pedro Inventado\",\"cambios\":[" +
            "{\"poner\":[\"comidas\",{\"k\":\"dia\",\"v\":\"Jueves\"},\"telefono\"],\"valor\":\"600000000\"}," +
            "{\"anadir\":[\"asuntos\"],\"valor\":{\"_id\":\"x1\",\"texto\":\"Un asunto inventado\",\"propone\":\"\"}}]}")).Result;
        var recibido = System.Text.Json.Nodes.JsonNode.Parse(espera.Result)!;
        long tardo = reloj.ElapsedMilliseconds;
        var comida = recibido["datos"]!["comidas"]![0]!;
        string ultimoEnvio;
        lock (envios) ultimoEnvio = envios.Last();
        Ver("Entre varios: lo cambiado por otra página llega enseguida (sin perder lo que había), con quién está; se guarda como borrador",
            $"{(int)cambio.StatusCode} {tardo < 5000} {recibido["v"]!.GetValue<string>() != version} {comida["familia"]} {comida["telefono"]} {recibido["datos"]!["asuntos"]![0]!["texto"]} "
            + $"{recibido["presentes"]!.ToJsonString()} {ultimoEnvio.Contains("\"borrador\":true")} {ultimoEnvio.Contains("600000000")}",
            "200 True True Familia Inventada 600000000 Un asunto inventado [{\"n\":\"Pedro Inventado\",\"d\":\"\"}] True True");

        conMarca.PostAsync(raiz + "/presencia", Json("{\"c\":\"pagina-b\",\"n\":\"Pedro Inventado\",\"d\":\"c:Jueves|Comida del jueves\"}")).Wait();
        string quien = System.Text.Json.Nodes.JsonNode.Parse(conMarca.GetStringAsync(raiz + "/cambios?v=&c=pagina-a").Result)!["presentes"]!.ToJsonString();
        conMarca.PostAsync(raiz + "/presencia", Json("{\"c\":\"pagina-b\",\"salir\":true}")).Wait();
        string sinNadie = System.Text.Json.Nodes.JsonNode.Parse(conMarca.GetStringAsync(raiz + "/cambios?v=&c=pagina-a").Result)!["presentes"]!.ToJsonString();
        var enviar = conMarca.PostAsync(raiz + "/enviar", Json("{\"c\":\"pagina-a\",\"n\":\"Ana\"}")).Result;
        lock (envios) ultimoEnvio = envios.Last();
        Ver("Entre varios: por dónde va cada uno, quien se va deja de estar, y «Enviar» lo deja terminado (sin marca de borrador)",
            $"{quien} {sinNadie} {(int)enviar.StatusCode} {ultimoEnvio.Contains("borrador")} {ultimoEnvio.Contains("Un asunto inventado")}",
            "[{\"n\":\"Pedro Inventado\",\"d\":\"c:Jueves|Comida del jueves\"}] [] 200 False True");

        for (int i = 0; i < 10; i++)
        {
            http.PostAsync(raiz + "/entrar", Json("{\"contrasena\":\"000000\"}")).Wait();
        }
        Ver("Contraseña: a los diez fallos, a esperar (aunque luego sea la buena)",
            (int)http.PostAsync(raiz + "/entrar", Json("{\"contrasena\":\"123456\"}")).Result.StatusCode, 429);

        try { System.IO.Directory.Delete(carpeta, true); } catch { }
    }

    // Descargar lo de los ancianos desde otro PC, con el formulario con contraseña (como el de verdad):
    // apagado, no contesta; en cuanto se enciende, se descarga. Con otra clave o sin firma, nada.
    private static void ArchivosDeOtroPcConContrasena()
    {
        const string direccion = "http://127.0.0.1:47397", clave = "clave-de-sincronizacion";
        string codigo = ProgramaWeb.NuevoCodigo();
        string carpeta = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sccosmos_otro_pc_" + Guid.NewGuid().ToString("N"));
        string destino = carpeta + "_descarga";
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(carpeta, "S-88"));
        System.IO.File.WriteAllText(System.IO.Path.Combine(carpeta, "S-88", "S-88 inventado.pdf"), "%PDF-1.4 prueba");

        using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        string Descargar(string conClave)
        {
            try
            {
                return ArchivosProgramaWeb.DescargarAsync(http, direccion, codigo, conClave, destino, CancellationToken.None).GetAwaiter().GetResult().ToString();
            }
            catch (Exception ex)
            {
                return ex.GetType().Name + (ex is System.Net.Http.HttpRequestException { StatusCode: { } estado } ? " " + (int)estado : "");
            }
        }

        string apagado = Descargar(clave);

        using (var servidor = new ServidorProgramaWeb(
                   47397,
                   c => c == codigo ? "{\"codigo\":\"x\"}" : null,
                   (_, _) => true,
                   "<html></html>",
                   c => c == codigo ? carpeta : null)
               {
                   Contrasena = c => c == codigo ? "123456" : null,
                   ClaveDescarga = () => clave
               })
        {
            servidor.Iniciar();

            Ver("Archivos de otro PC con contraseña: apagado no contesta; encendido, se descargan (y no se repiten); con otra clave, no",
                $"{apagado} | {Descargar(clave)} {Descargar(clave)} {System.IO.File.Exists(System.IO.Path.Combine(destino, "S-88", "S-88 inventado.pdf"))} | {Descargar("otra-clave")}",
                "HttpRequestException | (1, 0) (0, 1) True | UnauthorizedAccessException");

            string lista = direccion + "/programa/" + codigo + "/archivos";
            long ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Ver("Archivos de otro PC con contraseña: la lista, solo con la firma buena (sin firma, inventada o la de un archivo, no)",
                $"{(int)http.GetAsync(lista).Result.StatusCode} {(int)http.GetAsync(lista + "?h=1").Result.StatusCode} "
                + $"{(int)http.GetAsync($"{lista}?h={ahora}&f=mala").Result.StatusCode} "
                + $"{(int)http.GetAsync($"{lista}?h={ahora}&f={ArchivosProgramaWeb.FirmaDescarga(clave, codigo, "s88", "S-88 inventado.pdf", ahora)}").Result.StatusCode}",
                "403 403 403 403");
        }

        try { System.IO.Directory.Delete(carpeta, true); System.IO.Directory.Delete(destino, true); } catch { }
    }

    // Ajustes de la página Avisos: sin nada guardado, lo de siempre; ida y vuelta; el día de quedar con el CCA.
    private static void AjustesDeAvisos()
    {
        var vacio = AjustesAvisos.Leer(_ => "");
        Ver("Avisos: sin nada guardado, como siempre", $"{vacio.AlertaActiva("S302")}|{vacio.DiasAlerta("S302")}|{vacio.DiasAlerta("Documentacion")}|{vacio.DiasAlerta("Recordatorio")}|{vacio.TiempoActivo}|{vacio.CcaActivo}|{vacio.S303Activo}", "True|90|42|60|True|False|False");
        Ver("Avisos: el S-303 pendiente ya no es alerta", AjustesAvisos.Alertas.Any(a => a.Tipo == "S303"), false);
        var sinFormulario = new AjustesAvisos { ProgramaWebActivo = false }.Valores().ToDictionary(v => v.Clave, v => v.Valor);
        Ver("Avisos: el del formulario de los ancianos, activo sin nada guardado; se puede apagar",
            $"{vacio.ProgramaWebActivo} {AjustesAvisos.Leer(c => sinFormulario.TryGetValue(c, out string v) ? v : "").ProgramaWebActivo}",
            "True False");

        var ajustes = new AjustesAvisos { CcaActivo = true, CcaDia = DayOfWeek.Monday, CcaHora = new TimeSpan(9, 30, 0), S303Activo = true, S303Hora = new TimeSpan(21, 0, 0), TiempoActivo = false };
        ajustes.PonerAlerta("Documentacion", false, 30);
        var guardado = ajustes.Valores().ToDictionary(v => v.Clave, v => v.Valor);
        var leido = AjustesAvisos.Leer(c => guardado.TryGetValue(c, out string v) ? v : "");
        Ver("Avisos: ida y vuelta", $"{leido.CcaActivo}|{leido.CcaDia}|{leido.CcaHora:hh\\:mm}|{leido.S303Activo}|{leido.S303Hora:hh\\:mm}|{leido.TiempoActivo}|{leido.AlertaActiva("Documentacion")}|{leido.DiasAlerta("Documentacion")}|{leido.DiasAlerta("S302")}", "True|Monday|09:30|True|21:00|False|False|30|90");

        var martes = new DateTime(2026, 11, 17);
        Ver("Avisos: CCA el jueves de antes", AjustesAvisos.DiaCca(martes, DayOfWeek.Thursday), new DateTime(2026, 11, 12));
        Ver("Avisos: CCA el lunes de antes", AjustesAvisos.DiaCca(martes, DayOfWeek.Monday), new DateTime(2026, 11, 16));
        Ver("Avisos: CCA en martes, el de la semana antes", AjustesAvisos.DiaCca(martes, DayOfWeek.Tuesday), new DateTime(2026, 11, 10));
    }

    // Lo que llega del formulario web: el borrador se guarda sin tocar el programa; lo enviado
    // completo pasa solo al programa, también al reenviarlo, salvo que se haya cambiado a mano.
    private static void ProgramaWebRecibido()
    {
        // Las bases reales tienen Ubicacion (EsquemaBase); la de pruebas, creada por Windows, no.
        if (Texto("SELECT COUNT(*) FROM pragma_table_info('ProgramaVisitaV2') WHERE name = 'Ubicacion'") == "0")
        {
            Exec("ALTER TABLE ProgramaVisitaV2 ADD COLUMN Ubicacion TEXT");
        }

        Exec("INSERT INTO Congregaciones (Codigo, Nombre, DireccionSR) VALUES ('WEB1', 'Congregación Web', 'Calle del Salón 1')");
        // Una visita lejana: el formulario caduca a los 15 días y estas pruebas no deben dejar de valer.
        Exec("INSERT INTO Semanas (FechaMartes, Actividad, Congregacion) VALUES ('2036-12-02', 'Visita', 'Congregación Web')");
        string codigo = ProgramaWeb.NuevoCodigo();
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveCodigo("WEB1", "2036-12"), codigo);
        Ver("Enlace: ya creado para esa visita, no para otra (y sin crearlo al mirar)",
            $"{ProgramaWebPc.TieneEnlace("WEB1", "2036-12")} {ProgramaWebPc.TieneEnlace("WEB1", "2037-01")} {DatabaseHelper.VisitasConEnlaceProgramaWeb().Contains("WEB1_2036-12")} {ProgramaWebPc.TieneEnlace("WEB1", "2037-01")}",
            "True False True False");
        Ver("Calendario: enlace creado e importación hecha, en verde",
            $"{new SemanaCalendario { EnlaceGenerado = true }.ColorBotonEnlace} {new SemanaCalendario().ColorBotonEnlace} {new SemanaCalendario { TieneDatosImportados = true }.ColorBotonImportar}",
            "#10893E Transparent #10893E");

        string envio = """{"version":1,"reuniones":{"entreSemana":{"hora":"19:00","lugar":""},"ancianos":{"hora":"20:00","lugar":"Calle A 1","lat":39.9,"lon":-6.1}}}""";
        string borrador = envio.Replace("{\"version\":1,", "{\"version\":1,\"borrador\":true,");
        string Filas() => Texto("SELECT COUNT(*) FROM ProgramaVisitaV2 WHERE CongreCodigo = 'WEB1' AND MesReferencia = '2036-12'");
        string HoraAsm() => Texto("SELECT Hora FROM ProgramaVisitaV2 WHERE CongreCodigo = 'WEB1' AND TipoActividad = 'Reunión de A/SM'");

        // Los archivos de los ancianos, siempre en los datos de SCCosmos (nunca en el Archivo del circuito, aunque exista).
        string archivoCircuito = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sccosmos_arch_" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(archivoCircuito, "1 - 2 - S-303 y S-2", "7 - Congregación Web"));
        DatabaseHelper.GuardarConfiguracion("RutaArchivoCircuito", archivoCircuito);
        Ver("Archivos de los ancianos: en %LocalAppData%\\SCCosmos, no en el Archivo del circuito",
            ProgramaWebPc.CarpetaArchivos("WEB1", "2036-12"),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SCCosmos", "Archivos de los ancianos", "Congregación Web", "Diciembre 2036"));
        DatabaseHelper.GuardarConfiguracion("RutaArchivoCircuito", "");
        try { System.IO.Directory.Delete(archivoCircuito, true); } catch { }

        string Enviado() => DatabaseHelper.ObtenerConfiguracion(ProgramaWeb.ClaveEnviado("WEB1", "2036-12"), "");
        Ver("Web recibido: el borrador se guarda y no toca el programa",
            $"{ProgramaWebPc.Recibir(codigo, borrador)} {ProgramaWebPc.Recibido("WEB1", "2036-12")?.Completo} {Filas()} [{Enviado()}]", "True False 0 []");
        Ver("Web recibido: lo enviado pasa solo al programa",
            $"{ProgramaWebPc.Recibir(codigo, envio)} {ProgramaWebPc.Recibido("WEB1", "2036-12")?.Completo} {Filas()} {ProgramaWebPc.Aplicado("WEB1", "2036-12").HasValue}", "True True 2 True");
        string enviadoAntes = Enviado();
        Ver("Web recibido: al pulsar «Enviar» se apunta cuándo (para avisar en el móvil)",
            $"{ProgramaWeb.LeerEnviado(enviadoAntes)?.Cuando.Date == DateTime.Today} {ProgramaWebPc.EstadoJson(codigo) == "{\"enviado\":\"" + enviadoAntes + "\"}"} {ProgramaWebPc.EstadoJson(ProgramaWeb.NuevoCodigo()) is null}",
            "True True True");
        System.Threading.Thread.Sleep(1100);
        ProgramaWebPc.Recibir(codigo, borrador);
        Ver("Web recibido: lo que siguen escribiendo después no cambia cuándo se envió", Enviado(), enviadoAntes);
        Ver("Web recibido: sin lugar, el del salón",
            Texto("SELECT Direccion FROM ProgramaVisitaV2 WHERE CongreCodigo = 'WEB1' AND TipoActividad = 'Reunión entre semana'"), "Calle del Salón 1");
        ProgramaWebPc.Recibir(codigo, envio.Replace("20:00", "20:30"));
        Ver("Web recibido: al reenviarlo, el programa se actualiza", HoraAsm(), "20:30");
        Exec("UPDATE ProgramaVisitaV2 SET Hora = '21:00' WHERE CongreCodigo = 'WEB1' AND TipoActividad = 'Reunión de A/SM'");
        ProgramaWebPc.Recibir(codigo, envio);
        Ver("Web recibido: con cambios a mano, no se pisa", $"{HoraAsm()} {ProgramaWebPc.ProgramaSinTocar("WEB1", "2036-12")}", "21:00 False");
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveRecibido("WEB1", "2036-12"), "{\"recibido\":\"2026-11-17T10:00:00\",\"datos\":{\"version\":1}}");
        Ver("Web recibido: lo guardado antes de los borradores cuenta como enviado", ProgramaWebPc.Recibido("WEB1", "2036-12")?.Completo, true);

        // Servidor del formulario elegido en Configuración: todos los enlaces van a él y nadie lo cambia.
        Ver("Servidor: direcciones aceptadas",
            string.Join("|", ProgramaWeb.NormalizarDireccion("mi-pc.tail.ts.net/"), ProgramaWeb.NormalizarDireccion(" http://192.0.2.5:47320 "),
                ProgramaWeb.NormalizarDireccion("https://x.es/ruta"), ProgramaWeb.NormalizarDireccion("no es una dirección")),
            "https://mi-pc.tail.ts.net|http://192.0.2.5:47320||");
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveDireccion, "https://otro-pc.ts.net");
        ProgramaWebPc.ElegirServidor("servidor.ejemplo.org");
        Ver("Servidor elegido: los enlaces van a él (también en la clave que leen las versiones anteriores)",
            $"{ProgramaWebPc.DireccionPublica()} {ProgramaWebPc.Enlace("WEB1", "2036-12")} {DatabaseHelper.ObtenerConfiguracion(ProgramaWeb.ClaveDireccion, "")} {ProgramaWeb.DireccionEnlaces(c => DatabaseHelper.ObtenerConfiguracion(c, ""))}",
            $"https://servidor.ejemplo.org https://servidor.ejemplo.org/programa/{codigo} https://servidor.ejemplo.org https://servidor.ejemplo.org");
        Ver("Cambio de servidor: los enlaces que aún valen, con la dirección nueva",
            string.Join("|", ProgramaWebPc.EnlacesActivos().Select(a => $"{a.Congregacion} {a.Mes} {a.Enlace}")),
            $"WEB1 2036-12 https://servidor.ejemplo.org/programa/{codigo}");
        Ver("Cambio de servidor: este PC manda los enlaces antiguos al elegido (lo de dentro del PC, no)",
            $"{ProgramaWebPc.DestinoRedireccion("pc-viejo.tail.ts.net") ?? "aquí"} {ProgramaWebPc.DestinoRedireccion("servidor.ejemplo.org") ?? "aquí"} {ProgramaWebPc.DestinoRedireccion("localhost:47320") ?? "aquí"}",
            "https://servidor.ejemplo.org aquí aquí");
        ProgramaWebPc.ElegirServidor("");
        Ver("Servidor sin elegir: vuelve a ser automático", ProgramaWebPc.ServidorElegido(), "");
        Ver("Servidor sin elegir: no se redirige nada", ProgramaWebPc.DestinoRedireccion("pc-viejo.tail.ts.net") ?? "aquí", "aquí");
        CambioDeServidorConArchivos(codigo);

        // Comidas con la congregación: las de Configuración, salvo que la congregación tenga las suyas (Circuito).
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveDiasComida, "Jueves,Viernes");
        string ComidasWeb1() => string.Join(",", ProgramaWebPc.DiasComida("WEB1")) + " " + ProgramaWebPc.TieneDiasComidaPropios("WEB1");
        Ver("Comidas: sin elegir en la congregación, las de Configuración", ComidasWeb1(), "Jueves,Viernes False");
        ProgramaWebPc.GuardarDiasComida("WEB1", new[] { "Domingo", "Viernes" });
        Ver("Comidas: las propias de la congregación, también en el enlace",
            $"{ComidasWeb1()} {ProgramaWebPc.DatosVisitaJson(codigo, "WEB1", "2036-12").Contains("\"diasComida\":[\"Viernes\",\"Domingo\"]")}",
            "Viernes,Domingo True True");
        Ver("Comidas: al recibirlo, solo las de los días de esa congregación",
            string.Join(",", ProgramaWebPc.EventosRecibidos("WEB1", "{\"version\":1,\"comidas\":[{\"dia\":\"Jueves\",\"familia\":\"A\"},{\"dia\":\"Viernes\",\"familia\":\"B\"}]}").Select(e => e.DiaSemana)),
            "Viernes");
        ProgramaWebPc.GuardarDiasComida("WEB1", Array.Empty<string>());
        Ver("Comidas: ningún día con esa congregación", $"{ComidasWeb1()} {ProgramaWebPc.DatosVisitaJson(codigo, "WEB1", "2036-12").Contains("\"diasComida\":[]")}", " True True");
        ProgramaWebPc.GuardarDiasComida("WEB1", null);
        Ver("Comidas: «Como en Configuración» vuelve a las generales", ComidasWeb1(), "Jueves,Viernes False");
        DatabaseHelper.GuardarConfiguracion(ProgramaWeb.ClaveDiasComida, "");

        // La de contacto (pide las cuentas del Comité de Mantenimiento) y la coordinadora de idioma
        // (la S-28): se marcan en Circuito y el formulario lo recibe.
        string Tipos()
        {
            string datos = ProgramaWebPc.DatosVisitaJson(codigo, "WEB1", "2036-12");
            return $"{datos.Contains("\"contacto\":true")} {datos.Contains("\"coordinadoraIdioma\":true")}";
        }
        string sinMarcar = Tipos();
        Congregacion web1 = DatabaseHelper.ObtenerCongregaciones().First(c => c.Codigo == "WEB1");
        web1.CongregacionContacto = true;
        web1.CoordinadoraIdioma = true;
        DatabaseHelper.ActualizarCongregacion(web1);
        Congregacion leida = DatabaseHelper.ObtenerCongregaciones().First(c => c.Codigo == "WEB1");
        Ver("Web: la de contacto y la coordinadora de idioma (sin marcar; marcadas, guardadas y en el formulario)",
            $"{sinMarcar} / {leida.CongregacionContacto} {leida.CoordinadoraIdioma} {Tipos()}", "False False / True True True True");
    }

    // Otro PC pasa a ser el servidor del formulario («nuevo», publicado por el puerto 8443) y los ancianos
    // ya habían subido archivos al anterior («viejo»): el nuevo se los trae y quedan anotados en él.
    private static void CambioDeServidorConArchivos(string codigo)
    {
        const string sitio = "nuevo.tail.ts.net", nuevo = "https://nuevo.tail.ts.net:8443", viejo = "http://127.0.0.1:47396", clave = "clave-de-sincronizacion";
        string Publicado(string puertos) => "{\"Web\":{" + puertos + "}}";
        string Web(int puerto, int destino) => $"\"{sitio}:{puerto}\":{{\"Handlers\":{{\"/\":{{\"Proxy\":\"http://127.0.0.1:{destino}\"}}}}}}";
        Ver("Dirección publicada: la del puerto que lleva al formulario (el 443 puede ser de otro programa); sin nada publicado, la del equipo",
            string.Join("|",
                ProgramaWeb.DireccionPublicada(Publicado(Web(443, 2283) + "," + Web(8443, 47320)), sitio + ".", 47320),
                ProgramaWeb.DireccionPublicada(Publicado(Web(443, 47320)), sitio, 47320),
                ProgramaWeb.DireccionPublicada(Publicado(Web(443, 2283)), sitio, 47320),
                ProgramaWeb.DireccionPublicada("{}", sitio, 47320),
                ProgramaWeb.DireccionPublicada("No serve config", sitio, 47320),
                ProgramaWeb.DireccionPublicada("{}", "", 47320)),
            $"{nuevo}|https://{sitio}|https://{sitio}|https://{sitio}|https://{sitio}|");
        Ver("Redirección con puerto: el anterior manda al nuevo; el nuevo no se redirige a sí mismo",
            $"{ProgramaWeb.DestinoRedireccion("viejo.tail.ts.net", nuevo, "https://viejo.tail.ts.net")} {ProgramaWeb.DestinoRedireccion(sitio + ":8443", nuevo, nuevo) ?? "aquí"}",
            nuevo + " aquí");

        string carpetaVieja = Path.Combine(Path.GetTempPath(), "sccosmos_servidor_viejo_" + Guid.NewGuid().ToString("N"));
        string carpetaNueva = ProgramaWebPc.CarpetaArchivos("WEB1", "2036-12");
        Directory.CreateDirectory(Path.Combine(carpetaVieja, "S-88"));
        File.WriteAllText(Path.Combine(carpetaVieja, "S-88", "S-88 inventado.pdf"), "%PDF-1.4 prueba");
        string claveArchivos = ProgramaWeb.ClaveArchivos("WEB1", "2036-12");
        string Anotado() => DatabaseHelper.ObtenerConfiguracion(claveArchivos, "");
        var config = typeof(SincronizacionRed).GetField("_config", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        try
        {
            config.SetValue(null, new SincroConfiguracion { Clave = clave });
            ProgramaWebPc.DireccionPropiaParaPruebas = nuevo;
            ProgramaWebPc.ElegirServidor(ProgramaWebPc.DireccionTailscale());
            string enElViejo = $"{{\"n\":1,\"en\":\"{viejo}\"}}";
            DatabaseHelper.GuardarConfiguracion(claveArchivos, enElViejo);

            ProgramaWebPc.TraerArchivosDelServidorAnteriorAsync().Wait();
            string apagado = $"{Anotado() == enElViejo} {ProgramaWebPc.ArchivosSubidos("WEB1", "2036-12")}";

            using (var servidor = new ServidorProgramaWeb(47396, c => c == codigo ? "{}" : null, (_, _) => true, "<html></html>", c => c == codigo ? carpetaVieja : null)
                   {
                       Contrasena = c => c == codigo ? "123456" : null,
                       ClaveDescarga = () => clave
                   })
            {
                servidor.Iniciar();
                ProgramaWebPc.TraerArchivosDelServidorAnteriorAsync().Wait();
            }

            Ver("Cambio de servidor: con el anterior apagado no se pierde nada; encendido, sus archivos pasan al nuevo y quedan anotados en él",
                $"{apagado} | {File.Exists(Path.Combine(carpetaNueva, "S-88", "S-88 inventado.pdf"))} {Anotado()} {ProgramaWebPc.ArchivosDeVisita("WEB1", "2036-12")}",
                $"True 0 | True {{\"n\":1,\"en\":\"{nuevo}\"}} (1, )");

            // El anterior vuelve a arrancar, con su copia: ni pisa lo anotado ni ofrece la suya.
            ProgramaWebPc.DireccionPropiaParaPruebas = "https://viejo.tail.ts.net";
            ProgramaWebPc.DireccionTailscale();
            ProgramaWebPc.AnotarArchivos("WEB1", "2036-12", alArrancar: true);
            Ver("Cambio de servidor: el anterior, al arrancar, no pisa lo anotado y descarga del nuevo",
                $"{Anotado()} {ProgramaWebPc.ArchivosDeVisita("WEB1", "2036-12")}",
                $"{{\"n\":1,\"en\":\"{nuevo}\"}} (1, {nuevo})");
        }
        finally
        {
            config.SetValue(null, null);
            ProgramaWebPc.DireccionPropiaParaPruebas = null;
            ProgramaWebPc.DireccionTailscale();
            ProgramaWebPc.ElegirServidor("");
            DatabaseHelper.GuardarConfiguracion(claveArchivos, "");
            try { Directory.Delete(carpetaVieja, true); Directory.Delete(Path.GetDirectoryName(carpetaNueva)!, true); } catch { }
        }
    }

    // Tarjeta S-21 «Registro de publicador» con las casillas escritas como «☐» y «☒», como las
    // que sacan algunos programas de congregación (mPDF, A5): inventada, con el reparto de las de Cantavieja.
    private static void TarjetaS21CasillasDeTexto()
    {
        string fuenteSimbolos = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "seguisym.ttf");

        if (!File.Exists(fuenteSimbolos))
        {
            Ver("S-21 con casillas de texto (este Windows no tiene Segoe UI Symbol)", true, true);
            return;
        }

        string raiz = Path.Combine(Path.GetTempPath(), "sccosmos_s21_" + Guid.NewGuid().ToString("N"));
        string carpetaGrupo = Path.Combine(raiz, "S-21", "1");
        Directory.CreateDirectory(carpetaGrupo);

        using (var escritor = new iText.Kernel.Pdf.PdfWriter(Path.Combine(carpetaGrupo, "Tarjeta de prueba - 25_26.pdf")))
        using (var documento = new iText.Kernel.Pdf.PdfDocument(escritor))
        {
            var pagina = documento.AddNewPage(iText.Kernel.Geom.PageSize.A5);
            float alto = pagina.GetPageSize().GetHeight();
            var fuente = iText.Kernel.Font.PdfFontFactory.CreateFont(fuenteSimbolos, iText.IO.Font.PdfEncodings.IDENTITY_H, iText.Kernel.Font.PdfFontFactory.EmbeddingStrategy.PREFER_EMBEDDED);
            var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(pagina);

            void Texto(float x, float y, string texto, float tamano = 6) =>
                lienzo.BeginText().SetFontAndSize(fuente, tamano).MoveText(x, alto - y).ShowText(texto).EndText();

            Texto(80, 25, "REGISTRO DE PUBLICADOR DE LA CONGREGACIÓN", 9);
            Texto(17, 37, "Nombre:"); Texto(165, 37, "(Hermano) Prueba Ejemplo, Juan");
            Texto(17, 48, "Fecha de nacimiento:"); Texto(164, 48, "05-03-1980");
            Texto(300, 48, "☐", 8); Texto(310, 48, "Hombre"); Texto(357, 48, "☐", 8); Texto(366, 48, "Mujer");
            Texto(17, 59, "Fecha de bautismo:"); Texto(160, 59, "10-06-1995");
            Texto(300, 59, "☒", 8); Texto(310, 59, "Otras ovejas"); Texto(357, 59, "☐", 8); Texto(366, 59, "Ungido");
            Texto(17, 70, "☒", 8); Texto(26, 70, "Anciano"); Texto(59, 70, "☐", 8); Texto(69, 70, "Siervo ministerial");
            Texto(135, 70, "☒", 8); Texto(144, 70, "Precursor regular"); Texto(210, 70, "☐", 8); Texto(219, 70, "Precursor especial");
            Texto(288, 70, "☐", 8); Texto(297, 70, "Misionero que sirve en el campo");
            Texto(29, 80, "Año de servicio:"); Texto(92, 80, "Participación en el"); Texto(172, 80, "Cursos"); Texto(217, 80, "Precursor");
            Texto(266, 84, "Horas"); Texto(348, 84, "Notas");
            Texto(44, 88, "25/26"); Texto(105, 88, "ministerio"); Texto(170, 88, "bíblicos"); Texto(220, 88, "Auxiliar");

            string[] meses = { "Septiembre", "Octubre", "Noviembre", "Diciembre", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto" };

            for (int i = 0; i < 12; i++)
            {
                float y = 98 + i * 12.75f;
                Texto(17, y, meses[i]);

                if (i == 7)
                {
                    continue; // abril, sin nada
                }

                Texto(116, y, "☒", 8);
                Texto(228, y, i == 1 ? "☒" : "☐", 8);
                Texto(268, y, (50 + i).ToString(CultureInfo.InvariantCulture));

                if (i == 2)
                {
                    Texto(181, y, "3");
                }

                if (i == 11)
                {
                    Texto(320, y, "55 HORAS - 5 CRÉDITO");
                }
            }

            Texto(229, 251, "Total"); Texto(269, 251, "600");
        }

        var tarjeta = ConvertidorS21.ConvertirCarpeta(Path.Combine(raiz, "S-21"), 2025).Tarjetas.FirstOrDefault();
        string Mes(string mes) =>
            tarjeta?.Informe.FirstOrDefault(i => i.Mes == mes) is { } m
                ? $"{(m.Participacion ? "P" : "-")}{(m.PrecursorAuxiliar ? "A" : "-")} {m.CursosBiblicos}/{m.Horas}/{m.Notas}"
                : "?";

        Ver("S-21 con casillas de texto (☐/☒): la cabecera (sin el paréntesis, el año «25/26» y un anciano sin el sexo marcado)",
            tarjeta is null ? "no la lee" : $"{tarjeta.Nombre} | {tarjeta.Grupo} | {tarjeta.Sexo} | {tarjeta.Esperanza} | {tarjeta.Nombramiento} | {tarjeta.Servicio} | {tarjeta.AnioServicio} | {tarjeta.FechaNacimiento} | {tarjeta.FechaBautismo}",
            "Prueba Ejemplo, Juan | 1 | Hombre | Otras ovejas | Anciano | Precursor regular | 2026 | 05-03-1980 | 10-06-1995");
        Ver("S-21: fechas escritas a mano (separadores sueltos, una «O» por un 0, con el nombre del mes, solo mes y año, imposibles)",
            string.Join(" | ", new[] { "05 - 03 - 1980", "5- 3 -80", "05 03 - 1980", "O5 - 03 - 19O5", "9 de Julio del 1999", "12 de Septiembre 1975",
                "07 - 1985", "07 . 1985", "31 - 02 - 1980", "13 - 1985", "Hombre", "05.03.28", "05.03.12" }.Select(ConvertidorS21.FechaEscrita)),
            "05-03-1980 | 05-03-1980 | 05-03-1980 | 05-03-1905 | 09-07-1999 | 12-09-1975 | 07-1985 | 07-1985 |  |  |  | 05-03-1928 | 05-03-2012");
        Ver("S-21 formulario: la fecha como la pone JW Hub en el campo («Ene 15 1980») y con puntos, a dd-mm-aaaa",
            string.Join(" | ", new[] { "Ene 15 1980", "Sept 3 2001", "05.03.1980" }.Select(f =>
                (string)typeof(ConvertidorS21).GetMethod("FechaFormulario", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, new object[] { f })!)),
            "15-01-1980 | 03-09-2001 | 05-03-1980");
        Ver("S-21 con casillas de texto: los meses (participó, auxiliar, cursos, horas y notas)",
            string.Join(" · ", new[] { "septiembre", "octubre", "noviembre", "abril", "agosto" }.Select(Mes)),
            "P- /50/ · PA /51/ · P- 3/52/ · -- // · P- /61/55 HORAS - 5 CRÉDITO");

        try { Directory.Delete(raiz, true); } catch (IOException) { }
    }

    // Tarjeta S-21 «Registro de publicador» con las casillas en la fuente Wingdings («¨» vacía, «x»
    // marcada), como las de una congregación: inventada, con su reparto (la segunda casilla de la cabecera, en 466).
    private static void TarjetaS21Wingdings()
    {
        string fuenteCasillas = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "wingding.ttf");

        if (!File.Exists(fuenteCasillas))
        {
            Ver("S-21 con casillas de Wingdings (este Windows no tiene la fuente)", true, true);
            return;
        }

        string raiz = Path.Combine(Path.GetTempPath(), "sccosmos_s21_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(raiz, "S-21", "G2"));

        using (var escritor = new iText.Kernel.Pdf.PdfWriter(Path.Combine(raiz, "S-21", "G2", "Tarjeta inventada.pdf")))
        using (var documento = new iText.Kernel.Pdf.PdfDocument(escritor))
        {
            var pagina = documento.AddNewPage(iText.Kernel.Geom.PageSize.A4);
            float alto = pagina.GetPageSize().GetHeight();
            var letra = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
            var casillas = iText.Kernel.Font.PdfFontFactory.CreateFont(fuenteCasillas, iText.IO.Font.PdfEncodings.WINANSI, iText.Kernel.Font.PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED);
            var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(pagina);

            void Escribir(iText.Kernel.Font.PdfFont fuente, float x, float y, string texto, float tamano) =>
                lienzo.BeginText().SetFontAndSize(fuente, tamano).MoveText(x, alto - y).ShowText(texto).EndText();
            void Texto(float x, float y, string texto) => Escribir(letra, x, y, texto, 8);
            void Casilla(float x, float y, bool marcada) => Escribir(casillas, x, y, marcada ? "x" : "¨", 14);

            Texto(110, 39, "REGISTRO DE PUBLICADOR DE LA CONGREGACIÓN");
            Texto(24, 64, "Nombre:"); Texto(143, 64, "Prueba Ejemplo Eva");
            Texto(24, 77, "Fecha de nacimiento:"); Texto(143, 77, "05.03.1980");
            Casilla(348, 79, false); Texto(362, 77, "Hombre"); Casilla(466, 79, true); Texto(480, 77, "Mujer");
            Texto(24, 93, "Fecha de bautismo:"); Texto(143, 93, "10.06.1995");
            Casilla(348, 95, true); Texto(362, 93, "Otras ovejas"); Casilla(466, 95, false); Texto(480, 93, "Ungido");
            Casilla(24, 114, false); Texto(38, 114, "Anciano"); Casilla(90, 114, false); Texto(104, 114, "Siervo ministerial");
            Casilla(227, 114, true); Texto(241, 114, "Precursor regular"); Casilla(346, 114, false); Texto(360, 114, "Precursor especial");
            Casilla(458, 114, false); Texto(472, 114, "Misionero en el campo");

            string[] meses = { "septiembre", "octubre", "noviembre", "diciembre", "enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto" };
            float[] columnas = { 20, 100, 178, 262, 330, 412, 580 };

            // Dos años en la página: 2026 arriba y 2027 debajo, solo con dos meses.
            foreach (var (anio, arriba) in new[] { ("2026", 219f), ("2027", 552f) })
            {
                Texto(25, arriba - 44, "Año de servicio"); Texto(49, arriba - 31, anio);
                Texto(105, arriba - 44, "Participación"); Texto(105, arriba - 31, "predicación");
                Texto(182, arriba - 38, "Cursos bíblicos"); Texto(272, arriba - 44, "Precursor"); Texto(276, arriba - 31, "Auxiliar");
                Texto(358, arriba - 48, "Horas"); Texto(459, arriba - 38, "Notas");

                foreach (float x in columnas)
                {
                    lienzo.MoveTo(x, alto - arriba + 55).LineTo(x, alto - arriba - 11 * 18.7f - 6).Stroke();
                }

                for (int i = 0; i < 12; i++)
                {
                    float y = arriba + i * 18.7f;
                    bool conDatos = anio == "2026" ? i != 4 : i < 2;
                    Texto(24, y, meses[i]);
                    Casilla(132, y, conDatos);
                    Casilla(288, y, anio == "2026" && i == 1);
                    if (conDatos && i == 0) Texto(365, y, "52");
                    if (conDatos && i == 1) { Texto(365, y, "30"); Texto(210, y, "2"); }
                    if (conDatos && i == 2) Texto(425, y, "Una nota");
                }
            }
        }

        var tarjetas = ConvertidorS21.ConvertirCarpeta(Path.Combine(raiz, "S-21"), 2026).Tarjetas;
        string Meses(TarjetaS21 t) => string.Join("", t.Informe.Select(m => m.PrecursorAuxiliar ? "A" : m.Participacion ? "P" : "-"));
        Ver("S-21 con casillas de Wingdings: la cabecera, los dos años y, en cada mes, participación, auxiliar, cursos, horas y notas",
            string.Join(" || ", tarjetas.OrderBy(t => t.AnioServicio).Select(t =>
                $"{t.Nombre} | {t.Grupo} | {t.Sexo} | {t.Esperanza} | {t.Nombramiento} | {t.Servicio} | {t.AnioServicio} | {Meses(t)} | {t.Informe[0].Horas}/{t.Informe[1].Horas}/{t.Informe[1].CursosBiblicos}/{t.Informe[2].Notas}")),
            "Prueba Ejemplo Eva | 2 | Mujer | Otras ovejas |  | Precursor regular | 2026 | PAPP-PPPPPPP | 52/30/2/Una nota"
            + " || Prueba Ejemplo Eva | 2 | Mujer | Otras ovejas |  | Precursor regular | 2027 | PP---------- | 52/30/2/");

        try { Directory.Delete(raiz, true); } catch (IOException) { }
    }

    // Tarjeta S-21 «Registro de publicador» con dos años de servicio en la misma página (arriba el
    // más reciente), como las de otra congregación: inventada, solo con texto (sin rejilla ni casillas).
    private static void TarjetaS21DosAnios()
    {
        string raiz = Path.Combine(Path.GetTempPath(), "sccosmos_s21_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(raiz, "S-21"));

        using (var escritor = new iText.Kernel.Pdf.PdfWriter(Path.Combine(raiz, "S-21", "S-21.pdf")))
        using (var documento = new iText.Kernel.Pdf.PdfDocument(escritor))
        {
            var fuente = iText.Kernel.Font.PdfFontFactory.CreateFont(iText.IO.Font.Constants.StandardFonts.HELVETICA);
            string[] meses = { "Septiembre", "Octubre", "Noviembre", "Diciembre", "Enero", "Febrero", "Marzo", "Abril", "Mayo", "Junio", "Julio", "Agosto" };

            // La segunda página no trae nada en el año anterior: una sola tarjeta, como hasta ahora.
            foreach (var (nombre, conAnterior) in new[] { ("Prueba Ejemplo, Ana", true), ("Prueba Ejemplo, Lope", false) })
            {
                var pagina = documento.AddNewPage(iText.Kernel.Geom.PageSize.A4);
                float alto = pagina.GetPageSize().GetHeight();
                var lienzo = new iText.Kernel.Pdf.Canvas.PdfCanvas(pagina);

                void Texto(float x, float y, string texto) =>
                    lienzo.BeginText().SetFontAndSize(fuente, 7).MoveText(x, alto - y).ShowText(texto).EndText();

                Texto(150, 30, "REGISTRO DE PUBLICADOR DE LA CONGREGACION");
                Texto(17, 50, "Nombre:"); Texto(60, 50, nombre);

                foreach (var (anio, arriba) in new[] { ("2027", 130f), ("2026", 340f) })
                {
                    Texto(17, arriba, "Ano de servicio"); Texto(17, arriba + 10, anio);
                    Texto(270, arriba, "Horas"); Texto(360, arriba, "Notas");

                    for (int i = 0; i < 12; i++)
                    {
                        float y = arriba + 30 + i * 14;
                        Texto(17, y, meses[i]);

                        if (anio == "2027" && i < 2)
                        {
                            Texto(270, y, i == 0 ? "30" : "25");
                        }
                        else if (anio == "2026" && conAnterior && i != 7)
                        {
                            Texto(270, y, (12 + i).ToString(CultureInfo.InvariantCulture));
                        }
                    }
                }
            }
        }

        var tarjetas = ConvertidorS21.ConvertirCarpeta(Path.Combine(raiz, "S-21"), 2025).Tarjetas;
        Ver("S-21 con dos años de servicio en la página: una tarjeta por año con datos (primero el más reciente)",
            string.Join(" | ", tarjetas.Select(t => $"{t.Nombre} {t.AnioServicio}: "
                + string.Join(" ", t.Informe.Where(i => !(i.Horas is string h && h.Length == 0)).Select(i => $"{i.Mes[..3]}={i.Horas}")))),
            "Prueba Ejemplo, Ana 2027: sep=30 oct=25 | Prueba Ejemplo, Ana 2026: sep=12 oct=13 nov=14 dic=15 ene=16 feb=17 mar=18 may=20 jun=21 jul=22 ago=23 | Prueba Ejemplo, Lope 2027: sep=30 oct=25");
        Ver("S-21 con dos años: el resumen de la conversión", ConvertidorS21.PersonasYAnios(tarjetas), "2 personas · años de servicio 2026 y 2027");

        try { Directory.Delete(raiz, true); } catch (IOException) { }
    }

    // Direcciones con Google Maps, sin red: lo que se le pide a Google y cómo se lee lo que contesta.
    private static void DireccionesGoogle()
    {
        var sugerencias = new GoogleFalso(200,
            """{"suggestions":[{"placePrediction":{"placeId":"ChIJ_fuente_4_pueblo","text":{"text":"Calle la Fuente, 4, Cantavieja, España"},"types":["street_address","geocode"]}},{"placePrediction":{"placeId":"mal/id","text":{"text":"Otro"}}},"""
            + """{"placePrediction":{"placeId":"ChIJ_solo_el_pueblo","text":{"text":"Cantavieja, Teruel, España"},"types":["locality","political","geocode"]}},"""
            + """{"placePrediction":{"placeId":"ChIJ_sin_tipos_pueblo","text":{"text":"La Cuba, Teruel, España"}}}]}""");
        string? lista = LugaresGoogle.SugerenciasAsync(new System.Net.Http.HttpClient(sugerencias), "CLAVE", "calle la fuente 4", "sesion-1234", (40.56, -0.48), CancellationToken.None).Result;
        Ver("Google: sugerencias (sin «España», sin ids raros, sin pueblos solos ni las que no dicen qué son)", lista, """[{"id":"ChIJ_fuente_4_pueblo","texto":"Calle la Fuente, 4, Cantavieja"}]""");
        Ver("Google: pide los tipos de cada sugerencia (para quitar los pueblos)",
            string.Join("", sugerencias.Ultima?.Headers.GetValues("X-Goog-FieldMask") ?? []).Contains("suggestions.placePrediction.types"),
            true);
        Ver("Google: lo que se le pide (clave en cabecera, sesión, España y cerca de la congregación)",
            $"{sugerencias.Ultima?.RequestUri} {string.Join("", sugerencias.Ultima?.Headers.GetValues("X-Goog-Api-Key") ?? [])} "
            + $"{sugerencias.Cuerpo.Contains("\"input\":\"calle la fuente 4\"")} {sugerencias.Cuerpo.Contains("\"sessionToken\":\"sesion-1234\"")} "
            + $"{sugerencias.Cuerpo.Contains("\"includedRegionCodes\":[\"es\"]")} {sugerencias.Cuerpo.Contains("\"latitude\":40.56")}",
            "https://places.googleapis.com/v1/places:autocomplete CLAVE True True True True");

        var lugar = new GoogleFalso(200, """{"formattedAddress":"C. la Fuente, 4, 44140 Cantavieja, Teruel, España","location":{"latitude":40.5655,"longitude":-0.4841},"types":["street_address"],"addressComponents":"""
            + """[{"longText":"4","types":["street_number"]},{"longText":"Calle la Fuente","types":["route"]},{"longText":"Cantavieja","types":["locality","political"]}]}""");
        string? coordenadas = LugaresGoogle.LugarAsync(new System.Net.Http.HttpClient(lugar), "CLAVE", "ChIJ_fuente_4_pueblo", "sesion-1234", CancellationToken.None).Result;
        Ver("Google: coordenadas de la elegida (solo campos de la tarifa básica, misma sesión)",
            $"{coordenadas} {lugar.Ultima?.RequestUri?.AbsolutePath} {lugar.Ultima?.RequestUri?.Query.Contains("sessionToken=sesion-1234")} {string.Join("", lugar.Ultima?.Headers.GetValues("X-Goog-FieldMask") ?? [])}",
            """{"lat":40.5655,"lon":-0.4841,"direccion":"C. la Fuente, 4, 44140 Cantavieja, Teruel"} /v1/places/ChIJ_fuente_4_pueblo True location,formattedAddress,addressComponents,types""");

        // Elegida sin calle: un sitio de un pueblo (sin «route») o el pueblo mismo; con su calle, sí.
        string Elegida(string respuesta) =>
            LugaresGoogle.LugarAsync(new System.Net.Http.HttpClient(new GoogleFalso(200, respuesta)), "CLAVE", "ChIJ_fuente_4_pueblo", "sesion-1234", CancellationToken.None).Result ?? "null";
        Ver("Google: la elegida tiene que tener calle (un sitio o un pueblo sin calle, no)",
            Elegida("""{"formattedAddress":"Ermita, 44140 Cantavieja, España","location":{"latitude":40.56,"longitude":-0.48},"types":["place_of_worship","point_of_interest","establishment"],"addressComponents":[{"longText":"Cantavieja","types":["locality","political"]}]}""")
            + " " + Elegida("""{"formattedAddress":"Cantavieja, Teruel, España","location":{"latitude":40.56,"longitude":-0.48},"types":["locality","political"]}""")
            + " " + Elegida("""{"formattedAddress":"Bar La Plaza, C. Mayor, 2, Cantavieja, España","location":{"latitude":40.56,"longitude":-0.48},"types":["bar","establishment"],"addressComponents":[{"longText":"2","types":["street_number"]},{"longText":"Calle Mayor","types":["route"]}]}"""),
            """{"sinCalle":true} {"sinCalle":true} {"lat":40.56,"lon":-0.48,"direccion":"Bar La Plaza, C. Mayor, 2, Cantavieja"}""");

        var rechazo = new GoogleFalso(403, """{"error":{"code":403}}""");
        Ver("Google: clave mala, id raro o sesión rara → nada (la página sigue con OpenStreetMap)",
            $"{LugaresGoogle.SugerenciasAsync(new System.Net.Http.HttpClient(rechazo), "MALA", "cantavieja", "sesion-1234", null, CancellationToken.None).Result is null} "
            + $"{LugaresGoogle.LugarAsync(new System.Net.Http.HttpClient(lugar), "CLAVE", "../otra/cosa", "sesion-1234", CancellationToken.None).Result is null} "
            + $"{LugaresGoogle.SugerenciasAsync(new System.Net.Http.HttpClient(sugerencias), "CLAVE", "cantavieja", "x", null, CancellationToken.None).Result is null}",
            "True True True");

        // TomTom: cada sugerencia ya trae sus coordenadas; los sitios, con su nombre delante.
        var tomtom = new GoogleFalso(200,
            """{"results":[{"type":"Point Address","address":{"streetName":"Calle de la Fuente Vieja","streetNumber":"4","freeformAddress":"Calle de la Fuente Vieja, 4, 44140 Cantavieja"},"position":{"lat":40.566082,"lon":-0.484563}},"""
            + """{"type":"POI","poi":{"name":"La Fuente"},"address":{"streetName":"Calle del Pino","streetNumber":"59","freeformAddress":"Calle del Pino, 59, 44140 Cantavieja"},"position":{"lat":40.5615,"lon":-0.4773}},"""
            + """{"type":"POI","poi":{"name":"Ermita"},"address":{"freeformAddress":"44140 Cantavieja"},"position":{"lat":40.56,"lon":-0.48}},"""
            + """{"type":"Street","address":{"streetName":"Calle Sin Posición","freeformAddress":"Sin posición"}},"""
            + """{"type":"Geography","entityType":"Municipality","address":{"freeformAddress":"Cantavieja"},"position":{"lat":40.56,"lon":-0.48}}]}""");
        Ver("TomTom: sugerencias con sus coordenadas (sin las que no las tienen, ni pueblos solos ni sitios sin calle)",
            LugaresTomTom.SugerenciasAsync(new System.Net.Http.HttpClient(tomtom), "CLAVE", "calle la fuente 4", (40.56, -0.48), CancellationToken.None).Result,
            """[{"texto":"Calle de la Fuente Vieja, 4, 44140 Cantavieja","lat":40.566082,"lon":-0.484563},{"texto":"La Fuente, Calle del Pino, 59, 44140 Cantavieja","lat":40.5615,"lon":-0.4773}]""");
        Ver("TomTom: lo que se le pide (España, en español, mientras se escribe, cerca de la congregación)",
            tomtom.Ultima?.RequestUri?.AbsoluteUri,
            "https://api.tomtom.com/search/2/search/calle%20la%20fuente%204.json?key=CLAVE&countrySet=ES&language=es-ES&limit=5&typeahead=true&lat=40.56&lon=-0.48");
        LugaresTomTom.SugerenciasAsync(new System.Net.Http.HttpClient(tomtom), "CLAVE", "calle 1/2 cantavieja", null, CancellationToken.None).Wait();
        Ver("TomTom: una barra en lo escrito no cambia la ruta; clave mala → nada",
            $"{tomtom.Ultima?.RequestUri?.AbsolutePath} {LugaresTomTom.SugerenciasAsync(new System.Net.Http.HttpClient(rechazo), "MALA", "cantavieja", null, CancellationToken.None).Result is null}",
            "/search/2/search/calle%201%202%20cantavieja.json True");

        // En el PC: Google si tiene su clave; si no, TomTom; si no, la página busca con OpenStreetMap.
        string codigo = DatabaseHelper.ObtenerConfiguracion(ProgramaWeb.ClaveCodigo("WEB1", "2036-12"), "");
        string Buscador() => System.Text.RegularExpressions.Regex.Match(ProgramaWebPc.DatosVisitaJson(codigo, "WEB1", "2036-12"), "\"buscador\":\"([a-z]*)\"").Groups[1].Value;
        Ver("Buscador: sin claves, OpenStreetMap (el PC no pregunta a nadie)",
            $"[{Buscador()}] {ProgramaWebPc.SugerenciasAsync(codigo, "cantavieja", "sesion-1234", CancellationToken.None).Result is null}",
            "[] True");
        DatabaseHelper.GuardarConfiguracion(LugaresTomTom.ClaveApi, "CLAVE-TOMTOM");
        string conTomTom = Buscador();
        DatabaseHelper.GuardarConfiguracion(LugaresGoogle.ClaveApi, "CLAVE-GOOGLE");
        Ver("Buscador: con clave de TomTom, TomTom; con la de Google también, Google",
            $"{conTomTom} {Buscador()}",
            "tomtom google");
        Ver("Buscador: con un enlace que no es de ninguna visita o un id raro, nada",
            $"{ProgramaWebPc.SugerenciasAsync(ProgramaWeb.NuevoCodigo(), "cantavieja", "sesion-1234", CancellationToken.None).Result is null} {ProgramaWebPc.LugarGoogleAsync(codigo, "../x", "sesion-1234", CancellationToken.None).Result is null}",
            "True True");

        // Si Google no encuentra nada con calle, TomTom; si tampoco, la página prueba con OpenStreetMap.
        var http = ProgramaWebPc.HttpLugares;
        const string soloPuebloGoogle = """{"suggestions":[{"placePrediction":{"placeId":"ChIJ_solo_el_pueblo","text":{"text":"Cantavieja, Teruel, España"},"types":["locality","political"]}}]}""";
        ProgramaWebPc.HttpLugares = new System.Net.Http.HttpClient(new FalsoPorServidor(new() {
            ["places.googleapis.com"] = soloPuebloGoogle,
            ["api.tomtom.com"] = """{"results":[{"type":"Point Address","address":{"streetName":"Calle Mayor","streetNumber":"1","freeformAddress":"Calle Mayor, 1, 44140 Cantavieja"},"position":{"lat":40.56,"lon":-0.48}}]}""" }));
        string deTomTom = ProgramaWebPc.SugerenciasAsync(codigo, "calle mayor 1", "sesion-1234", CancellationToken.None).Result ?? "null";
        ProgramaWebPc.HttpLugares = new System.Net.Http.HttpClient(new FalsoPorServidor(new() {
            ["places.googleapis.com"] = soloPuebloGoogle,
            ["api.tomtom.com"] = """{"results":[{"type":"Geography","address":{"freeformAddress":"Cantavieja"},"position":{"lat":40.56,"lon":-0.48}}]}""" }));
        string deNadie = ProgramaWebPc.SugerenciasAsync(codigo, "cantavieja", "sesion-1234", CancellationToken.None).Result ?? "null";
        ProgramaWebPc.HttpLugares = http;
        Ver("Buscador: Google sin calle → TomTom; ninguno → lista vacía (la página sigue con OpenStreetMap)",
            deTomTom + " " + deNadie,
            """{"fuente":"TomTom","lugares":[{"texto":"Calle Mayor, 1, 44140 Cantavieja","lat":40.56,"lon":-0.48}]} {"fuente":"","lugares":[]}""");
        DatabaseHelper.GuardarConfiguracion(LugaresGoogle.ClaveApi, "");
        DatabaseHelper.GuardarConfiguracion(LugaresTomTom.ClaveApi, "");
    }

    // Las direcciones de las personas (DireccionesPersonas), sin red: limpiarlas, situarlas y corregirlas.
    private static void DireccionesDePersonas()
    {
        Ver("Direcciones: limpiar (la vía entera, sin «nº»; mayúsculas si venía toda en mayúsculas o en minúsculas)",
            string.Join(" | ", new[]
            {
                "C/ MAYOR Nº 5 2ºB", "avda. de la constitución, 12 , bajo a", "Plaza de España 3", "Callejón del Gato 2",
                "PZA ESPAÑA, 1", "c/ los santos y mártires 4", "C/ MAYOR 5 BLOQUE A", "Rdaxxx 3"
            }.Select(d => DireccionesPersonas.Limpiar(d))),
            "Calle Mayor, 5 2ºB | Avenida de la Constitución, 12, Bajo A | Plaza de España 3 | Callejón del Gato 2 | Plaza España, 1"
            + " | Calle los Santos y Mártires 4 | Calle Mayor 5 Bloque A | Rdaxxx 3");

        const string delPueblo = """{"long_name":"Cantavieja","types":["locality","political"]},{"long_name":"Teruel","types":["administrative_area_level_2","political"]},"""
            + """{"long_name":"Aragón","types":["administrative_area_level_1","political"]},{"long_name":"España","types":["country","political"]},{"long_name":"44140","types":["postal_code"]}""";
        const string denegada = """{"status":"REQUEST_DENIED","results":[]}""";
        const string tomTomCasa = """{"results":[{"type":"Point Address","position":{"lat":40.56,"lon":-0.48}}]}""";

        string Google(string calle, string numero, string precision = "ROOFTOP", bool parcial = false) =>
            "{\"status\":\"OK\",\"results\":[{\"geometry\":{\"location\":{\"lat\":40.5655,\"lng\":-0.4841},\"location_type\":\"" + precision + "\"},"
            + (parcial ? "\"partial_match\":true," : "")
            + "\"address_components\":[" + (numero.Length > 0 ? "{\"long_name\":\"" + numero + "\",\"types\":[\"street_number\"]}," : "")
            + "{\"long_name\":\"" + calle + "\",\"types\":[\"route\"]}," + delPueblo + "]}]}";

        System.Net.Http.HttpClient Con(string google, string tomTom = "{}", string osm = "[]", string teselas = "{}") =>
            new(new FalsoPorServidor(new Dictionary<string, string>
            {
                ["maps.googleapis.com"] = google, ["api.tomtom.com"] = tomTom, ["nominatim.openstreetmap.org"] = osm, ["tile.googleapis.com"] = teselas
            }));

        string Situar(System.Net.Http.HttpClient http, string direccion, string claveGoogle, string claveTomTom)
        {
            var (u, contesto) = DireccionesPersonas.SituarAsync(http, direccion, claveGoogle, claveTomTom, CancellationToken.None).Result;
            return string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{(contesto ? "contesta" : "sin red")}: {u?.Fuente ?? "nada"} {u?.Latitud} {u?.Longitud} {u?.Corregida}").Trim();
        }

        Ver("Direcciones: Google la encuentra (y la propone bien escrita, con el piso de la original)",
            Situar(Con(Google("Calle Mayor", "5")), "c/ mayor nº5 2ºb, cantavieja", "CLAVE-OK", ""),
            "contesta: Google 40.5655 -0.4841 Calle Mayor, 5, 2ºB, 44140 Cantavieja");
        Ver("Direcciones: Google rechaza la clave (la API sin activar) → TomTom",
            Situar(Con(denegada, tomTomCasa), "Calle Mayor 5, Cantavieja", "CLAVE-NO", "TT"), "contesta: TomTom 40.56 -0.48");
        var segunda = new FalsoPorServidor(new Dictionary<string, string> { ["maps.googleapis.com"] = denegada, ["api.tomtom.com"] = tomTomCasa });
        Situar(new System.Net.Http.HttpClient(segunda), "Calle Mayor 7, Cantavieja", "CLAVE-NO", "TT");
        Ver("Direcciones: una clave rechazada no se vuelve a probar en cada dirección", string.Join(",", segunda.Pedidos), "api.tomtom.com");
        Ver("Direcciones: Google no la encuentra, TomTom solo da el pueblo → OpenStreetMap, como hasta ahora (aunque sea el pueblo)",
            Situar(Con("""{"status":"ZERO_RESULTS","results":[]}""", """{"results":[{"type":"Geography","position":{"lat":38.0,"lon":-5.0}}]}""",
                """[{"lat":"40.5","lon":"-0.4","category":"place","type":"town"}]"""), "Calle Inventada 1, Cantavieja", "CLAVE-OK", "TT"),
            "contesta: OpenStreetMap 40.5 -0.4");
        Ver("Direcciones: de Google, solo el pueblo no vale; nadie la encuentra",
            Situar(Con(Google("", "", "APPROXIMATE")), "Calle Inventada 1, Cantavieja", "CLAVE-OK", ""), "contesta: nada");
        Ver("Direcciones: sin conexión, no se da por no encontrada",
            Situar(new System.Net.Http.HttpClient(new SinRed()), "Calle Mayor 5, Cantavieja", "CLAVE-OFF", "TT"), "sin red: nada");

        string Corregir(string google, string direccion) =>
            DireccionesPersonas.CorregirAsync(Con(google), direccion, "CLAVE-C", CancellationToken.None).Result;

        Ver("Corregir sin clave: la limpia", DireccionesPersonas.CorregirAsync(Con("{}"), "c/ mayor nº5", "", CancellationToken.None).Result, "Calle Mayor, 5");
        Ver("Corregir: Google arregla el nombre (una letra mal) y pone el código postal",
            Corregir(Google("Calle José de Espronceda", "3"), "C/ Jose Espronzeda 3, Cantavieja (Teruel)"), "Calle José de Espronceda, 3, 44140 Cantavieja");
        Ver("Corregir: el piso sin «º» se queda", Corregir(Google("Calle Mayor", "5"), "Calle Mayor 5, 3 Izda, 44140 Cantavieja"), "Calle Mayor, 5, 3 Izda, 44140 Cantavieja");
        Ver("Corregir: sin número, «s/n»", Corregir(Google("Calle Real", "", "GEOMETRIC_CENTER"), "CALLE REAL S/N CANTAVIEJA"), "Calle Real, s/n, 44140 Cantavieja");
        Ver("Corregir: lo que Google encuentra a medias no se propone (la limpia)",
            Corregir(Google("Calle Mayor", "5", parcial: true), "c/ mayor 5"), "Calle Mayor 5");
        Ver("Corregir: con otro número, no", Corregir(Google("Calle Mayor", "5"), "Calle Mayor 7, Cantavieja"), "Calle Mayor 7, Cantavieja");
        Ver("Corregir: si se perdería un nombre (la barriada), no",
            Corregir(Google("Calle B", "5"), "Bda. Pinar, Calle B 5, Cantavieja"), "Barriada Pinar, Calle B 5, Cantavieja");
        Ver("Corregir: si tras el número hay algo que no es el piso ni la puerta, no",
            Corregir(Google("Calle Mayor", "5"), "Calle Mayor 5, Edificio Los Pinos, Cantavieja"), "Calle Mayor 5, Edificio Los Pinos, Cantavieja");

        Ver("Callejero de Google: la sesión y la dirección de las teselas",
            DireccionesPersonas.CallejeroGoogleAsync(Con("{}", teselas: """{"session":"SES-1","expiry":"1893456000","tileWidth":256}"""), "CLAVE-T", CancellationToken.None).Result ?? "null",
            "https://tile.googleapis.com/v1/2dtiles/{z}/{x}/{y}?session=SES-1&key=CLAVE-T");
        Ver("Callejero de Google: sin clave o sin sesión (la API sin activar), OpenStreetMap",
            (DireccionesPersonas.CallejeroGoogleAsync(Con("{}"), "", CancellationToken.None).Result ?? "null") + " "
            + (DireccionesPersonas.CallejeroGoogleAsync(Con("{}", teselas: """{"error":{"code":403}}"""), "CLAVE-T2", CancellationToken.None).Result ?? "null"),
            "null null");
    }

    // El cupo gratis de Google (CupoGoogle): lo que se apunta, los límites del día y del mes, y qué pasa sin cupo.
    private static void CupoDeGoogle(string carpeta)
    {
        string? archivoAntes = CupoGoogle.Archivo;
        var ahora = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

        try
        {
            CupoGoogle.Archivo = Path.Combine(carpeta, "cupo_prueba.json");
            CupoGoogle.AhoraUtc = () => ahora;

            int bien = Enumerable.Range(0, 301).Count(_ => CupoGoogle.Gastar(CupoGoogle.Servicio.Geocoding));
            Ver("Cupo de Google: como mucho 300 consultas al día (la 301, no; y no se apunta)",
                $"{bien} {CupoGoogle.Queda(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Gastado(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Queda(CupoGoogle.Servicio.Teselas)}",
                "300 False (300, 300) True");

            var segunda = new FalsoPorServidor(new Dictionary<string, string>
            {
                ["maps.googleapis.com"] = """{"status":"OK","results":[]}""",
                ["nominatim.openstreetmap.org"] = """[{"lat":"40.5","lon":"-0.4"}]"""
            });
            var (ubicacion, _) = DireccionesPersonas.SituarAsync(new System.Net.Http.HttpClient(segunda), "Calle Mayor 5, Cantavieja", "CLAVE-CUPO", "", CancellationToken.None).Result;
            Ver("Cupo de Google: agotado, no se le pregunta (lo busca OpenStreetMap)", $"{ubicacion?.Fuente} {string.Join(",", segunda.Pedidos)}", "OpenStreetMap nominatim.openstreetmap.org");
            Ver("Cupo de Google: agotado, sin callejero de Google (y el mapa, con OpenStreetMap)",
                (CupoGoogle.Gastar(CupoGoogle.Servicio.Teselas, 3000) ? "" : "no apuntó ")
                + (DireccionesPersonas.CallejeroGoogleAsync(new System.Net.Http.HttpClient(new FalsoPorServidor(new Dictionary<string, string>
                    { ["tile.googleapis.com"] = """{"session":"SES-CUPO","expiry":"1893456000"}""" })), "CLAVE-CUPO", CancellationToken.None).Result ?? "null")
                + " " + SCCosmos.CallejeroMapa.Js("https://tile.googleapis.com/v1/2dtiles/{z}/{x}/{y}?session=S&key=K").Contains("openstreetmap", StringComparison.Ordinal)
                + " " + SCCosmos.CallejeroMapa.Js("https://tile.googleapis.com/v1/2dtiles/{z}/{x}/{y}?session=S&key=K").Contains("googleapis", StringComparison.Ordinal),
                "null True False");

            ahora = ahora.AddDays(1);
            Ver("Cupo de Google: al día siguiente vuelve a haber (lo del mes sigue contando)",
                $"{CupoGoogle.Queda(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Gastado(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Gastado(CupoGoogle.Servicio.Teselas)}",
                "True (0, 300) (0, 3000)");
            Ver("Cupo de Google: con cupo, el mapa usa el de Google y apunta cada tesela",
                SCCosmos.CallejeroMapa.Js("https://tile.googleapis.com/v1/2dtiles/{z}/{x}/{y}?session=S&key=K").Contains("window.external.Tesela()", StringComparison.Ordinal),
                true);

            File.WriteAllText(CupoGoogle.Archivo, """{"Mes":"2026-12","Dia":"2026-12-11","GeocodingDia":0,"GeocodingMes":8999}""");
            Ver("Cupo de Google: como mucho 9.000 al mes (se lee lo apuntado en el archivo)",
                $"{CupoGoogle.Gastar(CupoGoogle.Servicio.Geocoding, 2)} {CupoGoogle.Gastar(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Queda(CupoGoogle.Servicio.Geocoding)}",
                "False True False");

            ahora = new DateTime(2027, 1, 1, 7, 59, 0, DateTimeKind.Utc);
            bool aunDiciembre = !CupoGoogle.Queda(CupoGoogle.Servicio.Geocoding);
            ahora = ahora.AddMinutes(2);
            Ver("Cupo de Google: el mes cambia a la medianoche del Pacífico (8:00 UTC)",
                $"{aunDiciembre} {CupoGoogle.Queda(CupoGoogle.Servicio.Geocoding)} {CupoGoogle.Gastado(CupoGoogle.Servicio.Geocoding)}", "True True (0, 0)");
        }
        finally
        {
            CupoGoogle.Archivo = archivoAntes;
            CupoGoogle.AhoraUtc = () => DateTime.UtcNow;
        }
    }

    // Sin conexión: ninguna petición llega.
    private sealed class SinRed : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage peticion, CancellationToken token) =>
            Task.FromException<System.Net.Http.HttpResponseMessage>(new System.Net.Http.HttpRequestException("sin red"));
    }

    // Google y TomTom de mentira a la vez: contesta según a qué servidor se pregunte (y apunta a cuáles).
    private sealed class FalsoPorServidor(Dictionary<string, string> respuestas) : System.Net.Http.HttpMessageHandler
    {
        public List<string> Pedidos { get; } = new();

        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage peticion, CancellationToken token)
        {
            Pedidos.Add(peticion.RequestUri?.Host ?? "");

            return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(respuestas.TryGetValue(peticion.RequestUri?.Host ?? "", out string? r) ? r : "{}")
            });
        }
    }

    // Google de mentira: apunta lo que se le pide y contesta lo que se le diga.
    private sealed class GoogleFalso(int estado, string respuesta) : System.Net.Http.HttpMessageHandler
    {
        public System.Net.Http.HttpRequestMessage? Ultima { get; private set; }

        public string Cuerpo { get; private set; } = "";

        protected override async Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage peticion, CancellationToken token)
        {
            Ultima = peticion;
            Cuerpo = peticion.Content is null ? "" : await peticion.Content.ReadAsStringAsync(token);

            return new System.Net.Http.HttpResponseMessage((System.Net.HttpStatusCode)estado) { Content = new System.Net.Http.StringContent(respuesta) };
        }
    }

    private static void Ver(string que, object obtenido, object esperado)
    {
        _total++;
        if (!Equals(obtenido, esperado)) { _fallos++; Console.WriteLine($"[FALLO] {que}: {obtenido} (se esperaba {esperado})"); }
    }

    // Datos de contacto frente a JW Hub: de lo que SCCosmos tiene distinto a propósito (las listas de
    // contacto) solo se avisa si JW Hub cambia (ContactoJwHub, lo anotado en JwHubUltimo).
    private static void ContactoFrenteAJwHub()
    {
        Ver("JW Hub: del teléfono, el email y la dirección, avisa sin nada aquí o si JW Hub cambia",
            string.Join(" ",
                ContactoJwHub.Avisar("", "600 1", null),
                ContactoJwHub.Avisar("600 1", " 600  1 ", null),
                ContactoJwHub.Avisar("600 1", "", null),
                ContactoJwHub.Avisar("600 1", "611 2", null),
                ContactoJwHub.Avisar("600 1", "611 2", "600 1"),
                ContactoJwHub.Avisar("622 3", "611 2", "600 1")),
            "False False True False False True");

        var anotacion = ContactoJwHub.Anotacion(("622 3", "ana@correo.es", ""), ("611 2", "", "Calle 1"), ("600 1", null, null));
        Ver("JW Hub: se anota lo que no avisa (lo que avisa, al resolverlo o descartarlo)",
            $"{anotacion.Telefono ?? "-"}|{anotacion.Email ?? "-"}|{anotacion.Direccion ?? "-"}", "-|-|");

        // La revisión del PC con una ficha inventada a la que se le cambiaron aquí el teléfono y la dirección.
        long ana = Ficha("JW1", "Prueba Jw, Ana", hub: "Prueba Jw, Ana");
        Exec($"UPDATE Personas SET Telefono = '611 222 333', Direccion = 'Calle Nueva 1' WHERE Id = {ana}");
        Persona DeJw(string telefono) => new Persona
        {
            Nombre = "Prueba Jw, Ana", NombreJWHub = "Prueba Jw, Ana", NombreComun = "Prueba Jw, Ana", CongregacionCodigo = "JW1",
            Telefono = telefono, Direccion = "Calle Vieja 9", Email = "", EmailJW = "", Nombramiento = "", Servicio = "",
            Privilegios = "", Solicitudes = "", Esperanza = "", Sexo = ""
        };
        int Conflictos(SyncHubWindow w) => ((System.Collections.IList)typeof(SyncHubWindow)
            .GetField("_conflictos", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(w)!).Count;
        string Anotado() { var u = DatabaseHelper.ObtenerUltimoJwHub()[ana]; return $"{u.Telefono}|{u.Direccion}"; }

        string trasLaPrimera = $"{Conflictos(new SyncHubWindow(new List<Persona> { DeJw("600 000 000") }))} {Anotado()}";
        string conLaMisma = $"{Conflictos(new SyncHubWindow(new List<Persona> { DeJw("600 000 000") }))}";
        string conOtra = $"{Conflictos(new SyncHubWindow(new List<Persona> { DeJw("622 444 555") }))} {Anotado()}";
        Ver("JW Hub (PC): distinto aquí, sin aviso y anotado; lo mismo, sin aviso; JW Hub cambia el teléfono, aviso (sin anotarlo hasta resolverlo)",
            $"{trasLaPrimera} / {conLaMisma} / {conOtra}",
            "0 600 000 000|Calle Vieja 9 / 0 / 1 600 000 000|Calle Vieja 9");
    }

    private static void Exec(string sql) { using var c = new SqliteConnection(_cadena); c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql; cmd.ExecuteNonQuery(); }

    private static string Texto(string sql) { using var c = new SqliteConnection(_cadena); c.Open(); using var cmd = c.CreateCommand(); cmd.CommandText = sql; return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? ""; }

    private static long Ficha(string congre, string nombre, string hub = "", string servicio = "", string nombramiento = "", string nacimiento = "", string origen = "JWHub")
    {
        Exec($"INSERT INTO Personas (Nombre, NombreJWHub, NombreComun, CongregacionCodigo, Servicio, Nombramiento, FechaNacimiento, OrigenRegistro) VALUES ('{nombre}', '{hub}', '{nombre}', '{congre}', '{servicio}', '{nombramiento}', '{nacimiento}', '{origen}')");
        return long.Parse(Texto("SELECT MAX(Id) FROM Personas"), CultureInfo.InvariantCulture);
    }

    private static PersonaJson Tarjeta(string nombre, string servicio = "", string nombramiento = "", string nacimiento = "", string horas = "") =>
        JsonSerializer.Deserialize<PersonaJson>(JsonSerializer.Serialize(new PersonaJson { Nombre = nombre, Servicio = servicio, Nombramiento = nombramiento, FechaNacimiento = nacimiento, FechaBautismo = "", Sexo = "", Esperanza = "", AnioServicio = "2026", Informe = new List<InformeJson> { new InformeJson { Mes = "septiembre", Participacion = true, CursosBiblicos = "", Horas = horas, Notas = "" } } }));

    private static void Guardar(string congre, string mes, params PersonaJson[] tarjetas) => DatabaseHelper.GuardarVersionHistoricaJSON(congre, mes, tarjetas.ToList());

    private static Persona Fila(string congre, string mes, long raiz) => DatabaseHelper.ObtenerPersonasHistoricasPorMes(congre, mes).First(p => p.Id == raiz || p.PersonaRaizId == raiz);

    private static string Campo(long id, string columna) => Texto($"SELECT {columna} FROM Personas WHERE Id = {id}");

    private static string Marca() => Texto("SELECT COALESCE(MAX(Seq), 0) FROM SCCosmos_Cambios");

    private static string Cambios(string desde) => Texto($"SELECT COUNT(*) FROM SCCosmos_Cambios WHERE Seq > {desde} AND Tabla = 'ActividadPersonas'");

    private static string Conflictos(string congre, params PersonaJson[] tarjetas) => ((TextBlock)new SyncJsonWindow(congre, tarjetas.ToList(), null, "2026-10").FindName("TxtNumConflictos")).Text;
}