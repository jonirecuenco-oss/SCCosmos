#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SCCosmos.Sincro;

/// <summary>
/// Los Excel (.xls) y Word (.doc) de Office 97-2003, leídos directamente (sin Office): el
/// archivo «compuesto» que los guarda, las hojas del Excel con sus celdas y el texto del
/// Word con sus tablas. Los protegidos con contraseña y los anteriores a 1997, no.
/// </summary>
public static partial class ConvertidorContactos
{
    private static ushort U16(byte[] d, int p) => BitConverter.ToUInt16(d, p);

    private static int I32(byte[] d, int p) => BitConverter.ToInt32(d, p);

    private static uint U32(byte[] d, int p) => BitConverter.ToUInt32(d, p);


    // ================================================================
    // EL ARCHIVO COMPUESTO (un pequeño sistema de archivos dentro del archivo)
    // ================================================================

    /// <summary>Los flujos con esos nombres que cuelgan de la raíz del archivo compuesto.</summary>
    private static Dictionary<string, byte[]> LeerCompuesto(byte[] datos, params string[] nombres)
    {
        if (datos.Length < 512 || BitConverter.ToUInt64(datos, 0) != 0xE11AB1A1E011CFD0)
        {
            throw new InvalidDataException("No es un archivo de Office 97-2003.");
        }

        int tamSector = 1 << U16(datos, 0x1E);
        int tamMini = 1 << U16(datos, 0x20);
        int sectoresDeFat = I32(datos, 0x2C);
        uint primerDirectorio = U32(datos, 0x30);
        uint corteMini = U32(datos, 0x38);
        uint primerMiniFat = U32(datos, 0x3C);
        uint primerDifat = U32(datos, 0x44);
        const uint FinDeCadena = 0xFFFFFFFA;

        if (tamSector is not (512 or 4096) || tamMini != 64)
        {
            throw new InvalidDataException("El archivo de Office 97-2003 está dañado.");
        }

        int Posicion(uint sector)
        {
            long posicion = (sector + 1L) * tamSector;
            return posicion < datos.Length ? (int)posicion : throw new InvalidDataException("El archivo de Office 97-2003 está cortado o dañado.");
        }

        // Dónde está la FAT: 109 sectores en la cabecera y el resto en la cadena DIFAT.
        var sectoresFat = new List<uint>();

        for (int i = 0; i < 109 && sectoresFat.Count < sectoresDeFat; i++)
        {
            sectoresFat.Add(U32(datos, 0x4C + i * 4));
        }

        uint difat = primerDifat;

        for (int vueltas = 0; sectoresFat.Count < sectoresDeFat && difat < FinDeCadena && vueltas < 100000; vueltas++)
        {
            int inicio = Posicion(difat);
            int porSector = tamSector / 4 - 1;

            for (int i = 0; i < porSector && sectoresFat.Count < sectoresDeFat; i++)
            {
                sectoresFat.Add(U32(datos, inicio + i * 4));
            }

            difat = U32(datos, inicio + porSector * 4);
        }

        var fat = new uint[sectoresFat.Count * tamSector / 4];

        for (int s = 0; s < sectoresFat.Count; s++)
        {
            int inicio = Posicion(sectoresFat[s]);
            Buffer.BlockCopy(datos, inicio, fat, s * tamSector, Math.Min(tamSector, datos.Length - inicio));
        }

        // Una cadena de sectores (o de minisectores dentro del miniflujo).
        byte[] Cadena(byte[] origen, uint[] tabla, int tam, Func<uint, int> donde, uint primero, long largo)
        {
            using var salida = new MemoryStream();
            uint sector = primero;

            for (int vueltas = 0; sector < FinDeCadena && (largo < 0 || salida.Length < largo); vueltas++)
            {
                if (vueltas > tabla.Length)
                {
                    throw new InvalidDataException("El archivo de Office 97-2003 está dañado.");
                }

                int inicio = donde(sector);
                salida.Write(origen, inicio, Math.Min(tam, origen.Length - inicio));
                sector = sector < tabla.Length ? tabla[sector] : FinDeCadena;
            }

            byte[] bytes = salida.ToArray();
            return largo >= 0 && bytes.Length > largo ? bytes[..(int)largo] : bytes;
        }

        byte[] directorio = Cadena(datos, fat, tamSector, Posicion, primerDirectorio, -1);
        int entradas = directorio.Length / 128;

        long Tamano(int entrada) => tamSector == 512 ? U32(directorio, entrada * 128 + 0x78) : BitConverter.ToInt64(directorio, entrada * 128 + 0x78);

        // El miniflujo (los flujos pequeños van dentro) lo guarda la raíz.
        byte[] miniflujo = Cadena(datos, fat, tamSector, Posicion, U32(directorio, 0x74), Tamano(0));
        byte[] bytesMiniFat = Cadena(datos, fat, tamSector, Posicion, primerMiniFat, -1);
        var miniFat = new uint[bytesMiniFat.Length / 4];
        Buffer.BlockCopy(bytesMiniFat, 0, miniFat, 0, miniFat.Length * 4);

        int PosicionMini(uint sector)
        {
            long posicion = (long)sector * tamMini;
            return posicion < miniflujo.Length ? (int)posicion : throw new InvalidDataException("El archivo de Office 97-2003 está dañado.");
        }

        // Los hijos de la raíz (un árbol por hermanos izquierdo y derecho).
        var flujos = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var pendientes = new Stack<uint>();
        var vistas = new HashSet<uint>();
        pendientes.Push(U32(directorio, 0x4C));

        while (pendientes.Count > 0)
        {
            uint id = pendientes.Pop();

            if (id >= entradas || !vistas.Add(id))
            {
                continue;
            }

            int e = (int)id * 128;
            pendientes.Push(U32(directorio, e + 0x44));
            pendientes.Push(U32(directorio, e + 0x48));

            int largoNombre = Math.Clamp((int)U16(directorio, e + 0x40), 2, 64);
            string nombre = Encoding.Unicode.GetString(directorio, e, largoNombre - 2);

            if (directorio[e + 0x42] != 2 || !nombres.Contains(nombre, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            long largo = Tamano((int)id);
            uint inicio = U32(directorio, e + 0x74);

            flujos[nombre] = largo < corteMini
                ? Cadena(miniflujo, miniFat, tamMini, PosicionMini, inicio, largo)
                : Cadena(datos, fat, tamSector, Posicion, inicio, largo);
        }

        return flujos;
    }

    // Un archivo antiguo dañado no debe dar un error raro: se dice qué pasa.
    private static List<Tabla> Antiguo(string tipo, Func<List<Tabla>> leer)
    {
        try
        {
            return leer();
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException)
        {
            throw new InvalidDataException($"El {tipo} está dañado o tiene algo que no se entiende. Ábrelo y guárdalo de nuevo.", ex);
        }
    }


    // ================================================================
    // EXCEL 97-2003 (.xls)
    // ================================================================

    private static List<Tabla> LeerXls(string ruta) => Antiguo("Excel", () =>
    {
        Dictionary<string, byte[]> flujos = LeerCompuesto(File.ReadAllBytes(ruta), "Workbook", "Book");

        if (!flujos.TryGetValue("Workbook", out byte[]? libro))
        {
            throw new NotSupportedException(flujos.ContainsKey("Book")
                ? "Es un Excel de antes de 1997: ábrelo y guárdalo como .xlsx."
                : "No es un Excel (.xls).");
        }

        // Los registros: tipo (2 bytes), largo (2) y sus datos.
        var registros = new List<(int Tipo, int Inicio, int Largo)>();
        var porPosicion = new Dictionary<int, int>();

        for (int p = 0; p + 4 <= libro.Length;)
        {
            int largo = U16(libro, p + 2);

            if (p + 4 + largo > libro.Length)
            {
                break;
            }

            porPosicion[p] = registros.Count;
            registros.Add((U16(libro, p), p + 4, largo));
            p += 4 + largo;
        }

        // Lo general del libro (hasta su primer EOF): las hojas y la tabla de textos.
        var hojas = new List<(int Posicion, string Nombre)>();
        var trozosTextos = new List<(int Inicio, int Largo)>();

        for (int i = 0; i < registros.Count && registros[i].Tipo != 0x000A; i++)
        {
            (int tipo, int inicio, int largo) = registros[i];

            if (tipo == 0x002F)
            {
                throw new NotSupportedException("El Excel está protegido con contraseña: quítasela y guárdalo de nuevo.");
            }

            if (tipo == 0x0085 && largo >= 8 && libro[inicio + 5] == 0)
            {
                // BoundSheet8: dónde empieza la hoja, y su nombre (solo las hojas de cálculo).
                int cch = libro[inicio + 6];
                bool anchos = (libro[inicio + 7] & 1) != 0;
                string nombre = anchos
                    ? Encoding.Unicode.GetString(libro, inicio + 8, Math.Min(cch * 2, largo - 8))
                    : Encoding.Latin1.GetString(libro, inicio + 8, Math.Min(cch, largo - 8));
                hojas.Add((I32(libro, inicio), nombre));
            }
            else if (tipo == 0x00FC)
            {
                trozosTextos.Add((inicio, largo));

                for (int j = i + 1; j < registros.Count && registros[j].Tipo == 0x003C; j++)
                {
                    trozosTextos.Add((registros[j].Inicio, registros[j].Largo));
                }
            }
        }

        List<string> textos = TextosDelLibro(libro, trozosTextos);
        var tablas = new List<Tabla>();

        foreach ((int posicion, string nombre) in hojas)
        {
            if (!porPosicion.TryGetValue(posicion, out int primero))
            {
                continue;
            }

            var celdas = new SortedDictionary<int, SortedDictionary<int, string>>();

            void Poner(int fila, int columna, string valor)
            {
                if (valor.Trim().Length == 0)
                {
                    return;
                }

                if (!celdas.TryGetValue(fila, out SortedDictionary<int, string>? deLaFila))
                {
                    celdas[fila] = deLaFila = new SortedDictionary<int, string>();
                }

                deLaFila[columna] = valor.Trim();
            }

            (int Fila, int Columna)? formulaConTexto = null;

            for (int i = primero + 1; i < registros.Count && registros[i].Tipo != 0x000A; i++)
            {
                (int tipo, int d, int largo) = registros[i];

                switch (tipo)
                {
                    case 0x00FD when largo >= 10:   // LabelSst
                        int indice = I32(libro, d + 6);
                        Poner(U16(libro, d), U16(libro, d + 2), indice >= 0 && indice < textos.Count ? textos[indice] : "");
                        break;
                    case 0x0204 or 0x00D6 when largo >= 9:   // Label, RString
                        Poner(U16(libro, d), U16(libro, d + 2), TextoXls(libro, d + 6, d + largo));
                        break;
                    case 0x0203 when largo >= 14:   // Number
                        Poner(U16(libro, d), U16(libro, d + 2), NumeroXls(BitConverter.ToDouble(libro, d + 6)));
                        break;
                    case 0x027E when largo >= 10:   // RK
                        Poner(U16(libro, d), U16(libro, d + 2), NumeroXls(Rk(U32(libro, d + 6))));
                        break;
                    case 0x00BD when largo >= 6:   // MulRk: varias RK seguidas en la fila
                        for (int k = 0; k < (largo - 6) / 6; k++)
                        {
                            Poner(U16(libro, d), U16(libro, d + 2) + k, NumeroXls(Rk(U32(libro, d + 4 + k * 6 + 2))));
                        }

                        break;
                    case 0x0006 when largo >= 14:   // Formula: el resultado guardado
                        formulaConTexto = null;

                        if (U16(libro, d + 12) != 0xFFFF)
                        {
                            Poner(U16(libro, d), U16(libro, d + 2), NumeroXls(BitConverter.ToDouble(libro, d + 6)));
                        }
                        else if (libro[d + 6] == 0)
                        {
                            formulaConTexto = (U16(libro, d), U16(libro, d + 2));
                        }

                        break;
                    case 0x0207 when formulaConTexto is { } celda:   // String: el texto de la fórmula anterior
                        Poner(celda.Fila, celda.Columna, TextoXls(libro, d, d + largo));
                        formulaConTexto = null;
                        break;
                }
            }

            int ancho = celdas.Count == 0 ? 0 : celdas.Values.Max(f => f.Keys.Max()) + 1;

            tablas.Add(new Tabla
            {
                Nombre = nombre,
                Filas = celdas.Values
                    .Select(f => Enumerable.Range(0, ancho).Select(c => f.TryGetValue(c, out string? valor) ? valor : "").ToArray())
                    .ToList()
            });
        }

        return tablas;
    });

    // Un número con cifras de teléfono, sin «.0» ni notación científica.
    private static string NumeroXls(double valor) =>
        Math.Abs(valor - Math.Round(valor)) < 1e-9 && Math.Abs(valor) < 1e15
            ? Math.Round(valor).ToString("0", CultureInfo.InvariantCulture)
            : valor.ToString("G15", CultureInfo.InvariantCulture);

    // Un RK: un entero o un decimal recortado, quizá multiplicado por 100.
    private static double Rk(uint rk)
    {
        double valor = (rk & 0x02) != 0
            ? (int)rk >> 2
            : BitConverter.Int64BitsToDouble((long)(rk & 0xFFFFFFFC) << 32);

        return (rk & 0x01) != 0 ? valor / 100 : valor;
    }

    // XLUnicodeString: largo (2), si son de dos bytes (1) y las letras.
    private static string TextoXls(byte[] d, int p, int fin)
    {
        if (p + 3 > fin)
        {
            return "";
        }

        int cch = U16(d, p);
        bool anchos = (d[p + 2] & 1) != 0;

        return anchos
            ? Encoding.Unicode.GetString(d, p + 3, Math.Min(cch * 2, (fin - p - 3) / 2 * 2))
            : Encoding.Latin1.GetString(d, p + 3, Math.Min(cch, fin - p - 3));
    }

    /// <summary>
    /// La tabla de textos del libro (SST), que sigue en registros CONTINUE: un texto partido
    /// entre dos sigue en el siguiente tras un byte que dice si sus letras son de uno o de
    /// dos bytes.
    /// </summary>
    private static List<string> TextosDelLibro(byte[] libro, List<(int Inicio, int Largo)> trozos)
    {
        var textos = new List<string>();

        if (trozos.Count == 0 || trozos[0].Largo < 8)
        {
            return textos;
        }

        int t = 0;
        int pos = trozos[0].Inicio + 8;
        int fin = trozos[0].Inicio + trozos[0].Largo;
        int unicos = I32(libro, trozos[0].Inicio + 4);

        for (int i = 0; i < unicos; i++)
        {
            if (pos + 3 > fin)
            {
                break;
            }

            int cch = U16(libro, pos);
            byte opciones = libro[pos + 2];
            pos += 3;
            int formatos = 0;
            int fonetica = 0;

            if ((opciones & 0x08) != 0)
            {
                formatos = U16(libro, pos);
                pos += 2;
            }

            if ((opciones & 0x04) != 0)
            {
                fonetica = I32(libro, pos);
                pos += 4;
            }

            var texto = new StringBuilder(cch);
            int faltan = cch;

            while (true)
            {
                bool anchos = (opciones & 0x01) != 0;
                int caben = Math.Min(anchos ? (fin - pos) / 2 : fin - pos, faltan);
                texto.Append(anchos ? Encoding.Unicode.GetString(libro, pos, caben * 2) : Encoding.Latin1.GetString(libro, pos, caben));
                pos += anchos ? caben * 2 : caben;
                faltan -= caben;

                if (faltan == 0)
                {
                    break;
                }

                if (++t >= trozos.Count)
                {
                    textos.Add(texto.ToString());
                    return textos;
                }

                (pos, fin) = (trozos[t].Inicio, trozos[t].Inicio + trozos[t].Largo);
                opciones = libro[pos];
                pos++;
            }

            for (int r = 0; r < formatos; r++)
            {
                if (pos >= fin && t + 1 < trozos.Count)
                {
                    t++;
                    (pos, fin) = (trozos[t].Inicio, trozos[t].Inicio + trozos[t].Largo);
                }

                pos += 4;
            }

            pos += fonetica;

            while (pos >= fin && t + 1 < trozos.Count)
            {
                pos = trozos[t + 1].Inicio + (pos - fin);
                t++;
                fin = trozos[t].Inicio + trozos[t].Largo;
            }

            textos.Add(texto.ToString());
        }

        return textos;
    }


    // ================================================================
    // WORD 97-2003 (.doc)
    // ================================================================

    // Las letras de 0x80 a 0x9F de Windows-1252 (en un Word, el texto de un byte).
    private const string Windows1252 =
        "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F" +
        "\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    private static List<Tabla> LeerDoc(string ruta) => Antiguo("Word", () =>
    {
        Dictionary<string, byte[]> flujos = LeerCompuesto(File.ReadAllBytes(ruta), "WordDocument", "0Table", "1Table");

        if (!flujos.TryGetValue("WordDocument", out byte[]? documento) || documento.Length < 0x200 || U16(documento, 0) != 0xA5EC)
        {
            throw new NotSupportedException("No es un Word (.doc) que se pueda leer.");
        }

        if (U16(documento, 2) < 0x00C1)
        {
            throw new NotSupportedException("Es un Word de antes de 1997: ábrelo y guárdalo como .docx.");
        }

        int banderas = U16(documento, 0x0A);

        if ((banderas & 0x0100) != 0)
        {
            throw new NotSupportedException("El Word está protegido con contraseña: quítasela y guárdalo de nuevo.");
        }

        if (!flujos.TryGetValue((banderas & 0x0200) != 0 ? "1Table" : "0Table", out byte[]? tabla))
        {
            throw new InvalidDataException("Al Word le falta una de sus partes.");
        }

        // La cabecera (FIB): cuánto texto tiene el cuerpo y dónde están sus piezas y las
        // propiedades de los párrafos.
        int p = 32;
        p += 2 + U16(documento, p) * 2;
        int enteros = p + 2;
        p += 2 + U16(documento, p) * 4;
        int pares = U16(documento, p);
        int inicioPares = p + 2;

        (int Fc, int Largo) Par(int i) => i < pares ? (I32(documento, inicioPares + i * 8), I32(documento, inicioPares + i * 8 + 4)) : (0, 0);

        int letrasDelCuerpo = I32(documento, enteros + 3 * 4);
        (int fcPiezas, int largoPiezas) = Par(33);
        (int fcParrafos, int largoParrafos) = Par(13);

        // Las piezas (Clx: Prc* y luego Pcdt): qué trozo del texto está en qué sitio, y si
        // va en un byte por letra o en dos.
        int c = fcPiezas;

        while (c < fcPiezas + largoPiezas && tabla[c] == 0x01)
        {
            c += 3 + BitConverter.ToInt16(tabla, c + 1);
        }

        if (c >= fcPiezas + largoPiezas || tabla[c] != 0x02)
        {
            throw new InvalidDataException("El Word no tiene su tabla de piezas.");
        }

        int plc = c + 5;
        int piezas = (I32(tabla, c + 1) - 4) / 12;
        var texto = new StringBuilder();
        var posiciones = new List<int>();

        for (int i = 0; i < piezas; i++)
        {
            int desde = I32(tabla, plc + i * 4);
            int hasta = Math.Min(I32(tabla, plc + (i + 1) * 4), letrasDelCuerpo);
            uint fc = U32(tabla, plc + (piezas + 1) * 4 + i * 8 + 2);
            bool deUnByte = (fc & 0x40000000) != 0;
            int inicio = deUnByte ? (int)(fc & 0x3FFFFFFF) / 2 : (int)(fc & 0x3FFFFFFF);

            for (int cp = desde; cp < hasta; cp++)
            {
                int donde = deUnByte ? inicio + (cp - desde) : inicio + (cp - desde) * 2;

                if (donde + (deUnByte ? 1 : 2) > documento.Length)
                {
                    break;
                }

                byte b = documento[donde];
                texto.Append(deUnByte ? (b is >= 0x80 and <= 0x9F ? Windows1252[b - 0x80] : (char)b) : (char)U16(documento, donde));
                posiciones.Add(donde);
            }
        }

        List<(int Desde, int Hasta, bool EnTabla, bool FinDeFila)> propiedades = PropiedadesDeParrafos(documento, tabla, fcParrafos, largoParrafos);

        (bool EnTabla, bool FinDeFila) De(int fc)
        {
            int a = 0;
            int b = propiedades.Count - 1;

            while (a <= b)
            {
                int m = (a + b) / 2;

                if (fc < propiedades[m].Desde)
                {
                    b = m - 1;
                }
                else if (fc >= propiedades[m].Hasta)
                {
                    a = m + 1;
                }
                else
                {
                    return (propiedades[m].EnTabla, propiedades[m].FinDeFila);
                }
            }

            return (false, false);
        }

        // Los párrafos, sin lo que no se ve (el código de los campos, dibujos, marcas).
        var tablas = new List<Tabla>();
        var lineas = new List<string>();
        List<string[]>? filas = null;
        var fila = new List<string>();
        var celda = new StringBuilder();
        var actual = new StringBuilder();
        var campos = new Stack<bool>();

        void CerrarTabla()
        {
            if (fila.Count > 0)
            {
                filas!.Add(fila.ToArray());
                fila.Clear();
            }

            if (filas is { Count: > 0 })
            {
                tablas.Add(new Tabla { Nombre = "Tabla " + (tablas.Count + 1), Filas = filas });
            }

            filas = null;
            celda.Clear();
        }

        for (int i = 0; i < texto.Length; i++)
        {
            char letra = texto[i];

            if (letra is '\r' or '\x07' or '\x0C')
            {
                string parrafo = actual.ToString();
                actual.Clear();
                (bool enTabla, bool finDeFila) = De(posiciones[i]);

                if (finDeFila)
                {
                    // El final de una fila.
                    filas ??= new List<string[]>();

                    if (fila.Count > 0)
                    {
                        filas.Add(fila.ToArray());
                    }

                    fila.Clear();
                    celda.Clear();
                }
                else if (enTabla)
                {
                    filas ??= new List<string[]>();
                    celda.Append(celda.Length > 0 && parrafo.Trim().Length > 0 ? " " : "").Append(parrafo.Replace('\n', ' ').Trim());

                    if (letra == '\x07')
                    {
                        fila.Add(celda.ToString());
                        celda.Clear();
                    }
                }
                else
                {
                    if (filas is not null)
                    {
                        CerrarTabla();
                    }

                    lineas.AddRange(parrafo.Split('\n'));
                }

                continue;
            }

            switch (letra)
            {
                case '\x13':
                    campos.Push(true);
                    break;
                case '\x14':
                    if (campos.Count > 0)
                    {
                        campos.Pop();
                        campos.Push(false);
                    }

                    break;
                case '\x15':
                    if (campos.Count > 0)
                    {
                        campos.Pop();
                    }

                    break;
                default:
                    if (campos.Contains(true))
                    {
                        break;
                    }

                    if (letra == '\x0B')
                    {
                        actual.Append('\n');
                    }
                    else if (letra == '\x1E')
                    {
                        actual.Append('-');
                    }
                    else if (letra == '\t' || letra >= ' ')
                    {
                        actual.Append(letra);
                    }

                    break;
            }
        }

        if (filas is not null)
        {
            CerrarTabla();
        }

        return tablas.Count > 0 ? (Fichas(tablas) is { } unidas ? new List<Tabla> { unidas } : tablas) : DesdeLineas(lineas);
    });

    /// <summary>
    /// Qué tramos del texto (en bytes del documento) son párrafos de tabla y cuáles cierran
    /// una fila: las propiedades de párrafo (PAPX) de sus páginas FKP.
    /// </summary>
    private static List<(int Desde, int Hasta, bool EnTabla, bool FinDeFila)> PropiedadesDeParrafos(byte[] documento, byte[] tabla, int fc, int largo)
    {
        var propiedades = new List<(int Desde, int Hasta, bool EnTabla, bool FinDeFila)>();
        int paginas = (largo - 4) / 8;

        for (int i = 0; i < paginas; i++)
        {
            int pagina = (I32(tabla, fc + (paginas + 1) * 4 + i * 4) & 0x3FFFFF) * 512;

            if (pagina + 512 > documento.Length)
            {
                continue;
            }

            int parrafos = documento[pagina + 511];

            for (int j = 0; j < parrafos; j++)
            {
                bool enTabla = false;
                bool finDeFila = false;
                int desplazamiento = documento[pagina + (parrafos + 1) * 4 + j * 13];

                if (desplazamiento != 0)
                {
                    int q = pagina + desplazamiento * 2;
                    int cb = documento[q];
                    int inicio = cb == 0 ? q + 2 : q + 1;
                    int fin = Math.Min(inicio + (cb == 0 ? documento[q + 1] * 2 : cb * 2 - 1), pagina + 511);

                    // Las propiedades, sin el estilo (2 bytes): cada una, su código y su valor.
                    for (int k = inicio + 2; k + 2 <= fin;)
                    {
                        int sprm = U16(documento, k);
                        k += 2;

                        int valor = (sprm >> 13) switch
                        {
                            0 or 1 => 1,
                            2 or 4 or 5 => 2,
                            3 => 4,
                            7 => 3,
                            _ => sprm is 0xD608 or 0xC615 ? U16(documento, k) + 1 : documento[k] + 1
                        };

                        if (k < fin)
                        {
                            if (sprm == 0x2416)
                            {
                                enTabla = documento[k] != 0;
                            }
                            else if (sprm == 0x2417)
                            {
                                finDeFila = documento[k] != 0;
                            }
                            else if (sprm == 0x6649 && k + 4 <= fin)
                            {
                                enTabla |= I32(documento, k) > 0;
                            }
                        }

                        k += valor;
                    }
                }

                propiedades.Add((I32(documento, pagina + j * 4), I32(documento, pagina + (j + 1) * 4), enTabla, finDeFila));
            }
        }

        return propiedades.OrderBy(x => x.Desde).ToList();
    }
}
