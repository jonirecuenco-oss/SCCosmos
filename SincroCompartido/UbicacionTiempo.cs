#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SCCosmos.Sincro;

// ============================================================
// LA UBICACIÓN ELEGIDA PARA EL TIEMPO
//
// En el cuadro del tiempo (Inicio del PC y del móvil, y el widget) se
// puede elegir dónde: «donde estoy», la de la actividad de la semana (el
// salón de la visita: lo de siempre) o, si es una visita, cualquier pueblo
// de la congregación (los suyos de Circuito y donde viven sus
// publicadores). Va en Configuracion («Tiempo_Eleccion»), que se
// sincroniza, y vale solo para esa semana (de lunes a domingo, como en el
// Calendario): la siguiente vuelve sola a la de la actividad. El lunes ya
// se puede elegir la visita que empieza el martes y sus pueblos (sin
// elegir nada, el lunes es «donde estoy»: aún no se está allí).
// ============================================================

public static class UbicacionTiempo
{
    public const string Clave = "Tiempo_Eleccion";

    public const string DondeEstoy = "aqui";

    public const string Actividad = "actividad";

    public const string Pueblo = "pueblo";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;


    /// <summary>
    /// Una opción del menú: su tipo, el texto y el sitio (null en «donde estoy»:
    /// cada dispositivo sabe dónde está).
    /// </summary>
    public sealed record Opcion(string Tipo, string Texto, LugarTiempo? Lugar);


    /// <summary>
    /// El martes de la semana de ese día (la semana va de lunes a domingo, como en
    /// el Calendario: el lunes es el de la visita que empieza al día siguiente).
    /// </summary>
    public static DateTime Martes(DateTime dia) =>
        dia.DayOfWeek == DayOfWeek.Monday
            ? dia.Date.AddDays(1)
            : dia.Date.AddDays(-(((int)dia.DayOfWeek - (int)DayOfWeek.Tuesday + 7) % 7));


    /// <summary>Lo elegido para la semana de ese día; null si esa semana no se eligió nada.</summary>
    public static (string Tipo, LugarTiempo? Lugar)? Leer(string? valor, DateTime dia)
    {
        string[] p = (valor ?? "").Split('|');

        if (p.Length < 2 || p[0] != Martes(dia).ToString("yyyy-MM-dd", Inv))
        {
            return null;
        }

        if (p[1] != Pueblo)
        {
            return (p[1], null);
        }

        return p.Length >= 7
               && p[2].Length == 5
               && double.TryParse(p[4], NumberStyles.Float, Inv, out double latitud)
               && double.TryParse(p[5], NumberStyles.Float, Inv, out double longitud)
            ? (Pueblo, new LugarTiempo(p[2], p[3], p[6], latitud, longitud))
            : null;
    }


    /// <summary>Lo que se guarda en Configuracion para esa opción y la semana de ese día.</summary>
    public static string Escribir(DateTime dia, Opcion opcion)
    {
        string martes = Martes(dia).ToString("yyyy-MM-dd", Inv);

        if (opcion.Tipo != Pueblo || opcion.Lugar is null)
        {
            return martes + "|" + opcion.Tipo;
        }

        static string Limpio(string texto) => (texto ?? "").Replace('|', ' ');

        LugarTiempo l = opcion.Lugar;

        return string.Join(
            "|",
            martes,
            Pueblo,
            l.Ine,
            Limpio(l.Nombre),
            l.Latitud.ToString("0.####", Inv),
            l.Longitud.ToString("0.####", Inv),
            Limpio(l.Motivo));
    }


    /// <summary>
    /// El sitio de ese día. «visita»: el salón de la visita de esa semana (de lunes
    /// a domingo; null si no hay). Lo elegido esa semana (un pueblo o la visita,
    /// solo si la hay; «donde estoy», si se sabe) y, si no, lo de siempre: la
    /// visita de martes a domingo y donde estoy el lunes (aún no se está allí) y
    /// las semanas sin visita.
    /// </summary>
    public static LugarTiempo? LugarParaDia(
        string? eleccion,
        DateTime dia,
        Func<LugarTiempo?> visita,
        Func<LugarTiempo?> dondeEstoy)
    {
        var elegido = Leer(eleccion, dia);
        LugarTiempo? deLaVisita = visita();

        if (elegido is { Tipo: Pueblo, Lugar: { } pueblo } && deLaVisita is not null)
        {
            return pueblo;
        }

        if (elegido is { Tipo: Actividad } && deLaVisita is not null)
        {
            return deLaVisita;
        }

        if (elegido is { Tipo: DondeEstoy } && dondeEstoy() is { } aqui)
        {
            return aqui;
        }

        return dia.DayOfWeek == DayOfWeek.Monday
            ? dondeEstoy() ?? deLaVisita
            : deLaVisita ?? dondeEstoy();
    }


