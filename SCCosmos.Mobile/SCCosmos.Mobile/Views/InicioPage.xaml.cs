using SCCosmos.Sincro;
using System.Collections.ObjectModel;
using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;
using SCCosmos.Mobile.Services;

namespace SCCosmos.Mobile.Views;

public partial class InicioPage : ContentPage, IActualizableMobile
{
    public ObservableCollection<ActividadHoy>
        ProgramaHoy
    { get; } = new();

    private SemanaCalendario? _semanaActual;

    // Programa del día en Inicio: código y mes de la visita en curso, día
    // elegido y el lunes de esa semana (para no salirse de ella).
    private string _codigoVisitaActual = "";
    private string _mesVisitaActual = "";
    private DateTime _diaPrograma;
    private DateTime _lunesVisitaActual;

    private SemanaCalendario? _proximaActividad;

    public InicioPage()
    {
        InitializeComponent();

        BindingContext = this;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        await CargarPaginaAsync();
        Perf.Registrar("Inicio", reloj.ElapsedMilliseconds);

        // Mantiene al día las notificaciones del sistema y el contador
        // del icono de la app.
        _ = AlertasNotificacionService
            .ActualizarAsync();

        // Comprobación de versión nueva (una vez por sesión).
        _ = ComprobarActualizacionAsync();
    }


    private static bool _actualizacionComprobada;

    /// <summary>
    /// Comprueba si hay una versión nueva. Si la actualización automática
    /// está activada se descarga sola y se abre el instalador; si no, se
    /// pregunta antes.
    /// </summary>
    private async Task ComprobarActualizacionAsync()
    {
        if (_actualizacionComprobada)
        {
            return;
        }

        _actualizacionComprobada = true;

        try
        {
            await Task.Delay(
                TimeSpan.FromSeconds(10));

            var resultado =
                await ActualizacionMobileService
                    .ComprobarAsync();

            if (!ActualizacionMobileService.HayNueva(
                    resultado))
            {
                return;
            }

            var version =
                resultado.Version;

            if (!ActualizacionMobileService.AutoActiva)
            {
                string notas =
                    (version.Notas ?? "").Trim();

                if (notas.Length > 400)
                {
                    notas =
                        notas.Substring(0, 400) + "…";
                }

                bool actualizar =
                    await DisplayAlert(
                        "Actualización disponible",
                        "Hay una versión nueva de SCCosmos (v"
                        + version.Numero + ").\n\n"
                        + (notas.Length == 0
                            ? ""
                            : notas + "\n\n")
                        + "¿Descargarla e instalarla ahora?",
                        "Actualizar",
                        "Más tarde");

                if (!actualizar)
                {
                    return;
                }
            }

            bool ok =
                await ActualizacionMobileService
                    .DescargarEInstalarAsync(
                        version);

            if (!ok)
            {
                await DisplayAlert(
                    "Actualización",
                    "No se pudo descargar la actualización. "
                    + "Puedes intentarlo de nuevo desde "
                    + "Configuración.",
                    "Aceptar");
            }
        }
        catch
        {
        }
    }

    public void DatosActualizados()
    {
        try
        {
            _ = CargarPaginaAsync();
        }
        catch
        {
        }
    }


