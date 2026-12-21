#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SCCosmos.Sincro;

// =============================================================
// LAS DIRECCIONES DE LAS LISTAS DE CONTACTO
//
// Al comparar la de una lista con la de la ficha, lo que solo cambia la forma
// («C/» o «Calle», «Avda.» o «Avenida», «nº», «de», comas…) no es un cambio.
//
// Al guardar una distinta, el código postal y el pueblo de la ficha no se
// pierden: si la de la lista acaba en ese pueblo («…, Pueblo»), se pone el de la
// ficha («…, 44140 Pueblo, Provincia»); si no dice ninguno, se añade; y si acaba
// en otro lugar, se queda como viene (se habrá mudado).
//
// Las coordenadas solo se vuelven a buscar si cambia la calle o el número, no si
// solo cambia el piso o la puerta.
// =============================================================

public static partial class ConvertidorContactos
{
    // Abreviaturas de las direcciones con su palabra, ya normalizadas (sin tildes ni mayúsculas).
    private static readonly Dictionary<string, string> AbreviaturasDireccion = new(StringComparer.Ordinal)
    {
        ["cl"] = "calle", ["cll"] = "calle", ["avda"] = "avenida", ["avd"] = "avenida", ["av"] = "avenida",
        ["pza"] = "plaza", ["plza"] = "plaza", ["ctra"] = "carretera", ["crta"] = "carretera", ["pso"] = "paseo",
        ["urb"] = "urbanizacion", ["bda"] = "barriada", ["trav"] = "travesia", ["trva"] = "travesia", ["rda"] = "ronda",
        ["gta"] = "glorieta", ["cno"] = "camino", ["cmno"] = "camino", ["izq"] = "izquierda", ["izqda"] = "izquierda",
        ["izda"] = "izquierda", ["dcha"] = "derecha", ["dch"] = "derecha", ["bj"] = "bajo", ["pta"] = "puerta",
        ["esc"] = "escalera", ["edif"] = "edificio", ["blq"] = "bloque",
    };

    private static readonly HashSet<string> TiposDeVia = new(StringComparer.Ordinal)
    {
        "calle", "avenida", "plaza", "plazuela", "paseo", "carretera", "camino", "travesia", "ronda", "glorieta",
        "urbanizacion", "barriada", "pasaje", "callejon", "cuesta",
    };

    // Del piso, la puerta…: no dicen en qué edificio.
    private static readonly HashSet<string> DelPiso = new(StringComparer.Ordinal)
    {
        "bajo", "bajos", "piso", "planta", "puerta", "izquierda", "derecha", "centro", "escalera", "portal", "bloque",
        "letra", "interior", "exterior", "atico", "entresuelo", "entreplanta", "local", "casa", "chalet",
    };

    // Lo que no dice dónde está: artículos, «nº», «s/n»…
    private static readonly HashSet<string> SinLugar = new(StringComparer.Ordinal)
    {
        "de", "del", "la", "las", "el", "los", "y", "no", "num", "numero", "sn",
    };

    private static readonly Regex CodigoPostal = new(@"\b\d{5}\b", RegexOptions.Compiled);

    // Lo que separa el pueblo de lo de antes, y lo que se quita del final de lo de antes.
    private static readonly char[] SeparadoresDeTrozo = { ',', ';', '-', '–', '(' };
    private static readonly char[] SobraAlFinal = { ' ', ',', ';', '-', '–', '(' };


    /// <summary>
    /// La misma dirección (la de la lista no dice nada nuevo): todas sus palabras, sin contar la forma
    /// (abreviaturas, «de», «nº», signos… y el tipo de vía, si la de la ficha no lo lleva), están en la de la ficha.
    /// </summary>
    public static bool MismaDireccion(string? antes, string? nuevo)
    {
        HashSet<string> deLaFicha = PalabrasDireccion(antes);
        HashSet<string> deLaLista = PalabrasDireccion(nuevo);

        if (!deLaFicha.Overlaps(TiposDeVia))
        {
            deLaLista.ExceptWith(TiposDeVia);
        }

        return deLaLista.Count > 0 && deLaLista.IsSubsetOf(deLaFicha);
    }


    /// <summary>
    /// Lo que se guarda en lugar de la dirección de la ficha: la de la lista, con el código postal y el pueblo de la
    /// ficha si no trae código postal. De la ficha se toma desde su código postal («44140 Pueblo, Provincia») o, si
    /// no lo tiene, su último trozo cuando es uno de <paramref name="pueblos"/> (los de la congregación).
    /// </summary>
    public static string DireccionAlGuardar(string? antes, string? nuevo, IEnumerable<string>? pueblos = null)
    {
        string lista = (nuevo ?? "").Trim();
        string ficha = (antes ?? "").Trim();

        if (lista.Length == 0 || ficha.Length == 0 || CodigoPostal.IsMatch(lista))
        {
            return lista;
        }

        string cola;
        string pueblo;
        Match postal = CodigoPostal.Match(ficha);

        if (postal.Success)
        {
            cola = ficha[postal.Index..].Trim();
            pueblo = Regex.Match(ficha[(postal.Index + postal.Length)..], @"^[\s,\-–]*([^,]*)").Groups[1].Value.Trim();
        }
        else
        {
            int coma = ficha.LastIndexOf(',');
            string ultimo = coma >= 0 ? ficha[(coma + 1)..].Trim() : "";
            string plano = Normalizar(ultimo);

            if (plano.Length == 0 || !(pueblos ?? Enumerable.Empty<string>()).Any(p => Normalizar(p) == plano))
            {
                return lista;
            }

            cola = pueblo = ultimo;
        }

        // Lo que va detrás del pueblo en la de la ficha (la provincia, el país), por si la lista también lo pone.
        HashSet<string> regiones = PalabrasSueltas(cola).Where(p => !p.All(char.IsDigit)).Except(PalabrasSueltas(pueblo)).Append("espana").ToHashSet();
        (int corte, bool otroLugar) = FinalDeLaLista(lista, pueblo, regiones);

        if (corte >= 0)
        {
            return lista[..corte].TrimEnd(SobraAlFinal) + ", " + cola;
        }

        return otroLugar ? lista : lista.TrimEnd(',', ' ') + ", " + cola;
    }


