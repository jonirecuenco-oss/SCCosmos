using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace SCCosmos
{
    // =====================================================================
    // DOCUMENTOS DE LA BASE ABIERTOS EN OTRO PROGRAMA
    //
    // El S-303, una carta de nombramiento… se abren con el programa de cada
    // uno (Acrobat, Edge, Word), sobre una copia. Cada vez que allí se guardan
    // cambios, vuelven a la base mientras SCCosmos siga abierto. Antes solo se
    // guardaba la primera vez que se volvía a la ventana: lo escrito después
    // se perdía.
    // =====================================================================

    public static class DocumentosAbiertos
    {
        private sealed class Copia
        {
            public string Ruta = "";

            /// <summary>Lo último guardado en la base.</summary>
            public byte[] Guardado = Array.Empty<byte>();

            /// <summary>Cómo estaba el archivo al leerlo por última vez.</summary>
            public (DateTime Fecha, long Largo) Leido;

            /// <summary>Cómo estaba en la vuelta anterior: si sigue cambiando, aún se está escribiendo.</summary>
            public (DateTime Fecha, long Largo) Visto;
        }

        private static readonly Dictionary<int, Copia> _copias = new();
        private static DispatcherTimer _reloj;

        /// <summary>Se ha guardado en la base lo cambiado en ese documento (su Id).</summary>
        public static event Action<int> Guardado;

        /// <summary>Abre el documento con su programa; desde entonces, lo que se guarde allí vuelve a la base.</summary>
        public static void Abrir(int documentoId, string nombreArchivo)
        {
            GuardarCambios(ya: true);

            string ruta = DatabaseHelper.ExtraerDocumentoDesdeBD(documentoId, nombreArchivo);

            if (string.IsNullOrWhiteSpace(ruta) || !File.Exists(ruta))
            {
                throw new FileNotFoundException("No se ha podido recuperar el documento desde la base de datos.");
            }

            Vigilar(documentoId, ruta);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ruta) { UseShellExecute = true });
        }

        public static void Vigilar(int documentoId, string ruta)
        {
            (DateTime, long) ahora = Estado(ruta);
            _copias[documentoId] = new Copia { Ruta = ruta, Guardado = Leer(ruta), Leido = ahora, Visto = ahora };

            if (_reloj == null && Application.Current != null)
            {
                _reloj = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _reloj.Tick += (_, _) => GuardarCambios();
                _reloj.Start();
            }
        }

        /// <summary>
        /// Guarda en la base lo cambiado en los documentos abiertos; lo que se está escribiendo en ese
        /// momento, en la vuelta siguiente (con «ya», como esté). Devuelve cuántos se han guardado.
        /// </summary>
        public static int GuardarCambios(bool ya = false)
        {
            int guardados = 0;

            foreach ((int id, Copia copia) in _copias.ToList())
            {
                try
                {
                    (DateTime, long Largo) ahora = Estado(copia.Ruta);

                    if (ahora == copia.Leido || ahora.Largo <= 0)
                    {
                        continue;
                    }

                    if (ahora != copia.Visto && !ya)
                    {
                        copia.Visto = ahora;
                        continue;
                    }

                    byte[] contenido = Leer(copia.Ruta);

                    if (!contenido.AsSpan().SequenceEqual(copia.Guardado))
                    {
                        DatabaseHelper.ActualizarContenidoDocumento(id, contenido);
                        copia.Guardado = contenido;
                        guardados++;
                        Guardado?.Invoke(id);
                    }

                    copia.Leido = ahora;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // El otro programa lo tiene cogido: en la vuelta siguiente.
                }
                catch (Exception error)
                {
                    RegistroErrores.Anotar(error, "DocumentosAbiertos");
                }
            }

            return guardados;
        }

        /// <summary>Si la copia de ese documento tiene cambios que aún no están en la base: no se puede escribir encima.</summary>
        public static bool TieneCambios(int documentoId)
        {
            try
            {
                return _copias.TryGetValue(documentoId, out Copia copia)
                    && File.Exists(copia.Ruta)
                    && Estado(copia.Ruta) != copia.Leido
                    && !Leer(copia.Ruta).AsSpan().SequenceEqual(copia.Guardado);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return true;
            }
        }

        /// <summary>El documento se ha borrado.</summary>
        public static void Olvidar(int documentoId) => _copias.Remove(documentoId);

        private static (DateTime Fecha, long Largo) Estado(string ruta)
        {
            var archivo = new FileInfo(ruta);
            return archivo.Exists ? (archivo.LastWriteTimeUtc, archivo.Length) : (default, -1);
        }

        private static byte[] Leer(string ruta)
        {
            using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var memoria = new MemoryStream();
            archivo.CopyTo(memoria);
            return memoria.ToArray();
        }
    }
}