    private async Task CargarPaginaAsync()
    {
        LblError.IsVisible = false;

        try
        {
            if (!DatabaseHelper.ExisteBaseLocal)
            {
                MostrarSinBaseDatos();
                return;
            }

            // La esposa del SC no ve la campana de alertas ni recibe
            // notificaciones.
            PanelCampana.IsVisible =
                PerfilAccesoService.AccesoCompleto;

            PintarCoche();

            // La campana se pinta según las alertas pendientes: gris si
            // no hay ninguna, dorada con el número si las hay.
            try
            {
                var relojAlertas =
                    System.Diagnostics.Stopwatch.StartNew();

                int pendientes =
                    (await Task.Run(
                        () => AlertasMobileService.Calcular()))
                    .Count;

                ActualizarCampana(
                    pendientes);

                Services.Perf.Registrar(
                    "Inicio.Alertas",
                    relojAlertas.ElapsedMilliseconds);
            }
            catch
            {
            }

            // Si el dispositivo lo usa la esposa del SC, el saludo es con su
            // nombre (Nombre de la esposa); si no está puesto, se usa el
            // nombre del SC.
            bool esEsposa =
                PerfilAccesoService.Configurado
                && !PerfilAccesoService.EsHombre;

            string nombre =
                await Task.Run(() =>
                    DatabaseHelper.ObtenerConfiguracion(
                        esEsposa
                            ? "NombreEsposaSC"
                            : "NombreSC",
                        ""));

            if (string.IsNullOrWhiteSpace(nombre)
                && esEsposa)
            {
                nombre =
                    await Task.Run(() =>
                        DatabaseHelper.ObtenerConfiguracion(
                            "NombreSC",
                            ""));
            }

            TxtSaludo.Text =
                string.IsNullOrWhiteSpace(nombre)
                    ? "¡Hola!"
                    : $"¡Hola, {nombre}!";

            var relojSemana =
                System.Diagnostics.Stopwatch.StartNew();

            Task semanaTask =
                CargarSemanaActualAsync();

            var relojEstadisticas =
                System.Diagnostics.Stopwatch.StartNew();

            Task estadisticasTask =
                CargarEstadisticasAsync();

            await Task.WhenAll(
                semanaTask,
                estadisticasTask);

            Services.Perf.Registrar(
                "Inicio.Semana",
                relojSemana.ElapsedMilliseconds);

            Services.Perf.Registrar(
                "Inicio.Estadisticas",
                relojEstadisticas.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            LblError.Text =
                $"No se pudo cargar Inicio: {ex.Message}";

            LblError.IsVisible = true;
        }
    }

    /// <summary>
    /// Pinta la campana: gris si no hay alertas, dorada con el número
    /// de alertas pendientes si las hay.
    /// </summary>
    private void ActualizarCampana(
        int pendientes)
    {
        try
        {
            bool hay =
                pendientes > 0;

            LblCampana.Text =
                hay ? "🔔" : "🔕";

            LblCampana.Opacity =
                hay ? 1.0 : 0.45;

            BadgeCampana.IsVisible =
                hay;

            LblCampanaNumero.Text =
                pendientes > 99
                    ? "99+"
                    : pendientes.ToString();
        }
        catch
        {
        }
    }


    // La semana (su martes) de las anotaciones de la tarjeta de esta semana y
    // sus actividades (cada una tiene las suyas: AnotacionesSemana).
    private DateTime _martesAnotaciones;

    private List<(long Id, string Nombre, string Texto)> _actividadesAnotaciones =
        new();

    private void MostrarAnotaciones(
        List<(long Id, string Nombre, string Texto)> actividades)
    {
        _actividadesAnotaciones =
            actividades;

        var conTexto =
            actividades
                .Where(a => a.Texto.Length > 0)
                .ToList();

        // Con varias actividades en la semana, cada texto bajo la suya.
        string texto =
            actividades.Count > 1
                ? string.Join(
                    "\n\n",
                    conTexto.Select(a => a.Nombre + "\n" + a.Texto))
                : string.Concat(
                    conTexto.Select(a => a.Texto));

        LblAnotacionesSemana.Text =
            texto.Length > 0
                ? texto
                : "Añadir anotaciones de esta semana";

        LblAnotacionesSemana.TextColor =
            texto.Length > 0
                ? TemaMovil.Color("TextoPrincipal", "#FFFFFF")
                : TemaMovil.Color("TextoSecundario", "#B0B6BE");

        PanelAnotacionesSemana.IsVisible =
            true;
    }

    private async void Anotaciones_Tapped(
        object sender,
        TappedEventArgs e)
    {
        // Sin nada guardado en la semana: Id 0 (se guarda al anotar).
        long id =
            0;

        string nombre =
            "";

        if (_actividadesAnotaciones.Count == 1)
        {
            (id, nombre, _) =
                _actividadesAnotaciones[0];
        }
        else if (_actividadesAnotaciones.Count > 1)
        {
            // Con varias actividades, de cuál (con su número si dos se llaman igual).
            string[] opciones =
                _actividadesAnotaciones
                    .Select((a, i) =>
                        _actividadesAnotaciones.Count(b => b.Nombre == a.Nombre) > 1
                            ? $"{a.Nombre} ({i + 1})"
                            : a.Nombre)
                    .ToArray();

            string? elegida =
                await DisplayActionSheet(
                    "¿De qué actividad?",
                    "Cancelar",
                    null,
                    opciones);

            int indice =
                Array.IndexOf(
                    opciones,
                    elegida);

            if (indice < 0)
            {
                return;
            }

            (id, nombre, _) =
                _actividadesAnotaciones[indice];
        }

        await Navigation.PushAsync(
            new AnotacionesSemanaPage(
                id,
                _martesAnotaciones,
                nombre,
                texto => { _ = RecargarAnotacionesAsync(); }));
    }

    private async Task RecargarAnotacionesAsync()
    {
        DateTime martes =
            _martesAnotaciones;

        MostrarAnotaciones(
            await Task.Run(() =>
                DatabaseHelper.ObtenerAnotacionesDeLaSemana(
                    martes)));
    }

    private async Task CargarSemanaActualAsync()
    {
        DateTime hoy =
            DateTime.Today;

        // La semana empieza en LUNES: se toma el lunes de esta semana y el
        // martes (la fecha con la que se guardan las semanas) es el
        // siguiente día. Así en lunes ya aparece la semana que empieza.
        int diasDesdeLunes =
            ((int)hoy.DayOfWeek
             - (int)DayOfWeek.Monday
             + 7) % 7;

        DateTime lunesDeEstaSemana =
            hoy.AddDays(-diasDesdeLunes).Date;

        DateTime martesDeEstaSemana =
            lunesDeEstaSemana.AddDays(1);

        string fechaIso =
            martesDeEstaSemana.ToString(
                "yyyy-MM-dd");

        await CargarProximaActividadAsync(
            martesDeEstaSemana);

        SemanaCalendario? semana =
            await Task.Run(() =>
                DatabaseHelper.ObtenerSemana(
                    fechaIso));

        _semanaActual = semana;

        // Las anotaciones de la semana de este perfil (AnotacionesSemana):
        // cada uno ve las suyas; al tocarlas, se escriben.
        _martesAnotaciones =
            martesDeEstaSemana;

        await RecargarAnotacionesAsync();

        CargarHorasMes();

        ProgramaHoy.Clear();

        _codigoVisitaActual = "";

        // El tiempo de hoy (si hay visita, se vuelve a cargar con el día que se vea).
        _ = CargarTiempoAsync();
        _mesVisitaActual = "";

        PanelProgramaDia.IsVisible = false;
        NavDiaPrograma.IsVisible = false;
        PanelVisita.IsVisible = false;
        PanelOtraActividad.IsVisible = false;
        TxtSinDatos.IsVisible = false;
        LblTipoSemana.IsVisible = true;
        LblTipoSemana.TextColor = Color.FromArgb("#858C96");
        MarcoIconoSemana.IsVisible = true;
        BtnVerVisitaSemana.IsVisible = false;

        if (semana == null)
        {
            LblTipoSemana.Text =
                "SEMANA ACTUAL";

            LblActividad.Text =
                "Sin actividad";

            LblFechas.Text =
                FormatearRango(
                    martesDeEstaSemana);

            TxtSinDatos.IsVisible = true;

            return;
        }

        LblFechas.Text =
            "📅 " + semana.RangoFechas;

        LblActividad.Text =
            string.IsNullOrWhiteSpace(
                semana.Actividad)
                ? "Sin actividad"
                : semana.Actividad;

        if (EsVisita(semana))
        {
            // Tarjeta como la de Windows: antetítulo azul, nombre de la
            // congregación como título (ojo a la derecha) y fechas.
            LblTipoSemana.Text =
                "VISITA A CONGREGACIÓN";

            LblTipoSemana.TextColor =
                Color.FromArgb("#4BA3E3");

            MarcoIconoSemana.IsVisible =
                false;

            BtnVerVisitaSemana.IsVisible =
                await Task.Run(() =>
                    SCCosmos.Sincro.VisitasGuardadas.ConDatos(
                        DatabaseHelper.ObtenerVisitasGuardadas(),
                        semana.Congregacion,
                        semana.FechaMartes));

            PanelVisita.IsVisible = true;

            LblActividad.Text =
                string.IsNullOrWhiteSpace(
                    semana.Congregacion)
                    ? "Visita"
                    : semana.Congregacion;

            if (!string.IsNullOrWhiteSpace(
                    semana.Acompanante))
            {
                LblAcompanante.Text =
                    $"Acompañante: {semana.AcompananteVisual}";

                LblAcompanante.IsVisible =
                    true;
            }
            else
            {
                LblAcompanante.IsVisible =
                    false;
            }

            string codigo =
                await Task.Run(() =>
                    DatabaseHelper
                        .ObtenerCodigoCongregacion(
                            semana.Congregacion));

            if (!string.IsNullOrWhiteSpace(codigo))
            {
                string mes =
                    martesDeEstaSemana.ToString(
                        "yyyy-MM");

                // Para poder mover el programa de día en día.
                _codigoVisitaActual =
                    codigo;

                _mesVisitaActual =
                    mes;

                _lunesVisitaActual =
                    martesDeEstaSemana.AddDays(-1);

                _diaPrograma =
                    hoy;

                ActualizarEtiquetaDiaPrograma();

                await CargarProgramaDelDiaAsync(
                    codigo,
                    mes,
                    hoy.DayOfWeek);
            }
        }
        else
        {
            LblTipoSemana.Text =
                "ACTIVIDAD DE LA SEMANA";

            LblIconoSemana.Text =
                "◆";

            PanelOtraActividad.IsVisible =
                true;

            string detalle =
                semana.CongregacionVisual;

            if (string.IsNullOrWhiteSpace(detalle))
            {
                detalle =
                    semana.Tipo;
            }

            LblOtraActividad.Text =
                detalle;
        }
    }

    /// <summary>
    /// Comprueba si la semana es una visita, como hace Windows: se admite
    /// cualquier variante de mayúsculas/minúsculas o espacios y también el
    /// tipo «Visita SC».
    /// </summary>
    /// <summary>Minutos de la hora («9:30» → 570); sin hora, al final.</summary>
    private static int OrdenHora(
        string hora)
    {
        string valor =
            (hora ?? "").Trim();

        if (valor.Length == 0)
        {
            return int.MaxValue;
        }

        string[] formatos =
        {
            @"h\:mm",
            @"hh\:mm",
            @"h\.mm",
            @"hh\.mm"
        };

        if (TimeSpan.TryParseExact(
                valor,
                formatos,
                System.Globalization.CultureInfo.InvariantCulture,
                out TimeSpan ts))
        {
            return (int)ts.TotalMinutes;
        }

        if (DateTime.TryParse(
                valor,
                System.Globalization.CultureInfo.GetCultureInfo("es-ES"),
                System.Globalization.DateTimeStyles.NoCurrentDateDefault,
                out DateTime dt))
        {
            return dt.Hour * 60 + dt.Minute;
        }

        return int.MaxValue - 1;
    }


    private static bool EsVisita(
        SemanaCalendario semana)
    {
        string actividad =
            (semana.Actividad ?? "").Trim();

        string tipo =
            (semana.Tipo ?? "").Trim();

        return actividad.Equals(
                   "Visita",
                   StringComparison.OrdinalIgnoreCase)
               ||
               tipo.StartsWith(
                   "Visita",
                   StringComparison.OrdinalIgnoreCase);
    }


    private int _columnasEstadisticas = 2;

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);

