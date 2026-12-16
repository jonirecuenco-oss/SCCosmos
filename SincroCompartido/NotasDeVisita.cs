#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LAS NOTAS PERSONALES DE CADA VISITA
//
// Un cuestionario por visita (NotasVisita, por el Id de su semana), el mismo
// en Windows y en Android. Hasta que se escribe algo no se guarda nada: abrir
// una visita solo para verla no crea sus preguntas en blanco.
// =============================================================

/// <summary>Una pregunta con lo anotado. Sin Id, la visita aún no tiene notas guardadas.</summary>
public sealed record NotaDeVisita(long Id, string Cabecera, string Pregunta, string Respuesta, bool EsAlerta);


public static class NotasDeVisita
{
    /// <summary>Las de esa visita, en su orden; si aún no tiene ninguna, las preguntas en blanco (sin guardarlas).</summary>
    public static List<NotaDeVisita> Leer(SqliteConnection conexion, long semanaId) => Leer(conexion, null, semanaId);

    private static List<NotaDeVisita> Leer(SqliteConnection conexion, SqliteTransaction? transaccion, long semanaId)
    {
        var notas = new List<NotaDeVisita>();

        if (semanaId <= 0)
        {
            return notas;
        }

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = "SELECT Id, COALESCE(Cabecera, ''), COALESCE(Pregunta, ''), COALESCE(Respuesta, ''), COALESCE(EsAlerta, 0) FROM NotasVisita WHERE SemanaId = $semana ORDER BY Id;";
        cmd.Parameters.AddWithValue("$semana", semanaId);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            notas.Add(new NotaDeVisita(lector.GetInt64(0), lector.GetString(1), lector.GetString(2), lector.GetString(3), lector.GetInt64(4) == 1));
        }

