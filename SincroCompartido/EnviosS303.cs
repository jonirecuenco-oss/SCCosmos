#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LO QUE SE ENVIÓ Y SE DECIDIÓ EN EL S-303 DE CADA VISITA
//
// Al enviar el S-303 se guarda el mensaje (a quién, asunto, texto y archivos)
// y, según se aplican en JW Hub, los nombramientos y bajas aprobados o
// cancelados. En la visita se vuelve a ver, sin poder cambiarlo ni enviarlo.
// Va en Configuracion, una clave por visita, y se sincroniza. La carta de
// nombramientos se guarda en su carpeta del Archivo del circuito.
//
// Antes de la v2.1.147 no se guardaba: de esas visitas solo están el S-303 y
// las cartas que haya en el Archivo del circuito.
// =============================================================

/// <summary>Un nombramiento o una baja que ya se ha tramitado en JW Hub.</summary>
public sealed record DecisionS2(string Hermano, string Tipo, string RecomendadoComo, bool Aprobada, DateTime Fecha)
{
    public string Resultado => Aprobada ? "Aprobado" : "Cancelado";
}


public sealed class EnvioS303
{
    /// <summary>Cuándo se envió el mensaje; null si solo hay decisiones (el correo no llegó a salir).</summary>
    public DateTime? Enviado { get; set; }

    public string Para { get; set; } = "";

    public string Asunto { get; set; } = "";

    /// <summary>En HTML.</summary>
    public string Cuerpo { get; set; } = "";

    public List<string> Adjuntos { get; } = new();

    public List<DecisionS2> Decisiones { get; } = new();

    /// <summary>La carta guardada que aún no ha ido en ningún mensaje («» si no hay) y cuántos aprobados lleva.</summary>
    public string CartaSinEnviar { get; set; } = "";

    public int AprobadosEnCarta { get; set; }

    /// <summary>
    /// Lo aprobado que aún no ha ido en ningún mensaje: si JW Hub se paró a medias o el correo no llegó a salir,
    /// la carta que se haga después también lo lleva.
    /// </summary>
    public List<DecisionS2> AprobadasSinEnviar => Decisiones.Where(d => d.Aprobada && (Enviado is null || d.Fecha > Enviado)).ToList();
}


public static class EnviosS303
{
    public const string NombreCarta = "Carta de nombramientos.pdf";

    private const string FormatoFecha = "yyyy-MM-dd HH:mm";

    public static string Clave(string codigo, string mes) => $"Visita_S303_{codigo}_{mes}";

