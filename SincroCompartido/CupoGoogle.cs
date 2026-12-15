#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Text.Json.Nodes;

namespace SCCosmos.Sincro;

// ============================================================
// EL CUPO GRATIS DE GOOGLE MAPS
//
// Google regala cada mes 10.000 consultas de la Geocoding API (las
// coordenadas y la dirección corregida) y 100.000 teselas de la Map
// Tiles API (el callejero). Para no pasar de ahí, la app apunta lo que
// gasta y se para antes, con margen: como mucho 300 consultas y 3.000
// teselas al día, y 9.000 y 90.000 al mes. Sin cupo, las coordenadas las
// buscan TomTom y OpenStreetMap y el mapa es el de OpenStreetMap, hasta
// el día (o el mes) siguiente. El día y el mes son los de Google (hora
// del Pacífico, UTC−8). Lo gastado se apunta en un archivo de este
// dispositivo, junto a la base (no se sincroniza); sin archivo, solo en
// memoria.
// ============================================================

public static class CupoGoogle
{
    public enum Servicio
    {
        Geocoding,
        Teselas
    }

    /// <summary>Lo que se puede gastar de cada servicio al día y al mes.</summary>
    public static (int Dia, int Mes) Limite(Servicio servicio) =>
        servicio == Servicio.Geocoding ? (300, 9000) : (3000, 90000);

    /// <summary>Dónde se apunta lo gastado (lo pone la app al abrir la base).</summary>
    public static string? Archivo { get; set; }

    /// <summary>La hora (UTC); cambiable en las pruebas.</summary>
    public static Func<DateTime> AhoraUtc { get; set; } = () => DateTime.UtcNow;

    private static readonly object Cerrojo = new();

    private static JsonObject? _gastado;

    private static string? _leidoDe;


    /// <summary>Apunta «cuantas» peticiones a Google. False (y no apunta nada) si se pasaría del cupo del día o del mes.</summary>
    public static bool Gastar(Servicio servicio, int cuantas = 1)
    {
        lock (Cerrojo)
        {
            JsonObject gastado = AlDia();
            (int dia, int mes) = Usado(gastado, servicio);
            (int limiteDia, int limiteMes) = Limite(servicio);

            if (dia + cuantas > limiteDia || mes + cuantas > limiteMes)
            {
                return false;
            }

            gastado[servicio + "Dia"] = dia + cuantas;
            gastado[servicio + "Mes"] = mes + cuantas;
            Guardar(gastado);
            return true;
        }
    }

    /// <summary>Si queda cupo hoy (y este mes) para una petición más.</summary>
    public static bool Queda(Servicio servicio)
    {
        lock (Cerrojo)
        {
            (int dia, int mes) = Usado(AlDia(), servicio);
            (int limiteDia, int limiteMes) = Limite(servicio);
            return dia < limiteDia && mes < limiteMes;
        }
    }

    /// <summary>Lo gastado hoy y este mes.</summary>
    public static (int Dia, int Mes) Gastado(Servicio servicio)
    {
        lock (Cerrojo)
        {
            return Usado(AlDia(), servicio);
        }
    }


    private static (int Dia, int Mes) Usado(JsonObject gastado, Servicio servicio) =>
        (Entero(gastado[servicio + "Dia"]), Entero(gastado[servicio + "Mes"]));

    private static int Entero(JsonNode? nodo) =>
        int.TryParse(nodo?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor) ? valor : 0;

    // Lo apuntado, con el día y el mes de hoy (en Google: hora del Pacífico): de otro día, a cero.
    // Con archivo, se relee cada vez: otra copia de la app abierta a la vez también apunta en él.
    private static JsonObject AlDia()
    {
        if (_gastado is null || Archivo is { Length: > 0 } || !string.Equals(_leidoDe, Archivo, StringComparison.OrdinalIgnoreCase))
        {
            _gastado = Leer();
            _leidoDe = Archivo;
        }

        DateTime pacifico = AhoraUtc().AddHours(-8);
        string dia = pacifico.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string mes = pacifico.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        if (_gastado["Mes"]?.ToString() != mes)
        {
            _gastado = new JsonObject { ["Mes"] = mes, ["Dia"] = dia };
        }
        else if (_gastado["Dia"]?.ToString() != dia)
        {
            _gastado["Dia"] = dia;

            foreach (Servicio servicio in Enum.GetValues(typeof(Servicio)))
            {
                _gastado[servicio + "Dia"] = 0;
            }
        }

        return _gastado;
    }

    private static JsonObject Leer()
    {
        try
        {
            if (Archivo is { Length: > 0 } ruta && File.Exists(ruta) && JsonNode.Parse(File.ReadAllText(ruta)) is JsonObject leido)
            {
                return leido;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
        }

        return new JsonObject();
    }

    private static void Guardar(JsonObject gastado)
    {
        try
        {
            if (Archivo is { Length: > 0 } ruta)
            {
                File.WriteAllText(ruta, gastado.ToJsonString());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
