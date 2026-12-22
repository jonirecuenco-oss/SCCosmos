#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SCCosmos.Sincro;

// ============================================================
// AÑOS DE LAS S-21 QUE SUBEN LOS ANCIANOS
//
// Para avisar en el formulario si a alguien le falta la tarjeta
// del año de servicio actual o la del anterior. Se mira por
// persona, juntando sus tarjetas de todos los archivos y grupos
// (cada año puede venir en un PDF distinto), como al importarlas
// en SCCosmos. Solo es un aviso: no impide enviar.
//
// Cada archivo se lee una vez con ConvertidorS21, en cuanto se
// sube, y se recuerda mientras no cambie. Se lee una copia, para
// que se pueda quitar el archivo mientras tanto.
// ============================================================

public static class ComprobacionS21
{
    // El año que se le pasa al lector: la tarjeta que sale con él no dice su año de servicio
    // (ni lo trae el nombre del archivo), como las de «Últimos 12 meses».
    private const int SinAnio = 1;

    // De un ZIP, como mucho (para que uno raro no llene el disco).
    private const int MaxPdfsZip = 2000;

    private const long MaxBytesZip = 500L * 1024 * 1024;

    // Un nombre «parecido» (0-100, ConvertidorContactos.Parecido): con un apellido de menos o una
    // letra cambiada, como vienen a veces las de un año sacadas de otro programa.
    private const int NombreParecido = 75;

    // De cada tarjeta, lo que hace falta para saber de quién es y de qué años (0: no lo dice).
    private sealed record Tarjeta(string Nombre, string Nacimiento, string Bautismo, string Sexo, int Anio, IReadOnlyList<int> SinDatos);

    private sealed record Archivo(string Tipo, string Nombre, IReadOnlyList<Tarjeta> Tarjetas);

    private static readonly object Cerrojo = new();

    // Ruta → tamaño y fecha del archivo leído, y sus tarjetas.
    private static readonly Dictionary<string, (long Tamano, DateTime Escrito, Lazy<IReadOnlyList<Tarjeta>> Tarjetas)> Leidos =
        new(StringComparer.OrdinalIgnoreCase);

    // Carpeta de la visita → su lectura (la que está en curso o la última) y por dónde va.
    private static readonly Dictionary<string, Task<List<Archivo>>> EnCurso = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, (int Leidos, int Total)> Progreso = new(StringComparer.OrdinalIgnoreCase);


    /// <summary>
    /// Los años de servicio cuyas S-21 hacen falta en una visita: el actual y el anterior (cada uno
    /// se nombra por el año en que acaba: 2027 va de septiembre de 2026 a agosto de 2027). En
    /// septiembre, el que empieza aún no tiene ningún informe: solo el anterior.
    /// </summary>
    public static int[] AniosEsperados(DateTime visita)
    {
        int actual = visita.Month >= 9 ? visita.Year + 1 : visita.Year;

        return visita.Month == 9 ? new[] { actual - 1 } : new[] { actual - 1, actual };
    }


    /// <summary>
    /// El formulario, con el aviso de los años de las S-21: el servidor pregunta aquí y cada S-21
    /// que llega se lee ya, aparte.
    /// </summary>
    public static void Conectar(ServidorProgramaWeb servidor)
    {
        servidor.AniosS21 = async (carpeta, esperados, espera, token) =>
            (await ResumenAsync(carpeta, esperados, espera, token).ConfigureAwait(false)).ToJsonString();
        servidor.S21Subida = ruta => Task.Run(() => Leer(ruta));
    }


    /// <summary>Lee una S-21 recién subida, para tener ya sus años cuando la página los pida.</summary>
    public static void Leer(string ruta)
    {
        try
        {
            Tarjetas(ruta);
        }
        catch
        {
        }
    }


