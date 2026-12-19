using System.Net;
using System.Net.Http;
using System.Text;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

// Los horarios de las reuniones desde el buscador público de JW Hub (HorariosReuniones), con un JW Hub de mentira.
internal static partial class Programa
{
    private sealed class JwHubDeMentira : HttpMessageHandler
    {
        public readonly List<string> Pedidas = new();
        public bool SinRed;
        public int RespuestasAntesDeCortar = int.MaxValue;
        public int EsperasPendientes;
        public HttpStatusCode? Falla;
        public Dictionary<string, string> Respuestas = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage peticion, CancellationToken token)
        {
            string ruta = peticion.RequestUri!.PathAndQuery;
            Pedidas.Add(ruta);
            if (SinRed || Pedidas.Count > RespuestasAntesDeCortar) throw new HttpRequestException("sin red");
            if (EsperasPendientes > 0)
            {
                EsperasPendientes--;
                var espera = new HttpResponseMessage((HttpStatusCode)429);
                espera.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.Zero);
                return Task.FromResult(espera);
            }
            if (Falla is HttpStatusCode falla) return Task.FromResult(new HttpResponseMessage(falla));
            string? json = Respuestas.FirstOrDefault(r => ruta.Contains(r.Key, StringComparison.Ordinal)).Value;
            return Task.FromResult(new HttpResponseMessage(json is null ? HttpStatusCode.NotFound : HttpStatusCode.OK)
            {
                Content = new StringContent(json ?? "", Encoding.UTF8, "application/json")
            });
        }
    }

    private static string Reunion(string id, int diaSemana, string horaSemana, int diaFin, string horaFin) =>
        $"{{\"items\":[{{\"id\":\"sitio\",\"congregationMeetings\":[{{\"id\":\"{id}\",\"name\":\"x\",\"midweekMeetingDay\":{diaSemana},\"midweekMeetingTime\":\"{horaSemana}:00\",\"weekendMeetingDay\":{diaFin},\"weekendMeetingTime\":\"{horaFin}:00\"}}]}}]}}";

    private static void HorariosDeJwHub()
    {
        // Las congregaciones de las demás pruebas, aparte.
        Exec("CREATE TABLE CongregacionesAparte AS SELECT * FROM Congregaciones; DELETE FROM Congregaciones;");
        Exec("INSERT INTO Congregaciones (Codigo, Nombre, DiaEntreSemana, HoraEntreSemana, DiaFinSemana, HoraFinSemana) VALUES "
            + "('HR1', 'Allepuz', 'Miércoles', '19:00', 'Domingo', '12:15'), ('HR2', 'Cedrillas', 'Martes', '19:00', 'Domingo', '19:00'), ('HR3', 'Fortanete', 'Jueves', '20:00', 'Sábado', '18:00')");
        Exec("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('HR0', 'Bezas')");

        // Buscando «Allepuz», también la de otro país (otro número); buscando «Fortanete», solo otra que lo lleva en el nombre.
        var hub = new JwHubDeMentira();
        hub.Respuestas["congregationName=Allepuz"] = "[{\"congregationGuid\":\"g-otra\",\"formattedName\":\"Allepuz (99)\"},{\"congregationGuid\":\"g-allepuz\",\"formattedName\":\"Allepuz (HR1)\"}]";
        hub.Respuestas["congregationName=Cedrillas"] = "[{\"congregationGuid\":\"g-cedrillas\",\"formattedName\":\"Cedrillas (HR2)\"}]";
        hub.Respuestas["congregationName=Fortanete"] = "[{\"congregationGuid\":\"g-arriba\",\"formattedName\":\"Fortanete de Arriba (HR9)\"}]";
        hub.Respuestas["meetingLocationEventGuid=g-allepuz"] = Reunion("g-allepuz", 3, "19:00", 6, "19:00");
        hub.Respuestas["meetingLocationEventGuid=g-cedrillas"] = Reunion("g-cedrillas", 2, "19:00", 0, "19:00");
        hub.Respuestas["meetingLocationEventGuid=g-otra"] = Reunion("g-otra", 1, "18:00", 0, "10:00");
        hub.Respuestas["meetingLocationEventGuid=g-arriba"] = Reunion("g-arriba", 1, "18:00", 0, "10:00");

        var anotados = new List<string>();
        TimeSpan pausa = HorariosReuniones.EntrePeticiones;
        HorariosReuniones.EntrePeticiones = TimeSpan.Zero;

        HorariosReuniones.Resultado Pasada()
        {
            using var c = new SqliteConnection(_cadena);
            c.Open();
            using var cliente = HorariosReuniones.CrearCliente(hub);
            return HorariosReuniones.ActualizarAsync(c, cliente, cambio => anotados.Add(cambio.ToString())).GetAwaiter().GetResult();
        }

        string Horarios() => Texto("SELECT group_concat(Nombre || ': ' || DiaEntreSemana || ' ' || HoraEntreSemana || ' / ' || DiaFinSemana || ' ' || HoraFinSemana, ' | ') FROM (SELECT * FROM Congregaciones WHERE Codigo LIKE 'HR%' ORDER BY Codigo)");
        string Guardado(string codigo) => Texto($"SELECT Valor FROM Configuracion WHERE Clave = 'JwHub_Reuniones_{codigo}'");

        try
        {
            var primera = Pasada();
            Ver("Horarios de JW Hub: cambia lo distinto (el de su número, no el de otra del mismo nombre o parecido) y lo anota; lo que no encuentra, como estaba",
                $"{Horarios()} || {string.Join(" / ", anotados)} || {primera.Resumen()}",
                "Allepuz: Miércoles 19:00 / Sábado 19:00 | Cedrillas: Martes 19:00 / Domingo 19:00 | Fortanete: Jueves 20:00 / Sábado 18:00"
                + " || Allepuz: miércoles 19:00 y sábado 19:00 (antes, miércoles 19:00 y domingo 12:15)"
                + " || Horarios de reuniones: 2 de 4 leídos, 1 cambiado; sin encontrar: Bezas, Fortanete.");

            // La noche siguiente ya no se busca por el nombre (y si JW Hub pide esperar, se espera).
            hub.Pedidas.Clear();
            hub.EsperasPendientes = 2;
            hub.Respuestas["meetingLocationEventGuid=g-allepuz"] = Reunion("g-allepuz", 4, "19:30", 0, "11:30");
            var segunda = Pasada();
            Ver("Horarios de JW Hub: la noche siguiente, con el identificador guardado",
                $"{hub.Pedidas.Count(p => p.Contains("congregationName=Allepuz"))} búsquedas | {Horarios().Split(" | ")[0]} | {segunda.Cambios.Count}",
                "0 búsquedas | Allepuz: Jueves 19:30 / Domingo 11:30 | 1");

            // Si el identificador guardado deja de valer (no trae la reunión, o JW Hub ya no lo conoce), se busca otra vez.
            Exec("UPDATE Configuracion SET Valor = 'g-caducado' WHERE Clave = 'JwHub_Reuniones_HR2'");
            hub.Respuestas["meetingLocationEventGuid=g-caducado"] = "{\"items\":[]}";
            var tercera = Pasada();
            Exec("UPDATE Configuracion SET Valor = 'g-borrado' WHERE Clave = 'JwHub_Reuniones_HR2'");
            var cuarta = Pasada();
            Ver("Horarios de JW Hub: un identificador que ya no vale se cambia por el del nombre",
                $"{Guardado("HR2")} | {tercera.Leidas} y {cuarta.Leidas} leídos | {tercera.Cambios.Count + cuarta.Cambios.Count} cambios",
                "g-cedrillas | 2 y 2 leídos | 0 cambios");

            // Si deja de contestar a mitad, lo leído queda y el resto, para otra vez.
            hub.Pedidas.Clear();
            hub.RespuestasAntesDeCortar = 2;
            var cortada = Pasada();
            hub.RespuestasAntesDeCortar = int.MaxValue;
            Ver("Horarios de JW Hub: si deja de contestar a mitad, lo dice", cortada.Resumen(),
                "Horarios de reuniones: 1 de 4 leídos, ninguno ha cambiado; sin encontrar: Bezas; JW Hub dejó de contestar.");

            // Si JW Hub falla, no se sigue preguntando; si sigue pidiendo esperar o no hay red, no se toca nada.
            hub.Pedidas.Clear();
            hub.Falla = HttpStatusCode.ServiceUnavailable;
            var falla = Pasada();
            hub.Falla = null;
            Ver("Horarios de JW Hub: si falla, no se sigue preguntando", $"{falla.Resumen()} | peticiones: {hub.Pedidas.Count}",
                "Horarios de reuniones: JW Hub no ha contestado. | peticiones: 1");

            hub.EsperasPendientes = 100;
            Exec("UPDATE Congregaciones SET HoraEntreSemana = '18:00' WHERE Codigo = 'HR2'");
            var esperando = Pasada();
            Ver("Horarios de JW Hub: si sigue pidiendo esperar, se deja para otra vez", $"{esperando.Resumen()} | {Horarios().Split(" | ")[1]}",
                "Horarios de reuniones: JW Hub no ha contestado. | Cedrillas: Martes 18:00 / Domingo 19:00");

            hub.EsperasPendientes = 0;
            hub.SinRed = true;
            var sinRed = Pasada();
            Ver("Horarios de JW Hub: sin red, no se toca nada", $"{sinRed.Resumen()} | {Horarios().Split(" | ")[1]}",
                "Horarios de reuniones: JW Hub no ha contestado. | Cedrillas: Martes 18:00 / Domingo 19:00");

            Ver("Horarios de JW Hub: cómo se dice un horario vacío", new HorariosReuniones.Horario("", "", "Domingo", "10:00") + " | " + new HorariosReuniones.Horario("", "", "", ""),
                "domingo 10:00 | sin horario");
        }
        finally
        {
            HorariosReuniones.EntrePeticiones = pausa;
            Exec("DELETE FROM Congregaciones; INSERT INTO Congregaciones SELECT * FROM CongregacionesAparte; DROP TABLE CongregacionesAparte; DELETE FROM Configuracion WHERE Clave LIKE 'JwHub_Reuniones_HR%';");
        }
    }
}
