using System.Collections.ObjectModel;
using System.ComponentModel;

using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;
using SCCosmos.Mobile.Services;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Views;

/// <summary>
/// Archivo del circuito en Android. Muestra, igual que Windows, el árbol de
/// carpetas y archivos de cada sección. Todo está en la base (ArchivoCircuitoDatos).
/// </summary>
public partial class ArchivoCircuitoPage : ContentPage
{
    private List<SeccionVfs> _secciones =
        new();

    private List<CarpetaVfs> _carpetas =
        new();

    private List<ArchivoVfs> _archivos =
        new();

    /// <summary>Carpetas expandidas (por Id) para no cerrar el árbol al recargar.</summary>
    private readonly HashSet<string> _expandidas =
        new();

    private bool _cargando;

    public ArchivoCircuitoPage()
    {
        InitializeComponent();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        await CargarAsync();
        Services.Perf.Registrar(
            "Archivo",
            reloj.ElapsedMilliseconds);
    }

    // ==================================================================
    // CARGA
    // ==================================================================

    private async Task CargarAsync()
    {
        if (_cargando)
        {
            return;
        }

        _cargando = true;

        try
        {
            try
            {
                await DatabaseHelper.PasarArchivoAntiguoAsync();
            }
            catch (Exception ex)
            {
                // Lo de antes se vuelve a intentar al entrar otra vez; lo de la base se ve igual.
                System.Diagnostics.Debug.WriteLine(ex);
            }

            await Task.Run(Releer);

            ConstruirLista();
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo del circuito",
                "No se pudo leer el archivo: " +
                ex.Message,
                "Aceptar");
        }
        finally
        {
            _cargando = false;
        }
    }

    private void Releer()
    {
        ContenidoArchivo contenido =
            DatabaseHelper.EnArchivo(
                ArchivoCircuitoDatos.Leer);

        _secciones =
            contenido.Secciones;

        _carpetas =
            contenido.Carpetas;

        _archivos =
            contenido.Archivos;
    }

    /// <summary>Un cambio en el Archivo y la lista al día. Si no se puede, dice por qué.</summary>
    private async Task<bool> HacerAsync(
        Action<Microsoft.Data.Sqlite.SqliteConnection> cambio,
        SeccionVfsUi? seccion = null)
    {
        try
        {
            await Task.Run(() =>
            {
                DatabaseHelper.EnArchivo(cambio);
                Releer();
            });
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo del circuito",
                ex.Message,
                "Aceptar");

            return false;
        }

        if (seccion is null)
        {
            ConstruirLista();
        }
        else
        {
            RefrescarSeccion(
                seccion);
        }

        return true;
    }

    // ==================================================================
    // CONSTRUCCIÓN DE LA LISTA Y DEL ÁRBOL
    // ==================================================================

    private void ConstruirLista()
    {
        List<SeccionVfsUi> lista =
            _secciones
                .Select(CrearSeccionUi)
                .ToList();

        Lista.ItemsSource =
            lista;

        LblCarpeta.Text =
            $"{_secciones.Count} secciones · {_archivos.Count} archivos";
    }

    private SeccionVfsUi CrearSeccionUi(
        SeccionVfs seccion)
    {
        List<CarpetaVfs> carpetas =
            _carpetas
                .Where(c => string.Equals(
                    c.SeccionId,
                    seccion.Id,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

        List<ArchivoVfs> archivos =
            _archivos
                .Where(a => string.Equals(
                    a.SeccionId,
                    seccion.Id,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

        var ui =
            new SeccionVfsUi
            {
                Original = seccion,
                Nombre = seccion.NombreLimpio,
                EsTablaEspecial =
                    seccion.IdEspecial is 12 or 14,
                Resumen =
                    $"{carpetas.Count} carpetas · " +
                    $"{archivos.Count} archivos"
            };

        if (seccion.IdEspecial == 10)
        {
            ui.EsScs = true;
            ui.Scs = CrearListaScs();
        }

        ui.Nodos =
            Aplanar(
                seccion,
                null,
                0,
                carpetas,
                archivos,
                ui);

        return ui;
    }

    private static string Normalizar(
        string? id)
    {
        return string.IsNullOrWhiteSpace(id)
            ? ""
            : id.Trim();
    }

    private List<NodoVfsUi> Aplanar(
        SeccionVfs seccion,
        string? parentId,
        int nivel,
        List<CarpetaVfs> carpetas,
        List<ArchivoVfs> archivos,
        SeccionVfsUi seccionUi)
    {
        var nodos =
            new List<NodoVfsUi>();

        string padre =
            Normalizar(parentId);

        foreach (
            CarpetaVfs carpeta
            in carpetas
                .Where(c => Normalizar(c.ParentId) == padre)
                .OrderBy(c => c.Orden)
                .ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase))
        {
            bool expandida =
                _expandidas.Contains(carpeta.Id);

            int dentro =
                ArchivosDentro(carpeta.Id);

            nodos.Add(
                new NodoVfsUi
                {
                    EsCarpeta = true,
                    Expandida = expandida,
                    Id = carpeta.Id,
                    Nombre = dentro > 0
                        ? $"{carpeta.Nombre}  ({dentro})"
                        : carpeta.Nombre,
                    Icono = expandida ? "📂" : "📁",
                    Color = Color.FromArgb("#B9DEFF"),
                    TamanoTexto = 13,
                    Grosor = FontAttributes.Bold,
                    Sangria = new Thickness(nivel * 14, 0, 0, 0),
                    Fondo = Color.FromArgb("#1B2129"),
                    Borde = Color.FromArgb("#2E3742"),
                    Accion1 = "＋",
                    Accion2 = "⬆️",
                    // Las congregaciones y las visitas salen del calendario.
                    Accion3 = carpeta.Fija ? "" : "✏️",
                    Accion4 = carpeta.Fija ? "" : "🗑️",
                    Carpeta = carpeta,
                    Seccion = seccionUi
                });

            if (expandida)
            {
                nodos.AddRange(
                    Aplanar(
                        seccion,
                        carpeta.Id,
                        nivel + 1,
                        carpetas,
                        archivos,
                        seccionUi));
            }
        }

        foreach (
            ArchivoVfs archivo
            in archivos
                .Where(a => Normalizar(a.CarpetaId) == padre)
                .OrderBy(a => a.NombreOriginal))
        {
            nodos.Add(
                new NodoVfsUi
                {
                    EsArchivo = true,
                    Id = archivo.Id,
                    Nombre = archivo.NombreOriginal,
                    Icono = "📄",
                    Color = Color.FromArgb("#E4E8ED"),
                    TamanoTexto = 12.5,
                    Grosor = FontAttributes.None,
                    Sangria = new Thickness(nivel * 14, 0, 0, 0),
                    Fondo = Color.FromArgb("#12151A"),
                    Borde = Color.FromArgb("#262D36"),
                    Accion1 = "↗",
                    // El S-303 de una visita se llama siempre como su congregación.
                    Accion2 = archivo.EsS303 ? "" : "✏️",
                    Accion3 = "🗑️",
                    Archivo = archivo,
                    Seccion = seccionUi
                });
        }

        return nodos;
    }

    private int ArchivosDentro(
        string carpetaId) =>
        _archivos.Count(a => a.CarpetaId == carpetaId)
        + _carpetas
            .Where(c => c.ParentId == carpetaId)
            .Sum(c => ArchivosDentro(c.Id));

    private static List<LineaScsUi> CrearListaScs()
    {
        var lista =
            new List<LineaScsUi>();

        try
        {
            foreach (
                Persona persona
                in DatabaseHelper
                    .ObtenerPersonas()
                    .OrderBy(p => p.NombreMostrarTabla))
            {
                string privilegios =
                    (persona.Privilegios ?? "").ToLowerInvariant();

                string nombramiento =
                    (persona.Nombramiento ?? "").ToLowerInvariant();

                bool esScs =
                    privilegios.Contains("scs")
                    || privilegios.Contains("sustituto")
                    || nombramiento.Contains("scs")
                    || nombramiento.Contains("sustituto");

                if (!esScs)
                {
                    continue;
                }

                string contacto =
                    !string.IsNullOrWhiteSpace(persona.Telefono)
                        ? persona.Telefono
                        : persona.EmailJW;

                lista.Add(
                    new LineaScsUi
                    {
                        Linea =
                            $"• {persona.NombreMostrarTabla}" +
                            (string.IsNullOrWhiteSpace(
                                 persona.CongregacionNombre)
                                ? ""
                                : $" — {persona.CongregacionNombre}") +
                            (string.IsNullOrWhiteSpace(contacto)
                                ? ""
                                : $" — {contacto}")
                    });
            }

            if (lista.Count == 0)
            {
                lista.Add(
                    new LineaScsUi
                    {
                        Linea = "• No hay hermanos marcados como SCS."
                    });
            }
        }
        catch
        {
        }

        return lista;
    }

    private void RefrescarSeccion(
        SeccionVfsUi seccion)
    {
        List<CarpetaVfs> carpetas =
            _carpetas
                .Where(c => string.Equals(
                    c.SeccionId,
                    seccion.Original.Id,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

        List<ArchivoVfs> archivos =
            _archivos
                .Where(a => string.Equals(
                    a.SeccionId,
                    seccion.Original.Id,
                    StringComparison.OrdinalIgnoreCase))
                .ToList();

        seccion.Resumen =
            $"{carpetas.Count} carpetas · {archivos.Count} archivos";

        seccion.Nodos =
            Aplanar(
                seccion.Original,
                null,
                0,
                carpetas,
                archivos,
                seccion);
    }

    // ==================================================================
    // ACCIONES DE SECCIÓN
    // ==================================================================

    private async void BtnActualizar_Clicked(
        object sender,
        EventArgs e)
    {
        await CargarAsync();
    }

    private async void Refrescar_Refreshing(
        object sender,
        EventArgs e)
    {
        try
        {
            await CargarAsync();
        }
        finally
        {
            Refrescar.IsRefreshing =
                false;
        }
    }

    private async void BtnNuevaSeccion_Clicked(
        object sender,
        EventArgs e)
    {
        string nombre =
            await DisplayPromptAsync(
                "Nueva sección",
                "Nombre de la sección:",
                "Crear",
                "Cancelar");

        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.CrearSeccion(
                c,
                nombre.Trim().ToUpper()));
    }

    private async void BtnRenombrarSeccion_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        string nuevo =
            await DisplayPromptAsync(
                "Renombrar sección",
                "Nuevo nombre:",
                "Guardar",
                "Cancelar",
                initialValue: seccion.Original.NombreLimpio);

        if (string.IsNullOrWhiteSpace(nuevo))
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.RenombrarSeccion(
                c,
                seccion.Original,
                nuevo.Trim().ToUpper()));
    }

    private async void BtnEliminarSeccion_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        bool eliminar =
            await DisplayAlert(
                "Eliminar sección",
                $"¿Eliminar «{seccion.Original.NombreLimpio}» " +
                "y TODO su contenido?",
                "Eliminar",
                "Cancelar");

        if (!eliminar)
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.EliminarSeccion(
                c,
                seccion.Original));
    }

    private async void BtnNuevaCarpetaSeccion_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        await CrearCarpetaAsync(
            seccion,
            null);
    }

    private async void BtnSubirSeccion_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        await SubirArchivoAsync(
            seccion,
            null);
    }

    // ==================================================================
    // ACCIONES DEL ÁRBOL (carpetas y archivos)
    // ==================================================================

    private void Seccion_Tapped(
        object sender,
        TappedEventArgs e)
    {
        if (e.Parameter is not SeccionVfsUi seccion)
        {
            return;
        }

        seccion.Abierta =
            !seccion.Abierta;
    }


    private void Nodo_Tapped(
        object sender,
        TappedEventArgs e)
    {
        if (e.Parameter is not NodoVfsUi nodo
            ||
            !nodo.EsCarpeta
            ||
            nodo.Seccion is null)
        {
            return;
        }

        if (!_expandidas.Remove(
                nodo.Id))
        {
            _expandidas.Add(
                nodo.Id);
        }

        RefrescarSeccion(
            nodo.Seccion);
    }

    private async void Accion1_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not NodoVfsUi nodo)
        {
            return;
        }

        if (nodo.EsCarpeta)
        {
            // Nueva subcarpeta
            await CrearCarpetaAsync(
                nodo.Seccion!,
                nodo.Carpeta!);
        }
        else
        {
            // Abrir archivo
            await AbrirArchivoAsync(
                nodo.Archivo!);
        }
    }

    private async void Accion2_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not NodoVfsUi nodo)
        {
            return;
        }

        if (nodo.EsCarpeta)
        {
            // Subir archivo dentro de esta carpeta
            await SubirArchivoAsync(
                nodo.Seccion!,
                nodo.Carpeta!);
        }
        else
        {
            // Renombrar archivo
            await RenombrarArchivoAsync(
                nodo.Archivo!,
                nodo.Seccion!);
        }
    }

    private async void Accion3_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not NodoVfsUi nodo)
        {
            return;
        }

        if (nodo.EsCarpeta)
        {
            // Renombrar carpeta
            string nuevo =
                await DisplayPromptAsync(
                    "Renombrar carpeta",
                    "Nuevo nombre:",
                    "Guardar",
                    "Cancelar",
                    initialValue: nodo.Carpeta!.Nombre);

            if (string.IsNullOrWhiteSpace(nuevo))
            {
                return;
            }

            await HacerAsync(
                c => ArchivoCircuitoDatos.RenombrarCarpeta(
                    c,
                    nodo.Carpeta,
                    nuevo.Trim()),
                nodo.Seccion!);
        }
        else
        {
            // Eliminar archivo
            await EliminarArchivoAsync(
                nodo.Archivo!,
                nodo.Seccion!);
        }
    }

    private async void Accion4_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not NodoVfsUi nodo
            ||
            !nodo.EsCarpeta)
        {
            return;
        }

        bool eliminar =
            await DisplayAlert(
                "Eliminar carpeta",
                $"¿Eliminar «{nodo.Carpeta!.Nombre}» y todo su " +
                "contenido?",
                "Eliminar",
                "Cancelar");

        if (!eliminar)
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.EliminarCarpeta(
                c,
                nodo.Carpeta),
            nodo.Seccion!);
    }

    // ==================================================================
    // OPERACIONES CON CARPETAS Y ARCHIVOS
    // ==================================================================

    private async Task CrearCarpetaAsync(
        SeccionVfsUi seccion,
        CarpetaVfs? padre)
    {
        string nombre =
            await DisplayPromptAsync(
                "Nueva carpeta",
                padre is null
                    ? "Nombre de la carpeta (primer nivel):"
                    : $"Nombre de la subcarpeta en «{padre.Nombre}»:",
                "Crear",
                "Cancelar");

        if (string.IsNullOrWhiteSpace(nombre))
        {
            return;
        }

        if (padre is not null)
        {
            _expandidas.Add(
                padre.Id);
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.CrearCarpeta(
                c,
                seccion.Original.Id,
                padre?.Id,
                nombre.Trim()),
            seccion);
    }

    private async Task SubirArchivoAsync(
        SeccionVfsUi seccion,
        CarpetaVfs? destino)
    {
        try
        {
            FileResult? archivo =
                await FilePicker.Default.PickAsync(
                    new PickOptions
                    {
                        PickerTitle =
                            destino is null
                                ? "Selecciona el archivo para la sección"
                                : $"Selecciona el archivo para «{destino.Nombre}»"
                    });

            if (archivo is null)
            {
                return;
            }

            using Stream stream =
                await archivo.OpenReadAsync();

            using var memoria =
                new MemoryStream();

            await stream.CopyToAsync(
                memoria);

            string lugar =
                destino?.Id
                ?? seccion.Original.Id;

            if (ArchivoCircuitoDatos.EsS303DeVisita(lugar, archivo.FileName)
                && DatabaseHelper.EnArchivo(c => ArchivoCircuitoDatos.HayS303(c, lugar))
                && !await DisplayAlert(
                    "S-303",
                    $"Esta visita ya tiene su S-303. ¿Sustituirlo por «{archivo.FileName}»?",
                    "Sustituir",
                    "Cancelar"))
            {
                return;
            }

            if (destino is not null)
            {
                _expandidas.Add(
                    destino.Id);
            }

            await HacerAsync(
                c => ArchivoCircuitoDatos.GuardarArchivo(
                    c,
                    lugar,
                    archivo.FileName,
                    memoria.ToArray()),
                seccion);
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo del circuito",
                "No se pudo subir el archivo: " +
                ex.Message,
                "Aceptar");
        }
    }

    private async Task RenombrarArchivoAsync(
        ArchivoVfs archivo,
        SeccionVfsUi seccion)
    {
        string nuevo =
            await DisplayPromptAsync(
                "Renombrar archivo",
                "Nuevo nombre visible (mantén la extensión):",
                "Guardar",
                "Cancelar",
                initialValue: archivo.NombreOriginal);

        if (string.IsNullOrWhiteSpace(nuevo))
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.RenombrarArchivo(
                c,
                archivo.DocumentoId,
                nuevo.Trim()),
            seccion);
    }

    private async Task EliminarArchivoAsync(
        ArchivoVfs archivo,
        SeccionVfsUi seccion)
    {
        bool eliminar =
            await DisplayAlert(
                "Eliminar archivo",
                $"¿Eliminar «{archivo.NombreOriginal}»?" +
                (archivo.EsS303
                    ? " Es el mismo de la pestaña S-303 de la visita: se borrará también allí."
                    : ""),
                "Eliminar",
                "Cancelar");

        if (!eliminar)
        {
            return;
        }

        await HacerAsync(
            c => ArchivoCircuitoDatos.EliminarArchivo(
                c,
                archivo.DocumentoId),
            seccion);
    }

    private async Task AbrirArchivoAsync(
        ArchivoVfs archivo)
    {
        try
        {
            byte[] contenido =
                await Task.Run(() =>
                    DatabaseHelper.EnArchivo(c =>
                        ArchivoCircuitoDatos.LeerArchivo(
                            c,
                            archivo.DocumentoId)));

            if (contenido.Length == 0)
            {
                await DisplayAlert(
                    "Archivo",
                    "El archivo ya no está en la base de datos.",
                    "Aceptar");

                return;
            }

            string ruta =
                Path.Combine(
                    FileSystem.CacheDirectory,
                    archivo.NombreOriginal);

            await File.WriteAllBytesAsync(
                ruta,
                contenido);

            await Launcher.Default.OpenAsync(
                new OpenFileRequest(
                    archivo.NombreOriginal,
                    new ReadOnlyFile(
                        ruta)));
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo",
                "No se pudo abrir el archivo: " +
                ex.Message,
                "Aceptar");
        }
    }

    // ==================================================================
    // SECCIONES ESPECIALES (12 y 14): tabla y PDF
    // ==================================================================

    private async void BtnTablaEspecial_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        await Navigation.PushAsync(
            new ArchivoEspecialPage(
                seccion.Original.IdEspecial == 12));

        await CargarAsync();
    }

    private async void BtnPdfEspecial_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                SeccionVfsUi seccion)
        {
            return;
        }

        try
        {
            bool esPotencial =
                seccion.Original.IdEspecial == 12;

            List<ItemEspecialUi> filas =
                await Task.Run(() =>
                    CrearFilasEspeciales(
                        esPotencial));

            byte[] pdf =
                ArchivoEspecialPdfService.Generar(
                    seccion.Original.NombreLimpio,
                    filas);

            string nombreOriginal =
                $"Reporte_{seccion.Original.NombreLimpio}_" +
                $"{DateTime.Now:dd-MM-yyyy}.pdf";

            if (!await HacerAsync(
                    c => ArchivoCircuitoDatos.GuardarArchivo(
                        c,
                        seccion.Original.Id,
                        nombreOriginal,
                        pdf),
                    seccion))
            {
                return;
            }

            await DisplayAlert(
                "Archivo del circuito",
                $"PDF generado y añadido a la sección:\n" +
                $"{nombreOriginal}",
                "Aceptar");
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Archivo del circuito",
                "No se pudo generar el PDF: " +
                ex.Message,
                "Aceptar");
        }
    }

    private static List<ItemEspecialUi>
        CrearFilasEspeciales(
            bool esPotencial)
    {
        var filas =
            new List<ItemEspecialUi>();

        if (esPotencial)
        {
            List<FilaPotencial> potenciales =
                DatabaseHelper.EnArchivo(
                    ArchivoCircuitoDatos.LeerPotencial);

            Dictionary<int, string> nombres =
                DatabaseHelper
                    .ObtenerPersonas()
                    .GroupBy(p => p.Id)
                    .ToDictionary(
                        g => g.Key,
                        g => g.First().NombreMostrarTabla);

            foreach (
                FilaPotencial h in potenciales)
            {
                filas.Add(
                    new ItemEspecialUi
                    {
                        Id = h.Id,
                        Titulo =
                            nombres.TryGetValue(
                                h.PersonaId,
                                out string? nombre)
                                ? nombre
                                : "Desconocido",
                        Descripcion = h.Descripcion
                    });
            }
        }
        else
        {
            List<FilaProblema> problemas =
                DatabaseHelper.EnArchivo(
                    ArchivoCircuitoDatos.LeerProblemas);

            foreach (
                FilaProblema p in problemas)
            {
                filas.Add(
                    new ItemEspecialUi
                    {
                        Id = p.Id,
                        Titulo = p.Congregacion,
                        Descripcion = p.Descripcion
                    });
            }
        }

        return filas;
    }
}


