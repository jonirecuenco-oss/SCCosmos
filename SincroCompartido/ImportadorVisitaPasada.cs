#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// EL S-21 DE UNA VISITA QUE YA PASÓ
//
// Importar un S-21 pone al día las fichas: es lo que hace falta con la última
// visita. Con el de una anterior, no: llevaría a las fichas el grupo, el
// servicio o el nombramiento de hace meses, y volvería a dar de alta a quien ya
// no está.
//
// Por eso, si ya se ha importado una visita posterior, de las fichas solo se
// rellena lo que no cambia con el tiempo y está en blanco (el sexo, la fecha de
// nacimiento…). De cada persona se guarda cómo era entonces (la instantánea de
// esa visita, con el grupo, el servicio y el nombramiento de su tarjeta) y se
// añaden los meses de actividad que falten, sin cambiar los que ya tienen algo.
// La visita queda cerrada (InstantaneasVisita.Cerrar): enseña a quienes traían
// tarjeta, ni más ni menos.
//
// Quien no tiene ficha recibe una ya de baja, desde el mes siguiente a la última
// visita en la que sale: hace falta para guardar su actividad, y no aparece entre
// las personas de ahora.
// =============================================================

public static class ImportadorVisitaPasada
{
    /// <summary>Lo que se ha guardado: las personas de la visita, las fichas que ha habido que crear y los meses de actividad añadidos.</summary>
    public sealed record Resultado(int Personas, int FichasNuevas, int Meses);

    public sealed record Ficha(long Id, string Nombre, string NombreJWHub, string Nacimiento, string Bautismo, string Sexo);

    /// <summary>Una persona del S-21: sus tarjetas (una por año de servicio, la más reciente la primera) y su ficha.</summary>
    public sealed class PersonaS21
    {
        public string Nombre { get; set; } = "";
        public string Nacimiento { get; set; } = "";
        public string Bautismo { get; set; } = "";
        public string Sexo { get; set; } = "";
        public int Grupo { get; set; }
        public List<TarjetaS21> Tarjetas { get; set; } = new();
        public Ficha? Ficha { get; set; }

        /// <summary>Por qué se sabe que esa ficha es la suya.</summary>
        public string Regla { get; set; } = "";

        internal HashSet<string> Palabras { get; set; } = new();
    }

    private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

    private static readonly CultureInfo Espanol = CultureInfo.GetCultureInfo("es-ES");

    // Los meses del año de servicio, de septiembre a agosto.
    private static readonly string[] Meses =
    {
        "septiembre", "octubre", "noviembre", "diciembre", "enero", "febrero",
        "marzo", "abril", "mayo", "junio", "julio", "agosto"
    };


