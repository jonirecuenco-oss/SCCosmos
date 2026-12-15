using System.Globalization;

using SCCosmos.Mobile.Data;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Services;

// =============================================================================
// TIEMPO DE AEMET EN ANDROID
// =============================================================================
//
// Lo de AEMET (descargas, avisos, municipios) es común con Windows:
// SincroCompartido/TiempoAemet.cs. Aquí se decide dónde se va a estar cada día
// —el salón de la congregación que se visita (de martes a domingo) o, si no,
// la última ubicación del móvil— y se avisa con notificaciones.

public static class TiempoAemetService
{
    private const string ClaveUbicacion =
        "Tiempo_Ubicacion";

    private const string ClavePermisoPedido =
        "Tiempo_PermisoUbicacionPedido";

    /// <summary>
    /// Dónde está el móvil del SC (municipio y coordenadas aproximadas), en
    /// Configuracion: se sincroniza y Windows enseña en Inicio el tiempo de ahí.
    /// </summary>
    public const string ClaveUbicacionCompartida =
        "TiempoUbicacionMovil";


    /// <summary>Por qué no se pudo saber dónde está el móvil (para el aviso de Inicio).</summary>
    public static string ProblemaUbicacion { get; private set; } = "";


    static TiempoAemetService()
    {
        TiempoAemet.CarpetaCache = FileSystem.CacheDirectory;
    }


    // =========================================================================
    // DÓNDE SE VA A ESTAR
    // =========================================================================

    /// <summary>
    /// Lo elegido en el cuadro del tiempo esa semana (UbicacionTiempo) o, si
    /// no, el salón de la congregación que se visita ese día (de martes a
    /// domingo) y, sin visita (o el lunes), la última ubicación del móvil.
    /// </summary>
    public static LugarTiempo? LugarParaDia(DateTime dia) =>
        UbicacionTiempo.LugarParaDia(
            DatabaseHelper.ObtenerConfiguracion(UbicacionTiempo.Clave),
            dia,
            () => LugarVisita(dia),
            UbicacionGuardada);


    /// <summary>Si ese día se está en la visita (de martes a domingo: el lunes aún no).</summary>
    public static bool HayVisita(DateTime dia) =>
        dia.DayOfWeek != DayOfWeek.Monday && LugarVisita(dia) is not null;


    /// <summary>Las opciones del botón de la ubicación para ese día y cuál está puesta.</summary>
    public static (List<UbicacionTiempo.Opcion> Opciones, int Elegida) OpcionesParaDia(DateTime dia)
    {
        var visita = Visita(dia);

        // Los suyos y donde viven sus publicadores (ya con sus coordenadas).
        List<LugarTiempo> pueblos =
            visita is { } v
                ? UbicacionTiempo.PueblosDeLaVisita(
                    v.Lugar,
                    DatabaseHelper.ObtenerPueblosDelTerritorio(v.Codigo, v.Lugar),
                    Array.Empty<string>())
                : new List<LugarTiempo>();

        var opciones =
            UbicacionTiempo.Opciones("Donde estoy", UbicacionGuardada(), visita?.Lugar, pueblos);

        return (opciones, UbicacionTiempo.Elegida(opciones, DatabaseHelper.ObtenerConfiguracion(UbicacionTiempo.Clave), dia));
    }


    /// <summary>
    /// Guarda la opción elegida para la semana de ese día (se sincroniza con el
    /// PC); con «donde estoy», antes mira dónde está el móvil (desde el widget,
    /// sin pedir el permiso: fuera de la app no se puede).
    /// </summary>
    public static async Task ElegirAsync(DateTime dia, UbicacionTiempo.Opcion opcion, bool pedirPermiso = true)
    {
        if (opcion.Tipo == UbicacionTiempo.DondeEstoy)
        {
            await ActualizarUbicacionAsync(pedirPermiso);
        }

        string valor = await UbicacionTiempo.ValorAsync(dia, opcion, CancellationToken.None);

        await Task.Run(() => DatabaseHelper.GuardarConfiguracion(UbicacionTiempo.Clave, valor));
    }


    private static LugarTiempo? LugarVisita(DateTime dia) =>
        Visita(dia)?.Lugar;


