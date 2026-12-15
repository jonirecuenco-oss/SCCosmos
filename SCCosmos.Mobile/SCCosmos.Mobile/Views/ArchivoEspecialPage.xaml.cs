using Microsoft.Maui.ApplicationModel.DataTransfer;
using Microsoft.Maui.Storage;

using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;
using SCCosmos.Mobile.Services;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Views;

/// <summary>
/// Secciones especiales del Archivo del circuito: hermanos con
/// potencial y problemas pendientes. En la base, como en Windows.
/// </summary>
public partial class ArchivoEspecialPage : ContentPage
{
    private readonly bool _esPotencial;

    private Dictionary<int, string> _nombres =
        new();

    public ArchivoEspecialPage(
        bool esPotencial)
    {
        InitializeComponent();

        _esPotencial =
            esPotencial;

        Title =
            esPotencial
                ? "Hermanos con potencial"
                : "Problemas pendientes";

        LblTitulo.Text =
            Title;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        await CargarAsync();
    }

    private async Task CargarAsync()
    {
        try
        {
            if (_esPotencial)
            {
                List<FilaPotencial> potenciales =
                    await Task.Run(
                        () => DatabaseHelper.EnArchivo(
                            ArchivoCircuitoDatos.LeerPotencial));

                _nombres =
                    (await Task.Run(
                        () => DatabaseHelper.ObtenerPersonas()))
                    .ToDictionary(
                        p => p.Id,
                        p => p.NombreMostrarTabla);

                Lista.ItemsSource =
                    potenciales
                        .Select(p => new ItemEspecialUi
                        {
                            Id = p.Id,
                            Titulo = _nombres.TryGetValue(
                                         p.PersonaId,
                                         out string? n)
                                         ? n
                                         : "(persona #" +
                                           p.PersonaId + ")",
                            Descripcion = p.Descripcion
                        })
                        .ToList();
            }
            else
            {
                List<FilaProblema> problemas =
                    await Task.Run(
                        () => DatabaseHelper.EnArchivo(
                            ArchivoCircuitoDatos.LeerProblemas));

                Lista.ItemsSource =
                    problemas
                        .Select(p => new ItemEspecialUi
                        {
                            Id = p.Id,
                            Titulo = string.IsNullOrWhiteSpace(
                                         p.Congregacion)
                                         ? "(sin congregación)"
                                         : p.Congregacion,
                            Descripcion = p.Descripcion
                        })
                        .ToList();
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                Title,
                "No se pudo cargar: " +
                ex.Message,
                "Aceptar");
        }
    }

    private async void BtnAnadir_Clicked(
        object sender,
        EventArgs e)
    {
        try
        {
            if (_esPotencial)
            {
                List<Persona> personas =
                    await Task.Run(
                        () => DatabaseHelper.ObtenerPersonas());

                if (personas.Count == 0)
                {
                    return;
                }

                var etiquetas =
                    personas
                        .OrderBy(p => p.NombreMostrarTabla)
                        .Select(p => p.NombreMostrarTabla)
                        .ToArray();

                string elegido =
                    await DisplayActionSheet(
                        "Hermano con potencial:",
                        "Cancelar",
                        null,
                        etiquetas);

                int idx =
                    Array.IndexOf(
                        etiquetas,
                        elegido);

                if (idx < 0)
                {
                    return;
                }

                Persona persona =
                    personas
                        .OrderBy(p => p.NombreMostrarTabla)
                        .ElementAt(idx);

                string descripcion =
                    await DisplayPromptAsync(
                        "Descripción",
                        "Detalle (opcional):",
                        "Guardar",
                        "Cancelar");

                DatabaseHelper.EnArchivo(
                    c => ArchivoCircuitoDatos.GuardarPotencial(
                        c,
                        new FilaPotencial(
                            Guid.NewGuid().ToString(),
                            persona.Id,
                            descripcion ?? "")));
            }
            else
            {
                string congregacion =
                    await DisplayPromptAsync(
                        "Problema pendiente",
                        "Congregación:",
                        "Siguiente",
                        "Cancelar");

                if (string.IsNullOrWhiteSpace(
                        congregacion))
                {
                    return;
                }

                string descripcion =
                    await DisplayPromptAsync(
                        "Problema pendiente",
                        "Descripción:",
                        "Guardar",
                        "Cancelar");

                DatabaseHelper.EnArchivo(
                    c => ArchivoCircuitoDatos.GuardarProblema(
                        c,
                        new FilaProblema(
                            Guid.NewGuid().ToString(),
                            congregacion.Trim(),
                            descripcion ?? "")));
            }

            await CargarAsync();
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                Title,
                "No se pudo añadir: " +
                ex.Message,
                "Aceptar");
        }
    }

    private async void BtnEliminar_Clicked(
        object sender,
        EventArgs e)
    {
        if (sender is not Button boton
            ||
            boton.CommandParameter is not
                ItemEspecialUi item)
        {
            return;
        }

        bool eliminar =
            await DisplayAlert(
                "Eliminar",
                "¿Eliminar este registro?",
                "Eliminar",
                "Cancelar");

        if (!eliminar)
        {
            return;
        }

        if (_esPotencial)
        {
            DatabaseHelper.EnArchivo(
                c => ArchivoCircuitoDatos.EliminarPotencial(c, item.Id));
        }
        else
        {
            DatabaseHelper.EnArchivo(
                c => ArchivoCircuitoDatos.EliminarProblema(c, item.Id));
        }

        await CargarAsync();
    }

    private async void BtnPdf_Clicked(
        object sender,
        EventArgs e)
    {
        try
        {
            var filas =
                (Lista.ItemsSource as IEnumerable<ItemEspecialUi>)
                    ?.ToList()
                ?? new List<ItemEspecialUi>();

            byte[] pdf =
                await Task.Run(
                    () =>
                        ArchivoEspecialPdfService.Generar(
                            Title,
                            filas));

            string ruta =
                Path.Combine(
                    FileSystem.CacheDirectory,
                    (_esPotencial
                        ? "HermanosPotencial"
                        : "ProblemasPendientes") +
                    ".pdf");

            await File.WriteAllBytesAsync(
                ruta,
                pdf);

            await Share.Default.RequestAsync(
                new ShareFileRequest
                {
                    Title = Title,
                    File = new ShareFile(ruta)
                });
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                Title,
                "No se pudo generar el PDF: " +
                ex.Message,
                "Aceptar");
        }
    }
}
