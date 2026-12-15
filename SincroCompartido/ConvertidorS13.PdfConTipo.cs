using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SCCosmos.Sincro;

// ============================================================
// S-13 EN PDF CON LA COLUMNA «TIPO» (una hoja de cálculo de Google impresa)
//
// Cada territorio ocupa dos renglones: arriba, la zona y los nombres; abajo,
// el código y, de cada asignación, la fecha en que se asignó, la fecha en que
// se completó y el tipo de salida («Mañana», «Finde»…), que no se guarda.
//
// Las asignaciones que no caben a lo ancho siguen en otras páginas, sin el
// código: las de la página N, en la N + las que ocupa la hoja a lo alto.
//
// Da todas las asignaciones (un registro por cada una), como el Excel.
// ============================================================

public static partial class ConvertidorS13
{
    private sealed class BloqueConTipo
    {
        public float Inicio;
        public float Completo;
        public float Tipo;
        public float Fin;
    }

    private sealed class PaginaConTipo
    {
        public int Numero;
        public float YCabecera;
        public List<PalabraPdf> Palabras = new();
        public List<BloqueConTipo> Bloques = new();
        public List<PalabraPdf> Codigos = new();
    }


    // paginas: las palabras de cada página del PDF (1…), con su ancho. Null si no es este formato.
    private static List<TerritorioS13> LeerRegistroConTipo(
        IReadOnlyList<(int Numero, float Ancho, List<PalabraPdf> Palabras)> paginas,
        int total)
    {
        var conTipo = paginas
            .Select(p => PaginaDeRegistroConTipo(p.Numero, p.Ancho, p.Palabras))
            .Where(p => p is not null)
            .ToList();

        var principales = conTipo.Where(p => p.Codigos.Count > 0).ToList();

        if (principales.Count == 0)
        {
            return null;
        }

        var continuaciones = conTipo.Where(p => p.Codigos.Count == 0).ToList();
        int salto = SaltoDeContinuacion(principales, continuaciones, total);
        var resultado = new List<TerritorioS13>();
        int conNombre = 0;

        foreach (PaginaConTipo pagina in principales)
        {
            float alto = AltoDeTerritorio(pagina.Codigos);
            float izquierda = pagina.Bloques[0].Inicio;

            // La propia página y, si las hay, las que siguen a lo ancho.
            var hojas = new List<PaginaConTipo> { pagina };

            for (int n = pagina.Numero + salto; salto > 0 && n <= total; n += salto)
            {
                if (continuaciones.FirstOrDefault(c => c.Numero == n) is { } siguiente)
                {
                    hojas.Add(siguiente);
                }
            }

            foreach (PalabraPdf codigo in pagina.Codigos)
            {
                float y = codigo.CentroY;
                bool EnNombres(PalabraPdf p) => p.CentroY >= y - alto * 0.75f && p.CentroY < y - alto * 0.22f;
                bool EnFechas(PalabraPdf p) => Math.Abs(p.CentroY - y) <= alto * 0.22f;

                string zona = UnirPalabras(pagina.Palabras.Where(p => EnNombres(p) && p.CentroX < izquierda && !EsFecha(p.Texto) && Regex.IsMatch(p.Texto, @"\p{L}")));
                string ultima = pagina.Palabras
                    .Where(p => EnFechas(p) && p.CentroX < izquierda && !ReferenceEquals(p, codigo) && EsFecha(p.Texto))
                    .Select(p => NormalizarFecha(p.Texto))
                    .FirstOrDefault() ?? "";

                int antes = resultado.Count;

                foreach (PaginaConTipo hoja in hojas)
                {
                    foreach (BloqueConTipo bloque in hoja.Bloques)
                    {
                        var suyas = hoja.Palabras.Where(p => p.CentroX >= bloque.Inicio && p.CentroX < bloque.Fin).ToList();
                        string nombre = UnirPalabras(suyas.Where(p => EnNombres(p) && Regex.IsMatch(p.Texto, @"\p{L}")));
                        var fechas = suyas.Where(p => EnFechas(p) && EsFecha(p.Texto)).ToList();
                        string asignado = fechas.Where(p => p.CentroX < bloque.Completo).Select(p => NormalizarFecha(p.Texto)).FirstOrDefault() ?? "";
                        string completado = fechas.Where(p => p.CentroX >= bloque.Completo).Select(p => NormalizarFecha(p.Texto)).FirstOrDefault() ?? "";

                        if (nombre.Length == 0 && asignado.Length == 0 && completado.Length == 0)
                        {
                            continue;
                        }

                        conNombre += nombre.Length > 0 ? 1 : 0;
                        resultado.Add(new TerritorioS13
                        {
                            Nombre = codigo.Texto,
                            Localidad = zona,
                            UltimaFechaCompletado = ultima,
                            AsignadoA = nombre,
                            FechaAsignado = asignado,
                            FechaCompletado = completado
                        });
                    }
                }

                // Sin ninguna asignación también cuenta: el territorio existe.
                if (resultado.Count == antes)
                {
                    resultado.Add(new TerritorioS13 { Nombre = codigo.Texto, Localidad = zona, UltimaFechaCompletado = ultima });
                }
            }
        }

        // Con los nombres en otro sitio (en el mismo renglón que las fechas), no es este reparto.
        return conNombre > 0 ? resultado : null;
    }


    private static string UnirPalabras(IEnumerable<PalabraPdf> palabras) =>
        string.Join(" ", palabras.OrderBy(p => p.X0).Select(p => p.Texto));