    /// <summary>
    /// Sigue en el mismo sitio y sus coordenadas valen: lo que la ficha dice de la calle y el número (antes de su
    /// código postal y sin el piso, la puerta…) está todo en la nueva.
    /// </summary>
    public static bool MismaUbicacion(string? antes, string? nueva)
    {
        string ficha = (antes ?? "").Trim();
        Match postal = CodigoPostal.Match(ficha);
        string calle = Regex.Replace(postal.Success ? ficha[..postal.Index] : ficha, @"\d+\s*[ºª°]", " ");
        HashSet<string> deLaFicha = PalabrasDireccion(calle);
        deLaFicha.ExceptWith(DelPiso);

        return deLaFicha.Count > 0 && deLaFicha.IsSubsetOf(PalabrasDireccion(nueva));
    }


    // Cómo acaba la de la lista: en el pueblo de la ficha (dónde empieza lo que se cambia por el suyo, con el código
    // postal), quizá abreviado o con la provincia detrás; en otro lugar (se queda como viene: se habrá mudado de
    // pueblo); o en ninguno (−1, false).
    private static (int Corte, bool OtroLugar) FinalDeLaLista(string lista, string pueblo, HashSet<string> regiones)
    {
        HashSet<string> delPueblo = PalabrasDireccion(pueblo);

        if (delPueblo.Count == 0)
        {
            return (-1, false);
        }

        // Por trozos, desde el final: «…, 2º Izq. - Pueblo (Provincia)».
        int hasta = lista.Length;

        for (int i = lista.Length - 1; i >= 0; i--)
        {
            if (!SeparadoresDeTrozo.Contains(lista[i]))
            {
                continue;
            }

            string trozo = lista[(i + 1)..hasta];

            if (trozo.Any(char.IsDigit))
            {
                return (-1, false);
            }

            HashSet<string> palabras = PalabrasDireccion(trozo);
            palabras.ExceptWith(regiones);

            if (palabras.Count == 0)
            {
                hasta = i;
                continue;
            }

            if (palabras.IsSubsetOf(delPueblo))
            {
                return (i, false);
            }

            return (-1, palabras.Any(p => p.Length >= 4 && !DelPiso.Contains(p) && !TiposDeVia.Contains(p)));
        }

        // Sin separadores: «Calle Peñarroya 9 Pueblo» (con un número antes: «Calle Pueblo» es la calle).
        var palabrasLista = Regex.Matches(lista[..hasta], @"[\p{L}\p{N}]+")
            .Select(m => (Palabra: Normalizar(m.Value), m.Index))
            .Where(x => x.Palabra.Length > 0 && !SinLugar.Contains(x.Palabra) && !regiones.Contains(x.Palabra))
            .ToList();
        List<string> enOrden = PalabrasSueltas(pueblo).Where(p => !SinLugar.Contains(p)).ToList();
        int primera = palabrasLista.Count - enOrden.Count;

        if (enOrden.Count > 0 && primera > 0
            && palabrasLista.Skip(primera).Select(x => x.Palabra).SequenceEqual(enOrden)
            && lista[..palabrasLista[primera].Index].Any(char.IsDigit))
        {
            return (palabrasLista[primera].Index, false);
        }

        return (-1, false);
    }

    private static IEnumerable<string> PalabrasSueltas(string? texto) =>
        Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // Las palabras de una dirección que dicen dónde está, sin abreviaturas («C/» y «Pº» al principio de un trozo;
    // «C.» y «Pl.», solo al principio, que «, Pl. 2» es la planta; las demás, por su palabra) ni lo que no dice nada.
    private static HashSet<string> PalabrasDireccion(string? texto)
    {
        string t = Regex.Replace(texto ?? "", @"(^|,)\s*[Cc]\s*/\s*", "$1 calle ");
        t = Regex.Replace(t, @"^\s*[Cc]\s*\.\s*", "calle ");
        t = Regex.Replace(t, @"^\s*[Pp]l\s*[/.]\s*", "plaza ");
        t = Regex.Replace(t, @"(^|,)\s*[Pp]\s*[º°]\s*\.?\s*", "$1 paseo ");

        return PalabrasSueltas(t)
            .Select(p => AbreviaturasDireccion.TryGetValue(p, out string? palabra) ? palabra : p)
            .Where(p => (p.Length > 1 || p.All(char.IsDigit)) && !SinLugar.Contains(p))
            .ToHashSet(StringComparer.Ordinal);
    }
}