        if (width <= 0)
        {
            return;
        }

        // Tablet o fold abierto: el resumen reparte las tarjetas en más
        // columnas para aprovechar el ancho.
        int columnas =
            width >= 900 ? 4 : width >= 600 ? 3 : 2;

        if (columnas != _columnasEstadisticas)
        {
            _columnasEstadisticas = columnas;
            AdaptarEstadisticas(columnas);
        }
    }

    private void AdaptarEstadisticas(int columnas)
    {
        if (GridEstadisticas == null)
        {
            return;
        }

        GridEstadisticas.ColumnDefinitions.Clear();

        for (int i = 0; i < columnas; i++)
        {
            GridEstadisticas.ColumnDefinitions.Add(
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        }

        int filas =
            (GridEstadisticas.Children.Count + columnas - 1) / columnas;

        GridEstadisticas.RowDefinitions.Clear();

        for (int i = 0; i < filas; i++)
        {
            GridEstadisticas.RowDefinitions.Add(
                new RowDefinition(new GridLength(1, GridUnitType.Auto)));
        }

        for (int i = 0; i < GridEstadisticas.Children.Count; i++)
        {
            IView hijo =
                GridEstadisticas.Children[i];

            GridEstadisticas.SetRow(hijo, i / columnas);
            GridEstadisticas.SetColumn(hijo, i % columnas);
        }
    }

    private async void BtnDiaAnterior_Clicked(
        object sender,
        EventArgs e)
    {
        await CambiarDiaProgramaAsync(-1);
    }


    private async void BtnDiaSiguiente_Clicked(
        object sender,
        EventArgs e)
    {
        await CambiarDiaProgramaAsync(1);
    }


    private async Task CambiarDiaProgramaAsync(
        int dias)
    {
        if (string.IsNullOrWhiteSpace(
                _codigoVisitaActual))
        {
            return;
        }

        DateTime nuevo =
            _diaPrograma.AddDays(dias);

        // Dentro de la semana de la visita (lunes a domingo).
        if (_lunesVisitaActual != default
            && (nuevo < _lunesVisitaActual
                || nuevo > _lunesVisitaActual.AddDays(6)))
        {
            return;
        }

        _diaPrograma =
            nuevo;

        ActualizarEtiquetaDiaPrograma();

        await CargarProgramaDelDiaAsync(
            _codigoVisitaActual,
            _mesVisitaActual,
            nuevo.DayOfWeek);
    }


    private void ActualizarEtiquetaDiaPrograma()
    {
        try
        {
            string texto;

            if (_diaPrograma.Date == DateTime.Today)
            {
                texto = "HOY";
            }
            else if (_diaPrograma.Date == DateTime.Today.AddDays(1))
            {
                texto = "MAÑANA";
            }
            else if (_diaPrograma.Date == DateTime.Today.AddDays(-1))
            {
                texto = "AYER";
            }
            else
            {
                texto =
                    _diaPrograma.ToString(
                        "dddd d MMM",
                        System.Globalization.CultureInfo
                            .GetCultureInfo("es-ES"))
                        .ToUpperInvariant();
            }

            LblDiaPrograma.Text =
                texto;

            // El tiempo sigue al día que se ve.
            _ = CargarTiempoAsync();
        }
        catch
        {
        }
    }


    // =========================================================
    // TIEMPO (AEMET)
    // =========================================================

    private CancellationTokenSource? _cargaTiempo;


    /// <summary>
    /// El tiempo del día que se ve en las actividades (en la semana de la
    /// visita se puede cambiar de día) o el de hoy, en el sitio donde se va a
    /// estar: el salón de la congregación visitada o, si no, la ubicación.
    /// </summary>
    // El día del cuadro del tiempo: el que se ve en la semana de la visita o, si no, hoy.
    private DateTime DiaTiempo() =>
        string.IsNullOrWhiteSpace(_codigoVisitaActual) || _diaPrograma == default
            ? DateTime.Today
            : _diaPrograma.Date;


    /// <summary>
    /// Dónde ver el tiempo esta semana: donde estoy, la actividad (el salón de la
    /// visita) o un pueblo de la congregación. Se sincroniza y lo sigue el widget.
    /// </summary>
    private async void UbicacionTiempo_Tapped(object? sender, TappedEventArgs e)
    {
        try
        {
            DateTime dia = DiaTiempo();

            var (opciones, elegida) =
                await Task.Run(() => TiempoAemetService.OpcionesParaDia(dia));

            // La puesta, con su marca (sin depender del color).
            string[] textos =
                opciones.Select((o, i) => (i == elegida ? "✓ " : "") + o.Texto).ToArray();

            string? respuesta =
                await DisplayActionSheet("¿Dónde quieres ver el tiempo esta semana?", "Cancelar", null, textos);

            int indice = Array.IndexOf(textos, respuesta);

            if (indice < 0 || indice == elegida)
            {
                return;
            }

            LblPieTiempo.Text = "Buscando el tiempo de " + opciones[indice].Texto + "…";
            LblPieTiempo.IsVisible = true;

            await TiempoAemetService.ElegirAsync(dia, opciones[indice]);
            await CargarTiempoAsync();

            SCCosmos.Mobile.Platforms.Android.SccosmosWidgetProvider.ActualizarTodos();
        }
        catch
        {
        }
    }


    private async Task CargarTiempoAsync()
    {
        _cargaTiempo?.Cancel();

        var cancelacion =
            _cargaTiempo = new CancellationTokenSource();

        DateTime dia = DiaTiempo();

        try
        {
            bool hayVisita =
                await Task.Run(() => TiempoAemetService.HayVisita(dia));

            // Sin visita ese día: el tiempo es el de donde está el móvil.
            if (!hayVisita)
            {
                await TiempoAemetService.ActualizarUbicacionAsync(pedirPermiso: true);
            }

            TiempoDia? tiempo =
                await Task.Run(() => TiempoAemetService.ObtenerAsync(dia, cancelacion.Token));

            if (cancelacion.IsCancellationRequested)
            {
                return;
            }

            PintarTiempo(tiempo, hayVisita);

            // Los próximos días y los avisos nuevos (notificación), sin esperar.
            if (dia == DateTime.Today)
            {
                _ = Task.Run(() => TiempoAemetService.ActualizarEnSegundoPlanoAsync(CancellationToken.None));
            }
        }
        catch
        {
        }
    }


    private void PintarTiempo(
        TiempoDia? tiempo,
        bool hayVisita)
    {
        var es =
            System.Globalization.CultureInfo.GetCultureInfo("es-ES");

        TarjetaTiempo.IsVisible = true;
        PanelHorasTiempo.Children.Clear();
        LblMaxMinTiempo.Text = "";

        // Abajo solo sale un mensaje cuando no hay previsión.
        LblPieTiempo.Text = "";
        LblPieTiempo.IsVisible = false;

        if (tiempo is null)
        {
            LblTituloTiempo.Text = "TIEMPO";
            LblPieTiempo.Text =
                hayVisita
                    ? "No se ha podido obtener la previsión de AEMET."
                    : TiempoAemetService.ProblemaUbicacion.Length > 0
                        ? TiempoAemetService.ProblemaUbicacion
                        : "Activa la ubicación para ver el tiempo donde estás.";
            LblPieTiempo.IsVisible = true;
            return;
        }

        LblTituloTiempo.Text =
            tiempo.Lugar.ToUpper(es);

        if (tiempo.SinPrevision)
        {
            LblPieTiempo.Text = "AEMET todavía no tiene previsión para este día.";
            LblPieTiempo.IsVisible = true;
            return;
        }

        if (tiempo.Maxima is int maxima && tiempo.Minima is int minima)
        {
            LblMaxMinTiempo.Text = $"↑ {maxima}°   ↓ {minima}°" + (tiempo.ProbLluviaDia is int lluvia && lluvia > 0 ? $"   ·   lluvia {lluvia}%" : "");
        }

        bool esHoy = tiempo.Fecha == DateTime.Today;
        int horaActual = DateTime.Now.Hour;

        // Todas las horas del día, desde las 00h.
        List<HoraTiempo> visibles =
            tiempo.Horas.ToList();

        foreach (HoraTiempo hora in visibles)
        {
            View celda =
                CrearHoraTiempo(hora, destacada: esHoy && hora.Hora == horaActual);

            // Al tocar una hora con aviso, qué aviso es (sin depender del color).
            if (hora.Avisos.Count > 0)
            {
                var toque = new TapGestureRecognizer();
                toque.Tapped += async (_, _) => await DisplayAlert("Avisos de AEMET", hora.TextoAvisos, "Aceptar");
                celda.GestureRecognizers.Add(toque);
            }

            PanelHorasTiempo.Children.Add(celda);
        }

        // Hoy se ve desde la hora actual (las anteriores, deslizando a la
        // izquierda); a última hora, las últimas, con la actual al final.
        int indice =
            esHoy ? Math.Max(0, visibles.FindIndex(h => h.Hora == horaActual)) : 0;

        Dispatcher.DispatchDelayed(
            TimeSpan.FromMilliseconds(150),
            () => _ = ScrollHorasTiempo.ScrollToAsync(indice * 58, 0, false));
    }


    private static View CrearHoraTiempo(
        HoraTiempo hora,
        bool destacada)
    {
        var celda =
            new VerticalStackLayout
            {
                Spacing = 2,
                HorizontalOptions = LayoutOptions.Center
            };

        celda.Add(new Label { Text = hora.Etiqueta, FontSize = 11.5, TextColor = Color.FromArgb("#A7AEB8"), HorizontalTextAlignment = TextAlignment.Center });
        celda.Add(new Image { Source = hora.Icono + ".png", WidthRequest = 26, HeightRequest = 26, HorizontalOptions = LayoutOptions.Center });
        celda.Add(new Label { Text = hora.Temperatura is int t ? $"{t}°" : "", FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#F2F4F7"), HorizontalTextAlignment = TextAlignment.Center });
        celda.Add(new Label { Text = hora.TextoLluvia.Length > 0 ? hora.TextoLluvia : " ", FontSize = 11, TextColor = Color.FromArgb("#4BA3E3"), HorizontalTextAlignment = TextAlignment.Center });

        // El aviso que cubre esa hora: su icono, del color del nivel.
        if (hora.Aviso is AvisoTiempo aviso)
        {
            celda.Add(new Image { Source = $"icono_aviso_{aviso.NivelIcono}.png", WidthRequest = 18, HeightRequest = 22, HorizontalOptions = LayoutOptions.Center, Margin = new Thickness(0, 2, 0, 0) });
        }

        SemanticProperties.SetDescription(
            celda,
            $"{hora.Etiqueta}: {hora.Descripcion}" + (hora.Aviso is null ? "" : $". {hora.Aviso.Titulo}"));

        return new Border
        {
            Content = celda,

            // Los tramos («12–24 h», «Todo el día») necesitan más sitio que una hora.
            WidthRequest = hora.Hora < 0 ? 74 : 54,
            Padding = new Thickness(2, 6),
            StrokeThickness = 0,
            BackgroundColor = destacada ? Color.FromArgb("#1E2228") : Colors.Transparent,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
    }

    // =========================================================
    // HORAS PREDICADAS DEL MES
    // =========================================================

    private bool _suscritoHorasDialog;

    // El color normal de los datos del coche (en reserva van en rojo).
    private Color? _colorCocheDatos;

    // El coche (OBDLink): la última lectura del combustible y los km, si hay.
    private void PintarCoche()
    {
        try
        {
            if (SCCosmos.Sincro.Coche.Ultima(clave => DatabaseHelper.ObtenerConfiguracion(clave, "")) is not { } lectura)
            {
                TarjetaCoche.IsVisible = false;
                return;
            }

            int minimo = SCCosmos.Sincro.AjustesAvisos.Leer(clave => DatabaseHelper.ObtenerConfiguracion(clave, "")).CombustibleMinimo;

            var (datos, cuando) = SCCosmos.Sincro.Coche.Texto(
                lectura,
                DateTime.Now,
                DatabaseHelper.ObtenerConfiguracion("NombreSC", ""),
                DatabaseHelper.ObtenerConfiguracion("NombreEsposaSC", ""),
                minimo);

            // En reserva, en rojo (y el texto lo dice: «reserva»).
            _colorCocheDatos ??= LblCocheDatos.TextColor;
            LblCocheDatos.TextColor = SCCosmos.Sincro.Coche.EnReserva(lectura, minimo)
                ? Color.FromArgb("#FF5A52")
                : _colorCocheDatos;

            LblCocheDatos.Text = datos;
            LblCocheCuando.Text = cuando;
            TarjetaCoche.IsVisible = true;
        }
        catch
        {
            TarjetaCoche.IsVisible = false;
        }
    }


    private void CargarHorasMes()
    {
        try
        {
            if (!_suscritoHorasDialog)
            {
                _suscritoHorasDialog =
                    true;

                SCCosmos.Mobile.Platforms.Android
                    .HorasDialogActivity.AlGuardar +=
                    () => MainThread
                        .BeginInvokeOnMainThread(
                            CargarHorasMes);
            }

            string usuario =
                PerfilAccesoService.EsHombre
                    ? "SC"
                    : "Esposa";

            string mes =
                _mesPredicacion.ToString(
                    "yyyy-MM",
                    System.Globalization.CultureInfo.InvariantCulture);

            double horas =
                DatabaseHelper.ObtenerHorasMesMobile(
                    usuario,
                    mes);

            int cbs =
                DatabaseHelper.ObtenerCbsMesMobile(
                    usuario,
                    mes);

            LblHorasMes.Text =
                horas.ToString("0.#")
                + " h  ·  "
                + cbs.ToString()
                + " CBs";

            var es =
                System.Globalization.CultureInfo
                    .GetCultureInfo("es-ES");

            LblTituloPredicacion.Text =
                "PREDICACIÓN · "
                + _mesPredicacion
                    .ToString("MMMM yyyy", es)
                    .ToUpper(es);

            DateTime mesActual =
                new(DateTime.Today.Year, DateTime.Today.Month, 1);

            int diferencia =
                (mesActual.Year - _mesPredicacion.Year) * 12
                + mesActual.Month - _mesPredicacion.Month;

            LblHorasMesEtiqueta.Text =
                diferencia switch
                {
                    0 => "Este mes",
                    1 => "El mes pasado",
                    _ => $"Hace {diferencia} meses"
                };

            // Los meses futuros no tienen nada que ver: en el mes actual la
            // flecha de avanzar se apaga.
            BtnMesSiguiente.IsEnabled =
                diferencia > 0;

            BtnMesSiguiente.Opacity =
                diferencia > 0 ? 1 : 0.35;

            // El requisito del mes (50 h; 40 h la esposa desde los 40 años) y las
            // horas de adelanto o atraso: frente a lo que toca hasta hoy o, en
            // meses pasados, frente al requisito.
            int requisito =
                SCCosmos.Sincro.RequisitoHoras.Mensual(
                    usuario == "Esposa",
                    SCCosmos.Sincro.RequisitoHoras.LeerNacimiento(
                        DatabaseHelper.ObtenerConfiguracion(SCCosmos.Sincro.RequisitoHoras.ClaveNacimientoEsposa, "")),
                    _mesPredicacion);

            var adelanto =
                SCCosmos.Sincro.RequisitoHoras.Diferencia(horas, requisito, _mesPredicacion, DateTime.Today);

            // Junto a las horas, como en el widget: «25,5 h (−1,7)  ·  3 CBs».
            _lineaHoras =
                (horas.ToString("0.#") + " h",
                 adelanto.Texto.Length > 0 ? " (" + adelanto.Texto + ")" : "",
                 "  ·  " + cbs + " CBs",
                 adelanto.Signo);

            _escalaHoras = 1;

            PintarLineaHoras();
        }
        catch
        {
        }
    }


    // Mes que enseña la tarjeta de predicación (con las flechas se ven otros).
    private DateTime _mesPredicacion =
        new(DateTime.Today.Year, DateTime.Today.Month, 1);


    // La línea de las horas: horas, adelanto o atraso, CBs y el signo (color).
    private (string Horas, string Diferencia, string Cbs, int Signo) _lineaHoras =
        ("0 h", "", "  ·  0 CBs", 0);

    // Lo que se ha reducido la letra para que la línea quepa (1: sin reducir).
    private double _escalaHoras = 1;

    private const double TamanoHoras = 30;


    private void PintarLineaHoras()
    {
        double tamano =
            TamanoHoras * _escalaHoras;

        var linea =
            new FormattedString();

        linea.Spans.Add(new Span
        {
            Text = _lineaHoras.Horas,
            FontSize = tamano,
            FontAttributes = FontAttributes.Bold
        });

        if (_lineaHoras.Diferencia.Length > 0)
        {
            linea.Spans.Add(new Span
            {
                Text = _lineaHoras.Diferencia,
                FontSize = tamano * 0.65,
                FontAttributes = FontAttributes.Bold,
                TextColor =
                    Color.FromArgb(_lineaHoras.Signo < 0 ? "#FFB74D" : _lineaHoras.Signo > 0 ? "#7ED889" : "#A7AEB8")
            });
        }

        linea.Spans.Add(new Span
        {
            Text = _lineaHoras.Cbs,
            FontSize = tamano,
            FontAttributes = FontAttributes.Bold
        });

        LblHorasMes.FormattedText =
            linea;
    }


    // Si la línea se parte en dos (no cabe), la letra baja un poco y se
    // vuelve a pintar, hasta que quepa en una.
    private void LblHorasMes_SizeChanged(
        object? sender,
        EventArgs e)
    {
        if (LblHorasMes.Height > TamanoHoras * _escalaHoras * 1.9
            && _escalaHoras > 0.62)
        {
            _escalaHoras -= 0.06;

            PintarLineaHoras();
        }
    }


    private void BtnMesPredicacion_Clicked(
        object sender,
        EventArgs e)
    {
        int paso =
            (sender as ImageButton)?.CommandParameter is string texto
            && int.TryParse(texto, out int valor)
                ? valor
                : 0;

        DateTime nuevo =
            _mesPredicacion.AddMonths(paso);

        if (paso == 0
            || nuevo > new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1))
        {
            return;
        }

        _mesPredicacion = nuevo;
        CargarHorasMes();
    }


    private void BtnSumarHoras_Clicked(
        object sender,
        EventArgs e)
    {
        try
        {
            // La misma ventanita que usa el widget (sin abrir la app).
            var intencion =
                new global::Android.Content.Intent(
                    global::Android.App.Application.Context,
                    typeof(SCCosmos.Mobile.Platforms.Android
                        .HorasDialogActivity));

            // Se abre en el mes que se está viendo: hoy si es el actual; si
            // no, su último día (en la ventanita se puede cambiar de día).
            DateTime fecha =
                _mesPredicacion == new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)
                    ? DateTime.Today
                    : _mesPredicacion.AddMonths(1).AddDays(-1);

            intencion.PutExtra(
                SCCosmos.Mobile.Platforms.Android.HorasDialogActivity.ExtraFecha,
                fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

            intencion.AddFlags(
                global::Android.Content.ActivityFlags
                    .NewTask);

            global::Android.App.Application.Context
                .StartActivity(
                    intencion);
        }
        catch
        {
        }
    }


    private async void BtnMapaActividadInicio_Clicked(
        object sender,
        EventArgs e)
    {
        try
        {
            if (((sender as ImageButton)?.CommandParameter ?? (sender as Button)?.CommandParameter) is not ActividadHoy actividad)
            {
                return;
            }

            string consulta =
                "";

            if (actividad.Latitud != 0
                || actividad.Longitud != 0)
            {
                consulta =
                    actividad.Latitud.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                    + ","
                    + actividad.Longitud.ToString(
                        System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (!string.IsNullOrWhiteSpace(
                         actividad.Direccion))
            {
                consulta =
                    actividad.Direccion.Trim();
            }
            else if (!string.IsNullOrWhiteSpace(
                         _codigoVisitaActual))
            {
                Congregacion? congregacion =
                    DatabaseHelper
                        .ObtenerCongregacionPorCodigoMobile(
                            _codigoVisitaActual);

                consulta =
                    (congregacion?.DireccionSR ?? "")
                        .Trim();
            }

            if (string.IsNullOrWhiteSpace(consulta))
            {
                return;
            }

            await Launcher.Default.OpenAsync(
                new Uri(
                    "https://www.google.com/maps/search/?api=1&query="
                    + Uri.EscapeDataString(consulta)));
        }
        catch
        {
        }
    }


    private async Task CargarProgramaDelDiaAsync(
        string congreCodigo,
        string mesReferencia,
        DayOfWeek diaHoy)
    {
        string diaDb = diaHoy switch
        {
            DayOfWeek.Monday => "Lunes",
            DayOfWeek.Tuesday => "Martes",
            DayOfWeek.Wednesday => "Miércoles",
            DayOfWeek.Thursday => "Jueves",
            DayOfWeek.Friday => "Viernes",
            DayOfWeek.Saturday => "Sábado",
            DayOfWeek.Sunday => "Domingo",
            _ => ""
        };

        if (string.IsNullOrEmpty(diaDb))
            return;

        var programa =
            await Task.Run(() =>
            {
                var resultado =
                    new List<ActividadHoy>();

                // Se leen TODAS las actividades del día (SC, Esposa, Ambos,
                // Joni, Rebe...), como en Windows, para que aparezcan tanto
                // las del hombre como las de la mujer.
                List<ActividadPrograma> actividades =
                    DatabaseHelper
                        .ObtenerActividadesProgramaDia(
                            congreCodigo,
                            mesReferencia,
                            diaDb);

                foreach (ActividadPrograma actividad
                         in actividades)
                {
                    string responsableCrudo =
                        (actividad.Responsable ?? "").Trim();

                    bool esLegacy =
                        responsableCrudo.Equals("Comida", StringComparison.OrdinalIgnoreCase)
                        || responsableCrudo.Equals("Cenar", StringComparison.OrdinalIgnoreCase)
                        || responsableCrudo.Equals("Dormir", StringComparison.OrdinalIgnoreCase);

                    string responsable =
                        responsableCrudo.Equals("Ambos", StringComparison.OrdinalIgnoreCase)
                            ? ""
                            : (responsableCrudo.Equals("Rebe", StringComparison.OrdinalIgnoreCase)
                               || responsableCrudo.Equals("Esposa", StringComparison.OrdinalIgnoreCase))
                                ? DatabaseHelper.ObtenerConfiguracion("NombreEsposaSC", "").Trim()
                                : DatabaseHelper.ObtenerConfiguracion("NombreSC", "").Trim();

                    if (esLegacy)
                    {
                        responsable = "";
                    }

                    string tipo =
                        (actividad.TipoActividad ?? "").Trim();

                    if (string.IsNullOrWhiteSpace(tipo)
                        && esLegacy)
                    {
                        tipo = responsableCrudo;
                    }

                    if (string.IsNullOrWhiteSpace(tipo))
                    {
                        tipo = "Actividad";
                    }

                    (bool paraSC, bool paraEsposa) =
                        ClasificarResponsableActividad(
                            responsableCrudo);

                    resultado.Add(
                        new ActividadHoy
                        {
                            Hora =
                                actividad.Hora,

                            TipoActividad =
                                tipo,

                            Responsable =
                                responsable,

                            // Sin acompañante: ya no se guarda en el programa.
                            VerCompanero = false,

                            EsDelSC =
                                paraSC,

                            EsDeLaEsposa =
                                paraEsposa,

                            Ubicacion =
                                (actividad.Direccion ?? "").Trim(),

                            Direccion =
                                (actividad.Direccion ?? "").Trim(),

                            Latitud =
                                actividad.Latitud,

                            Longitud =
                                actividad.Longitud,

                            // A la esposa, de una visita de pastoreo, sin la descripción.
                            Notas =
                                PerfilAccesoService.EsEsposa
                                    ? ProgramaWeb.NotasParaEsposa(
                                        actividad.TipoActividad,
                                        actividad.NotasLibro)
                                    : (actividad.NotasLibro ?? "").Trim()
                        });
                }

                return resultado
                    .OrderBy(x => OrdenHora(x.Hora))
                    .ToList();
            });

        ProgramaHoy.Clear();

        foreach (ActividadHoy actividad
                 in programa)
        {
            ProgramaHoy.Add(actividad);
        }

        // Durante una visita el panel se mantiene visible aunque el día
        // esté vacío (p. ej. un lunes), para poder pasar de día.
        bool esDiaDeVisita =
            !string.IsNullOrWhiteSpace(
                _codigoVisitaActual);

        // Las flechas de día, en la semana de la visita (arriba del tiempo).
        NavDiaPrograma.IsVisible =
            esDiaDeVisita;

        // Las actividades, solo si las hay: sin mensaje de «no hay actividades».
        PanelProgramaDia.IsVisible =
            ProgramaHoy.Count > 0;

        MarcoListaProgramaDia.IsVisible =
            ProgramaHoy.Count > 0;

        // Tiempo en coche hasta los eventos con ubicación (con la
        // ubicación actual del dispositivo).
        _ = RefrescarTiemposViajeAsync();
    }


    private bool _refrescandoTiempos;

    /// <summary>
    /// Pinta el tiempo en coche de cada evento con ubicación: primero lo
    /// que ya esté en caché y después calcula el resto (pide el permiso
    /// de ubicación la primera vez; si se deniega, no se muestra nada).
    /// </summary>
    private async Task RefrescarTiemposViajeAsync()
    {
        // Solo se calcula si hay alguna clave configurada (TomTom o Google).
        if (_refrescandoTiempos
            || !TiempoViajeService.HayClaveConfigurada())
        {
            return;
        }

        _refrescandoTiempos = true;

        try
        {
            // El tiempo se muestra SOLO en el primer evento de HOY (el
            // próximo por hora) del SC y de la esposa; en otros días no
            // aparece.
            if (_diaPrograma.Date != DateTime.Today)
            {
                return;
            }

            int ahora =
                DateTime.Now.Hour * 60
                + DateTime.Now.Minute;

            ActividadHoy? proximoSC = null;
            ActividadHoy? proximaEsposa = null;

            foreach (ActividadHoy actividad in ProgramaHoy)
            {
                int minutos =
                    MinutosDeHora(
                        actividad.Hora);

                if (minutos < 0
                    || minutos < ahora)
                {
                    continue;
                }

                if (proximoSC is null
                    && actividad.EsDelSC)
                {
                    proximoSC = actividad;
                }

                if (proximaEsposa is null
                    && actividad.EsDeLaEsposa)
                {
                    proximaEsposa = actividad;
                }

                if (proximoSC is not null
                    && proximaEsposa is not null)
                {
                    break;
                }
            }

            var objetivos =
                new List<ActividadHoy>();

            if (proximoSC is not null)
            {
                objetivos.Add(proximoSC);
            }

            if (proximaEsposa is not null
                && !ReferenceEquals(
                    proximaEsposa,
                    proximoSC))
            {
                objetivos.Add(proximaEsposa);
            }

            if (objetivos.Count == 0
                || objetivos.All(
                    a => !a.MostrarMapa))
            {
                return;
            }

            await TiempoViajeService.ActualizarUbicacionAsync();

            foreach (ActividadHoy actividad in objetivos)
            {
                if (!actividad.MostrarMapa)
                {
                    continue;
                }

                string? cacheado =
                    TiempoViajeService.ObtenerTiempoTextoCacheado(
                        actividad.Latitud,
                        actividad.Longitud,
                        actividad.Direccion);

                if (!string.IsNullOrWhiteSpace(cacheado))
                {
                    actividad.TiempoCocheTexto = cacheado;
                    continue;
                }

                int? minutos =
                    await TiempoViajeService
                        .CalcularMinutosCocheAsync(
                            actividad.Latitud,
                            actividad.Longitud,
                            actividad.Direccion);

                if (minutos is int valor)
                {
                    actividad.TiempoCocheTexto =
                        "🚗 " +
                        TiempoViajeService.FormatearMinutos(valor);
                }
            }
        }
        catch
        {
        }
        finally
        {
            _refrescandoTiempos = false;
        }
    }


    /// <summary>Minutos de la hora («9:30» → 570); sin hora, −1.</summary>
    private static int MinutosDeHora(
        string hora)
    {
        string valor =
            (hora ?? "").Trim();

        if (valor.Length == 0)
        {
            return -1;
        }

        string[] formatos =
        {
            @"h\:mm",
            @"hh\:mm",
            @"h\.mm",
            @"hh\.mm"
        };

        if (TimeSpan.TryParseExact(
                valor,
                formatos,
                System.Globalization.CultureInfo.InvariantCulture,
                out TimeSpan ts))
        {
            return (int)ts.TotalMinutes;
        }

        if (DateTime.TryParse(
                valor,
                System.Globalization.CultureInfo.GetCultureInfo("es-ES"),
                System.Globalization.DateTimeStyles.NoCurrentDateDefault,
                out DateTime dt))
        {
            return dt.Hour * 60 + dt.Minute;
        }

        return -1;
    }


    /// <summary>
    /// A quién pertenece la actividad: (SC, esposa). «Ambos» y los
    /// valores desconocidos cuentan para los dos.
    /// </summary>
    private static (bool SC, bool Esposa) ClasificarResponsableActividad(
        string valor)
    {
        // («Joni» y «Rebe», los de los programas antiguos, son SC y Esposa.)
        string v =
            SCCosmos.Sincro.ResponsablePrograma.Normalizar(valor);

        if (v.Length == 0
            || v.Equals(
                "Ambos",
                StringComparison.OrdinalIgnoreCase))
        {
            return (true, true);
        }

        if (v.Equals(
                "SC",
                StringComparison.OrdinalIgnoreCase))
        {
            return (true, false);
        }

        if (v.Equals(
                "Esposa",
                StringComparison.OrdinalIgnoreCase))
        {
            return (false, true);
        }

        try
        {
            string nombreSC =
                DatabaseHelper
                    .ObtenerConfiguracion(
                        "NombreSC",
                        "")
                    .Trim();

            if (nombreSC.Length > 0
                && v.Equals(
                    nombreSC,
                    StringComparison.OrdinalIgnoreCase))
            {
                return (true, false);
            }

            string nombreEsposa =
                DatabaseHelper
                    .ObtenerConfiguracion(
                        "NombreEsposaSC",
                        "")
                    .Trim();

            if (nombreEsposa.Length > 0
                && v.Equals(
                    nombreEsposa,
                    StringComparison.OrdinalIgnoreCase))
            {
                return (false, true);
            }
        }
        catch
        {
        }

        // Cualquier otro nombre (p. ej. un acompañante): cuenta para los
        // dos, así nunca se pierde el tiempo del próximo evento.
        return (true, true);
    }

    private async Task CargarEstadisticasAsync()
    {
        var stats =
            await Task.Run(() =>
            {
                List<DatabaseHelper.PersonaEstadisticaMobile>
                    personasActivas =
                        DatabaseHelper
                            .ObtenerPersonasParaEstadisticasMobile();

                int precRegulares =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Servicio,
                            "Precursor regular"));

                int precEspeciales =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Servicio,
                            "Precursor especial"));

                int ancianos =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Nombramiento,
                            "Anciano"));

                int siervosM =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Nombramiento,
                            "Siervo ministerial"));

                int solA2 =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Solicitudes,
                            "A-2"));

                int solA19 =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Solicitudes,
                            "A-19"));

                int solA8 =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Solicitudes,
                            "A-8"));

                int solG8 =
                    personasActivas.Count(p =>
                        ContieneTexto(
                            p.Solicitudes,
                            "G-8"));

                int totalPublicadores =
                    personasActivas.Count;

                int hombres =
                    personasActivas.Count(p =>
                        string.Equals(
                            p.Sexo,
                            "Hombre",
                            StringComparison.OrdinalIgnoreCase));

                int mujeres =
                    personasActivas.Count(p =>
                        string.Equals(
                            p.Sexo,
                            "Mujer",
                            StringComparison.OrdinalIgnoreCase));

                int noBautizados =
                    personasActivas.Count(p =>
                        string.IsNullOrWhiteSpace(
                            p.FechaBautismo));

                int betel =
                    personasActivas.Count(p =>
                        // Igual que en Windows: por las designaciones de JW Hub.
                        SCCosmos.Sincro.ResumenActividadInicio.EsDeBetel(p.Designaciones));

                // Como en Windows (ResumenActividadInicio): LDC por su privilegio o sus
                // designaciones; instructores por sus privilegios; todas las solicitudes activas.
                int ldc =
                    personasActivas.Count(p =>
                        SCCosmos.Sincro.ResumenActividadInicio.EsDeLdc(p.Privilegios, p.Designaciones));

                int instructores =
                    personasActivas.Count(p =>
                        SCCosmos.Sincro.ResumenActividadInicio.EsInstructor(p.Privilegios));

                int solTotal =
                    personasActivas.Sum(p =>
                        SCCosmos.Sincro.ResumenActividadInicio.NumeroSolicitudes(p.Solicitudes));

                List<int> edades =
                    personasActivas
                        .Select(p =>
                            EscuelasService.CalcularEdad(
                                p.FechaNacimiento,
                                DateTime.Today))
                        .Where(e => e != "-"
                                    &&
                                    int.TryParse(e, out _))
                        .Select(int.Parse)
                        .ToList();

                string mediaEdad =
                    edades.Count > 0
                        ? edades.Average().ToString("0.0")
                        : "—";

                DatabaseHelper.EstadisticasExtraMobile extra =
                    DatabaseHelper
                        .ObtenerEstadisticasExtraMobile();

                return (
                    precRegulares,
                    precEspeciales,
                    ancianos,
                    siervosM,
                    solA2,
                    solA19,
                    solA8,
                    solG8,
                    totalPublicadores,
                    hombres,
                    mujeres,
                    noBautizados,
                    betel,
                    mediaEdad,
                    extra,
                    ldc,
                    instructores,
                    solTotal);
            });

        TxtTotalPrecReg.Text =
            stats.precRegulares.ToString();

        TxtTotalPrecEsp.Text =
            stats.precEspeciales.ToString();

        TxtTotalAncianos.Text =
            stats.ancianos.ToString();

        TxtTotalSM.Text =
            stats.siervosM.ToString();

        TxtTotalA2.Text =
            stats.solA2.ToString();

        TxtTotalA19.Text =
            stats.solA19.ToString();

        TxtTotalA8.Text =
            stats.solA8.ToString();

        TxtTotalG8.Text =
            stats.solG8.ToString();

        TxtTotalPublicadores.Text =
            stats.totalPublicadores.ToString();

        TxtTotalHombres.Text =
            stats.hombres.ToString();

        TxtTotalMujeres.Text =
            stats.mujeres.ToString();

        TxtTotalNoBautizados.Text =
            stats.noBautizados.ToString();

        TxtTotalBetel.Text =
            stats.betel.ToString();

        TxtTotalLdc.Text =
            stats.ldc.ToString();

        TxtTotalInstructores.Text =
            stats.instructores.ToString();

        TxtTotalSolicitudes.Text =
            stats.solTotal.ToString();

        TxtMediaEdad.Text =
            stats.mediaEdad;

        TxtTotalCursos.Text =
            stats.extra.CursosUltimoMes.ToString();

        TxtMediaPrecAux.Text =
            stats.extra.MediaPrecursoresAuxiliares
                .ToString("0.0");

        // De JW Hub (EstadisticasJwHub): los publicadores activos del circuito
        // en su último mes; con ellos, también los cursos y los auxiliares.
        TxtPublicadoresJw.Text =
            stats.extra.Publicadores?.ToString() ?? "—";

        TxtMesJw.Text =
            stats.extra.DeJwHub && stats.extra.Mes is DateTime mesJw
                ? mesJw.ToString("MMMM yyyy", new System.Globalization.CultureInfo("es-ES"))
                : "sin datos de JW Hub";
    }


    private static bool ContieneTexto(
        string? texto,
        string valor)
    {
        return
            !string.IsNullOrWhiteSpace(texto)
            &&
            texto.Contains(
                valor,
                StringComparison.OrdinalIgnoreCase);
    }

    private void MostrarSinBaseDatos()
    {
        TxtSaludo.Text =
            "¡Hola!";

        LblActividad.Text =
            "Base de datos no disponible";

        LblFechas.Text =
            "Ve a Configuración y actualiza desde la carpeta sincronizada.";

        PanelVisita.IsVisible = false;
        PanelOtraActividad.IsVisible = false;
        PanelProgramaDia.IsVisible = false;
        NavDiaPrograma.IsVisible = false;

        TxtSinDatos.IsVisible = true;

        TxtSinDatos.Text =
            "Todavía no hay una base de datos local.";
    }

    private static string FormatearRango(
        DateTime martes)
    {
        DateTime lunes =
            martes.AddDays(-1);

        DateTime domingo =
            martes.AddDays(5);

        return
            $"Del {lunes:dd-MMM} al {domingo:dd-MMM}"
                .ToLower();
    }

    private async void BtnAlertas_Click(
        object sender,
        EventArgs e)
    {
        await Navigation.PushAsync(
            new AlertasPage());
    }

    private async void Campana_Tapped(
        object sender,
        TappedEventArgs e)
    {
        await Navigation.PushAsync(
            new AlertasPage());
    }

    private async void BtnVerVisitaInicio_Click(
        object sender,
        EventArgs e)
    {
        if (_semanaActual is null)
        {
            return;
        }

        await Navigation.PushAsync(new VisitaDetallePage(
                    _semanaActual));
    }


    private async Task CargarProximaActividadAsync(
        DateTime martesDeEstaSemana)
    {
        try
        {
            _proximaActividad =
                await Task.Run(() =>
                    DatabaseHelper.ObtenerProximaActividad(
                        martesDeEstaSemana));

            if (_proximaActividad is null)
            {
                LblProximaActividad.IsVisible =
                    false;

                return;
            }

            LblProximaActividad.Text =
                "Próxima: " +
                TextoActividadProxima(
                    _proximaActividad);

            LblProximaActividad.IsVisible =
                true;
        }
        catch
        {
            LblProximaActividad.IsVisible =
                false;
        }
    }


    private static string TextoActividadProxima(
        SemanaCalendario semana)
    {
        string actividad =
            semana.Actividad?.Trim() ?? "";

        if (string.Equals(
                actividad,
                "Visita",
                StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(
                semana.Congregacion))
        {
            actividad =
                "Visita · " + semana.Congregacion;
        }
        else if (string.Equals(
                actividad,
                "Asamblea de circuito",
                StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(
                semana.SeccionAsamblea))
        {
            actividad =
                "Asamblea de circuito · Sección " +
                semana.SeccionAsamblea;
        }

        return actividad;
    }


    private async void ProximaActividad_Tapped(
        object sender,
        TappedEventArgs e)
    {
        if (_proximaActividad is null)
        {
            return;
        }

        CalendarioPage.SemanaDestacadaPendiente =
            _proximaActividad.FechaMartes
                .ToString("yyyy-MM-dd");

        await Shell.Current.GoToAsync(
            "//Calendario");
    }

    private async void TarjetaEstadistica_Tapped(
    object sender,
    TappedEventArgs e)
    {
        if (e.Parameter is not string parametro)
            return;

        string[] partes =
            parametro.Split(
                '|',
                2,
                StringSplitOptions.None);

        if (partes.Length != 2)
            return;

        string tipo = partes[0];
        string valor = partes[1];

        var filtros =
            new FiltrosPersonas();

        switch (tipo)
        {
            case "Servicio":
                filtros.Servicios.Add(valor);
                break;

            case "Nombramiento":
                filtros.Nombramiento = valor;
                break;

            case "Solicitud":
                filtros.Solicitudes.Add(valor);
                break;

            default:
                return;
        }

        PersonasNavigationState.Establecer(
            filtros);

        await Shell.Current.GoToAsync(
            "//personas");
    }
}