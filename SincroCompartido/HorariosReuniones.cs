#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LOS HORARIOS DE LAS REUNIONES, DE JW HUB
//
// El buscador público de reuniones (hub.jw.org/meetings: no hace falta
// iniciar sesión) da de cada congregación el día y la hora de la reunión de
// entre semana y de la del fin de semana. Se busca por su nombre y se elige
// la que lleva su número, «Allepuz (4321)», como en el buscador: el número
// solo no basta (se repite en otros países). Su identificador en el buscador
// se guarda (en Configuracion, que viaja), y ya no hace falta buscarla más.
//
// Se hace en la sincronización de JW Hub (la de cada noche del móvil y la de
// Windows). Solo se cambia lo que JW Hub dice distinto; si no encuentra una
// congregación o no contesta, se queda como estaba.
//
// JW Hub admite pocas peticiones por minuto (10, en diciembre de 2026; si se
// pasa, contesta 429 con lo que hay que esperar): se piden con calma, y si aun
// así pide esperar, se espera y se repite. Con 19 congregaciones son unos dos
// minutos (cuatro la primera vez, que hay que buscarlas).
// =============================================================

public static class HorariosReuniones
{
    public const string Api = "https://hub.jw.org/meetings/api/";

    /// <summary>La pausa antes de cada petición: así no pasan de 10 por minuto.</summary>
    public static TimeSpan EntrePeticiones { get; set; } = TimeSpan.FromSeconds(6.5);

    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromMinutes(2);

    private const int Reintentos = 3;

    // Su identificador en el buscador, para no buscarla por el nombre cada vez.
    private const string ClaveIdentificador = "JwHub_Reuniones_";

    // Como DayOfWeek: 0, domingo.
    private static readonly string[] Dias = { "Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado" };

    private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");


    public sealed record Horario(string DiaEntreSemana, string HoraEntreSemana, string DiaFinSemana, string HoraFinSemana)
    {
        /// <summary>«miércoles 19:00 y sábado 19:00».</summary>
        public override string ToString()
        {
            string[] partes = new[]
                {
                    $"{DiaEntreSemana.ToLower(Espanol)} {HoraEntreSemana}".Trim(),
                    $"{DiaFinSemana.ToLower(Espanol)} {HoraFinSemana}".Trim()
                }
                .Where(p => p.Length > 0)
                .ToArray();

            return partes.Length == 0 ? "sin horario" : string.Join(" y ", partes);
        }
    }

    public sealed record Cambio(string Codigo, string Nombre, Horario Antes, Horario Ahora)
    {
        /// <summary>«Allepuz: miércoles 19:00 y sábado 19:00 (antes, miércoles 19:00 y domingo 12:15)».</summary>
        public override string ToString() => $"{Nombre}: {Ahora} (antes, {Antes})";
    }

    /// <param name="Incompleta">JW Hub dejó de contestar (o no contestó) y no se terminó.</param>
    public sealed record Resultado(int Congregaciones, int Leidas, IReadOnlyList<Cambio> Cambios, IReadOnlyList<string> NoEncontradas, bool Incompleta)
    {
        /// <summary>Para el resumen de la sincronización.</summary>
        public string Resumen() =>
            Congregaciones == 0 ? "Horarios de reuniones: no hay congregaciones."
            : Leidas == 0 && Incompleta ? "Horarios de reuniones: JW Hub no ha contestado."
            : $"Horarios de reuniones: {Leidas} de {Congregaciones} leídos, "
              + (Cambios.Count switch { 0 => "ninguno ha cambiado", 1 => "1 cambiado", _ => $"{Cambios.Count} cambiados" })
              + (NoEncontradas.Count > 0 ? $"; sin encontrar: {string.Join(", ", NoEncontradas)}" : "")
              + (Incompleta ? "; JW Hub dejó de contestar" : "")
              + ".";
    }


    /// <summary>Un cliente para el buscador: pide JSON, como la página.</summary>
    public static HttpClient CrearCliente(HttpMessageHandler? manejador = null)
    {
        var cliente = manejador is null ? new HttpClient() : new HttpClient(manejador);
        cliente.Timeout = TimeSpan.FromSeconds(30);
        cliente.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        cliente.DefaultRequestHeaders.AcceptLanguage.ParseAdd("es-ES");
        cliente.DefaultRequestHeaders.UserAgent.ParseAdd("SCCosmos/2");
        return cliente;
    }


