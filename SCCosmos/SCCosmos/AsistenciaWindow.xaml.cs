using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using ConvertidorS88 = SCCosmos.Sincro.ConvertidorS88;

namespace SCCosmos
{
    /// <summary>
    /// La S-88 de la congregación (en «Importar actividad» y en Visitas › Reuniones): cada
    /// mes que trae, con su año de servicio, y en cada reunión lo nuevo y lo que había. Solo
    /// cambia lo que trae la S-88: lo que viene vacío no borra nada.
    /// </summary>
    public partial class AsistenciaWindow : Window
    {
        /// <summary>Para elegir la S-88 (en «Importar actividad» y en Visitas › Reuniones).</summary>
        public const string FiltroArchivos = "S-88 en PDF (*.pdf)|*.pdf|Todos los archivos (*.*)|*.*";

        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        private readonly string _congreCodigo;
        private readonly string _ruta;
        private List<FilaAsistencia> _filas = new();

        public AsistenciaWindow(string congreCodigo, string congreNombre, string ruta, string? paso)
        {
            InitializeComponent();
            _congreCodigo = congreCodigo;
            _ruta = ruta;
            TxtTitulo.Text = paso is null ? "Asistencia a las reuniones (S-88)" : $"{paso} · Asistencia a las reuniones (S-88)";
            TxtSubtitulo.Text = $"{congreNombre} · {System.IO.Path.GetFileName(ruta)}";
            Loaded += (_, _) => Cargar();
        }

