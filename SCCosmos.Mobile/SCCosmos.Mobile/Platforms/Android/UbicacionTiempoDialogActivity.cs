using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SCCosmos.Mobile.Services;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Platforms.Android;

// =============================================================
// VENTANITA DEL WIDGET: DÓNDE VER EL TIEMPO
//
// Como la de las horas: un diálogo flotante sobre el escritorio, sin
// traer la app al frente. Las mismas opciones que en Inicio
// (UbicacionTiempo): donde estoy, la actividad de la semana o un pueblo
// de la congregación que se visita. Al elegir, se descarga la previsión
// de ese sitio y se actualiza el widget.
// =============================================================

[global::Android.App.Activity(
    Theme = "@android:style/Theme.Material.Dialog.Alert",
    ExcludeFromRecents = true,
    NoHistory = true,
    TaskAffinity = "",
    LaunchMode = global::Android.Content.PM.LaunchMode.SingleInstance,
    Label = "Tiempo")]
public class UbicacionTiempoDialogActivity : global::Android.App.Activity
{
    protected override void OnCreate(
        global::Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        try
        {
            DateTime hoy = DateTime.Today;

            var (opciones, elegida) =
                TiempoAemetService.OpcionesParaDia(hoy);

            // Con un botón redondo cada una: la puesta, marcada (sin depender del color).
            var dialogo =
                new global::Android.App.AlertDialog.Builder(this)
                    .SetTitle("¿Dónde quieres ver el tiempo esta semana?")!
                    .SetSingleChoiceItems(
                        opciones.Select(o => o.Texto).ToArray(),
                        elegida,
                        (s, e) =>
                        {
                            UbicacionTiempo.Opcion opcion = opciones[e.Which];

                            if (e.Which != elegida)
                            {
                                global::Android.Widget.Toast.MakeText(this, "Buscando el tiempo de " + opcion.Texto + "…", global::Android.Widget.ToastLength.Short)?.Show();

                                _ = Task.Run(() => ElegirAsync(hoy, opcion));
                            }

                            (s as global::Android.App.Dialog)?.Dismiss();
                        })!
                    .SetNegativeButton("Cancelar", (s, e) => { })!
                    .Create()!;

            dialogo.DismissEvent += (s, e) => Finish();
            dialogo.Show();
        }
        catch
        {
            Finish();
        }
    }


    // Guarda lo elegido, descarga la previsión de hoy de ese sitio y repinta el widget.
    private static async Task ElegirAsync(DateTime dia, UbicacionTiempo.Opcion opcion)
    {
        try
        {
            await TiempoAemetService.ElegirAsync(dia, opcion, pedirPermiso: false);
            await TiempoAemetService.ObtenerAsync(dia, CancellationToken.None);
        }
        catch
        {
        }

        SccosmosWidgetProvider.ActualizarTodos();
    }
}
