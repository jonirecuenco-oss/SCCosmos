using System.Globalization;
using SCCosmos.Mobile.Data;

namespace SCCosmos.Mobile.Views;


// ============================================================================
// ANOTACIONES DE UNA SEMANA
// ============================================================================
//
// El texto libre de una actividad de la semana de este perfil
// (AnotacionesSemana, por el Id de su semana): cada uno ve y escribe solo las
// suyas. Se abre desde Inicio (la semana actual) y, para la esposa, que no
// edita las semanas, desde el Calendario.

public sealed class AnotacionesSemanaPage : ContentPage
{
    private readonly DateTime _martes;

    // 0: la semana aún no tiene nada guardado (se guarda su fila al anotar).
    private long _semanaId;

    private readonly Action<string>? _alGuardar;

    private readonly Editor _editor;

    private bool _cargado;


    public AnotacionesSemanaPage(
        long semanaId,
        DateTime martes,
        string nombreActividad = "",
        Action<string>? alGuardar = null)
    {
        _semanaId =
            semanaId;

        _martes =
            martes.Date;

        _alGuardar =
            alGuardar;

        Title =
            "Anotaciones de la semana";

        BackgroundColor =
            TemaMovil.Color("FondoPagina", "#101216");

        var es =
            new CultureInfo("es-ES");

        _editor =
            new Editor
            {
                AutoSize = EditorAutoSizeOption.TextChanges,
                MinimumHeightRequest = 220,
                Placeholder = "Lo que quieres hacer esta semana",
                BackgroundColor = TemaMovil.Color("Superficie", "#1B1F26"),
                TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF"),
                PlaceholderColor = TemaMovil.Color("TextoTerciario", "#80868E")
            };

        var guardar =
            new Button
            {
                Text = "Guardar",
                BackgroundColor = Microsoft.Maui.Graphics.Color.FromArgb("#0B6FC2"),
                TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF"),
                FontAttributes = FontAttributes.Bold,
                CornerRadius = 9,
                HeightRequest = 46
            };

        guardar.Clicked +=
            Guardar_Clicked;

        Content =
            new ScrollView
            {
                Content =
                    new VerticalStackLayout
                    {
                        Padding = new Thickness(16, 14, 16, 24),
                        Spacing = 12,
                        Children =
                        {
                            new Label
                            {
                                Text = $"Semana del {_martes.ToString("d 'de' MMMM", es)} al {_martes.AddDays(5).ToString("d 'de' MMMM", es)}",
                                FontSize = 18,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF")
                            },
                            // De cuál de las actividades de la semana (puede haber varias).
                            new Label
                            {
                                Text = nombreActividad,
                                IsVisible = !string.IsNullOrWhiteSpace(nombreActividad),
                                FontSize = 15,
                                TextColor = TemaMovil.Color("TextoPrincipal", "#FFFFFF")
                            },
                            new Label
                            {
                                Text = "Solo las ves tú, en tu perfil.",
                                FontSize = 13,
                                TextColor = TemaMovil.Color("TextoSecundario", "#B0B6BE")
                            },
                            _editor,
                            guardar
                        }
                    }
            };
    }


    protected override async void OnAppearing()
    {
        base.OnAppearing();

        if (_cargado)
        {
            return;
        }

        _editor.Text =
            await Task.Run(() =>
                DatabaseHelper.ObtenerAnotacionesSemana(
                    _semanaId));

        _cargado =
            true;
    }


    private async void Guardar_Clicked(
        object? sender,
        EventArgs e)
    {
        // Sin cargar, el cuadro está vacío: guardarlo las borraría.
        if (!_cargado)
        {
            return;
        }

        string texto =
            (_editor.Text ?? "").Trim();

        try
        {
            await Task.Run(() =>
            {
                // Una semana sin nada guardado: su fila primero (si hay algo que anotar).
                if (_semanaId <= 0)
                {
                    if (texto.Length == 0)
                    {
                        return;
                    }

                    _semanaId =
                        DatabaseHelper.ActividadParaAnotar(
                            _martes);
                }

                DatabaseHelper.GuardarAnotacionesSemana(
                    _semanaId,
                    texto);
            });
        }
        catch (Exception ex)
        {
            await DisplayAlert(
                "Anotaciones",
                "No se pudieron guardar:\n\n" + ex.Message,
                "Aceptar");

            return;
        }

        _alGuardar?.Invoke(
            texto);

        await Navigation.PopAsync();
    }
}
