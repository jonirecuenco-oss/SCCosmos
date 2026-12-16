using System.Globalization;

using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;
using SCCosmos.Mobile.Services;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Views;


// ============================================================================
// CADA VISITA CON LO SUYO
// ============================================================================
//
// Los botones «Visita 1, 2, 3…», qué pestañas tienen algo en cada visita, las
// anotaciones, la agenda y lo que ya se tramitó y se envió en el S-303. Las
// reglas son las de Windows (SincroCompartido/VisitasGuardadas, EnviosS303 y
// AgendasVisita).

public partial class VisitaDetallePage
{

    private List<VisitaGuardada> _visitas = new();

    // La que se está viendo; null si no está en el Calendario.
    private VisitaGuardada? _visita;

    // La pestaña que se está viendo.
    private string _pestana = "ministerio";

    private bool _anotacionesPreparadas;
    private bool _agendaPreparada;

    // Lo que había al leerlas: solo se guardan si se han cambiado aquí (si no, se pisaría lo escrito
    // mientras tanto en otro dispositivo).
    private string _anotacionesLeidas = "";

    // Lo que se envió y se decidió en esta visita; null si no consta nada.
    private EnvioS303? _envioS303;

    // El mensaje ya se envió, pero se está preparando otra vez.
    private bool _enviarOtraVez;


    private bool EsPasada =>
        _visita?.Pasada(DateTime.Today) == true;

    private bool SeVe(PartesVisita parte) =>
        _visita?.SeVe(parte, DateTime.Today) != false;

    private static PartesVisita ParteDe(string pestana) =>
        pestana switch
        {
            "programa" => PartesVisita.Programa,
            "notas" => PartesVisita.Notas,
            "anotaciones" => PartesVisita.Anotaciones,
            "territorios" => PartesVisita.Territorios,
            "contabilidad" => PartesVisita.Cuentas,
            "agenda" => PartesVisita.Agenda,
            "s303" => PartesVisita.S303,
            _ => PartesVisita.Publicadores
        };


    // ========================================================================
    // LOS BOTONES DE LAS VISITAS
    // ========================================================================

    private void LeerVisitas()
    {
        _visitas =
            DatabaseHelper
                .ObtenerVisitasGuardadas()
                .GetValueOrDefault((_semana.Congregacion ?? "").Trim())
            ?? new List<VisitaGuardada>();

        _visita =
            _visitas.FirstOrDefault(v =>
                v.Mes == _semana.FechaMartes.ToString("yyyy-MM", CultureInfo.InvariantCulture));
    }


    private void PintarBotonesVisitas()
    {
        LblPeriodo.Text =
            $"{_semana.RangoFechas} de {_semana.FechaDomingo:yyyy}";

        BotonesVisitas.Children.Clear();

        foreach (BotonVisita visita in VisitasGuardadas.Botones(
                     _visitas,
                     _visita?.Mes ?? "",
                     DateTime.Today))
        {
            var boton =
                new Button
                {
                    Text = visita.Texto,
                    IsEnabled = visita.ConDatos,
                    Opacity = visita.ConDatos || visita.Elegida ? 1 : 0.4,
                    BackgroundColor = Color.FromArgb(visita.Elegida ? "#0B6FC2" : "#2A3038"),
                    TextColor = Colors.White,
                    FontAttributes = visita.Elegida ? FontAttributes.Bold : FontAttributes.None,
                    FontSize = 12.5,
                    CornerRadius = 9,
                    Padding = new Thickness(12, 7)
                };

            SemanticProperties.SetDescription(
                boton,
                visita.Texto + ". " + visita.Detalle);

            VisitaGuardada destino =
                visita.Visita;

            boton.Clicked +=
                async (_, _) =>
                    await AbrirVisitaAsync(destino);

            BotonesVisitas.Children.Add(
                boton);
        }
    }


    // A otra visita, sin salir de la pestaña en la que se está (si de ella hay algo).
    private async Task AbrirVisitaAsync(
        VisitaGuardada visita)
    {
        if (visita.Mes == _visita?.Mes
            || OverlayCargando.IsVisible)
        {
            return;
        }

        GuardarAnotaciones();

        _semana =
            new SemanaCalendario
            {
                Id = (int)visita.Semana.SemanaId,
                FechaMartes = visita.Martes,
                Congregacion = _semana.Congregacion,
                Actividad = "Visita"
            };

        // Nada de la anterior: cada pestaña se vuelve a preparar al abrirla.
        _vista = null;
        _visita = null;
        _mesMinisterio = new DateTime(visita.Martes.Year, visita.Martes.Month, 1);
        _mesContabilidad = _mesMinisterio;
        _paginaTerritorios = 0;
        _programaPreparado = false;
        _notasPreparadas = false;
        _territoriosPreparados = false;
        _mapaPreparado = false;
        _contabilidadPreparada = false;
        _s303Preparado = false;
        _anotacionesPreparadas = false;
        _agendaPreparada = false;
        _enviarOtraVez = false;

        await CargarAsync();
    }