    /// <summary>
    /// Lee de JW Hub el horario de cada congregación de la base y cambia el que no coincida; con cada cambio llama a
    /// <paramref name="alCambiar"/> (para anotarlo en el historial). Si JW Hub deja de contestar, no cambia nada más.
    /// </summary>
    public static async Task<Resultado> ActualizarAsync(
        SqliteConnection conexion, HttpClient cliente, Action<Cambio>? alCambiar = null, CancellationToken token = default)
    {
        var congregaciones = new List<(string Codigo, string Nombre, Horario Antes)>();

        using (SqliteCommand cmd = conexion.CreateCommand())
        {
            cmd.CommandText = """
                SELECT trim(Codigo), trim(Nombre), COALESCE(DiaEntreSemana, ''), COALESCE(HoraEntreSemana, ''), COALESCE(DiaFinSemana, ''), COALESCE(HoraFinSemana, '')
                FROM Congregaciones
                WHERE trim(COALESCE(Codigo, '')) <> '' AND trim(COALESCE(Nombre, '')) <> ''
                ORDER BY Nombre;
                """;

            using SqliteDataReader lector = cmd.ExecuteReader();

            while (lector.Read())
            {
                congregaciones.Add((lector.GetString(0), lector.GetString(1),
                    new Horario(lector.GetString(2).Trim(), lector.GetString(3).Trim(), lector.GetString(4).Trim(), lector.GetString(5).Trim())));
            }
        }

        var cambios = new List<Cambio>();
        var sinEncontrar = new List<string>();
        int leidas = 0;
        bool incompleta = false;

        foreach (var (codigo, nombre, antes) in congregaciones)
        {
            token.ThrowIfCancellationRequested();

            Horario? ahora;

            try
            {
                ahora = await LeerAsync(conexion, cliente, codigo, nombre, token);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode estado && (int)estado < 500 && !token.IsCancellationRequested)
            {
                // JW Hub contesta, pero no la encuentra: las demás, sí.
                ahora = null;
            }
            catch (JsonException) when (!token.IsCancellationRequested)
            {
                ahora = null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !token.IsCancellationRequested)
            {
                // Sin red, JW Hub falla o sigue pidiendo esperar: esta vez no se cambia nada más.
                incompleta = true;
                break;
            }

            if (ahora is null)
            {
                sinEncontrar.Add(nombre);
                continue;
            }

            leidas++;

            if (ahora == antes)
            {
                continue;
            }

            using (SqliteCommand cmd = conexion.CreateCommand())
            {
                cmd.CommandText = """
                    UPDATE Congregaciones
                    SET DiaEntreSemana = $de, HoraEntreSemana = $he, DiaFinSemana = $df, HoraFinSemana = $hf
                    WHERE trim(Codigo) = $codigo;
                    """;
                cmd.Parameters.AddWithValue("$de", ahora.DiaEntreSemana);
                cmd.Parameters.AddWithValue("$he", ahora.HoraEntreSemana);
                cmd.Parameters.AddWithValue("$df", ahora.DiaFinSemana);
                cmd.Parameters.AddWithValue("$hf", ahora.HoraFinSemana);
                cmd.Parameters.AddWithValue("$codigo", codigo);
                cmd.ExecuteNonQuery();
            }

            var cambio = new Cambio(codigo, nombre, antes, ahora);
            cambios.Add(cambio);
            alCambiar?.Invoke(cambio);
        }

        return new Resultado(congregaciones.Count, leidas, cambios, sinEncontrar, incompleta);
    }


    // El horario de esa congregación en JW Hub; null si no la encuentra o no trae las dos reuniones.
    private static async Task<Horario?> LeerAsync(SqliteConnection conexion, HttpClient cliente, string codigo, string nombre, CancellationToken token)
    {
        string clave = ClaveIdentificador + codigo;
        string? guardado = Leer(conexion, clave);

        if (!string.IsNullOrEmpty(guardado))
        {
            Horario? horario = await HorarioAsync(cliente, guardado, token);

            if (horario is not null)
            {
                return horario;
            }

            // El identificador guardado ya no vale: se busca otra vez por el nombre.
        }

        string? identificador = await BuscarAsync(cliente, codigo, nombre, token);

        if (identificador is null)
        {
            return null;
        }

        if (identificador != guardado)
        {
            Guardar(conexion, clave, identificador);
        }

        return await HorarioAsync(cliente, identificador, token);
    }

