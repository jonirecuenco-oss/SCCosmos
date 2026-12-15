using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

using SCCosmos.Sincro;

using AndroidWebView =
    global::Android.Webkit.WebView;

using MauiMainThread =
    Microsoft.Maui.ApplicationModel.MainThread;

namespace SCCosmos.Mobile.Platforms.Android;


// =============================================================
// ESTADÍSTICAS DE JW HUB (Field Service de cada congregación)
//
// La lista de congregaciones del circuito y, de cada una, su
// página «Field Service»: el último mes arriba y, en el
// acordeón, los anteriores (se despliegan todos). De cada mes,
// en su tarjeta: los publicadores activos y la asistencia media
// del fin de semana y, por grupos (Publishers, Auxiliary
// Pioneers, Regular Pioneers), los informes, las horas y los
// cursos bíblicos. Se leen por su rótulo (en inglés o en
// español) y, si no se reconoce, por su orden. La congregación,
// por su número entre paréntesis («Congregación (1234)»), que es
// el código de SCCosmos.
// =============================================================

public static partial class JwHubExtractorAndroid
{
    private const string UrlCongregaciones =
        "https://hub.jw.org/circuit/es/" +
        "512bc4a5-94aa-ea11-815e-0050560012f5/" +
        "congregations";

    // La entrada de JW Hub a la misma lista (el enlace «Información de la congregación»),
    // por si la aplicación del circuito aún no tiene la sesión abierta.
    private static readonly string UrlEntradaCongregaciones =
        "https://hub.jw.org/circuit/api/login?postLoginUri=" +
        Uri.EscapeDataString(
            "/es/goto/entry-point/congregations?scope_id=" +
            "512bc4a5-94aa-ea11-815e-0050560012f5&scope_kind=circuit");


    private sealed class CongregacionJs
    {
        public string Nombre { get; set; } = "";
        public string Codigo { get; set; } = "";
        public string Url { get; set; } = "";
    }


    private sealed class ParJs
    {
        public string E { get; set; } = "";
        public double? V { get; set; }
    }


    private sealed class GrupoJs
    {
        public string Nombre { get; set; } = "";
        public List<ParJs> Pares { get; set; } = [];
    }


    private sealed class MesJs
    {
        public string Mes { get; set; } = "";
        public List<ParJs> General { get; set; } = [];
        public List<GrupoJs> Grupos { get; set; } = [];
    }


    /// <summary>
    /// Saca las estadísticas de todas las congregaciones del circuito. Una congregación que
    /// falla se salta (y se cuenta) sin parar las demás.
    /// </summary>
    public static async Task<(List<EstadisticasJwHub.Mes> Meses, int Congregaciones, int Fallos)>
        SintonizarEstadisticasAsync(
            CancellationToken token)
    {
        var meses =
            new List<EstadisticasJwHub.Mes>();

        int fallos =
            0;

        AndroidWebView? webView =
            null;

        try
        {
            webView =
                await CrearWebViewAsync();

            ActualizarEstado(
                "Leyendo las congregaciones del circuito...");

            bool hayLista =
                await CargarCircuitoAsync(
                    webView,
                    UrlCongregaciones,
                    "app-congregation-overview-card",
                    true,
                    token)
                ||
                await CargarCircuitoAsync(
                    webView,
                    UrlEntradaCongregaciones,
                    "app-congregation-overview-card",
                    false,
                    token);

            if (!hayLista)
            {
                throw new TimeoutException(
                    "JW Hub no mostró la lista de congregaciones del circuito.");
            }

            List<CongregacionJs> congregaciones =
                await LeerCongregacionesAsync(
                    webView,
                    token);

            for (int i = 0; i < congregaciones.Count; i++)
            {
                token.ThrowIfCancellationRequested();

                CongregacionJs congregacion =
                    congregaciones[i];

                ActualizarEstado(
                    $"Estadísticas de {congregacion.Nombre}...",
                    i + 1,
                    congregaciones.Count);

                try
                {
                    meses.AddRange(
                        await LeerEstadisticasCongregacionAsync(
                            webView,
                            congregacion,
                            token));
                }
                catch (System.OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    fallos++;
                }
            }

            return (meses, congregaciones.Count, fallos);
        }
        finally
        {
            if (webView is not null)
            {
                await DestruirWebViewAsync(
                    webView);
            }
        }
    }


