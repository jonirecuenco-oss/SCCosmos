#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SCCosmos.Sincro;

/// <summary>
/// La ficha «Información de Persona detallada» del programa NWS: una página por persona, sin
/// tabla. A la izquierda, nombre, dirección y correo; a la derecha, el teléfono; y más abajo,
/// los contactos de emergencia, hasta tres a lo ancho. Cada dato va a la altura de su rótulo y,
/// si no cabe, sigue en las líneas de debajo, hasta el rótulo siguiente.
/// </summary>
public static partial class ConvertidorContactos
{
    private static readonly string[] TitulosNws =
        { "Nombre y apellidos", "Teléfono", "Email", "Dirección", "Contacto de emergencia", "Teléfono de emergencia" };

    /// <summary>Una fila por persona, o null si el PDF no es de esas fichas.</summary>
    private static Tabla? FichasNws(List<List<List<Trozo>>> paginas)
    {
        var fichas = new List<List<List<Trozo>>>();

        foreach (List<List<Trozo>> lineas in paginas)
        {
            if (lineas.Take(3).Any(l => TextoDe(l).StartsWith("informacion de persona detallada", StringComparison.Ordinal)))
            {
                fichas.Add(new List<List<Trozo>>(lineas));
            }
            else if (fichas.Count > 0)
            {
                // Lo que no cabía en su página: sigue debajo.
                fichas[^1].AddRange(lineas);
            }
        }

        if (fichas.Count == 0)
        {
            return null;
        }

        var filas = new List<string[]> { TitulosNws };
        filas.AddRange(fichas.Select(FichaNws).Where(f => f is not null)!);

        return filas.Count > 1 ? new Tabla { Nombre = "Fichas", Filas = filas } : null;
    }

    private static string TextoDe(IEnumerable<Trozo> linea) =>
        Normalizar(string.Join(" ", linea.Select(p => p.Texto)));

    private static string[]? FichaNws(List<List<Trozo>> lineas)
    {
        // Los títulos de cada apartado van solos en su línea.
        int Apartado(string titulo, int desde) => lineas.FindIndex(desde, l => TextoDe(l) == titulo);

        int primera = lineas.FindIndex(l => TextoDe(l.Take(1)) == "nombre");

        if (primera < 0)
        {
            return null;
        }

        int familia = Apartado("miembros de la familia que son testigos", primera);
        int emergencia = Apartado("contactos de emergencia", primera);
        int espirituales = Apartado("datos espirituales", primera);
        int fin = new[] { familia, emergencia, espirituales, lineas.Count }.Where(i => i >= 0).Min();

        List<List<Trozo>> suyas = lineas.GetRange(primera, fin - primera);
        Trozo nombre = suyas[0][0];

        // Los rótulos acaban, todos, justo antes de donde empiezan los datos.
        float datos = nombre.X1 + 1f;
        Trozo? rotuloFamilia = suyas[0].FirstOrDefault(p => p.X0 > datos && Normalizar(p.Texto) == "familia");
        float datosDerecha = rotuloFamilia is null ? float.MaxValue : rotuloFamilia.X1 + 1f;

        // El rótulo más largo de la derecha («Fecha de nacimiento») dice dónde acaban los datos de la izquierda.
        float rotulosDerecha = suyas
            .SelectMany(l => l.Where((p, i) => p.X0 > datos && Normalizar(p.Texto) == "fecha" && i + 2 < l.Count && Normalizar(l[i + 2].Texto) == "nacimiento"))
            .Select(p => p.X0)
            .Append(rotuloFamilia?.X0 ?? float.MaxValue)
            .Min() - 1f;

        // Lo que hay de un rótulo al siguiente de su lado.
        List<string> Dato(string rotulo, bool derecha)
        {
            float x0 = derecha ? datosDerecha : datos;
            float x1 = derecha ? float.MaxValue : rotulosDerecha;
            float r0 = derecha ? rotulosDerecha : float.MinValue;
            var textos = new List<string>();
            bool dentro = false;

            foreach (List<Trozo> linea in suyas)
            {
                string suRotulo = TextoDe(linea.Where(p => p.X0 >= r0 && p.X0 < x0 - 1f && p.X1 <= x0 + 1f));

                // «electrónico»: la segunda línea de «Correo electrónico».
                if (suRotulo.Length > 0 && suRotulo != "electronico")
                {
                    dentro = suRotulo == rotulo || suRotulo.StartsWith(rotulo + " ", StringComparison.Ordinal);
                }

                string texto = string.Join(" ", linea.Where(p => p.X0 >= x0 && p.X0 < x1).Select(p => p.Texto));

                if (dentro && texto.Length > 0)
                {
                    textos.Add(texto);
                }
            }

            return textos;
        }

        var contactos = emergencia < 0
            ? new List<(string Nombre, List<string> Telefonos)>()
            : EmergenciasNws(lineas.Skip(emergencia + 1).Take((espirituales > emergencia ? espirituales : lineas.Count) - emergencia - 1).ToList());

        return new[]
        {
            string.Join(" ", Dato("nombre", false)),
            string.Join(" / ", TelefonosNws(Dato("telefono", true))),
            CorreoNws(Dato("correo", false)),
            DireccionNws(Dato("direccion", false)),
            string.Join(" · ", contactos.Select(c => c.Nombre).Where(n => n.Length > 0)),
            string.Join(" / ", contactos.SelectMany(c => c.Telefonos).Distinct())
        };
    }