    // Por el nombre, la que lleva su número: «Allepuz (4321)».
    private static async Task<string?> BuscarAsync(HttpClient cliente, string codigo, string nombre, CancellationToken token)
    {
        using JsonDocument json = JsonDocument.Parse(await PedirAsync(cliente,
            $"{Api}congregations?congregationName={Uri.EscapeDataString(nombre)}", token));

        return json.RootElement.ValueKind != JsonValueKind.Array
            ? null
            : json.RootElement.EnumerateArray()
                .Where(c => Texto(c, "formattedName").Trim().EndsWith($"({codigo})", StringComparison.Ordinal))
                .Select(c => Texto(c, "congregationGuid"))
                .FirstOrDefault(g => g.Length > 0);
    }

    // Las reuniones de ese identificador; null si JW Hub ya no lo conoce.
    private static async Task<Horario?> HorarioAsync(HttpClient cliente, string identificador, CancellationToken token)
    {
        string respuesta;

        try
        {
            respuesta = await PedirAsync(cliente,
                $"{Api}meeting-search?meetingLocationEventGuid={Uri.EscapeDataString(identificador)}", token);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is HttpStatusCode estado && (int)estado is >= 400 and < 500)
        {
            return null;
        }

        using JsonDocument json = JsonDocument.Parse(respuesta);

        foreach (JsonElement sitio in Lista(json.RootElement, "items"))
        {
            foreach (JsonElement reunion in Lista(sitio, "congregationMeetings"))
            {
                if (string.Equals(Texto(reunion, "id"), identificador, StringComparison.OrdinalIgnoreCase))
                {
                    return HorarioDe(reunion);
                }
            }
        }

        return null;
    }

    // Con su pausa y, si JW Hub pide esperar (429), esperando lo que diga (hasta dos minutos) y repitiendo.
    private static async Task<string> PedirAsync(HttpClient cliente, string url, CancellationToken token)
    {
        for (int intento = 0; ; intento++)
        {
            await Task.Delay(EntrePeticiones, token);

            using HttpResponseMessage respuesta = await cliente.GetAsync(url, token);

            if ((int)respuesta.StatusCode == 429)
            {
                if (intento >= Reintentos)
                {
                    // Sigue sin admitir más: como si no contestara (esta vez no se cambia nada más).
                    throw new HttpRequestException("JW Hub pide esperar.");
                }

                RetryConditionHeaderValue? pide = respuesta.Headers.RetryAfter;
                TimeSpan espera = pide?.Delta
                    ?? (pide?.Date is DateTimeOffset hasta ? hasta - DateTimeOffset.UtcNow : TimeSpan.FromSeconds(60));
                espera = espera < TimeSpan.Zero ? TimeSpan.Zero : espera > EsperaMaxima ? EsperaMaxima : espera;

                await Task.Delay(espera + TimeSpan.FromSeconds(1), token);
                continue;
            }

            respuesta.EnsureSuccessStatusCode();
            return await respuesta.Content.ReadAsStringAsync(token);
        }
    }

    private static Horario? HorarioDe(JsonElement reunion)
    {
        string? Dia(string campo) =>
            reunion.TryGetProperty(campo, out JsonElement d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out int n) && n is >= 0 and <= 6 ? Dias[n] : null;

        string? Hora(string campo) =>
            TimeSpan.TryParseExact(Texto(reunion, campo), new[] { @"hh\:mm\:ss", @"hh\:mm" }, CultureInfo.InvariantCulture, out TimeSpan h) && h < TimeSpan.FromDays(1)
                ? h.ToString(@"hh\:mm", CultureInfo.InvariantCulture)
                : null;

        return Dia("midweekMeetingDay") is string de && Hora("midweekMeetingTime") is string he
               && Dia("weekendMeetingDay") is string df && Hora("weekendMeetingTime") is string hf
            ? new Horario(de, he, df, hf)
            : null;
    }

    private static IEnumerable<JsonElement> Lista(JsonElement elemento, string campo) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(campo, out JsonElement lista) && lista.ValueKind == JsonValueKind.Array
            ? lista.EnumerateArray()
            : Enumerable.Empty<JsonElement>();

    private static string Texto(JsonElement elemento, string campo) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(campo, out JsonElement valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString() ?? ""
            : "";

    private static string? Leer(SqliteConnection conexion, string clave)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT Valor FROM Configuracion WHERE Clave = $clave;";
        cmd.Parameters.AddWithValue("$clave", clave);
        return cmd.ExecuteScalar() as string;
    }

    private static void Guardar(SqliteConnection conexion, string clave, string valor)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "INSERT INTO Configuracion (Clave, Valor) VALUES ($clave, $valor) ON CONFLICT(Clave) DO UPDATE SET Valor = excluded.Valor;";
        cmd.Parameters.AddWithValue("$clave", clave);
        cmd.Parameters.AddWithValue("$valor", valor);
        cmd.ExecuteNonQuery();
    }
}