    // Carga una página de la aplicación del circuito y espera a que se vea «selector» (y, si
    // se pide, a estar en su ruta). Como CargarUrlYEsperarElementoAsync, pero si no carga no
    // da por caducada la sesión de JW Hub: es otra aplicación y las personas no dependen de ella.
    private static async Task<bool>
        CargarCircuitoAsync(
            AndroidWebView webView,
            string url,
            string selector,
            bool comprobarRuta,
            CancellationToken token)
    {
        token.ThrowIfCancellationRequested();

        await MauiMainThread
            .InvokeOnMainThreadAsync(
                () =>
                {
                    webView.StopLoading();
                    webView.LoadUrl(url);
                });

        await Task.Delay(
            300,
            token);

        string ruta =
            JsonSerializer.Serialize(
                new Uri(url).AbsolutePath.TrimEnd('/'));

        string elemento =
            JsonSerializer.Serialize(
                selector);

        string javascript =
            "(() => {" +
            "const ruta = " + ruta + ";" +
            "const elemento = " + elemento + ";" +
            "const actual = (location.pathname || '').replace(/\\/+$/, '');" +
            "return ((" + (comprobarRuta ? "actual === ruta" : "true") + ")" +
            " && document.readyState === 'complete'" +
            " && document.querySelector(elemento)) ? '1' : '0';" +
            "})();";

        bool cargada =
            await EsperarCondicionAsync(
                webView,
                javascript,
                TimeSpan.FromSeconds(30),
                token);

        if (cargada)
        {
            await Task.Delay(
                200,
                token);
        }

        return cargada;
    }


    // Las congregaciones de la lista: nombre, número y dirección de su página.
    private static async Task<List<CongregacionJs>>
        LeerCongregacionesAsync(
            AndroidWebView webView,
            CancellationToken token)
    {
        const string script =
            """
            (() => {
                const vistos = {};
                const lista = [];
                document.querySelectorAll('a[href*="/congregations/"]').forEach(a => {
                    const texto = (a.textContent || '').replace(/\s+/g, ' ').trim();
                    const m = texto.match(/^(.*)\((\d+)\)\s*$/);
                    const href = (a.getAttribute('href') || '').replace(/^https?:\/\/[^\/]+/, '');
                    const id = (href.match(/\/congregations\/([0-9a-f-]{36})/i) || [])[1];
                    if (!m || !id || vistos[id]) { return; }
                    vistos[id] = 1;
                    lista.push({
                        nombre: m[1].trim(),
                        codigo: m[2],
                        url: 'https://hub.jw.org' + href.split('?')[0].replace(/\/(reports|overview)?\/?$/, '')
                    });
                });
                return JSON.stringify(lista);
            })();
            """;

        // Angular pinta las tarjetas poco a poco: se espera a que dejen de aparecer.
        int anteriores =
            -1;

        List<CongregacionJs> congregaciones =
            [];

        for (int intento = 0; intento < 20; intento++)
        {
            congregaciones =
                await EvaluarJsonAsync<List<CongregacionJs>>(
                    webView,
                    script,
                    token);

            if (congregaciones.Count > 0
                &&
                congregaciones.Count == anteriores)
            {
                break;
            }

            anteriores =
                congregaciones.Count;

            await Task.Delay(
                500,
                token);
        }

        if (congregaciones.Count == 0)
        {
            throw new Exception(
                "No se encontraron congregaciones en JW Hub.");
        }

        return congregaciones;
    }