    // En una visita pasada, en gris las pestañas de lo que no hay nada de entonces.
    private async Task PintarPestanasAsync()
    {
        (string Clave, Button Boton)[] pestanas =
            BotonesPestanas();

        foreach ((string clave, Button boton) in pestanas)
        {
            boton.IsEnabled = SeVe(ParteDe(clave));
            boton.Opacity = boton.IsEnabled ? 1 : 0.4;
        }

        bool SePuede((string Clave, Button Boton) p) =>
            p.Boton.IsVisible && p.Boton.IsEnabled;

        // Si de la que se estaba viendo no hay nada en esta visita, la primera que tenga algo.
        string pestana =
            pestanas.Any(p => p.Clave == _pestana && SePuede(p))
                ? _pestana
                : pestanas
                    .OrderBy(p => p.Clave is "mapa" or "informacion" or "grupos")
                    .Where(SePuede)
                    .OrderByDescending(p => _visita is not null && (_visita.Partes & ParteDe(p.Clave)) != 0)
                    .Select(p => p.Clave)
                    .FirstOrDefault() ?? "ministerio";

        await MostrarPestanaAsync(
            pestana);
    }


    // ========================================================================
    // ANOTACIONES
    // ========================================================================
    // Las de este perfil, por el Id de la semana de la visita: las mismas que
    // se ven en el Calendario, en Inicio y en Windows.

    private void PrepararAnotaciones()
    {
        if (_anotacionesPreparadas)
        {
            return;
        }

        long semanaId =
            _visita?.Semana.SemanaId ?? 0;

        TxtAnotaciones.IsEnabled =
            semanaId > 0;

        TxtAnotaciones.Text =
            DatabaseHelper.ObtenerAnotacionesSemana(
                semanaId);

        _anotacionesLeidas =
            TxtAnotaciones.Text ?? "";

        PintarArchivos(
            PanelArchivosAnotaciones,
            DatabaseHelper.ObtenerArchivosAnotacionesSemana(
                semanaId));

        _anotacionesPreparadas = true;
    }


    private void TxtAnotaciones_Unfocused(
        object? sender,
        FocusEventArgs e) =>
        GuardarAnotaciones();


    // Solo si se han llegado a leer (sin leer, el cuadro está vacío y se borrarían) y si cambian.
    private void GuardarAnotaciones()
    {
        string texto =
            TxtAnotaciones.Text ?? "";

        if (!_anotacionesPreparadas
            || _visita is null
            || texto == _anotacionesLeidas)
        {
            return;
        }

        try
        {
            DatabaseHelper.GuardarAnotacionesSemana(
                _visita.Semana.SemanaId,
                texto);

            _anotacionesLeidas = texto;
        }
        catch (Exception ex)
        {
            _ = DisplayAlert(
                "Anotaciones",
                "No se pudieron guardar:\n\n" + ex.Message,
                "Aceptar");
        }
    }


    protected override void OnDisappearing()
    {
        base.OnDisappearing();

        GuardarAnotaciones();
    }


    // ========================================================================
    // AGENDA
    // ========================================================================

    private async Task PrepararAgendaAsync()
    {
        if (_agendaPreparada
            || _vista is null)
        {
            return;
        }

        string codigo = _vista.CongregacionCodigo;
        string mes = _vista.MesReferencia;

        ((int Id, string Nombre)? word, List<string> puntos) =
            await Task.Run(() =>
                DatabaseHelper.EnArchivo(c => (
                    AgendasVisita.Buscar(c, codigo, mes),
                    AgendasVisita.Puntos(c, codigo, mes))));

        // Aparte de las de S-303: ahí puede haber decisiones ya elegidas.
        List<RecomendacionS2Mobile> pendientes =
            await LeerTramitadosAsync();

        PintarArchivos(
            PanelAgendaWord,
            word is { } hecha
                ? new List<(int Id, string Nombre)> { hecha }
                : new List<(int Id, string Nombre)>(),
            EsPasada
                ? "De esta visita no hay agenda en Word."
                : "Aún no está hecha: se prepara en Windows, en Visitas › Agenda.");

        PintarLineas(
            PanelAgendaPuntos,
            puntos.Select((p, i) => $"{i + 1}. {p}"),
            "No hay puntos apuntados.");

        static string Linea(string hermano, string tipo, string como) =>
            $"• {hermano}: {tipo}" + (string.IsNullOrWhiteSpace(como) ? "" : $" ({como.Trim()})");

        PintarLineas(
            PanelAgendaRecomendaciones,
            pendientes
                .Select(r => Linea(r.Hermano, r.Tipo, r.RecomendadoComo))
                .Concat((_envioS303?.Decisiones ?? new List<DecisionS2>())
                    .Select(d => Linea(d.Hermano, d.Tipo, d.RecomendadoComo) + " — " + d.Resultado.ToLowerInvariant())),
            EsPasada
                ? "De esta visita no consta ninguna recomendación."
                : "No hay recomendaciones ni bajas pendientes en JW Hub para esta visita.");

        _agendaPreparada = true;
    }