        /// <summary>Lee la S-88 y la compara con lo guardado (al abrirse).</summary>
        public void Cargar()
        {
            List<ConvertidorS88.Dato> leidos;

            try
            {
                leidos = ConvertidorS88.Leer(_ruta);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudo leer la S-88:\n{ex.Message}", "Asistencia a las reuniones", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }

            if (leidos.Count == 0)
            {
                MessageBox.Show(this,
                    "No se encuentra la asistencia en este PDF. Tiene que ser la S-88: el formulario relleno o impreso a PDF (si está escaneada, se puede escribir a mano en Visitas › Reuniones).",
                    "Asistencia a las reuniones", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }

            List<string> meses = leidos.Select(d => d.Mes).Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList();
            var guardada = DatabaseHelper
                .ObtenerAsistencia(_congreCodigo, meses[0], meses[^1])
                .ToDictionary(a => (a.MesReferencia, a.Tipo));

            CeldaAsistencia Celda(string mes, string tipo)
            {
                ConvertidorS88.Dato? dato = leidos.FirstOrDefault(d => d.Mes == mes && d.Tipo == tipo);
                guardada.TryGetValue((mes, tipo), out DatabaseHelper.AsistenciaMes? antes);
                return new CeldaAsistencia(antes?.Reuniones, antes?.Asistencia, dato?.Reuniones, dato?.Asistencia, dato is not null);
            }

            _filas = meses
                .Select(mes => new FilaAsistencia(mes, Celda(mes, ConvertidorS88.EntreSemana), Celda(mes, ConvertidorS88.FinDeSemana)))
                .ToList();
            GridAsistencia.ItemsSource = _filas;

            List<string> anios = _filas.Select(f => f.Anio).Distinct().ToList();
            string trae = $"La S-88 trae {Meses(_filas.Count)} "
                + (anios.Count == 1 ? $"del año de servicio {anios[0]}" : $"de los años de servicio {string.Join(", ", anios.Take(anios.Count - 1))} y {anios[^1]}");
            int cambian = _filas.Count(f => f.Cambia);
            int iguales = _filas.Count - cambian;

            TxtResumen.Text = cambian == 0
                ? $"{trae}, y ya están guardados igual: no hay nada que cambiar."
                : iguales == 0
                    ? $"{trae}: se guardarán todos (lo que cambia, en negrita)."
                    : $"{trae}: se guardarán {Meses(cambian)} (lo que cambia, en negrita); "
                        + (iguales == 1 ? "1 ya estaba guardado igual." : $"{iguales} ya estaban guardados igual.");
            BtnGuardar.IsEnabled = cambian > 0;
        }

        private static string Meses(int cuantos) => cuantos == 1 ? "1 mes" : $"{cuantos} meses";

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            var cambios = new List<DatabaseHelper.AsistenciaMes>();

            foreach (FilaAsistencia fila in _filas)
            {
                foreach ((string tipo, CeldaAsistencia celda) in new[] { (ConvertidorS88.EntreSemana, fila.EntreSemana), (ConvertidorS88.FinDeSemana, fila.FinDeSemana) })
                {
                    if (celda.Cambia)
                    {
                        cambios.Add(new DatabaseHelper.AsistenciaMes { MesReferencia = fila.Mes, Tipo = tipo, Reuniones = celda.Reuniones, Asistencia = celda.Asistencia });
                    }
                }
            }

            try
            {
                DatabaseHelper.GuardarAsistencia(_congreCodigo, cambios);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudo guardar la asistencia:\n{ex.Message}", "Asistencia a las reuniones", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            MessageBox.Show(this, $"Guardada la asistencia de {Meses(_filas.Count(f => f.Cambia))}.", "Asistencia a las reuniones", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
        }

        private void BtnOmitir_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        /// <summary>Un mes de la S-88: su año de servicio y las dos reuniones.</summary>
        public sealed class FilaAsistencia
        {
            public FilaAsistencia(string mes, CeldaAsistencia entreSemana, CeldaAsistencia finDeSemana)
            {
                DateTime fecha = DateTime.ParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture);
                string nombre = fecha.ToString("MMMM yyyy", Es);
                Mes = mes;
                Anio = (fecha.Month >= 9 ? fecha.Year + 1 : fecha.Year).ToString(CultureInfo.InvariantCulture);
                NombreMes = char.ToUpper(nombre[0], Es) + nombre[1..];
                EntreSemana = entreSemana;
                FinDeSemana = finDeSemana;
            }

            public string Mes { get; }

            public string Anio { get; }

            public string NombreMes { get; }

            public CeldaAsistencia EntreSemana { get; }

            public CeldaAsistencia FinDeSemana { get; }

            public bool Cambia => EntreSemana.Cambia || FinDeSemana.Cambia;
        }

        /// <summary>
        /// Una reunión de un mes: lo que quedará (lo de la S-88 y, lo que no trae, lo que
        /// había) y, debajo, lo que había («antes: …», «sin cambios», «nuevo»).
        /// </summary>
        public sealed class CeldaAsistencia
        {
            public CeldaAsistencia(int? reunionesAntes, int? asistenciaAntes, int? reuniones, int? asistencia, bool enLaS88)
            {
                bool habia = reunionesAntes is not null || asistenciaAntes is not null;
                Reuniones = reuniones ?? reunionesAntes;
                Asistencia = asistencia ?? asistenciaAntes;
                Cambia = Reuniones != reunionesAntes || Asistencia != asistenciaAntes;
                Nuevo = Texto(Reuniones, Asistencia);
                Nota = !enLaS88
                    ? (habia ? "no viene en la S-88" : "")
                    : !Cambia ? "sin cambios" : habia ? "antes: " + Texto(reunionesAntes, asistenciaAntes) : "nuevo";
            }

            public int? Reuniones { get; }

            public int? Asistencia { get; }

            public bool Cambia { get; }

            public string Nuevo { get; }

            public string Nota { get; }

            /// <summary>«4 reuniones · 310 en total · 77,5 de promedio»; «—» si no hay nada.</summary>
            public static string Texto(int? reuniones, int? asistencia)
            {
                var partes = new List<string>();

                if (reuniones is int r)
                {
                    partes.Add(r == 1 ? "1 reunión" : $"{r} reuniones");
                }

                if (asistencia is int a)
                {
                    partes.Add($"{a} en total");
                }

                if (reuniones is > 0 && asistencia is int total)
                {
                    partes.Add((total / (double)reuniones.Value).ToString("0.#", Es) + " de promedio");
                }

                return partes.Count == 0 ? "—" : string.Join(" · ", partes);
            }
        }
    }
}