    // Su cabecera: «Asignado a» y, debajo, «Fecha en que se asignó · Fecha en que se completó · Tipo»,
    // una vez por asignación.
    private static PaginaConTipo PaginaDeRegistroConTipo(int numero, float ancho, List<PalabraPdf> enteras)
    {
        // Lo que se sale de la página (el título de la hoja, en las que siguen a lo ancho) no se ve.
        List<PalabraPdf> palabras = Trocear(enteras).Where(p => p.X1 > 0 && p.X0 < ancho).ToList();
        var tipos = palabras.Where(p => Plano(p.Texto).Trim('.', ':') == "tipo").OrderBy(p => p.CentroY).ToList();

        if (tipos.Count == 0
            || !palabras.Any(p => Plano(p.Texto) == "asignado" && p.CentroY < tipos[0].CentroY + 2f && p.CentroY > tipos[0].CentroY - 45f))
        {
            return null;
        }

        float yTipo = tipos[0].CentroY;
        tipos = tipos.Where(p => Math.Abs(p.CentroY - yTipo) <= 3f).OrderBy(p => p.X0).ToList();

        var fechas = palabras
            .Where(p => Plano(p.Texto) == "fecha" && Math.Abs(p.CentroY - yTipo) <= 16f)
            .OrderBy(p => p.X0)
            .ToList();
        var bloques = new List<BloqueConTipo>();
        float desde = float.MinValue;

        foreach (PalabraPdf tipo in tipos)
        {
            // Las dos últimas antes de «Tipo»: se asignó y se completó (la de «Última fecha» va antes).
            var suyas = fechas.Where(f => f.X0 > desde && f.X0 < tipo.X0).ToList();
            desde = tipo.X1;

            if (suyas.Count >= 2)
            {
                bloques.Add(new BloqueConTipo { Inicio = suyas[^2].X0 - 6f, Completo = suyas[^1].X0 - 3f, Tipo = tipo.X0 });
            }
        }

        if (bloques.Count == 0)
        {
            return null;
        }

        for (int i = 0; i < bloques.Count; i++)
        {
            bloques[i].Fin = i + 1 < bloques.Count ? bloques[i + 1].Inicio : ancho;
        }

        // Acaba donde su último renglón («se asignó», «completó»).
        float yCabecera = palabras
            .Where(p => p.CentroY >= yTipo - 2f && p.CentroY <= yTipo + 16f && Plano(p.Texto).Trim('*') is "asigno" or "completo")
            .Select(p => p.CentroY)
            .DefaultIfEmpty(yTipo)
            .Max();

        return new PaginaConTipo
        {
            Numero = numero,
            YCabecera = yTipo,
            Palabras = palabras.Where(p => p.CentroY > yCabecera + 2f).ToList(),
            Bloques = bloques,
            Codigos = palabras
                .Where(p => p.CentroY > yCabecera + 2f && p.CentroX < bloques[0].Inicio && NumeroTerritorio.IsMatch(p.Texto) && Regex.IsMatch(p.Texto, @"\d"))
                .OrderBy(p => p.CentroY)
                .ToList()
        };
    }


    // Cuántas páginas más adelante sigue cada una a lo ancho: el salto con el que cada página sin
    // códigos cae sobre una con códigos y la cabecera a la misma altura. 0 si no hay o no cuadra.
    private static int SaltoDeContinuacion(
        List<PaginaConTipo> principales,
        List<PaginaConTipo> continuaciones,
        int total)
    {
        if (continuaciones.Count == 0)
        {
            return 0;
        }

        return Enumerable.Range(principales.Max(p => p.Numero), Math.Max(0, total - principales.Max(p => p.Numero)))
            .Where(salto => total % salto == 0)
            .FirstOrDefault(salto => continuaciones.All(c => principales.Any(p =>
                (c.Numero - p.Numero) % salto == 0 && c.Numero > p.Numero && Math.Abs(c.YCabecera - p.YCabecera) <= 4f)));
    }


    // Lo que hay de un código al siguiente (los saltos entre zonas son mayores: el de en medio).
    private static float AltoDeTerritorio(List<PalabraPdf> codigos)
    {
        var saltos = codigos.Zip(codigos.Skip(1), (a, b) => b.CentroY - a.CentroY).Where(s => s > 5f).OrderBy(s => s).ToList();

        return saltos.Count > 0 ? saltos[saltos.Count / 2] : 30f;
    }


    // Palabra a palabra: una fecha y el tipo («29/10/2026 Mañana») pueden venir juntos, por lo poco
    // que los separa.
    private static IEnumerable<PalabraPdf> Trocear(IEnumerable<PalabraPdf> palabras)
    {
        foreach (PalabraPdf palabra in palabras)
        {
            float porLetra = (palabra.X1 - palabra.X0) / Math.Max(1, palabra.Texto.Length);

            foreach (Match trozo in Regex.Matches(palabra.Texto, @"\d{1,2}/\d{1,2}/\d{2,4}|[^\s]+?(?=\d{1,2}/\d{1,2}/\d{2,4}|\s|$)"))
            {
                yield return new PalabraPdf
                {
                    Texto = trozo.Value,
                    X0 = palabra.X0 + porLetra * trozo.Index,
                    X1 = palabra.X0 + porLetra * (trozo.Index + trozo.Length),
                    Y0 = palabra.Y0,
                    Y1 = palabra.Y1
                };
            }
        }
    }
}