    /// <summary>Si de esa congregación ya se han importado las personas de una visita posterior a ese mes («yyyy-MM»).</summary>
    public static bool HayPosterior(SqliteConnection conexion, string congregacion, string mes)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM Personas WHERE CongregacionCodigo = $codigo AND MesHistorico > $mes LIMIT 1;";
        cmd.Parameters.AddWithValue("$codigo", congregacion);
        cmd.Parameters.AddWithValue("$mes", mes);
        return cmd.ExecuteScalar() is not null;
    }


    /// <summary>Lo que se pregunta antes de importarla.</summary>
    public static string Pregunta(string congregacion, string mes) =>
        $"Ya se ha importado una visita posterior de {congregacion}.\n\n"
        + $"Este S-21 se guardará solo como el de la visita de {NombreDelMes(mes)}: quiénes había entonces, con su grupo, su servicio y su nombramiento, y los meses de actividad que falten.\n\n"
        + "Las fichas de ahora no cambian; solo se rellena lo que tengan en blanco (el sexo, la fecha de nacimiento, la de bautismo).\n\n¿Continuar?";

    /// <summary>Lo que se dice al terminar.</summary>
    public static string Resumen(Resultado resultado, string mes)
    {
        string personas = resultado.Personas == 1 ? "1 persona" : $"{resultado.Personas} personas";
        string meses = resultado.Meses switch { 0 => "La actividad ya estaba toda.", 1 => "Se ha añadido 1 mes de actividad que faltaba.", _ => $"Se han añadido {resultado.Meses} meses de actividad que faltaban." };
        string fichas = resultado.FichasNuevas switch { 0 => "", 1 => " 1 persona que ya no está tiene ahora una ficha, de baja.", _ => $" {resultado.FichasNuevas} personas que ya no están tienen ahora una ficha, de baja." };

        return $"Guardada la visita de {NombreDelMes(mes)}: {personas}. {meses}{fichas}";
    }

    private static string NombreDelMes(string mes) => DateTime.ParseExact(mes + "-01", "yyyy-MM-dd", Invariante).ToString("MMMM 'de' yyyy", Espanol);


    // =========================================================
    // LAS PERSONAS DE LAS TARJETAS
    // =========================================================

    /// <summary>
    /// Las tarjetas, juntas por persona: con las mismas palabras en el nombre y fechas que encajan, o con la
    /// misma fecha de nacimiento y casi el mismo nombre (unos gemelos son dos). Si hay dos del mismo año, la
    /// que trae más.
    /// </summary>
    public static List<PersonaS21> Personas(IEnumerable<TarjetaS21> tarjetas)
    {
        var personas = new List<PersonaS21>();

        foreach (TarjetaS21 t in tarjetas.OrderByDescending(t => t.Grupo > 0).ThenByDescending(AnioServicio))
        {
            HashSet<string> palabras = Palabras(t.Nombre);

            if (palabras.Count == 0)
            {
                continue;
            }

            string nacimiento = FechaNormal(t.FechaNacimiento);
            string bautismo = FechaNormal(t.FechaBautismo);

            PersonaS21? persona =
                personas.FirstOrDefault(p =>
                    p.Palabras.SetEquals(palabras)
                    && (SexoEncaja(p.Sexo, t.Sexo) || MismaFecha(p.Nacimiento, nacimiento))
                    && (NombresPersona.FechasCompatibles(p.Nacimiento, nacimiento) || MismaFecha(p.Bautismo, bautismo)))
                ?? personas.FirstOrDefault(p =>
                    SexoEncaja(p.Sexo, t.Sexo)
                    && MismaFecha(p.Nacimiento, nacimiento)
                    && EnComun(p.Palabras, palabras) >= Math.Min(2, Math.Min(p.Palabras.Count, palabras.Count))
                    && !NombresDistintos(p.Palabras, palabras));

            if (persona is null)
            {
                persona = new PersonaS21 { Nombre = Regex.Replace(t.Nombre ?? "", @"\s+", " ").Trim(), Palabras = palabras };
                personas.Add(persona);
            }

            if (persona.Nacimiento.Length == 0) persona.Nacimiento = nacimiento;
            if (persona.Bautismo.Length == 0) persona.Bautismo = bautismo;
            if (persona.Sexo.Length == 0) persona.Sexo = (t.Sexo ?? "").Trim();
            if (persona.Grupo == 0) persona.Grupo = t.Grupo;

            int repetida = persona.Tarjetas.FindIndex(x => AnioServicio(x) == AnioServicio(t));

            if (repetida < 0)
            {
                persona.Tarjetas.Add(t);
            }
            else if (t.Informe.Count(ConAlgo) > persona.Tarjetas[repetida].Informe.Count(ConAlgo))
            {
                persona.Tarjetas[repetida] = t;
            }
        }

        foreach (PersonaS21 persona in personas)
        {
            persona.Tarjetas = persona.Tarjetas.OrderByDescending(AnioServicio).ToList();
        }

        return personas;
    }


    /// <summary>
    /// A cada persona, su ficha: la única que puede ser la suya y que no es de otra. De lo más seguro a lo
    /// menos: el nombre, las fechas (el S-21 y JW Hub escriben los nombres de distinta forma) y, al final, un
    /// nombre con una errata. «deOtras» son las fichas de las demás congregaciones, por si se ha mudado.
    /// </summary>
    public static void Emparejar(List<PersonaS21> personas, IReadOnlyCollection<Ficha> fichas, IReadOnlyCollection<Ficha> deOtras)
    {
        Dictionary<long, HashSet<string>[]> palabras = fichas.Concat(deOtras)
            .ToDictionary(f => f.Id, f => new[] { Palabras(f.Nombre), Palabras(f.NombreJWHub) });
        var usadas = new HashSet<long>();

        int Comunes(PersonaS21 p, Ficha f) => palabras[f.Id].Max(x => EnComun(p.Palabras, x));

        // Todas las palabras del más corto están en el otro.
        bool Contenido(PersonaS21 p, Ficha f) => palabras[f.Id].Any(x =>
            x.Count >= 2 && p.Palabras.Count >= 2 && EnComun(p.Palabras, x) >= Math.Min(x.Count, p.Palabras.Count));

        // Las mismas menos una, y esa, parecida.
        bool CasiIgual(PersonaS21 p, Ficha f) => palabras[f.Id].Any(x =>
            x.Count == p.Palabras.Count
            && x.Except(p.Palabras).ToList() is { Count: 1 } a
            && p.Palabras.Except(x).ToList() is { Count: 1 } b
            && ConvertidorContactos.Parecido(a[0], b[0]) >= 60);

        // Un año de diferencia, como mucho (o falta alguno).
        bool Cerca(string a, string b) => Anio(a) == 0 || Anio(b) == 0 || Math.Abs(Anio(a) - Anio(b)) <= 1;

        bool MismoAnio(string a, string b) => Anio(a) > 0 && Anio(a) == Anio(b);

        var reglas = new (string Nombre, bool ConSexo, Func<PersonaS21, Ficha, bool> Vale)[]
        {
            ("nombre", true, (p, f) => NombresPersona.PuedeSerLaMisma((f.Nombre, f.NombreJWHub, f.Nacimiento, f.Bautismo), p.Nombre, p.Nacimiento, p.Bautismo)),
            ("nacimiento y bautismo", true, (p, f) => MismaFecha(p.Nacimiento, f.Nacimiento) && MismaFecha(p.Bautismo, f.Bautismo) && Comunes(p, f) >= 1),
            ("nacimiento", true, (p, f) => MismaFecha(p.Nacimiento, f.Nacimiento) && Comunes(p, f) >= 1),
            ("bautismo", true, (p, f) => MismaFecha(p.Bautismo, f.Bautismo) && Comunes(p, f) >= 2 && Cerca(p.Nacimiento, f.Nacimiento)),
            ("nombre más corto", true, (p, f) => Contenido(p, f) && Cerca(p.Nacimiento, f.Nacimiento) && Cerca(p.Bautismo, f.Bautismo)),
            ("dos palabras y los años", true, (p, f) => Comunes(p, f) >= 2 && Anio(p.Nacimiento) > 0 && Anio(f.Nacimiento) > 0 && Cerca(p.Nacimiento, f.Nacimiento) && Cerca(p.Bautismo, f.Bautismo)),

            // Una errata en una fecha, o el sexo mal marcado.
            ("nombre y bautismo", false, (p, f) => Contenido(p, f) && MismaFecha(p.Bautismo, f.Bautismo)),
            ("nombre y un año", false, (p, f) => palabras[f.Id].Any(x => x.Count >= 2 && x.SetEquals(p.Palabras))
                && (MismoAnio(p.Nacimiento, f.Nacimiento) || (p.Palabras.Count >= 3 && MismoAnio(p.Bautismo, f.Bautismo)))),
            ("una palabra distinta", true, (p, f) => p.Palabras.Count >= 3 && CasiIgual(p, f) && Cerca(p.Nacimiento, f.Nacimiento) && Cerca(p.Bautismo, f.Bautismo)),
        };

        void Aplicar(string nombre, bool conSexo, Func<PersonaS21, Ficha, bool> vale, IReadOnlyCollection<Ficha> donde)
        {
            List<(PersonaS21 Persona, Ficha Ficha)> parejas =
                (from p in personas
                 where p.Ficha is null
                 from f in donde
                 where !usadas.Contains(f.Id) && (!conSexo || SexoEncaja(p.Sexo, f.Sexo)) && vale(p, f)
                 select (p, f)).ToList();

            // Sin dudas: ni la persona puede ser otra ficha ni la ficha otra persona.
            foreach ((PersonaS21 persona, Ficha ficha) in parejas)
            {
                if (parejas.Count(x => x.Persona == persona) == 1 && parejas.Count(x => x.Ficha.Id == ficha.Id) == 1)
                {
                    persona.Ficha = ficha;
                    persona.Regla = nombre;
                    usadas.Add(ficha.Id);
                }
            }
        }

        foreach ((string nombre, bool conSexo, Func<PersonaS21, Ficha, bool> vale) in reglas)
        {
            Aplicar(nombre, conSexo, vale, fichas);
        }

        Aplicar("en otra congregación", true, (p, f) => MismaFecha(p.Nacimiento, f.Nacimiento) && Comunes(p, f) >= 2, deOtras);
    }


    /// <summary>Las fichas (no las instantáneas) de esa congregación y las de las demás; también las que están de baja.</summary>
    public static (List<Ficha> Suyas, List<Ficha> DeOtras) Fichas(SqliteConnection conexion, SqliteTransaction? transaccion, string congregacion)
    {
        var suyas = new List<Ficha>();
        var deOtras = new List<Ficha>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            SELECT Id, COALESCE(Nombre, ''), COALESCE(NombreJWHub, ''), COALESCE(FechaNacimiento, ''), COALESCE(FechaBautismo, ''), COALESCE(Sexo, ''),
                   COALESCE(CongregacionCodigo, '') = $codigo
            FROM Personas WHERE MesHistorico IS NULL ORDER BY Id;
            """;
        cmd.Parameters.AddWithValue("$codigo", congregacion);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            (lector.GetInt32(6) == 1 ? suyas : deOtras).Add(new Ficha(
                lector.GetInt64(0), lector.GetString(1), lector.GetString(2), lector.GetString(3), lector.GetString(4), lector.GetString(5)));
        }

        return (suyas, deOtras);
    }


    // =========================================================
    // IMPORTAR
    // =========================================================

    /// <summary>Guarda las tarjetas como las de esa visita («yyyy-MM»). Repetirlo las sustituye.</summary>
    public static Resultado Importar(
        SqliteConnection conexion,
        SqliteTransaction transaccion,
        string congregacion,
        string mesVisita,
        IEnumerable<TarjetaS21> tarjetas)
    {
        List<PersonaS21> personas = Personas(tarjetas);

        if (personas.Count == 0)
        {
            return new Resultado(0, 0, 0);
        }

        // Si resulta ser la más reciente, la que lo era queda como se veía (y el registro de territorios, anotado).
        InstantaneasVisita.CongelarAnterior(conexion, transaccion, congregacion, mesVisita);

        (List<Ficha> fichas, List<Ficha> deOtras) = Fichas(conexion, transaccion, congregacion);
        Emparejar(personas, fichas, deOtras);

        DateTime visita = DateTime.ParseExact(mesVisita + "-01", "yyyy-MM-dd", Invariante);
        string baja = visita.AddMonths(1).ToString("dd/MM/yyyy", Invariante);
        int nuevas = 0;

        foreach (PersonaS21 persona in personas)
        {
            if (persona.Ficha is null)
            {
                persona.Ficha = CrearDeBaja(conexion, transaccion, congregacion, persona, baja);
                nuevas++;
                continue;
            }

            RellenarFicha(conexion, transaccion, persona);

            // Quien se creó de baja con una visita anterior, y también sale en esta.
            AlargarBaja(conexion, transaccion, persona.Ficha.Id, visita, baja);
        }

        Dictionary<long, int> grupos = GruposDeOtrasVisitas(conexion, transaccion, congregacion, visita);

        Ejecutar(conexion, transaccion, "DELETE FROM Personas WHERE CongregacionCodigo = $codigo AND MesHistorico = $mes;",
            ("$codigo", congregacion), ("$mes", mesVisita));

        foreach (PersonaS21 persona in personas)
        {
            GuardarInstantanea(conexion, transaccion, congregacion, mesVisita, visita, persona, grupos);
        }

        int meses = GuardarActividad(conexion, transaccion, personas, visita);

        InstantaneasVisita.Cerrar(conexion, transaccion, congregacion, mesVisita);

        return new Resultado(personas.Count, nuevas, meses);
    }


    private static Ficha CrearDeBaja(SqliteConnection conexion, SqliteTransaction transaccion, string congregacion, PersonaS21 persona, string baja)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            INSERT INTO Personas (Nombre, FechaNacimiento, Sexo, FechaBautismo, CongregacionCodigo, OrigenRegistro, FechaEliminacion)
            VALUES ($nombre, $nacimiento, $sexo, $bautismo, $codigo, 'S21', $baja);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$nombre", persona.Nombre);
        cmd.Parameters.AddWithValue("$nacimiento", persona.Nacimiento);
        cmd.Parameters.AddWithValue("$sexo", persona.Sexo);
        cmd.Parameters.AddWithValue("$bautismo", persona.Bautismo);
        cmd.Parameters.AddWithValue("$codigo", congregacion);
        cmd.Parameters.AddWithValue("$baja", baja);

        long id = Convert.ToInt64(cmd.ExecuteScalar(), Invariante);
        return new Ficha(id, persona.Nombre, "", persona.Nacimiento, persona.Bautismo, persona.Sexo);
    }


    // Lo que no cambia con el tiempo, si la ficha no lo tiene (o solo tiene el año: JW Hub da la edad).
    private static void RellenarFicha(SqliteConnection conexion, SqliteTransaction transaccion, PersonaS21 persona)
    {
        Ficha ficha = persona.Ficha!;
        string esperanza = persona.Tarjetas.Select(t => (t.Esperanza ?? "").Trim()).FirstOrDefault(e => e.Length > 0) ?? "";

        Ejecutar(conexion, transaccion, """
            UPDATE Personas
            SET FechaNacimiento = $nacimiento, FechaBautismo = $bautismo, Sexo = $sexo,
                Esperanza = CASE WHEN COALESCE(Esperanza, '') = '' THEN $esperanza ELSE Esperanza END
            WHERE Id = $id
              AND (COALESCE(FechaNacimiento, '') <> $nacimiento OR COALESCE(FechaBautismo, '') <> $bautismo OR COALESCE(Sexo, '') <> $sexo
                   OR (COALESCE(Esperanza, '') = '' AND $esperanza <> ''));
            """,
            ("$nacimiento", LaMejor(ficha.Nacimiento, persona.Nacimiento)),
            ("$bautismo", LaMejor(ficha.Bautismo, persona.Bautismo)),
            ("$sexo", ficha.Sexo.Trim().Length > 0 ? ficha.Sexo : persona.Sexo),
            ("$esperanza", esperanza),
            ("$id", ficha.Id));
    }


    // Solo la baja que puso CrearDeBaja (el día 1), si es anterior a esta visita; nunca la que haya puesto el usuario.
    private static void AlargarBaja(SqliteConnection conexion, SqliteTransaction transaccion, long id, DateTime visita, string baja)
    {
        if (Texto(conexion, transaccion, "SELECT OrigenRegistro FROM Personas WHERE Id = $id;", id) == "S21"
            && Fecha(Texto(conexion, transaccion, "SELECT FechaEliminacion FROM Personas WHERE Id = $id;", id)) is { Day: 1 } actual
            && actual <= visita)
        {
            Ejecutar(conexion, transaccion, "UPDATE Personas SET FechaEliminacion = $baja WHERE Id = $id;", ("$baja", baja), ("$id", id));
        }
    }


    // El grupo que tenía cada persona (por su ficha) en la visita más cercana, para las tarjetas que no lo traen.
    private static Dictionary<long, int> GruposDeOtrasVisitas(SqliteConnection conexion, SqliteTransaction transaccion, string congregacion, DateTime visita)
    {
        var grupos = new Dictionary<long, (int Lejos, int Grupo)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            SELECT CASE WHEN MesHistorico IS NULL THEN Id ELSE PersonaRaizId END, MesHistorico, Grupo FROM Personas
            WHERE CongregacionCodigo = $codigo AND COALESCE(Grupo, 0) > 0 AND (MesHistorico IS NULL OR PersonaRaizId > 0);
            """;
        cmd.Parameters.AddWithValue("$codigo", congregacion);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            // El de la ficha, solo si no se sabe el de ninguna visita.
            int lejos = lector.IsDBNull(1) || !DateTime.TryParseExact(lector.GetString(1) + "-01", "yyyy-MM-dd", Invariante, DateTimeStyles.None, out DateTime mes)
                ? int.MaxValue
                : Math.Abs((mes.Year - visita.Year) * 12 + mes.Month - visita.Month);

            if (!grupos.TryGetValue(lector.GetInt64(0), out (int Lejos, int Grupo) otro) || lejos < otro.Lejos)
            {
                grupos[lector.GetInt64(0)] = (lejos, lector.GetInt32(2));
            }
        }

        return grupos.ToDictionary(g => g.Key, g => g.Value.Grupo);
    }


    // Cómo era en esa visita: el grupo, el servicio y el nombramiento, de su tarjeta; lo que no cambia, de la ficha
    // (la foto no se repite: se lee de la ficha). Lo que pasó después (un bautismo, empezar de precursor), fuera.
    private static void GuardarInstantanea(
        SqliteConnection conexion,
        SqliteTransaction transaccion,
        string congregacion,
        string mesVisita,
        DateTime visita,
        PersonaS21 persona,
        Dictionary<long, int> grupos)
    {
        Ficha ficha = persona.Ficha!;
        TarjetaS21 tarjeta = persona.Tarjetas[0];
        DateTime hasta = visita.AddMonths(1).AddDays(-1);

        string HastaEntonces(string fecha) => Fecha(fecha) is DateTime f && f > hasta ? "" : fecha;
        string DeLaFicha(string columna) => HastaEntonces(Texto(conexion, transaccion, $"SELECT {columna} FROM Personas WHERE Id = $id;", ficha.Id));

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = """
            INSERT INTO Personas (Nombre, FechaNacimiento, Sexo, FechaBautismo, Esperanza, Nombramiento, Servicio, CongregacionCodigo, Grupo,
                                  Telefono, Email, FechaInicioPrec, FechaUltimaEscuela, NombreJWHub, NombreComun, Direccion, Latitud, Longitud,
                                  ConyugeId, EmailJW, RequisitoHoras, PersonaRaizId, MesHistorico, FechaExactaHistorico, OrigenRegistro)
            SELECT $nombre, $nacimiento, $sexo, $bautismo, COALESCE(NULLIF($esperanza, ''), Esperanza), $nombramiento, $servicio, $codigo, $grupo,
                   Telefono, Email, $precursor, $escuela, NombreJWHub, NombreComun, Direccion, Latitud, Longitud,
                   ConyugeId, EmailJW, RequisitoHoras, Id, $mes, $ahora, 'S21'
            FROM Personas WHERE Id = $ficha;
            """;
        cmd.Parameters.AddWithValue("$nombre", persona.Nombre);
        cmd.Parameters.AddWithValue("$nacimiento", LaMejor(ficha.Nacimiento, persona.Nacimiento));
        cmd.Parameters.AddWithValue("$sexo", ficha.Sexo.Length > 0 ? ficha.Sexo : persona.Sexo);
        cmd.Parameters.AddWithValue("$bautismo", HastaEntonces(LaMejor(ficha.Bautismo, persona.Bautismo)));
        cmd.Parameters.AddWithValue("$esperanza", tarjeta.Esperanza ?? "");
        cmd.Parameters.AddWithValue("$nombramiento", tarjeta.Nombramiento ?? "");
        cmd.Parameters.AddWithValue("$servicio", tarjeta.Servicio ?? "");
        cmd.Parameters.AddWithValue("$codigo", congregacion);
        cmd.Parameters.AddWithValue("$grupo", persona.Grupo > 0 ? persona.Grupo : grupos.GetValueOrDefault(ficha.Id));
        cmd.Parameters.AddWithValue("$precursor", DeLaFicha("FechaInicioPrec"));
        cmd.Parameters.AddWithValue("$escuela", DeLaFicha("FechaUltimaEscuela"));
        cmd.Parameters.AddWithValue("$mes", mesVisita);
        cmd.Parameters.AddWithValue("$ahora", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Invariante));
        cmd.Parameters.AddWithValue("$ficha", ficha.Id);
        cmd.ExecuteNonQuery();
    }


    // La de la ficha, salvo que sea solo aproximada (JW Hub da la edad) o falte, y la tarjeta traiga una.
    private static string LaMejor(string ficha, string tarjeta) =>
        tarjeta.Length > 0 && (ficha.Trim().Length == 0 || NombresPersona.FechaAproximada(ficha)) ? tarjeta : ficha;


    // =========================================================
    // LA ACTIVIDAD
    // =========================================================

    /// <summary>
    /// Añade los meses de las tarjetas hasta la visita que la ficha no tiene o tiene vacíos, y dice cuántos. Los
    /// que venían después, no: hay quien marca por adelantado la participación de todo el año. El de la propia
    /// visita, solo si lo trae al menos la mitad (si no, es una de esas marcas).
    /// </summary>
    public static int GuardarActividad(SqliteConnection conexion, SqliteTransaction transaccion, List<PersonaS21> personas, DateTime visita)
    {
        int anioVisita = visita.Month >= 9 ? visita.Year + 1 : visita.Year;
        int deEseAnio = personas.Count(p => p.Tarjetas.Any(t => AnioServicio(t) == anioVisita));
        int conElMes = personas.Count(p => p.Tarjetas.Any(t => t.Informe.Any(i => MesDe(t, i) == visita && (i.Participacion || Entero(i.Horas) > 0))));
        DateTime hasta = conElMes * 2 >= Math.Max(1, deEseAnio) ? visita : visita.AddMonths(-1);

        int guardados = 0;

        foreach (PersonaS21 persona in personas.Where(p => p.Ficha is not null))
        {
            Dictionary<(string Anio, string Mes), (long Id, bool Vacio)> suyos = MesesGuardados(conexion, transaccion, persona.Ficha!.Id);

            foreach (TarjetaS21 tarjeta in persona.Tarjetas)
            {
                foreach (InformeS21 informe in tarjeta.Informe)
                {
                    if (MesDe(tarjeta, informe) is not DateTime mes || mes > hasta)
                    {
                        continue;
                    }

                    (string, string) clave = (AnioServicio(tarjeta).ToString(Invariante), informe.Mes.Trim().ToLowerInvariant());
                    bool esta = suyos.TryGetValue(clave, out (long Id, bool Vacio) guardado);

                    if (esta && (!guardado.Vacio || !ConAlgo(informe)))
                    {
                        continue;
                    }

                    GuardarMes(conexion, transaccion, persona.Ficha!.Id, clave, informe, esta ? guardado.Id : 0);

                    if (ConAlgo(informe))
                    {
                        guardados++;
                    }
                }
            }
        }

        return guardados;
    }


    private static Dictionary<(string Anio, string Mes), (long Id, bool Vacio)> MesesGuardados(SqliteConnection conexion, SqliteTransaction transaccion, long ficha)
    {
        var meses = new Dictionary<(string, string), (long, bool)>();

        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = "SELECT Id, trim(AnioServicio), lower(trim(Mes)), Participacion, Horas, CursosBiblicos, PrecursorAuxiliar, Notas FROM ActividadPersonas WHERE PersonaId = $id;";
        cmd.Parameters.AddWithValue("$id", ficha);

        using SqliteDataReader lector = cmd.ExecuteReader();

        while (lector.Read())
        {
            bool vacio = Enumerable.Range(3, 4).All(c => Entero(lector.GetValue(c)) == 0) && Convert.ToString(lector.GetValue(7), Invariante)!.Trim().Length == 0;
            meses[(Convert.ToString(lector.GetValue(1), Invariante)!, Convert.ToString(lector.GetValue(2), Invariante)!)] = (lector.GetInt64(0), vacio);
        }

        return meses;
    }


    private static void GuardarMes(SqliteConnection conexion, SqliteTransaction transaccion, long ficha, (string Anio, string Mes) clave, InformeS21 informe, long id)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = id > 0
            ? """
              UPDATE ActividadPersonas
              SET Participacion = $participacion, CursosBiblicos = $cursos, Cursos = $cursosTexto, PrecursorAuxiliar = $auxiliar, Horas = $horas, Notas = $notas, Credito = $credito
              WHERE Id = $id;
              """
            : """
              INSERT INTO ActividadPersonas (PersonaId, Mes, AnioServicio, Participacion, CursosBiblicos, Cursos, PrecursorAuxiliar, Horas, Notas, Credito)
              VALUES ($persona, $mes, $anio, $participacion, $cursos, $cursosTexto, $auxiliar, $horas, $notas, $credito);
              """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$persona", ficha);
        cmd.Parameters.AddWithValue("$mes", clave.Mes);
        cmd.Parameters.AddWithValue("$anio", clave.Anio);
        cmd.Parameters.AddWithValue("$participacion", informe.Participacion ? 1 : 0);
        cmd.Parameters.AddWithValue("$cursos", Entero(informe.CursosBiblicos));
        cmd.Parameters.AddWithValue("$cursosTexto", (informe.CursosBiblicos?.ToString() ?? "").Trim());
        cmd.Parameters.AddWithValue("$auxiliar", informe.PrecursorAuxiliar ? 1 : 0);
        cmd.Parameters.AddWithValue("$horas", Entero(informe.Horas));
        cmd.Parameters.AddWithValue("$notas", (informe.Notas ?? "").Trim());
        cmd.Parameters.AddWithValue("$credito", RequisitoPrecursor.CreditoDeNotas(informe.Notas));
        cmd.ExecuteNonQuery();
    }


    /// <summary>El mes del calendario de una línea de la tarjeta; null si el año o el mes no valen.</summary>
    public static DateTime? MesDe(TarjetaS21 tarjeta, InformeS21 informe)
    {
        int anio = AnioServicio(tarjeta);
        int indice = Array.IndexOf(Meses, (informe.Mes ?? "").Trim().ToLowerInvariant());

        return anio < 2000 || indice < 0 ? null : new DateTime(indice < 4 ? anio - 1 : anio, indice < 4 ? indice + 9 : indice - 3, 1);
    }

    public static int AnioServicio(TarjetaS21 tarjeta) =>
        Regex.Match(tarjeta.AnioServicio ?? "", @"\d{4}") is { Success: true } m ? int.Parse(m.Value, Invariante) : 0;

    /// <summary>Si ese mes de la tarjeta tiene algo escrito.</summary>
    public static bool ConAlgo(InformeS21 informe) =>
        informe.Participacion || informe.PrecursorAuxiliar || Entero(informe.Horas) > 0 || Entero(informe.CursosBiblicos) > 0 || (informe.Notas ?? "").Trim().Length > 0;

    private static int Entero(object? valor) =>
        double.TryParse((Convert.ToString(valor, Invariante) ?? "").Replace(',', '.').Trim(), NumberStyles.Float, Invariante, out double numero) ? (int)Math.Round(numero) : 0;


    // =========================================================
    // NOMBRES Y FECHAS
    // =========================================================

    // Las palabras del nombre, sin tildes, partículas ni mayúsculas (NombresPersona.Clave no da las de un nombre
    // de una sola palabra: con dos de relleno, sí).
    private static HashSet<string> Palabras(string? nombre) =>
        string.IsNullOrWhiteSpace(nombre)
            ? new HashSet<string>()
            : NombresPersona.Clave(nombre + " xx yy").Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p is not ("xx" or "yy")).ToHashSet();

    // Cuántas palabras de uno están en el otro (con una letra distinta también valen).
    private static int EnComun(HashSet<string> a, HashSet<string> b) =>
        a.Count(p => b.Contains(p) || (p.Length >= 4 && b.Any(q => q.Length >= 4 && NombresPersona.UnaLetraDistinta("xx " + p, "xx " + q))));

    // Cada uno tiene palabras que no tiene el otro, y ninguna se parece: «CEBRIÁN RUIZ ADÁN» y «CEBRIÁN RUIZ ABEL».
    private static bool NombresDistintos(HashSet<string> a, HashSet<string> b)
    {
        List<string> soloA = a.Except(b).ToList();
        List<string> soloB = b.Except(a).ToList();

        return soloA.Count > 0 && soloB.Count > 0
            && !soloA.Any(x => soloB.Any(y => x.StartsWith(y, StringComparison.Ordinal) || y.StartsWith(x, StringComparison.Ordinal) || ConvertidorContactos.Parecido(x, y) >= 60));
    }

    private static bool SexoEncaja(string? a, string? b) =>
        string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b) || string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    // La misma fecha exacta (una aproximada, 01/01/año, no identifica a nadie).
    private static bool MismaFecha(string a, string b) =>
        Fecha(a) is DateTime x && Fecha(b) is DateTime y && x == y && !NombresPersona.FechaAproximada(FechaNormal(a));

    private static int Anio(string fecha) => Fecha(fecha)?.Year ?? 0;

    // También «15 DICIEMBRE 1980», como la escriben algunos.
    private static DateTime? Fecha(string? texto)
    {
        string t = (texto ?? "").Trim();

        return DateTime.TryParseExact(t, new[] { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd" }, Invariante, DateTimeStyles.None, out DateTime fecha)
            || (Regex.IsMatch(t, @"^\d{1,2}\D.*\p{L}{3,}.*\d{4}$") && DateTime.TryParse(t, Espanol, DateTimeStyles.AllowWhiteSpaces, out fecha))
                ? fecha
                : null;
    }

    /// <summary>«dd/MM/yyyy»; si no se entiende, como está.</summary>
    private static string FechaNormal(string? texto) =>
        Fecha(texto) is DateTime fecha ? fecha.ToString("dd/MM/yyyy", Invariante) : (texto ?? "").Trim();


    private static string Texto(SqliteConnection conexion, SqliteTransaction transaccion, string sql, long id)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteScalar() as string ?? "";
    }

    private static void Ejecutar(SqliteConnection conexion, SqliteTransaction transaccion, string sql, params (string Nombre, object Valor)[] parametros)
    {
        using SqliteCommand cmd = conexion.CreateCommand();
        cmd.Transaction = transaccion;
        cmd.CommandText = sql;

        foreach ((string nombre, object valor) in parametros)
        {
            cmd.Parameters.AddWithValue(nombre, valor);
        }

        cmd.ExecuteNonQuery();
    }
}