    // «Móvil: 600…», «Inicio: 924…»: los números, primero el móvil.
    private static IEnumerable<string> TelefonosNws(List<string> lineas) =>
        lineas
            .Select(l => (Movil: Normalizar(l).StartsWith("movil", StringComparison.Ordinal), Numero: NumeroNws(l)))
            .Where(t => t.Numero.Length > 0)
            .OrderByDescending(t => t.Movil)
            .Select(t => t.Numero)
            .Distinct();

    private static string NumeroNws(string texto)
    {
        Match numero = Regex.Match(texto, @"\+?\d[\d .\-]{4,}\d");

        return numero.Success && numero.Value.Count(char.IsDigit) >= 6 ? numero.Value.Trim() : "";
    }

    // Un correo largo sigue en la línea de debajo.
    private static string CorreoNws(List<string> lineas) =>
        lineas.Count(l => l.Contains('@')) > 1 ? string.Join(" ", lineas) : string.Concat(lineas).Replace(" ", "");

    // La calle (a veces en dos líneas) y, en la última, la localidad: «Calle Mayor 3, 2º, Cantavieja».
    private static string DireccionNws(List<string> lineas)
    {
        string direccion = "";

        foreach (string linea in lineas.Select(l => l.Trim().TrimEnd(',').Trim()).Where(l => l.Length > 0))
        {
            bool localidad = direccion.Any(char.IsDigit) && Regex.IsMatch(linea, @"^(\d{5}\s+)?\p{L}[^\d]{2,}$");
            direccion += direccion.Length == 0 ? linea : (localidad ? ", " : " ") + linea;
        }

        return direccion;
    }

    // Cada contacto, en su columna: «*Nombre (parentesco)», «(cel) 600…» y, a veces, su correo.
    private static List<(string Nombre, List<string> Telefonos)> EmergenciasNws(List<List<Trozo>> lineas)
    {
        // Debajo de todos, cuándo se comprobaron: ya no son contactos.
        int hasta = lineas.FindIndex(l => TextoDe(l).StartsWith("ultima comprobacion", StringComparison.Ordinal));
        List<List<Trozo>> suyas = (hasta < 0 ? lineas : lineas.Take(hasta)).Where(l => l.Count > 0).ToList();
        var contactos = new List<(string Nombre, List<string> Telefonos)>();

        if (suyas.Count == 0)
        {
            return contactos;
        }

        // Las columnas: donde empieza cada trozo separado del anterior por un hueco grande.
        var columnas = new List<float>();

        foreach (Trozo trozo in suyas.SelectMany(l => Segmentos(l, l[0].Alto * 1.2f)).OrderBy(t => t.X0))
        {
            if (columnas.Count == 0 || trozo.X0 - columnas[^1] > 60f)
            {
                columnas.Add(trozo.X0);
            }
        }

        for (int c = 0; c < columnas.Count; c++)
        {
            float x0 = columnas[c] - 2f;
            float x1 = c + 1 < columnas.Count ? columnas[c + 1] - 2f : float.MaxValue;
            bool nuevo = true;

            foreach (List<Trozo> linea in suyas)
            {
                string texto = string.Join(" ", linea.Where(p => p.X0 >= x0 && p.X0 < x1).Select(p => p.Texto)).Trim();

                if (texto.Length == 0 || texto.Contains('@'))
                {
                    continue;
                }

                // «(cel) 600…», «(casa) 924…»: un teléfono suyo.
                if (Regex.IsMatch(texto, @"^(\(\p{L}+\.?\)\s*)?\+?\d[\d .\-]+$"))
                {
                    if (contactos.Count == 0 || (nuevo && contactos[^1].Telefonos.Count > 0))
                    {
                        contactos.Add(("", new List<string>()));
                    }

                    if (NumeroNws(texto) is { Length: > 0 } numero)
                    {
                        contactos[^1].Telefonos.Add(numero);
                    }

                    nuevo = false;
                    continue;
                }

                string nombre = texto.TrimStart('*', ' ');
                bool sigue = !nuevo && !texto.StartsWith('*') && contactos[^1].Telefonos.Count == 0;

                if (sigue)
                {
                    // Un nombre largo, en dos líneas.
                    contactos[^1] = ((contactos[^1].Nombre + " " + nombre).Trim(), contactos[^1].Telefonos);
                }
                else
                {
                    contactos.Add((nombre, new List<string>()));
                }

                nuevo = false;
            }
        }

        return contactos;
    }
}