// ======================================================================
// MODELOS DE INTERFAZ
// ======================================================================

public sealed class SeccionVfsUi :
    INotifyPropertyChanged
{
    public SeccionVfs Original { get; set; } = new();

    public string Nombre { get; set; } = "";

    public string Resumen { get; set; } = "";

    public bool EsScs { get; set; }

    public bool EsTablaEspecial { get; set; }

    private bool _abierta = true;

    /// <summary>
    /// Cada sección se puede plegar y desplegar, también la primera que
    /// aparece abierta al entrar en la página.
    /// </summary>
    public bool Abierta
    {
        get => _abierta;
        set
        {
            if (_abierta == value)
            {
                return;
            }

            _abierta =
                value;

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(Abierta)));

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(IconoFlecha)));

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(MostrarResumen)));

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(MostrarScs)));

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(MostrarTablaEspecial)));
        }
    }

    public string IconoFlecha =>
        Abierta
            ? "▾"
            : "▸";

    public bool MostrarResumen =>
        Abierta;

    public bool MostrarScs =>
        EsScs
        && Abierta;

    public bool MostrarTablaEspecial =>
        EsTablaEspecial
        && Abierta;

    public List<LineaScsUi> Scs { get; set; } = new();

    private List<NodoVfsUi> _nodos =
        new();

    public List<NodoVfsUi> Nodos
    {
        get => _nodos;
        set
        {
            _nodos = value;

            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(
                    nameof(Nodos)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}


public sealed class LineaScsUi
{
    public string Linea { get; set; } = "";
}


public sealed class NodoVfsUi
{
    public bool EsCarpeta { get; set; }

    public bool EsArchivo { get; set; }

    public bool Expandida { get; set; }

    public string Id { get; set; } = "";

    public string Nombre { get; set; } = "";

    public string Icono { get; set; } = "";

    public Color Color { get; set; } = Colors.White;

    public double TamanoTexto { get; set; } = 13;

    public FontAttributes Grosor { get; set; } =
        FontAttributes.None;

    public Thickness Sangria { get; set; }

    public Color Fondo { get; set; } = Colors.Transparent;

    public Color Borde { get; set; } = Colors.Transparent;

    public string Accion1 { get; set; } = "";

    public string Accion2 { get; set; } = "";

    public string Accion3 { get; set; } = "";

    public string Accion4 { get; set; } = "";

    public bool TieneAccion1 =>
        !string.IsNullOrEmpty(Accion1);

    public bool TieneAccion2 =>
        !string.IsNullOrEmpty(Accion2);

    public bool TieneAccion3 =>
        !string.IsNullOrEmpty(Accion3);

    public bool TieneAccion4 =>
        !string.IsNullOrEmpty(Accion4);

    public CarpetaVfs? Carpeta { get; set; }

    public ArchivoVfs? Archivo { get; set; }

    public SeccionVfsUi? Seccion { get; set; }
}
