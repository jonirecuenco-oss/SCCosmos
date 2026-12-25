using System.Globalization;

using Microsoft.Maui.Storage;

using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;

namespace SCCosmos.Mobile.Services;

/// <summary>
/// Motor de alertas para Android: la revisión pendiente de JW Hub y los
/// avisos rojos de AEMET. Los envíos de cada semana (S-302, documentación,
/// recordatorio de la asamblea) ya no son alertas, sino tareas de Circuito
/// (TareasCircuito), que se crean y se ajustan al calcular las alertas.
/// </summary>
public static class AlertasMobileService
{
    private const string ClaveLeidas =
        "SCCosmos_AlertasLeidas";

    private static string Firma(
        AlertaMobile alerta)
    {
        if (!string.IsNullOrWhiteSpace(
                alerta.Identidad))
        {
            return alerta.Identidad;
        }

        return alerta.Tipo + "|" +
               alerta.Titulo + "|" +
               alerta.Descripcion;
    }

    private static HashSet<string> ObtenerLeidas()
    {
        var leidas =
            new HashSet<string>(
                StringComparer.Ordinal);

        try
        {
            foreach (string firma
                     in DatabaseHelper.ObtenerAlertasLeidasMobile())
            {
                leidas.Add(firma);
            }
        }
        catch
        {
        }

        // Migración única desde las preferencias locales.
        try
        {
            string texto =
                Preferences.Default.Get(
                    ClaveLeidas,
                    "");

            if (!string.IsNullOrWhiteSpace(texto))
            {
                string[] antiguas =
                    texto.Split(
                        '\u0001',
                        StringSplitOptions.RemoveEmptyEntries);

                var nuevas =
                    antiguas
                        .Where(x => !leidas.Contains(x))
                        .ToList();

                if (nuevas.Count > 0)
                {
                    DatabaseHelper.GuardarAlertasLeidasMobile(
                        nuevas);
                }

                foreach (string firma in antiguas)
                {
                    leidas.Add(firma);
                }

                Preferences.Default.Remove(
                    ClaveLeidas);
            }
        }
        catch
        {
        }

        return leidas;
    }

    public static void MarcarTodasLeidas(
        IEnumerable<AlertaMobile> alertas)
    {
        HashSet<string> leidas =
            ObtenerLeidas();

        foreach (AlertaMobile alerta in alertas)
        {
            leidas.Add(
                Firma(alerta));
        }

        DatabaseHelper.GuardarAlertasLeidasMobile(
            leidas);
    }

    /// <summary>Marca una sola alerta como leída.</summary>
    public static void MarcarLeida(
        AlertaMobile alerta)
    {
        if (alerta == null)
        {
            return;
        }

        HashSet<string> leidas =
            ObtenerLeidas();

        leidas.Add(
            Firma(alerta));

        DatabaseHelper.GuardarAlertasLeidasMobile(
            leidas);
    }


    /// <summary>La firma/identidad pública de una alerta (widget).</summary>
    public static string FirmaDe(
        AlertaMobile alerta)
    {
        return alerta == null
            ? ""
            : Firma(alerta);
    }


    /// <summary>Marca como leída una alerta por su firma (widget).</summary>
    public static void MarcarLeidaPorFirma(
        string firma)
    {
        if (string.IsNullOrWhiteSpace(firma))
        {
            return;
        }

        HashSet<string> leidas =
            ObtenerLeidas();

        leidas.Add(
            firma.Trim());

        DatabaseHelper.GuardarAlertasLeidasMobile(
            leidas);
    }


    public static List<AlertaMobile> Calcular()
    {
        // La esposa del SC no ve alertas: la programación, las tareas y
        // la predicación sí, pero las alertas son solo del esposo.
        if (PerfilAccesoService.Configurado
            && !PerfilAccesoService.EsHombre)
        {
            return new List<AlertaMobile>();
        }

        var alertas =
            new List<AlertaMobile>();

        // Qué alertas están activas y con qué plazo (página Avisos; se
        // sincroniza con Windows). Sin nada guardado, los de siempre.
        var ajustes =
            SCCosmos.Sincro.AjustesAvisos.Leer(
                clave => DatabaseHelper.ObtenerConfiguracion(clave, ""));

        // Lo que eran alertas del S-302, la documentación y el recordatorio
        // de la asamblea (y en Windows, el mensaje a Betel) son tareas de
        // Circuito: se crean y se ajustan aquí, y avisan como las demás
        // tareas. Solo en el móvil del SC.
        try
        {
            if (PerfilAccesoService.AccesoCompleto
                && DatabaseHelper.ActualizarTareasCircuito(DateTime.Now))
            {
                TareasAvisoService.ProgramarSiguiente();
            }
        }
        catch
        {
        }

#if ANDROID
        try
        {
            // Solo si hay algo que revisar (cambios, altas, bajas o traslados).
            if (ajustes.AlertaActiva("JWHub")
                && SCCosmos.Mobile.Platforms
                    .Android
                    .JwHubSyncAnalysisService
                    .UltimoAnalisis?
                    .HayQueRevisar == true)
            {
                alertas.Insert(
                    0,
                    new AlertaMobile
                    {
                        Tipo = "JWHub",
                        Identidad = "JWHub",
                        Titulo =
                            "Revisión de JW Hub pendiente",
                        Descripcion =
                            "Hay una sintonización de JW Hub sin " +
                            "revisar. Ábrela desde Personas → " +
                            "Revisar Hub."
                    });
            }
        }
        catch
        {
            // Sin revisión persistida accesible.
        }
#endif

        // Avisos rojos de AEMET en congregaciones del circuito (los guarda la
        // revisión del tiempo cada 30 minutos): arriba del todo, si las
        // alertas meteorológicas están activas.
        try
        {
            foreach (TiempoAemetService.AvisoRojo aviso
                     in ajustes.TiempoActivo
                         ? TiempoAemetService.AvisosRojosVigentes()
                         : new List<TiempoAemetService.AvisoRojo>())
            {
                alertas.Insert(
                    0,
                    new AlertaMobile
                    {
                        Tipo = TiempoAemetService.TipoAlertaRojo,
                        Identidad = aviso.Identidad,
                        Titulo = aviso.Titulo,
                        Descripcion = aviso.Texto
                    });
            }
        }
        catch
        {
        }

        HashSet<string> leidas =
            ObtenerLeidas();

        return alertas
            .Where(a => !leidas.Contains(Firma(a)))
            .ToList();
    }
}