    // La visita de la semana de ese día (de lunes a domingo: el lunes, la que empieza el martes).
    // Que el lunes salga donde estoy, si no se elige otra cosa, lo decide UbicacionTiempo.
    private static (LugarTiempo Lugar, string Codigo)? Visita(DateTime dia)
    {
        DateTime martes = UbicacionTiempo.Martes(dia);

        var visita =
            DatabaseHelper.ObtenerVisitaParaTiempo(martes);

        if (visita is null)
        {
            return null;
        }

        string? ine =
            TiempoAemet.BuscarIne(visita.Value.Municipio, visita.Value.Provincia);

        return ine is null
            ? null
            : (new LugarTiempo(
                ine,
                TiempoAemet.NombreMunicipio(ine, visita.Value.Municipio),
                "Visita a " + visita.Value.Congregacion,
                visita.Value.Latitud,
                visita.Value.Longitud),
               visita.Value.Codigo);
    }


    private static LugarTiempo? UbicacionGuardada()
    {
        string[] partes =
            Preferences.Default.Get(ClaveUbicacion, "").Split('|');

        if (partes.Length < 4
            || !double.TryParse(partes[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double latitud)
            || !double.TryParse(partes[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double longitud))
        {
            return null;
        }

        return new LugarTiempo(
            partes[0],
            partes[1],
            "Tu ubicación",
            latitud,
            longitud);
    }


    /// <summary>
    /// Guarda dónde está el móvil (municipio y coordenadas). Se llama desde
    /// Inicio, en primer plano: el widget y la revisión en segundo plano usan
    /// lo guardado. El permiso se pide una sola vez.
    /// </summary>
    public static async Task<bool> ActualizarUbicacionAsync(bool pedirPermiso)
    {
        ProblemaUbicacion = "";

        try
        {
            PermissionStatus estado =
                await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();

            if (estado != PermissionStatus.Granted
                && pedirPermiso
                && !Preferences.Default.Get(ClavePermisoPedido, false))
            {
                Preferences.Default.Set(ClavePermisoPedido, true);

                estado =
                    await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
            }

            if (estado != PermissionStatus.Granted)
            {
                ProblemaUbicacion = "Activa la ubicación para ver el tiempo donde estás.";
                return false;
            }

            Location? posicion =
                await Geolocation.GetLastKnownLocationAsync()
                ?? await Geolocation.GetLocationAsync(
                    new GeolocationRequest(GeolocationAccuracy.Low, TimeSpan.FromSeconds(10)));

            if (posicion is null)
            {
                ProblemaUbicacion = "No se ha podido saber dónde estás.";
                return false;
            }

            Placemark? sitio =
                (await Geocoding.GetPlacemarksAsync(posicion.Latitude, posicion.Longitude))
                ?.FirstOrDefault();

            string? ine =
                await Task.Run(() =>
                    TiempoAemet.BuscarIne(sitio?.Locality, sitio?.SubAdminArea)
                    ?? TiempoAemet.BuscarIne(sitio?.SubLocality, sitio?.SubAdminArea));

            if (ine is null)
            {
                ProblemaUbicacion = "No se ha encontrado tu municipio (hace falta conexión).";
                return false;
            }

            string nombre = TiempoAemet.NombreMunicipio(ine, sitio?.Locality ?? "");
            string latitud = posicion.Latitude.ToString("0.###", CultureInfo.InvariantCulture);
            string longitud = posicion.Longitude.ToString("0.###", CultureInfo.InvariantCulture);

            Preferences.Default.Set(
                ClaveUbicacion,
                string.Join("|", ine, nombre, latitud, longitud));

            await Task.Run(() => CompartirUbicacion(ine, nombre, latitud, longitud));

            return true;
        }
        catch
        {
            ProblemaUbicacion = "No se ha podido saber dónde estás.";
            return false;
        }
    }


    // Solo el móvil del SC, y solo al cambiar de municipio (no llena la sincronización).
    private static void CompartirUbicacion(
        string ine,
        string nombre,
        string latitud,
        string longitud)
    {
        if (!PerfilAccesoService.EsHombre)
        {
            return;
        }

        try
        {
            string anterior =
                DatabaseHelper.ObtenerConfiguracion(ClaveUbicacionCompartida);

            if (!anterior.StartsWith(ine + "|", StringComparison.Ordinal))
            {
                DatabaseHelper.GuardarConfiguracion(
                    ClaveUbicacionCompartida,
                    string.Join(
                        "|",
                        ine,
                        nombre,
                        latitud,
                        longitud,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
            }
        }
        catch
        {
        }
    }


    // =========================================================================
    // PREVISIÓN
    // =========================================================================

    public static async Task<TiempoDia?> ObtenerAsync(
        DateTime dia,
        CancellationToken ct)
    {
        LugarTiempo? lugar = LugarParaDia(dia);

        return lugar is null
            ? null
            : await TiempoAemet.ObtenerAsync(lugar, dia, soloCache: false, ct);
    }


    /// <summary>Sin red: lo último descargado (para el widget).</summary>
    public static TiempoDia? ObtenerDeCache(DateTime dia)
    {
        try
        {
            LugarTiempo? lugar = LugarParaDia(dia);

            return lugar is null
                ? null
                : TiempoAemet.ObtenerAsync(lugar, dia, soloCache: true, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
        }
        catch
        {
            return null;
        }
    }


    /// <summary>
    /// Descarga la previsión de hoy, mañana y pasado en el sitio de cada día y
    /// avisa (notificación) de los avisos nuevos. Cada 30 minutos, aunque la
    /// app esté cerrada.
    /// </summary>
    public static async Task ActualizarEnSegundoPlanoAsync(CancellationToken ct)
    {
        // El pueblo de cada casa, ya calculado (solo las nuevas o cambiadas): así el
        // menú del tiempo y Circuito no esperan.
        CalcularPueblosDeLasCasas();

        // Primero los avisos rojos del circuito: así, si uno es también donde
        // vas a estar, se notifica una sola vez y con «Marcar como leída».
        try
        {
            await RevisarAvisosRojosAsync(ct);
        }
        catch
        {
        }

        var avisos = new List<(AvisoTiempo Aviso, LugarTiempo Lugar)>();

        for (int i = 0; i < 3; i++)
        {
            DateTime dia = DateTime.Today.AddDays(i);

            LugarTiempo? lugar = LugarParaDia(dia);

            if (lugar is null)
            {
                continue;
            }

            TiempoDia tiempo =
                await TiempoAemet.ObtenerAsync(lugar, dia, soloCache: false, ct);

            avisos.AddRange(tiempo.Avisos.Select(a => (a, lugar)));
        }

        TiempoAemet.BorrarAvisosViejos();

        SCCosmos.Mobile.Platforms.Android.TiempoAvisosAndroid.Notificar(avisos);
    }


    // =========================================================================
    // AVISOS ROJOS EN EL CIRCUITO
    // =========================================================================

    private const string ClaveAvisosRojos =
        "Tiempo_AvisosRojos";

    /// <summary>Tipo de las alertas de la app que son avisos rojos de AEMET.</summary>
    public const string TipoAlertaRojo =
        "TiempoRojo";


    /// <summary>Un aviso rojo de AEMET en congregaciones del circuito.</summary>
    public sealed record AvisoRojo(
        string Identidad,
        string Titulo,
        string Congregaciones,
        DateTimeOffset Inicio,
        DateTimeOffset Fin,
        string Descripcion)
    {
        /// <summary>La del aviso de AEMET (la identidad lleva delante «TiempoRojo|»).</summary>
        public string Clave =>
            Identidad.StartsWith(TipoAlertaRojo + "|", StringComparison.Ordinal)
                ? Identidad[(TipoAlertaRojo.Length + 1)..]
                : Identidad;

        /// <summary>«Teruel - Norte, Teruel - Sur · hoy, 12:00–23:59».</summary>
        public string Texto =>
            $"{Congregaciones} · {new AvisoTiempo { Inicio = Inicio, Fin = Fin }.Periodo}";
    }


    /// <summary>Los avisos rojos de la última revisión que aún no han terminado.</summary>
    public static List<AvisoRojo> AvisosRojosVigentes()
    {
        var lista = new List<AvisoRojo>();

        foreach (string linea in Preferences.Default.Get(ClaveAvisosRojos, "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] c = linea.Split('\t');

            if (c.Length >= 6
                && long.TryParse(c[3], out long inicio)
                && long.TryParse(c[4], out long fin)
                && fin > DateTimeOffset.UtcNow.UtcTicks)
            {
                lista.Add(new AvisoRojo(
                    c[0],
                    c[1],
                    c[2],
                    new DateTimeOffset(inicio, TimeSpan.Zero),
                    new DateTimeOffset(fin, TimeSpan.Zero),
                    c[5]));
            }
        }

        return lista;
    }


    /// <summary>
    /// Calcula el pueblo de las casas de los publicadores de todo el circuito que aún no lo tienen
    /// (PueblosTerritorio.MunicipiosDeCasas: por sus coordenadas, una vez por casa).
    /// </summary>
    public static void CalcularPueblosDeLasCasas()
    {
        try
        {
            foreach (var congregacion in DatabaseHelper.ObtenerCongregacionesParaTiempo())
            {
                DatabaseHelper.ObtenerPueblosDelTerritorio(
                    congregacion.Codigo,
                    TiempoAemet.LugarDe(congregacion.Municipio, congregacion.Provincia, congregacion.Latitud, congregacion.Longitud, congregacion.Nombre));
            }
        }
        catch
        {
            // Lo que falte se calcula al pedirlo.
        }
    }


    /// <summary>
    /// Mira si hay avisos rojos de AEMET en alguna congregación del circuito
    /// (cada 30 minutos con la revisión del tiempo, y al abrir Circuito). Se
    /// guardan como alertas de la app, que se marcan como leídas, y de los
    /// nuevos se avisa con una notificación. Solo en el móvil del SC.
    /// </summary>
    public static async Task RevisarAvisosRojosAsync(CancellationToken ct)
    {
        if (!PerfilAccesoService.EsHombre)
        {
            return;
        }

        // Cada sitio es el salón de una congregación o un pueblo de su
        // territorio (con su nombre; "" en el salón).
        var nombres = new List<string>();
        var pueblos = new List<string>();
        var sitios = new List<LugarTiempo>();

        foreach (var congregacion in DatabaseHelper.ObtenerCongregacionesParaTiempo())
        {
            LugarTiempo? lugar =
                TiempoAemet.LugarDe(congregacion.Municipio, congregacion.Provincia, congregacion.Latitud, congregacion.Longitud, congregacion.Nombre);

            if (lugar is not null)
            {
                nombres.Add(congregacion.Nombre);
                pueblos.Add("");
                sitios.Add(lugar);
            }

            // Los suyos y donde viven sus publicadores (en las coordenadas de sus casas).
            foreach (PuebloTerritorio pueblo in DatabaseHelper.ObtenerPueblosDelTerritorio(congregacion.Codigo, lugar))
            {
                nombres.Add(congregacion.Nombre);
                pueblos.Add(pueblo.Nombre);
                sitios.Add(new LugarTiempo(pueblo.Ine, pueblo.Nombre, congregacion.Nombre, pueblo.Latitud, pueblo.Longitud));
            }
        }

        if (sitios.Count == 0)
        {
            return;
        }

        List<(AvisoTiempo Aviso, List<int> Sitios)>? rojos =
            await TiempoAemet.AvisosRojosAsync(sitios, ct);

        // Sin red: se queda lo de la última vez.
        if (rojos is null)
        {
            return;
        }

        static string Limpio(string texto) =>
            texto.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();

        // «Teruel - Norte, Cantavieja (Mirambel)»: entre
        // paréntesis los pueblos, si el aviso no llega a su salón.
        string Afectados(List<int> indices) =>
            string.Join(
                ", ",
                indices
                    .GroupBy(i => nombres[i])
                    .Select(g => g.Any(i => pueblos[i].Length == 0)
                        ? g.Key
                        : $"{g.Key} ({string.Join(", ", g.Select(i => pueblos[i]).Distinct())})"));

        List<AvisoRojo> lista =
            rojos
                .Select(r => new AvisoRojo(
                    TipoAlertaRojo + "|" + Limpio(r.Aviso.Clave),
                    Limpio(r.Aviso.Titulo),
                    Limpio(Afectados(r.Sitios)),
                    r.Aviso.Inicio,
                    r.Aviso.Fin,
                    Limpio(r.Aviso.Descripcion)))
                .ToList();

        Preferences.Default.Set(
            ClaveAvisosRojos,
            string.Join(
                "\n",
                lista.Select(a => string.Join(
                    "\t",
                    a.Identidad,
                    a.Titulo,
                    a.Congregaciones,
                    a.Inicio.UtcTicks.ToString(CultureInfo.InvariantCulture),
                    a.Fin.UtcTicks.ToString(CultureInfo.InvariantCulture),
                    a.Descripcion))));

        SCCosmos.Mobile.Platforms.Android.TiempoAvisosAndroid.NotificarRojos(lista);
    }
}