    // Los meses de una congregación: su página «Field Service», con el acordeón desplegado.
    private static async Task<List<EstadisticasJwHub.Mes>>
        LeerEstadisticasCongregacionAsync(
            AndroidWebView webView,
            CongregacionJs congregacion,
            CancellationToken token)
    {
        if (!await CargarCircuitoAsync(
                webView,
                congregacion.Url + "/reports",
                "app-congregation-reports article.card",
                true,
                token))
        {
            throw new TimeoutException(
                $"JW Hub no mostró el Field Service de {congregacion.Nombre}.");
        }

        // Se despliegan todos los meses anteriores (como «Mostrar todo»).
        await EvaluarJsAsync(
            webView,
            """
            (() => {
                document.querySelectorAll('app-congregation-reports button.accordion__collapse-button[aria-expanded="false"]')
                    .forEach(b => b.click());
                return '1';
            })();
            """,
            token);

        // Hasta que haya una tarjeta por mes (el último y uno por cada grupo del acordeón).
        await EsperarCondicionAsync(
            webView,
            """
            (() => {
                const tarjetas = document.querySelectorAll('app-congregation-reports article.card').length;
                const grupos = document.querySelectorAll('app-congregation-reports ptrn-accordion-group').length;
                return tarjetas >= grupos + 1 ? '1' : '0';
            })();
            """,
            TimeSpan.FromSeconds(12),
            token);

        List<MesJs> leidos =
            await EvaluarJsonAsync<List<MesJs>>(
                webView,
                """
                (() => {
                    const numero = t => {
                        t = (t || '').replace(/\s/g, '');
                        if (!/\d/.test(t)) { return null; }
                        if (/^\d{1,3}([.,]\d{3})+$/.test(t)) { return Number(t.replace(/[.,]/g, '')); }
                        const n = Number(t.replace(',', '.'));
                        return isNaN(n) ? null : n;
                    };
                    const meses = [];
                    document.querySelectorAll('app-congregation-reports article.card').forEach(tarjeta => {
                        const titulo = tarjeta.querySelector('.card__header-text');
                        const contenido = tarjeta.querySelector('.card__auxiliary-content');
                        if (!titulo || !contenido) { return; }
                        const mes = { mes: titulo.textContent.trim(), general: [], grupos: [] };
                        let pares = mes.general;
                        Array.prototype.forEach.call(contenido.children, el => {
                            if (el.tagName === 'H4') {
                                pares = [];
                                mes.grupos.push({ nombre: el.textContent.trim(), pares: pares });
                            } else if (el.tagName === 'DL') {
                                el.querySelectorAll('.data__pair').forEach(par => {
                                    const e = par.querySelector('dt');
                                    const v = par.querySelector('dd');
                                    pares.push({ e: e ? e.textContent.trim() : '', v: v ? numero(v.textContent) : null });
                                });
                            }
                        });
                        meses.push(mes);
                    });
                    return JSON.stringify(meses);
                })();
                """,
                token);

        return leidos
            .Select(m => AMes(congregacion.Codigo, m))
            .Where(m => m is not null)
            .Select(m => m!)
            .GroupBy(m => m.MesReferencia)
            .Select(g => g.First())
            .ToList();
    }


    // Un mes leído, como se guarda (EstadisticasJwHub.DesdeTarjeta: por sus rótulos y, si no
    // se reconocen, por su orden).
    private static EstadisticasJwHub.Mes? AMes(
        string codigo,
        MesJs leido) =>
        EstadisticasJwHub.DesdeTarjeta(
            codigo,
            leido.Mes,
            leido.General
                .Select(p => new EstadisticasJwHub.Dato(p.E, p.V))
                .ToList(),
            leido.Grupos
                .Select(g =>
                    new EstadisticasJwHub.Grupo(
                        g.Nombre,
                        g.Pares
                            .Select(p => new EstadisticasJwHub.Dato(p.E, p.V))
                            .ToList()))
                .ToList());
}
