using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using SCCosmos;
using SCCosmos.Sincro;

// Una semana con varias actividades (ActividadesSemana): dos visitas a la vez, dos asambleas. Datos inventados.
internal static partial class Programa
{
    private static void SemanaConVariasActividades()
    {
        // Las semanas de las demás pruebas, aparte.
        Exec("CREATE TABLE SemanasAparte AS SELECT * FROM Semanas; DELETE FROM Semanas;");
        IWebProxy red = HttpClient.DefaultProxy;

        try
        {
            static void Semana(DateTime martes, string actividad, string congregacion = "", string tipo = "", string seccion = "", string fecha = "") =>
                Exec($"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, Tipo, SeccionAsamblea, FechaAsamblea) VALUES ('{martes:yyyy-MM-dd} 00:00:00', '{actividad}', '{congregacion}', '{tipo}', '{seccion}', '{fecha}')");

            Exec("INSERT INTO Congregaciones (Codigo, Nombre, Municipio, Provincia) VALUES ('SV1', 'Aliaga', 'Aliaga', 'Teruel'), ('SV2', 'Cedrillas', 'Cedrillas', 'Teruel')");

            // La del sustituto se creó antes: va detrás. Y en la siguiente, una fila vacía (la de unas anotaciones).
            Semana(Martes(0), "Visita", "Cedrillas", "Visita de SCS");
            Semana(Martes(0), "Visita", "Aliaga", "Visita SC");
            Semana(Martes(2), "");
            Semana(Martes(2), "Visita", "Mora", "Visita de SCS");
            Semana(Martes(2), "Visita", "Cantavieja", "Visita SC");
            Semana(Martes(4), "Asamblea de circuito", seccion: "A", fecha: "Sábado 3 de abril");
            Semana(Martes(4), "Asamblea de circuito", seccion: "B", fecha: "Domingo 4 de abril");
            Semana(Martes(5), "Visita", "Alcalá", "Visita (con SCS)");

            static string Proximas(int semana) => ActividadesSemana.TextoProximas(DatabaseHelper.ObtenerProximasActividades(Martes(semana))).Replace("\n", " ");
            static string Esta(int semana) => ActividadesSemana.TextoDeEstaSemana(DatabaseHelper.ObtenerActividadesDeLaSemana(Martes(semana))).Replace("\n", " ");

            Ver("Varias actividades: la semana es de la del superintendente, aunque la de su sustituto se creara antes (y una fila vacía, la última)",
                string.Join(" | ", new[] { 0, 2 }.Select(s => DatabaseHelper.ObtenerSemana(Martes(s).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Congregacion)) + $" | {DatabaseHelper.ObtenerCongregacionEnVisitaActual()}",
                "Aliaga | Cantavieja | Aliaga");
            Ver("Varias actividades: «Próximas», todas las de la siguiente semana con algo; si es una, como siempre",
                $"{Proximas(0)} / {Proximas(2)} / {Proximas(4)} / [{Proximas(5)}]",
                "Próximas: • Visita · Cantavieja • Visita · Mora (SCS) / Próximas: • Asamblea de circuito · Sección A · sábado 3 de abril • Asamblea de circuito · Sección B · domingo 4 de abril / Próxima: Visita · Alcalá (con SCS) / []");
            Ver("Varias actividades: las de la propia semana, en su tarjeta (con una visita, las demás; con dos asambleas, las dos; con una sola, nada)",
                $"{Esta(0)} / {Esta(4)} / [{Esta(5)}]",
                "También: Visita · Cedrillas (SCS) / Esta semana: • Asamblea de circuito · Sección A · sábado 3 de abril • Asamblea de circuito · Sección B · domingo 4 de abril / []");

            object? lugar = typeof(TiempoPc).GetMethod("Visita", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object[] { Martes(0) });
            Ver("Varias actividades: el tiempo, el de la visita del superintendente", (((LugarTiempo Lugar, string Codigo)?)lugar)?.Codigo, "SV1");

            // La página de Inicio (sin red).
            HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9");
            var pagina = new InicioPage();
            string Linea(string nombre) => pagina.FindName(nombre) is TextBlock t && t.Visibility == Visibility.Visible ? t.Text.Replace("\n", " ") : "-";

            Ver("Inicio: la visita de esta semana, la otra que hay a la vez y las dos de la próxima",
                $"{((SemanaCalendario)pagina.DataContext).Congregacion} | {Linea("TxtOtrasSemana")} | {Linea("TxtProximaActividad")}",
                "Aliaga | También: Visita · Cedrillas (SCS) | Próximas: • Visita · Cantavieja • Visita · Mora (SCS)");

            Exec("DELETE FROM Semanas WHERE Tipo = 'Visita de SCS'");
            pagina.DatosActualizados();
            Ver("Inicio: con una sola actividad en cada semana, como siempre", $"{Linea("TxtOtrasSemana")} | {Linea("TxtProximaActividad")}", "- | Próxima: Visita · Cantavieja");

            Exec("DELETE FROM Semanas");
            pagina.DatosActualizados();
            Ver("Inicio: sin nada programado", $"{Linea("TxtOtrasSemana")} | {Linea("TxtProximaActividad")}", "- | -");
        }
        finally
        {
            HttpClient.DefaultProxy = red;
            Exec("DELETE FROM Semanas; INSERT INTO Semanas SELECT * FROM SemanasAparte; DROP TABLE SemanasAparte; DELETE FROM Congregaciones WHERE Codigo IN ('SV1', 'SV2');");
        }
    }
}