        return notas.Count > 0 ? notas : EnBlanco().ToList();
    }

    /// <summary>
    /// Guarda una nota, solo si cambia. La primera de una visita crea todas sus preguntas. Devuelve su Id, o
    /// null si no había nada que guardar.
    /// </summary>
    public static long? Guardar(SqliteConnection conexion, long semanaId, NotaDeVisita nota)
    {
        // Leer y guardar, en una transacción: dos notas a la vez (en el móvil se guardan solas) no crean dos veces las preguntas.
        using SqliteTransaction transaccion = conexion.BeginTransaction();
        List<NotaDeVisita> guardadas = Leer(conexion, transaccion, semanaId);
        NotaDeVisita? anterior = guardadas.FirstOrDefault(n => nota.Id > 0 ? n.Id == nota.Id : n.Cabecera == nota.Cabecera && n.Pregunta == nota.Pregunta);

        if (anterior is null || (anterior.Respuesta == nota.Respuesta && anterior.EsAlerta == nota.EsAlerta))
        {
            return null;
        }

        long id = anterior.Id;

        if (id == 0)
        {
            foreach (NotaDeVisita n in guardadas)
            {
                long nueva = Ejecutar(conexion, transaccion,
                    "INSERT INTO NotasVisita (SemanaId, Cabecera, Pregunta, Respuesta, EsAlerta) VALUES ($semana, $cabecera, $pregunta, '', 0); SELECT last_insert_rowid();",
                    ("$semana", semanaId), ("$cabecera", n.Cabecera), ("$pregunta", n.Pregunta));

                id = ReferenceEquals(n, anterior) ? nueva : id;
            }
        }

        Ejecutar(conexion, transaccion, "UPDATE NotasVisita SET Respuesta = $respuesta, EsAlerta = $alerta WHERE Id = $id;",
            ("$respuesta", nota.Respuesta), ("$alerta", nota.EsAlerta ? 1 : 0), ("$id", id));

        transaccion.Commit();
        return id;
    }

    private static long Ejecutar(SqliteConnection conexion, SqliteTransaction transaccion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = sql;

        foreach ((string nombre, object valor) in parametros)
        {
            cmd.Parameters.AddWithValue(nombre, valor);
        }

        return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L, CultureInfo.InvariantCulture);
    }

    private static IEnumerable<NotaDeVisita> EnBlanco() =>
        Preguntas.SelectMany(apartado => apartado.Preguntas.Select(pregunta => new NotaDeVisita(0, apartado.Cabecera, pregunta, "", false)));

    private static readonly (string Cabecera, string[] Preguntas)[] Preguntas =
    {
        ("REGISTROS", new[]
        {
            "¿Están ordenados y al día?",
            "¿Se están aplicando las medidas de retención de documentos? (sfl-a)",
            "¿Se indica en las tarjetas de publicadores inactivos (bautizados) la fecha en la que empezaron a serlo?",
            "¿Tienen los nombres de publicadores la structure correcta?",
            "¿Están todos los datos de contacto de los publicadores (incluidos inactivos)?"
        }),
        ("REUNIÓN CON CCA", new[]
        {
            "Apunta aquí los deberes para el CCA",
            "¿Quién hace la oración final?"
        }),
        ("REUNIÓN DE ANCIANOS", new[]
        {
            "Información sobre cada una de las recomendaciones. ¿Son unánimes?",
            "Si hay recomendaciones de baja, ¿qué requisitos bíblicos no cumple el hermano?",
            "Comentarios sobre los puntos a tratar",
            "¿Hay algún otro problema grave que requiera atención?"
        }),
        ("PASTOREO", new[]
        {
            "Comentarios sobre las visitas de pastoreo y llamadas programadas para la semana",
            "¿Cómo se está llevando a cabo el pastoreo en general?",
            "¿A qué publicadores podríamos llamar durante la semana?",
            "Si existe un grupo, ¿están recibiendo pastoreo sus miembros? ¿Muestran los A vivo interés en el progreso del grupo?",
            "¿Se ha hecho la visita anual a aquellos que cumplen un año bautizados?"
        }),
        ("PRECURSOR", new[]
        {
            "¿Hay algún PR que esté pasando por dificultades o necesite ayuda (horario, eficacia, desánimo, invisible, etc.)?",
            "¿Hay algún PR que resulta obvio que no puede continuar? Comenta el asunto con el CSC",
            "¿Hay algún PR de salud delicada o que podría encajar en tal perfil?",
            "¿Hay algún precursor especial o misionero? ¿Necesita ayuda/consejo? ¿Está apuntado para predicar?",
            "¿Hay graduados de la EER? ¿Cómo están? ¿Cómo se les usa? ¿Se les podría usar más plenamente?",
            "¿Hay alguien a quien podría animarse a servir como PR o PAux?"
        }),
        ("PUBLICADORES", new[]
        {
            "¿Hay publicadores que se hayan mudado a la congregación? Pregunta por ellos",
            "¿Hay publicadores en prisión que no estén recibiendo ayuda espiritual? ¿Se ha informado a la cong de contacto?",
            "¿Hay algún hermano con dificultades para obtener las cosas básicas? ¿Sirvió en el pasado como SETC?",
            "¿Cómo se puede ayudar a los publicadores irregulares?",
            "Los publicadores inactivos, ¿permiten que se les contacte? ¿Hay posibilidad de ayudarles?",
            "¿Hay algún sacado/desasociado reciente? ¿O algún comité/investigación en curso? ¿Por qué motivo bíblico?",
            "¿Hay hermanos que no sean ejemplares? ¿Hay hermanos con restricciones? ¿Se les van alzando paulatinamente?",
            "¿Hay algún noviazgo en vigor o matrimonio reciente? Si hay algún caso de libertad bíblica, informar a la sucursal",
            "¿Hay algún extranjero indocumentado? ¿Ha dado pasos en firme para obtener la residencia legal?",
            "¿Hay algún hermano/a que solo puede salir el fin de semana y que se beneficiaría especialmente de salir juntos?"
        }),
        ("CAPACITACIÓN", new[]
        {
            "¿Se trata este punto en las reuniones trimestrales?",
            "¿Están los jóvenes bien integrados y progresando? ¿Cómo se les usa? ¿Alguno que preocupe?",
            "Pregunta por algunos varones, quizás con posibilidad de asumir más responsabilidades",
            "Los varones, ¿presentan asignaciones aparte de lecturas y discursos? ¿Presentan discursos los pub no bautizados?",
            "¿Qué trabajos hacen los SM? (Dptos, partes en VyMC, pastoreo, discursos públicos, etc.)",
            "¿Se ha capacitado al siervo de publicaciones para cumplir con su asignación?",
            "¿Quién se encarga del mantenimiento? ¿Se capacita a padres e hijos en labores de mantenimiento y limpieza?"
        }),
        ("REUNIONES", new[]
        {
            "¿Qué tal la asistencia presencial a las reuniones?",
            "¿Cómo se muestra hospitalidad a los oradores? ¿Se les ofrece dinero y comidas?",
            "Si existe un grupo, ¿hay hermanos con posibilidad de apoyarlo? ¿Se organizan salidas con este? ¿Y durante la semana?",
            "Si existe un grupo, ¿celebra las reuniones en el mismo horario o diferente de la congregación anfitriona?"
        }),
        ("MINISTERIO", new[]
        {
            "¿Qué tal la asistencia presencial al ministerio?",
            "¿Quién es el SS? ¿Cómo hace las visitas a los grupos?",
            "¿Cómo se lleva a cabo la predicación como grupo?",
            "¿Apoyan la predicación semanalmente los varones nombrados? ¿Y sus familias?",
            "¿En qué aspectos del ministerio están obteniendo los publicadores buenos resultados?",
            "¿Cómo se organizan las reuniones para la predicación? ¿Se habilitará zoom durante la visita? ¿Quién lo organiza?",
            "¿Hay un calendario para la PPOC? ¿Cómo funciona?",
            "¿Habrá suficiente territorio para cada día de la visita?",
            "¿Se motiva a los publicadores a servir como precursores auxiliares en meses clave?",
            "¿Hay PR con asignaciones teocráticas adicionales? (Betel, RTO, LDC, CEH, etc.)",
            "¿Se ha abarcado todo el territorio en el último año de servicio?",
            "¿Hay territorios más de 2 años sin trabajar?",
            "¿Hay suficientes territorios en manos de los hermanos?",
            "¿Se aprovechan bien las campañas?",
            "¿Están equilibrados los grupos de predicación?",
            "¿Hay existencias de las publicaciones que mejor encajan en el territorio?",
            "Pregunta a un miembro del CSC sobre las tendencias que haya detectado, aspectos que merezcan elogio o consejo"
        }),
        ("OBSERVACIONES DE LA PREDICACIÓN", new[]
        {
            "¿Han recibido los hermanos capacitación para la predicación pública basada en el S-148?",
            "El programa de PPOC, ¿es eficaz? ¿Podría hacerse algún ajuste (horario, lugar, etc.)? ¿Está el equipo en buen estado?",
            "¿Existen residencias de ancianos o universidades en las que se pueda dar testimonio?",
            "Si hay personas que han pedido que no se les visite, ¿está la anotación en la tarjeta? ¿Se les contacta cada 2-3 años?",
            "¿Están progresando los CB?",
            "Los CB, ¿son mayoritariamente familiares de hermanos, o más bien del territorio?",
            "¿Hay personas que dependan de otro idioma diferente de la congregación?",
            "¿Saben los publicadores usar bien el kit de enseñanza?",
            "En general, cumplen los PR con el requisito de horas?",
            "¿Se ha formado algún campamento de refugiados en la zona? En tal caso habrá que avisar a SRV"
        }),
        ("CONTABILIDAD", new[]
        {
            "¿Se están indicando correctamente los fondos enviados a la sucursal?",
            "Las auditorías, ¿se llevan a cabo regularmente?",
            "Los fondos de la congregación, ¿superan el máximo establecido?",
            "¿Se está enviando la cantidad acordada a la cuenta de mantenimiento?",
            "¿Se han detectado irregularidades en las auditorías?",
            "¿Se ha conciliado correctamente el último estado de cuentas siguiendo las Instrucciones de contabilidad (S-27)?",
            "¿Pone el CCA sus iniciales en las facturas?",
            "¿Se hacen los ingresos semanalmente o hay una resolución aprobada para hacerlos con menos regularidad?",
            "¿Se han detectado otros puntos a mejorar?"
        }),
        ("SALÓN DEL REINO Y SEGURIDAD", new[]
        {
            "¿Se ciñe la organización de las reuniones a las pautas de audio y video?",
            "¿Hay un programa de limpieza establecido y colgado en el tablero de anuncios?",
            "¿Está el cartel de aviso transmisión colgado?",
            "¿Se hace uso de los programas grabados en JW Stream? ¿Con qué frecuencia se presentan discursos por zoom?",
            "¿Cómo es la asistencia en reference al número de publicadores?",
            "¿Ha habido algún incidente, quasi accidente, incendio, robo o allanamiento? ¿Se ha enviado el TO-5?",
            "¿Se presentan las necesidades relacionadas con la seguridad cada año?",
            "¿Cómo funciona el plan de emergencia para proteger a los publicadores con necesidades especiales y los registros?",
            "¿Entienden los A cómo proceder en caso de desastre? ¿Convendría recordárselo?"
        }),
        ("CUERPO DE ANCIANOS", new[]
        {
            "¿Están equilibradas las responsabilidades? ¿Cumplen bien los ancianos con ellas?",
            "¿Cómo es la relación entre los varones nombrados?",
            "¿Han animado a todos los publicadores a rellenar su DPA? ¿Conocen el procedimiento para contactar con el CEH?",
            "¿Qué tal la calidad de la enseñanza? Puedes valorar a quienes han tenido participación. Si algún anciano califica para tener una asignación en la AC, también se puede indicar",
            "¿Saben los ancianos redactar cartas claras y concisas? ¿Convendría capacitarles en este aspecto?",
            "¿Conviene recordarles la importancia de ser juzgar con justicia, discernimiento y sabiduría?",
            "¿Ponen normas innecesarias?",
            "En las RA, ¿toman nota solo de las decisiones? ¿O hacen informes demasiado detallados? (sfl 1:8)",
            "¿Dedican tiempo a predicar con los PR en diversas facetas? Comenta en la RA la actividad y circunstancias de los PR",
            "¿Están al tanto de las pautas sobre información pública? (sfl cap. 30)",
            "¿Tienen los ancianos la costumbre de elogiar de forma específica y sincera?"
        }),
        ("OTRAS ANOTACIONES", new[]
        {
            "Hasta donde se sabe, ¿tienen los hermanos buenas rutinas de estudio?",
            "¿Comentan los hermanos ejemplarmente en las reuniones?",
            "¿Celebran las familias la NAF regularmente? ¿Invitan a otros hermanos?",
            "¿Hay algún hermano/a con habilidades en un oficio que todavía no haya rellenado el A-2?",
            "¿Podría animarse a alguien a rellenar la solicitud A-19?",
            "¿Hermanos con potencial para servir como SM, A, PR, CEH, Betel, LDC, etc?",
            "¿Es la congregación hospitalaria? ¿Hacen actividades sanas juntos? ¿Llevan los varones nombrados la delantera?",
            "¿Necesita ayuda la congregación de algún tipo? ¿Convendría enviar un S-310?",
            "¿Hay que enviar algún S-326? Si merece consideración especial, indícalo en una carta a SRV - Ministros en el Campo",
            "¿Hay alguna solicitud G-8 para atender? ¿Hay alguien excepcional a quien se pueda invitar a rellenarla?",
            "¿Sigue reuniendo la entidad las condiciones expuestas en sfl apéndice B?",
            "¿Convendría dividir, disolver, proponer un grupo/pregrupo o hacer algún otro cambio ahora o a corto plazo?",
            "Anotaciones para próximas visitas:"
        })
    };
}