    // ========================================================================
    // S-303: LO TRAMITADO Y LO ENVIADO
    // ========================================================================

    private List<(int Id, string Nombre)> _cartas = new();


    // Lee lo tramitado en esta visita y sus cartas, y devuelve las recomendaciones que siguen pendientes (en
    // una visita pasada ya no hay).
    private async Task<List<RecomendacionS2Mobile>> LeerTramitadosAsync()
    {
        if (_vista is null)
        {
            return new List<RecomendacionS2Mobile>();
        }

        string nombre = _vista.CongregacionNombre;
        string codigo = _vista.CongregacionCodigo;
        string mes = _vista.MesReferencia;
        VisitaGuardada? visita = _visita;
        List<VisitaGuardada> visitas = _visitas;

        (List<RecomendacionS2Mobile> pendientes, _envioS303, _cartas) =
            await Task.Run(() => (
                DatabaseHelper
                    .ObtenerRecomendacionesS2VisitaMobile(nombre, codigo)
                    .Where(r => EnviosS303.EsDeLaVisita(r.Fecha, visita, visitas, DateTime.Today))
                    .ToList(),
                DatabaseHelper.EnArchivo(c => EnviosS303.Leer(c, codigo, mes)),
                DatabaseHelper.EnArchivo(c => EnviosS303.Cartas(c, codigo, mes))));

        return pendientes;
    }


    // La tabla de S-303: las que siguen pendientes (cada una a «No» hasta que se elija) y lo ya tramitado. Al
    // preparar el correo se tramita lo que haya en _s2Ui: después, siempre hay que volver a leerlo.
    private async Task CargarTablaS2Async()
    {
        _s2Ui =
            (await LeerTramitadosAsync())
                .Select(r => new RecomendacionS2Ui { Original = r })
                .ToList();

        PintarS2();
        PintarTramitadosS2();
    }


    private void PintarTramitadosS2()
    {
        List<DecisionS2> decisiones =
            _envioS303?.Decisiones ?? new List<DecisionS2>();

        PanelPendientesS2.IsVisible = !EsPasada;
        BtnPlantillaS303.IsVisible = !EsPasada;

        PanelTramitadosS2.IsVisible =
            EsPasada || decisiones.Count > 0 || _cartas.Count > 0;

        PintarLineas(
            PanelTramitadosS2Filas,
            decisiones.Select(d =>
                $"{d.Hermano}\n" + string.Join(" · ", new[] { d.Tipo, d.RecomendadoComo, d.Resultado, d.Fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) }.Where(t => !string.IsNullOrWhiteSpace(t)))),
            _cartas.Count > 0
                ? "No consta qué se aprobó o se canceló (se anota desde la versión 2.1.147). Está lo que hay en el Archivo del circuito:"
                : "De esta visita no consta ningún nombramiento ni baja.");

