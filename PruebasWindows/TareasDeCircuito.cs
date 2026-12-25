using System.IO;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

// Lo que eran alertas del S-302, la documentación, el recordatorio de la asamblea y el mensaje a Betel, como tareas de
// Circuito (datos inventados): se crean una vez, quedan hechas al marcar el envío, van con la visita y no se repiten.
internal static partial class Programa
{
    private static void TareasDeCircuito()
    {
        Ver("Tareas de Circuito: la esposa no las ve; las demás, como siempre",
            $"{TareasCircuito.LaVe("Circuito", "Esposa")} {TareasCircuito.LaVe("Circuito", "SC")} {TareasCircuito.LaVe("Personal", "Esposa")} {TareasCircuito.LaVe(null, "Esposa")}",
            "False True True True");
        Ver("Avisos: los plazos de las tareas de Circuito se guardan con las claves de cuando eran alertas",
            string.Join(",", new AjustesAvisos().Valores().Select(v => v.Clave).Where(c => c.StartsWith("Avisos_Alerta_", StringComparison.Ordinal))),
            "Avisos_Alerta_JWHub,Avisos_Alerta_S302,Avisos_Alerta_Documentacion,Avisos_Alerta_Recordatorio,Avisos_Alerta_RepBetel");

        string ruta = Path.Combine(Path.GetTempPath(), "sccosmos_circuito_" + Guid.NewGuid().ToString("N") + ".db");

        try
        {
            EsquemaBase.CrearSiHaceFalta(ruta);

            using var conexion = new SqliteConnection($"Data Source={ruta};Pooling=False");
            conexion.Open();

            void Sql(string sql)
            {
                using var comando = conexion.CreateCommand();
                comando.CommandText = sql;
                comando.ExecuteNonQuery();
            }

            string Escalar(string sql)
            {
                using var comando = conexion.CreateCommand();
                comando.CommandText = sql;
                return Convert.ToString(comando.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            }

            string Circuito()
            {
                using var comando = conexion.CreateCommand();
                comando.CommandText = "SELECT Titulo, FechaInicio, Hora, AvisoMinutos, CreadaPor, Completada FROM Tareas WHERE Categoria = 'Circuito' ORDER BY Titulo, Id;";
                using var lector = comando.ExecuteReader();
                var filas = new List<string>();

                while (lector.Read())
                {
                    string hora = lector.IsDBNull(2) ? "" : lector.GetString(2);
                    filas.Add($"{lector.GetString(0)} · {lector.GetString(1)}{(hora.Length > 0 ? " " + hora : "")} · aviso {lector.GetInt64(3)} · "
                        + $"{lector.GetString(4)} · {(lector.GetInt64(5) == 1 ? "hecha" : "pendiente")}");
                }

                return string.Join(" | ", filas);
            }

            Sql("INSERT INTO Congregaciones (Codigo, Nombre) VALUES ('VAL01', 'Valacloche'), ('JAB02', 'Jabaloyas');");
            Sql(@"INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, S302Enviado, DocEnviada) VALUES
                    ('2027-02-02', 'Visita', 'Valacloche', 1, 0),
                    ('2027-03-02', 'Visita', 'Jabaloyas', 0, 0),
                    ('2027-02-16', 'Visita', '', 0, 0),
                    ('2026-11-10', 'Visita', 'Valacloche', 0, 0);");
            Sql("INSERT INTO Semanas (FechaMartes, Actividad, SeccionAsamblea, TipoAsamblea, RecordatorioEnviado, RepBetelMensajeEnviado) VALUES ('2027-01-26', 'Asamblea de circuito', 'B', 'AC-BR', 0, 0);");
            // El mensaje a Betel, desactivado en Avisos; y una tarea de la pestaña de antes.
            Sql("INSERT INTO Configuracion (Clave, Valor) VALUES ('Avisos_Alerta_RepBetel', '0|30');");
            Sql("INSERT INTO Tareas (Titulo, FechaInicio, Categoria, CreadaPor, Completada) VALUES ('Llevar el informe a Valacloche', '2026-10-01', 'Calendario', 'SC', 1);");

            // Lunes 4 de enero: dentro del plazo, la documentación de febrero (42 días), el S-302 de marzo (90) y el
            // recordatorio de la asamblea (60); el mensaje a Betel, no (desactivado); ni la visita sin congregación ni la pasada.
            DateTime lunes = new DateTime(2027, 1, 4, 10, 0, 0);
            bool primera = TareasCircuito.Actualizar(conexion, lunes);
            string creadas = Circuito();
            bool segunda = TareasCircuito.Actualizar(conexion, lunes.AddMinutes(1));

            Ver("Tareas de Circuito: las que tocan, con su aviso a las 9:00, una sola vez (y la de «Calendario», a Circuito)",
                $"{primera} {segunda} {Circuito() == creadas} | {creadas}",
                "True False True | Enviar el S-302 a Jabaloyas · 2027-01-04 09:00 · aviso 0 · SC · pendiente | "
                + "Enviar el recordatorio de la asamblea a la sección B · 2027-01-04 09:00 · aviso 0 · SC · pendiente | "
                + "Enviar la documentación a Valacloche · 2027-01-04 09:00 · aviso 0 · SC · pendiente | "
                + "Llevar el informe a Valacloche · 2026-10-01 · aviso -1 · SC · hecha");
            Ver("Tareas de Circuito: para qué visita o asamblea es cada una",
                Escalar("SELECT group_concat(Descripcion, ' | ') FROM (SELECT Descripcion FROM Tareas WHERE Categoria = 'Circuito' AND Descripcion <> '' ORDER BY Titulo);"),
                "Visita del 2 al 7 de marzo de 2027. | Asamblea en la semana del 26 al 31 de enero de 2027. | Visita del 2 al 7 de febrero de 2027.");

            // Creada a la vez en otro aparato: se queda la de Id menor; si una está hecha, esa.
            string idRecordatorio = Escalar("SELECT Id FROM Tareas WHERE Titulo LIKE 'Enviar el recordatorio%';");
            Sql("INSERT INTO Tareas (Id, Titulo, FechaInicio, Hora, AvisoMinutos, Categoria, CreadaPor, Completada) VALUES (900001, 'Enviar el recordatorio de la asamblea a la sección B', '2027-01-04', '09:00', 0, 'Circuito', 'SC', 0);");
            Sql("INSERT INTO Configuracion (Clave, Valor) VALUES ('TareaCircuito|Recordatorio|B|2027-01|900001', '');");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(2));
            string unaPendiente = Escalar("SELECT group_concat(Id || ':' || Completada) FROM Tareas WHERE Titulo LIKE 'Enviar el recordatorio%';");
            Sql("INSERT INTO Tareas (Id, Titulo, FechaInicio, Hora, AvisoMinutos, Categoria, CreadaPor, Completada) VALUES (900002, 'Enviar el recordatorio de la asamblea a la sección B', '2027-01-04', '09:00', 0, 'Circuito', 'SC', 1);");
            Sql("INSERT INTO Configuracion (Clave, Valor) VALUES ('TareaCircuito|Recordatorio|B|2027-01|900002', '');");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(3));
            Ver("Tareas de Circuito: creada a la vez en dos aparatos, se queda una (la de Id menor o, si una está hecha, esa)",
                $"{unaPendiente == idRecordatorio + ":0"} {Escalar("SELECT group_concat(Id || ':' || Completada) FROM Tareas WHERE Titulo LIKE 'Enviar el recordatorio%';")}",
                "True 900002:1");

            // Marcado el envío en el Calendario, queda hecha; si la reabres, se queda abierta.
            Sql("UPDATE Semanas SET DocEnviada = 1 WHERE Congregacion = 'Valacloche' AND FechaMartes = '2027-02-02';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(4));
            string hecha = Escalar("SELECT Completada FROM Tareas WHERE Titulo LIKE 'Enviar la documentación%';");
            Sql("UPDATE Tareas SET Completada = 0 WHERE Titulo LIKE 'Enviar la documentación%';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(5));
            Ver("Tareas de Circuito: al marcar el envío queda hecha (y reabierta a mano, se queda abierta)",
                $"{hecha} {Escalar("SELECT Completada FROM Tareas WHERE Titulo LIKE 'Enviar la documentación%';")}",
                "1 0");

            // Si la visita cambia de semana dentro del mes, la tarea va con ella; si la has cambiado tú, no se toca.
            Sql("UPDATE Semanas SET FechaMartes = '2027-03-16' WHERE Congregacion = 'Jabaloyas';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(6));
            string movida = Escalar("SELECT Titulo || ' · ' || Descripcion || ' · ' || FechaInicio FROM Tareas WHERE Titulo LIKE '%S-302 a Jabaloyas';");
            Sql("UPDATE Tareas SET Titulo = 'Mandar el S-302 a Jabaloyas' WHERE Titulo = 'Enviar el S-302 a Jabaloyas';");
            Sql("UPDATE Semanas SET FechaMartes = '2027-03-23' WHERE Congregacion = 'Jabaloyas';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(7));
            Ver("Tareas de Circuito: va con la visita si cambia de semana (cambiada a mano, no se toca)",
                movida + " | " + Escalar("SELECT Titulo || ' · ' || Descripcion || ' · ' || FechaInicio FROM Tareas WHERE Titulo LIKE '%S-302 a Jabaloyas';"),
                "Enviar el S-302 a Jabaloyas · Visita del 16 al 21 de marzo de 2027. · 2027-01-04 | "
                + "Mandar el S-302 a Jabaloyas · Visita del 16 al 21 de marzo de 2027. · 2027-01-04");

            // Quitada la visita, su tarea sin hacer se quita; la hecha (la del recordatorio) se queda.
            Sql("DELETE FROM Semanas WHERE Congregacion = 'Jabaloyas' OR Actividad = 'Asamblea de circuito';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(8));
            Ver("Tareas de Circuito: quitada la visita, se quita su tarea sin hacer; la hecha se queda",
                $"{Escalar("SELECT COUNT(*) FROM Tareas WHERE Titulo LIKE '%S-302 a Jabaloyas';")} {Escalar("SELECT group_concat(Id || ':' || Completada) FROM Tareas WHERE Titulo LIKE 'Enviar el recordatorio%';")}",
                "0 900002:1");

            // Borrada a mano, no vuelve.
            Sql("INSERT INTO Semanas (FechaMartes, Actividad, Congregacion, S302Enviado, DocEnviada) VALUES ('2027-01-19', 'Visita', 'Valacloche', 1, 0);");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(9));
            string antes = Escalar("SELECT COUNT(*) FROM Tareas WHERE Descripcion = 'Visita del 19 al 24 de enero de 2027.';");
            Sql("DELETE FROM Tareas WHERE Descripcion = 'Visita del 19 al 24 de enero de 2027.';");
            TareasCircuito.Actualizar(conexion, lunes.AddMinutes(10));
            Ver("Tareas de Circuito: borrada a mano, no vuelve",
                $"{antes} {Escalar("SELECT COUNT(*) FROM Tareas WHERE Descripcion = 'Visita del 19 al 24 de enero de 2027.';")}",
                "1 0");
        }
        finally
        {
            try { File.Delete(ruta); } catch (IOException) { }
        }
    }
}