    /// <summary>
    /// Para la página: los años de cada S-21 subida a la carpeta de la visita y, por persona, cuáles
    /// de los esperados le faltan. Si al cabo de «espera» aún se están leyendo, por dónde va
    /// ({"listo":false,"leidos":3,"total":40}), y la página vuelve a preguntar.
    /// </summary>
    public static async Task<JsonObject> ResumenAsync(string carpeta, IReadOnlyCollection<int> esperados, TimeSpan espera, CancellationToken token)
    {
        Task<List<Archivo>> lectura = Empezar(carpeta);

        if (!lectura.IsCompleted)
        {
            await Task.WhenAny(lectura, Task.Delay(espera, token)).ConfigureAwait(false);
        }

        if (!lectura.IsCompleted)
        {
            var (leidos, total) = Progreso.TryGetValue(carpeta, out var progreso) ? progreso : (0, 0);

            return new JsonObject { ["listo"] = false, ["leidos"] = leidos, ["total"] = total };
        }

        List<Archivo> archivos;

        try
        {
            archivos = await lectura.ConfigureAwait(false);
        }
        catch
        {
            archivos = new List<Archivo>();
        }

        return Resumen(archivos, esperados);
    }


    // La lectura de la carpeta: la que está en curso o, si no hay, una nueva (lo ya leído no se vuelve a leer).
    private static Task<List<Archivo>> Empezar(string carpeta)
    {
        lock (Cerrojo)
        {
            if (!EnCurso.TryGetValue(carpeta, out var lectura) || lectura.IsCompleted)
            {
                lectura = Task.Run(() => LeerCarpeta(carpeta));
                EnCurso[carpeta] = lectura;
            }

            return lectura;
        }
    }


    // Todas las S-21 subidas a la carpeta (sus grupos). Si mientras se leen suben o quitan alguna,
    // se vuelve a mirar.
    private static List<Archivo> LeerCarpeta(string carpeta)
    {
        for (int vuelta = 1; ; vuelta++)
        {
            var subidas = Subidas(carpeta);
            var archivos = new List<Archivo>();

            for (int i = 0; i < subidas.Count; i++)
            {
                Progreso[carpeta] = (i, subidas.Count);

                if (Tarjetas(subidas[i].Ruta) is { } tarjetas)
                {
                    archivos.Add(new Archivo(subidas[i].Tipo, subidas[i].Nombre, tarjetas));
                }
            }

            Progreso[carpeta] = (subidas.Count, subidas.Count);

            if (vuelta >= 5 || Subidas(carpeta).SequenceEqual(subidas))
            {
                Olvidar(carpeta, subidas);

                return archivos;
            }
        }
    }


    private static List<(string Tipo, string Nombre, string Ruta)> Subidas(string carpeta) =>
        ArchivosProgramaWeb.Subidos(carpeta)
            .Where(s => s.Tipo.StartsWith("s21", StringComparison.Ordinal))
            .Select(s => (s.Tipo, s.Nombre, Path.GetFullPath(Path.Combine(carpeta, ArchivosProgramaWeb.Carpeta(s.Tipo)!, s.Nombre))))
            .ToList();


    // Las tarjetas de un archivo, las ya leídas si no ha cambiado; null si ya no está.
    private static IReadOnlyList<Tarjeta>? Tarjetas(string ruta)
    {
        ruta = Path.GetFullPath(ruta);

        var info = new FileInfo(ruta);

        if (!info.Exists)
        {
            return null;
        }

        Lazy<IReadOnlyList<Tarjeta>> lectura;

        lock (Cerrojo)
        {
            if (!Leidos.TryGetValue(ruta, out var leido)
                || leido.Tamano != info.Length
                || leido.Escrito != info.LastWriteTimeUtc)
            {
                leido = (info.Length, info.LastWriteTimeUtc, new Lazy<IReadOnlyList<Tarjeta>>(() => LeerTarjetas(ruta)));
                Leidos[ruta] = leido;
            }

            lectura = leido.Tarjetas;
        }

        return lectura.Value;
    }