        PintarArchivos(
            PanelTramitadosS2Filas,
            _cartas,
            vaciar: false);
    }


    // El mensaje: si se envió, se ve sin poder cambiarlo; si no, se escribe aquí y se prepara el correo.
    // En una visita pasada de la que no consta ninguno, no sale nada.
    private async Task PintarMensajeS303Async()
    {
        if (_vista is null)
        {
            return;
        }

        bool enviado =
            _envioS303?.Enviado is not null
            && (EsPasada || !_enviarOtraVez);

        bool porEnviar =
            !enviado && !EsPasada;

        PanelMensajeS303.IsVisible = enviado || porEnviar;
        LblDatosEnvioS303.IsVisible = enviado;
        PanelCopiaSRV.IsVisible = porEnviar;
        BtnEnviarS303.IsVisible = porEnviar;
        BtnEnviarOtraVezS303.IsVisible = enviado && !EsPasada;
        TxtAsuntoS303.IsReadOnly = enviado;
        TxtCuerpoS303.IsReadOnly = enviado;

        if (enviado)
        {
            LblDatosEnvioS303.Text =
                $"Enviado el {_envioS303!.Enviado!.Value.ToString("d 'de' MMMM 'de' yyyy 'a las' H:mm", CultureInfo.GetCultureInfo("es-ES"))} a {_envioS303.Para}"
                + (_envioS303.Adjuntos.Count > 0 ? "\nCon: " + string.Join(", ", _envioS303.Adjuntos) : "");

            TxtAsuntoS303.Text = _envioS303.Asunto;
            TxtCuerpoS303.Text = HtmlATextoPlano(_envioS303.Cuerpo);

            return;
        }

        string nombre =
            _vista.CongregacionNombre;

        (string asunto, string cuerpo) =
            await Task.Run(() => (
                DatabaseHelper.ObtenerConfiguracionVisitaMobile(
                    "Asunto_Envío de S-303",
                    "Informe S-303"),
                DatabaseHelper.ObtenerConfiguracionVisitaMobile(
                    "Email_Envío de S-303",
                    "Queridos hermanos,<br><br>Adjunto el informe S-303 de la visita.<br><br>Un saludo cariñoso.")));

        TxtAsuntoS303.Text = asunto.Replace("[Congregacion]", nombre);
        TxtCuerpoS303.Text = HtmlATextoPlano(cuerpo.Replace("[Congregacion]", nombre));
    }


    private async void BtnEnviarOtraVezS303_Clicked(
        object sender,
        EventArgs e)
    {
        _enviarOtraVez = true;

        await PintarMensajeS303Async();
    }


    // Lo que se acaba de hacer fuera (JW Hub, el correo), a la base. Si no se puede, no para lo demás: se avisa.
    private async Task AnotarEnEnvioAsync(
        Action<Microsoft.Data.Sqlite.SqliteConnection> anotar)
    {
        try
        {
            await Task.Run(() =>
                DatabaseHelper.EnArchivo(anotar));
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "S-303",
                "Está hecho, pero no se ha podido guardar en la visita:\n\n" + ex.Message,
                "Aceptar");
        }
    }


    // ========================================================================
    // LISTAS
    // ========================================================================

    private static void PintarLineas(
        VerticalStackLayout panel,
        IEnumerable<string> lineas,
        string siVacio)
    {
        panel.Children.Clear();

        foreach (string linea in lineas)
        {
            panel.Children.Add(
                new Label
                {
                    Text = linea,
                    TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF"),
                    FontSize = 13,
                    LineBreakMode = LineBreakMode.WordWrap
                });
        }

        if (panel.Children.Count == 0)
        {
            panel.Children.Add(
                TextoVacio(siVacio));
        }
    }


    private static Label TextoVacio(string texto) =>
        new()
        {
            Text = texto,
            TextColor = TemaMovil.Color("TextoSecundario", "#B0B6BE"),
            FontSize = 12,
            LineBreakMode = LineBreakMode.WordWrap
        };


    // Archivos de Documentos: el nombre y «Ver» (se abre con su programa, solo para verlo).
    private void PintarArchivos(
        VerticalStackLayout panel,
        List<(int Id, string Nombre)> archivos,
        string siVacio = "",
        bool vaciar = true)
    {
        if (vaciar)
        {
            panel.Children.Clear();
        }

        foreach ((int id, string nombre) in archivos)
        {
            var ver =
                new Button
                {
                    Text = "Ver",
                    BackgroundColor = TemaMovil.Color("SuperficieAlta", "#242830"),
                    TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF"),
                    FontSize = 12,
                    CornerRadius = 8,
                    Padding = new Thickness(14, 6)
                };

            ver.Clicked +=
                async (_, _) =>
                    await VerArchivoAsync(id, nombre);

            var fila =
                new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    },
                    ColumnSpacing = 8
                };

            fila.Add(
                new Label
                {
                    Text = nombre,
                    TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF"),
                    FontSize = 13,
                    LineBreakMode = LineBreakMode.WordWrap,
                    VerticalOptions = LayoutOptions.Center
                },
                0,
                0);

            fila.Add(
                ver,
                1,
                0);

            panel.Children.Add(
                fila);
        }

        if (archivos.Count == 0
            && siVacio.Length > 0)
        {
            panel.Children.Add(
                TextoVacio(siVacio));
        }
    }


    private async Task VerArchivoAsync(
        int documentoId,
        string nombre)
    {
        try
        {
            byte[] contenido =
                await Task.Run(() =>
                    DatabaseHelper.EnArchivo(c =>
                        ArchivoCircuitoDatos.LeerArchivo(c, documentoId)));

            if (contenido.Length == 0)
            {
                throw new FileNotFoundException(
                    "El archivo ya no está en la base de datos.");
            }

            string ruta =
                Path.Combine(
                    FileSystem.CacheDirectory,
                    string.Concat(nombre.Select(x => Path.GetInvalidFileNameChars().Contains(x) ? '_' : x)));

            await File.WriteAllBytesAsync(
                ruta,
                contenido);

            await Launcher.Default.OpenAsync(
                new OpenFileRequest(
                    nombre,
                    new ReadOnlyFile(ruta)));
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo",
                "No se pudo abrir:\n\n" + ex.Message,
                "Aceptar");
        }
    }
}
