using System;

namespace SCCosmos.Mobile.Platforms.Android;

// =============================================================
// VENTANITA DEL WIDGET: LA DIRECCIÓN DE UN EVENTO
//
// Al pulsar un evento del programa: un diálogo flotante sobre el
// escritorio (como el del tiempo), sin traer la app al frente, con
// la línea del evento y su dirección (se puede seleccionar para
// copiarla). «Cómo llegar» abre Google Maps (como el 📍) y «Abrir
// SCCosmos» hace lo que antes hacía pulsar la fila.
// =============================================================

[global::Android.App.Activity(
    Theme = "@android:style/Theme.Material.Dialog.Alert",
    ExcludeFromRecents = true,
    NoHistory = true,
    TaskAffinity = "",
    LaunchMode = global::Android.Content.PM.LaunchMode.SingleInstance,
    Label = "Evento")]
public class EventoWidgetDialogActivity : global::Android.App.Activity
{
    protected override void OnCreate(
        global::Android.OS.Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        try
        {
            string titulo =
                Intent?.GetStringExtra(SccosmosWidgetProvider.ExtraTituloItem) ?? "";

            string direccion =
                (Intent?.GetStringExtra(SccosmosWidgetProvider.ExtraDireccionItem) ?? "").Trim();

            string consulta =
                (Intent?.GetStringExtra(SccosmosWidgetProvider.ExtraConsultaItem) ?? "").Trim();

            string mensaje =
                direccion.Length > 0
                    ? direccion
                    : consulta.Length > 0
                        ? "Sin dirección escrita (solo su ubicación en el mapa)."
                        : "Sin dirección anotada.";

            // Con tres botones Android los apila (positivo, negativo, neutro): «Cerrar», el último.
            var constructor =
                new global::Android.App.AlertDialog.Builder(this)
                    .SetTitle(titulo.Length > 0 ? titulo : "Evento")!
                    .SetMessage(mensaje)!
                    .SetNegativeButton("Abrir SCCosmos", (s, e) => SccosmosWidgetProvider.AbrirApp(this, "visita"))!
                    .SetNeutralButton("Cerrar", (s, e) => { })!;

            if (consulta.Length > 0)
            {
                constructor.SetPositiveButton("Cómo llegar", (s, e) => SccosmosWidgetProvider.AbrirMapa(this, consulta));
            }

            var dialogo =
                constructor.Create()!;

            dialogo.DismissEvent += (s, e) => Finish();
            dialogo.Show();

            // La dirección se puede seleccionar (para copiarla).
            try
            {
                dialogo.FindViewById<global::Android.Widget.TextView>(global::Android.Resource.Id.Message)
                    ?.SetTextIsSelectable(true);
            }
            catch
            {
            }
        }
        catch
        {
            Finish();
        }
    }
}