    // Lee una copia con el mismo nombre (el año puede venir en él) y, de un ZIP (así descarga
    // JW Hub varias tarjetas), cada PDF que trae. Lo demás, o lo que no se puede leer, sin tarjetas.
    private static IReadOnlyList<Tarjeta> LeerTarjetas(string ruta)
    {
        string extension = Path.GetExtension(ruta).ToLowerInvariant();

        if (extension is not (".pdf" or ".zip"))
        {
            return Array.Empty<Tarjeta>();
        }

        string carpetaCopia = Path.Combine(Path.GetTempPath(), "sccosmos_anios_s21_" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(carpetaCopia);

            string copia = Path.Combine(carpetaCopia, Path.GetFileName(ruta));

            using (var origen = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var destino = File.Create(copia))
            {
                origen.CopyTo(destino);
            }

            if (extension == ".pdf")
            {
                return LeerPdf(copia);
            }

            var tarjetas = new List<Tarjeta>();
            long descomprimidos = 0;
            int pdfs = 0;

            using (ZipArchive zip = ZipFile.OpenRead(copia))
            {
                foreach (ZipArchiveEntry entrada in zip.Entries)
                {
                    // Solo el nombre (sin carpetas) y solo los PDF; sin las copias ocultas que añade el Mac.
                    string? nombre = ArchivosProgramaWeb.NombreSeguro(entrada.Name);

                    if (nombre is null
                        || !nombre.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                        || entrada.FullName.Contains("__MACOSX", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    descomprimidos += entrada.Length;

                    if (++pdfs > MaxPdfsZip || descomprimidos > MaxBytesZip)
                    {
                        break;
                    }

                    string pdf = Path.Combine(carpetaCopia, pdfs.ToString(CultureInfo.InvariantCulture), nombre);

                    Directory.CreateDirectory(Path.GetDirectoryName(pdf)!);
                    entrada.ExtractToFile(pdf);
                    tarjetas.AddRange(LeerPdf(pdf));
                    File.Delete(pdf);
                }
            }

            return tarjetas;
        }
        catch
        {
            return Array.Empty<Tarjeta>();
        }
        finally
        {
            try
            {
                Directory.Delete(carpetaCopia, true);
            }
            catch
            {
            }
        }
    }


    private static IReadOnlyList<Tarjeta> LeerPdf(string ruta)
    {
        try
        {
            return ConvertidorS21.ConvertirArchivo(ruta, SinAnio)
                .Select(t => new Tarjeta(
                    t.Nombre ?? "",
                    t.FechaNacimiento ?? "",
                    t.FechaBautismo ?? "",
                    t.Sexo ?? "",
                    Anio(t.AnioServicio),
                    t.AniosSinDatos.Select(Anio).Where(a => a > 0).ToList()))
                .ToList();
        }
        catch
        {
            return Array.Empty<Tarjeta>();
        }
    }


    // «2026» → 2026; 0 si la tarjeta no dice su año.
    private static int Anio(string? texto) =>
        int.TryParse(Regex.Match(texto ?? "", @"\d{4}").Value, out int anio) ? anio : 0;


    // Lo leído de archivos que ya no están en la carpeta, fuera.
    private static void Olvidar(string carpeta, List<(string Tipo, string Nombre, string Ruta)> subidas)
    {
        string dentro = Path.GetFullPath(carpeta).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var siguen = new HashSet<string>(subidas.Select(s => s.Ruta), StringComparer.OrdinalIgnoreCase);

        lock (Cerrojo)
        {
            foreach (string ruta in Leidos.Keys.Where(r => r.StartsWith(dentro, StringComparison.OrdinalIgnoreCase) && !siguen.Contains(r)).ToList())
            {
                Leidos.Remove(ruta);
            }
        }
    }


    // Los años de cada archivo y, por persona, los esperados que no tiene.
    private static JsonObject Resumen(List<Archivo> archivos, IReadOnlyCollection<int> esperados)
    {
        static IEnumerable<int> Anios(IEnumerable<Tarjeta> tarjetas) =>
            tarjetas.SelectMany(t => t.SinDatos.Append(t.Anio)).Where(a => a > 0).Distinct().OrderBy(a => a);

        var lista = new JsonArray();

        foreach (var archivo in archivos)
        {
            lista.Add(new JsonObject
            {
                ["tipo"] = archivo.Tipo,
                ["nombre"] = archivo.Nombre,
                ["tarjetas"] = archivo.Tarjetas.Count,
                ["sinAnio"] = archivo.Tarjetas.Count(t => t.Anio == 0),
                ["anios"] = Numeros(Anios(archivo.Tarjetas)),
            });
        }

        var personas = Personas(archivos.SelectMany(a => a.Tarjetas));
        var faltan = new List<(string Nombre, List<int> Anios)>();
        int sinComprobar = 0;

        foreach (var persona in personas)
        {
            var tiene = Anios(persona).ToHashSet();
            var falta = esperados.Where(a => !tiene.Contains(a)).Distinct().OrderBy(a => a).ToList();

            if (falta.Count == 0)
            {
                continue;
            }

            // Si alguna de sus tarjetas no dice el año, puede ser la que falta: no se sabe.
            if (persona.Any(t => t.Anio == 0))
            {
                sinComprobar++;
                continue;
            }

            string nombre = persona[0].Nombre.Trim();

            faltan.Add((nombre.Length > 0 ? nombre : "(sin nombre)", falta));
        }

        return new JsonObject
        {
            ["listo"] = true,
            ["archivos"] = lista,
            ["personas"] = personas.Count,
            ["sinComprobar"] = sinComprobar,
            ["faltan"] = new JsonArray(faltan
                .OrderBy(f => f.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .Select(f => (JsonNode?)new JsonObject { ["nombre"] = f.Nombre, ["anios"] = Numeros(f.Anios) })
                .ToArray()),
        };
    }


    private static JsonArray Numeros(IEnumerable<int> numeros) =>
        new(numeros.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray());


    // Las tarjetas, por persona, como al importarlas (SyncJsonWindow.AgruparTarjetas): con el mismo
    // nombre o, si son de años distintos y las fechas y el sexo encajan, con el nombre escrito de
    // otra forma (puntuación, tildes, orden…). Para el aviso, que no cambia ningún dato, también con
    // un nombre parecido si tienen la misma fecha de nacimiento o de bautismo.
    private static List<List<Tarjeta>> Personas(IEnumerable<Tarjeta> tarjetas)
    {
        var personas = new List<List<Tarjeta>>();

        foreach (var tarjeta in tarjetas)
        {
            string nombre = tarjeta.Nombre.Trim();

            var persona = nombre.Length == 0 ? null : personas.FirstOrDefault(p =>
                p.Any(o => string.Equals(o.Nombre.Trim(), nombre, StringComparison.OrdinalIgnoreCase))
                || (p.All(o => o.Anio != tarjeta.Anio)
                    && p.Any(o => Encajan(o, tarjeta)
                                  && (NombresPersona.Equivalentes(o.Nombre, nombre)
                                      || (MismaFecha(o, tarjeta)
                                          && ConvertidorContactos.Parecido(NombresPersona.Clave(o.Nombre), NombresPersona.Clave(nombre)) >= NombreParecido)))));

            if (persona != null)
            {
                persona.Add(tarjeta);
            }
            else
            {
                personas.Add(new List<Tarjeta> { tarjeta });
            }
        }

        return personas;
    }


    // La misma fecha de nacimiento o de bautismo, escrita en las dos.
    private static bool MismaFecha(Tarjeta a, Tarjeta b)
    {
        static bool Igual(string x, string y) => x.Trim().Length > 0 && string.Equals(x.Trim(), y.Trim(), StringComparison.Ordinal);

        return Igual(a.Nacimiento, b.Nacimiento) || Igual(a.Bautismo, b.Bautismo);
    }


    // ¿Las fechas y el sexo pueden ser de la misma persona? Lo que falta no lo descarta.
    private static bool Encajan(Tarjeta a, Tarjeta b) =>
        NombresPersona.FechasCompatibles(a.Nacimiento, b.Nacimiento)
        && NombresPersona.FechasCompatibles(a.Bautismo, b.Bautismo)
        && (a.Sexo.Trim().Length == 0
            || b.Sexo.Trim().Length == 0
            || string.Equals(a.Sexo.Trim(), b.Sexo.Trim(), StringComparison.OrdinalIgnoreCase));
}