    /// <summary>Lo guardado de esa visita; null si no hay nada.</summary>
    public static EnvioS303? Leer(SqliteConnection conexion, string codigo, string mes)
    {
        if (ArchivoCircuitoDatos.LeerClave(conexion, Clave(codigo, mes)) is not { } datos)
        {
            return null;
        }

        static string Texto(JsonObject objeto, string campo) => ArchivoCircuitoDatos.Texto(objeto, campo);
        static DateTime? Fecha(string texto) => DateTime.TryParseExact(texto, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha) ? fecha : null;

        var envio = new EnvioS303
        {
            Enviado = Fecha(Texto(datos, "enviado")),
            Para = Texto(datos, "para"),
            Asunto = Texto(datos, "asunto"),
            Cuerpo = Texto(datos, "cuerpo"),
            CartaSinEnviar = Texto(datos, "carta"),
            AprobadosEnCarta = int.TryParse(Texto(datos, "enCarta"), NumberStyles.None, CultureInfo.InvariantCulture, out int enCarta) ? enCarta : 0
        };

        envio.Adjuntos.AddRange((datos["adjuntos"] as JsonArray ?? new JsonArray()).Select(a => a?.ToString() ?? "").Where(a => a.Length > 0));
        envio.Decisiones.AddRange((datos["decisiones"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(d =>
            new DecisionS2(Texto(d, "hermano"), Texto(d, "tipo"), Texto(d, "como"), Texto(d, "aprobada") == "1", Fecha(Texto(d, "fecha")) ?? default)));

        return envio;
    }

    /// <summary>Anota lo que se acaba de aplicar en JW Hub (aunque después el correo no salga).</summary>
    public static void AnotarDecision(SqliteConnection conexion, string codigo, string mes, DecisionS2 decision)
    {
        EnvioS303 envio = Leer(conexion, codigo, mes) ?? new EnvioS303();
        envio.Decisiones.Add(decision);
        Guardar(conexion, codigo, mes, envio);
    }

    /// <summary>Anota el mensaje enviado (si se envía otra vez, el último). Las decisiones se conservan.</summary>
    public static void AnotarMensaje(SqliteConnection conexion, string codigo, string mes, DateTime cuando, string para, string asunto, string cuerpo, IEnumerable<string> adjuntos)
    {
        EnvioS303 envio = Leer(conexion, codigo, mes) ?? new EnvioS303();
        envio.Enviado = cuando;
        envio.Para = para;
        envio.Asunto = asunto;
        envio.Cuerpo = cuerpo;
        envio.Adjuntos.Clear();
        envio.Adjuntos.AddRange(adjuntos);
        envio.CartaSinEnviar = "";
        envio.AprobadosEnCarta = 0;
        Guardar(conexion, codigo, mes, envio);
    }

    private static void Guardar(SqliteConnection conexion, string codigo, string mes, EnvioS303 envio) =>
        ArchivoCircuitoDatos.Poner(conexion, Clave(codigo, mes), new JsonObject
        {
            ["enviado"] = envio.Enviado?.ToString(FormatoFecha, CultureInfo.InvariantCulture) ?? "",
            ["para"] = envio.Para,
            ["asunto"] = envio.Asunto,
            ["cuerpo"] = envio.Cuerpo,
            ["adjuntos"] = new JsonArray(envio.Adjuntos.Select(a => (JsonNode)a).ToArray()),
            ["carta"] = envio.CartaSinEnviar,
            ["enCarta"] = envio.AprobadosEnCarta.ToString(CultureInfo.InvariantCulture),
            ["decisiones"] = new JsonArray(envio.Decisiones.Select(d => (JsonNode)new JsonObject
            {
                ["hermano"] = d.Hermano,
                ["tipo"] = d.Tipo,
                ["como"] = d.RecomendadoComo,
                ["aprobada"] = d.Aprobada ? "1" : "0",
                ["fecha"] = d.Fecha.ToString(FormatoFecha, CultureInfo.InvariantCulture)
            }).ToArray())
        });


    // =========================================================
    // LAS CARTAS (EL ARCHIVO DEL CIRCUITO)
    // =========================================================

    /// <summary>Las cartas y demás archivos de la visita en el Archivo del circuito (sin el S-303).</summary>
    public static List<(int Id, string Nombre)> Cartas(SqliteConnection conexion, string codigo, string mes) =>
        ArchivoCircuitoDatos.DeCategoria(conexion, CategoriaCartas(codigo, mes));

    /// <summary>
    /// Guarda en la carpeta de la visita la carta de lo aprobado, en lugar de la que se quedara sin enviar, y
    /// devuelve su nombre. Las enviadas y las que ya hubiera no se tocan: la nueva va aparte («… (2).pdf»).
    /// </summary>
    public static string GuardarCarta(SqliteConnection conexion, string codigo, string mes, byte[] contenido)
    {
        EnvioS303 envio = Leer(conexion, codigo, mes) ?? new EnvioS303();

        if (envio.CartaSinEnviar.Length == 0)
        {
            HashSet<string> hay = Cartas(conexion, codigo, mes).Select(c => c.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
            envio.CartaSinEnviar = NombreCarta;

            for (int n = 2; hay.Contains(envio.CartaSinEnviar); n++)
            {
                envio.CartaSinEnviar = NombreCarta.Replace(".pdf", $" ({n}).pdf");
            }
        }

        ArchivoCircuitoDatos.Sustituir(conexion, CategoriaCartas(codigo, mes), envio.CartaSinEnviar, contenido);
        envio.AprobadosEnCarta = envio.AprobadasSinEnviar.Count;
        Guardar(conexion, codigo, mes, envio);

        return envio.CartaSinEnviar;
    }

    /// <summary>
    /// La carta ya hecha que acompaña al mensaje cuando ahora no se aprueba nada: la que se quedó sin enviar o, al
    /// enviarlo otra vez, la del último. Null si no hay, o si le falta algo de lo aprobado (hay que volver a hacerla).
    /// </summary>
    public static (int Id, string Nombre)? CartaHecha(SqliteConnection conexion, string codigo, string mes)
    {
        if (Leer(conexion, codigo, mes) is not { } envio)
        {
            return null;
        }

        int sinEnviar = envio.AprobadasSinEnviar.Count;

        foreach ((int Id, string Nombre) carta in Cartas(conexion, codigo, mes))
        {
            if (sinEnviar > 0
                ? carta.Nombre == envio.CartaSinEnviar && envio.AprobadosEnCarta == sinEnviar
                : envio.Adjuntos.Contains(carta.Nombre))
            {
                return carta;
            }
        }

        return null;
    }

    private static string CategoriaCartas(string codigo, string mes) =>
        ArchivoCircuitoDatos.PrefijoCategoria + ArchivoCircuitoDatos.CarpetaVisita(codigo, mes);


    // =========================================================
    // LAS RECOMENDACIONES PENDIENTES
    // =========================================================

    /// <summary>
    /// Si una recomendación pendiente de JW Hub es de esta visita: su fecha («22 de diciembre de 2026», la
    /// de la visita) cae en su semana o no cae en la de ninguna otra de la congregación. En una visita
    /// pasada no hay pendientes: lo que siga pendiente es de la siguiente.
    /// </summary>
    public static bool EsDeLaVisita(string? fecha, VisitaGuardada? visita, IEnumerable<VisitaGuardada> todas, DateTime hoy)
    {
        if (visita is null)
        {
            return true;
        }

        if (visita.Pasada(hoy))
        {
            return false;
        }

        bool EnSuSemana(VisitaGuardada v, DateTime dia) => dia >= v.Martes.AddDays(-1) && dia <= v.Domingo;

        return !DateTime.TryParse(fecha, CultureInfo.GetCultureInfo("es-ES"), DateTimeStyles.None, out DateTime dia)
            || EnSuSemana(visita, dia.Date)
            || !todas.Any(v => EnSuSemana(v, dia.Date));
    }
}