    /// <summary>
    /// Los pueblos de la congregación que se visita, sin el del salón: los suyos
    /// (Circuito › Pueblos) y, detrás, donde viven sus publicadores (por cuántos).
    /// Los de las direcciones no traen coordenadas (se buscan al elegirlos).
    /// </summary>
    public static List<LugarTiempo> PueblosDeLaVisita(
        LugarTiempo salon,
        IEnumerable<PuebloTerritorio> suyos,
        IEnumerable<string> direcciones)
    {
        var lista = suyos
            .Where(p => p.Ine != salon.Ine)
            .Select(p => new LugarTiempo(p.Ine, p.Nombre, salon.Motivo, p.Latitud, p.Longitud))
            .ToList();

        foreach (var (ine, nombre, _) in PueblosTerritorio.Sugerencias(direcciones, salon.Ine))
        {
            if (lista.All(p => p.Ine != ine))
            {
                lista.Add(new LugarTiempo(ine, nombre, salon.Motivo, 0, 0));
            }
        }

        return lista;
    }


    /// <summary>
    /// Las opciones del menú: «donde estoy» (con el municipio, si se sabe) y, si
    /// hay actividad con sitio, la suya y sus pueblos.
    /// </summary>
    public static List<Opcion> Opciones(
        string textoDondeEstoy,
        LugarTiempo? dondeEstoy,
        LugarTiempo? actividad,
        IEnumerable<LugarTiempo> pueblos)
    {
        // («Donde estoy» lleva su sitio solo para saber si se conoce: no se guarda.)
        var lista = new List<Opcion>
        {
            new(DondeEstoy, dondeEstoy is null ? textoDondeEstoy : $"{textoDondeEstoy} ({dondeEstoy.Nombre})", dondeEstoy)
        };

        if (actividad is null)
        {
            return lista;
        }

        lista.Add(new Opcion(Actividad, $"{actividad.Motivo}: {actividad.Nombre} (salón)", actividad));

        foreach (LugarTiempo pueblo in pueblos.Where(p => p.Ine != actividad.Ine).GroupBy(p => p.Ine).Select(g => g.First()))
        {
            lista.Add(new Opcion(Pueblo, pueblo.Nombre, pueblo));
        }

        return lista;
    }


    /// <summary>
    /// La opción que está puesta para ese día; sin elegir nada, la de la actividad
    /// (el lunes, «donde estoy» si se sabe: como LugarParaDia).
    /// </summary>
    public static int Elegida(IReadOnlyList<Opcion> opciones, string? eleccion, DateTime dia)
    {
        var elegido = Leer(eleccion, dia);

        int indice = elegido switch
        {
            { Tipo: Pueblo, Lugar: { } pueblo } => FindIndex(opciones, o => o.Tipo == Pueblo && o.Lugar?.Ine == pueblo.Ine),
            { Tipo: Actividad } => FindIndex(opciones, o => o.Tipo == Actividad),
            { Tipo: DondeEstoy } => FindIndex(opciones, o => o.Tipo == DondeEstoy),
            _ => -1
        };

        if (indice < 0 && dia.DayOfWeek == DayOfWeek.Monday)
        {
            indice = FindIndex(opciones, o => o.Tipo == DondeEstoy && o.Lugar is not null);
        }

        if (indice < 0)
        {
            indice = FindIndex(opciones, o => o.Tipo == Actividad);
        }

        return indice >= 0 ? indice : FindIndex(opciones, o => o.Tipo == DondeEstoy);
    }


    /// <summary>
    /// Lo que se guarda al elegir una opción; un pueblo sin coordenadas las busca
    /// antes (para sus avisos). Si no las encuentra, se queda sin avisos, pero con
    /// la previsión.
    /// </summary>
    public static async Task<string> ValorAsync(DateTime dia, Opcion opcion, CancellationToken ct)
    {
        if (opcion is { Tipo: Pueblo, Lugar: { Latitud: 0, Longitud: 0 } sinCoordenadas })
        {
            var coordenadas = await PueblosTerritorio.CoordenadasAsync(sinCoordenadas.Ine, ct);

            if (coordenadas is { } c)
            {
                opcion = opcion with { Lugar = sinCoordenadas with { Latitud = c.Latitud, Longitud = c.Longitud } };
            }
        }

        return Escribir(dia, opcion);
    }


    private static int FindIndex(IReadOnlyList<Opcion> opciones, Func<Opcion, bool> condicion)
    {
        for (int i = 0; i < opciones.Count; i++)
        {
            if (condicion(opciones[i]))
            {
                return i;
            }
        }

        return -1;
    }
}
