using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using ConvertidorCuentas = SCCosmos.Sincro.ConvertidorCuentas;

namespace SCCosmos
{
    /// <summary>
    /// Las S-30 y S-26 de la congregación (Visitas › Contabilidad), varias a la vez: cada mes
    /// que traen, con su año de servicio, y en cada dato lo que quedará y lo que había. Solo
    /// cambia lo que traen los archivos: lo que no traen no borra nada.
    /// </summary>
    public partial class CuentasWindow : Window
    {
        /// <summary>Para elegir las S-30 y S-26.</summary>
        public const string FiltroArchivos = "S-30 y S-26 en PDF (*.pdf)|*.pdf|Todos los archivos (*.*)|*.*";

        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        private readonly string _congreCodigo;
        private readonly IReadOnlyList<string> _rutas;
        private List<FilaCuentas> _filas = new();

        public CuentasWindow(string congreCodigo, string congreNombre, IReadOnlyList<string> rutas, string? paso = null)
        {
            InitializeComponent();
            _congreCodigo = congreCodigo;
            _rutas = rutas;

            // Como último paso de «Insertar actividad» (Calendario), con su número.
            if (paso is not null)
            {
                TxtTitulo.Text = $"{paso} · Cuentas de la congregación (S-30 y S-26)";
            }

            TxtSubtitulo.Text = rutas.Count == 1
                ? $"{congreNombre} · {System.IO.Path.GetFileName(rutas[0])}"
                : $"{congreNombre} · {rutas.Count} archivos";
            Loaded += (_, _) => Cargar();
        }

        /// <summary>Lee los archivos y los compara con lo guardado (al abrirse).</summary>
        public void Cargar()
        {
            var informes = new Dictionary<string, ConvertidorCuentas.InformeMes>();
            var conciliaciones = new Dictionary<string, ConvertidorCuentas.ConciliacionMes>();
            var problemas = new List<string>();

            // Del archivo más antiguo al más reciente: si dos traen el mismo mes, el último.
            foreach (string ruta in _rutas.OrderBy(File.GetLastWriteTimeUtc))
            {
                string nombre = System.IO.Path.GetFileName(ruta);
                ConvertidorCuentas.Lectura lectura;

                try
                {
                    lectura = ConvertidorCuentas.Leer(ruta);
                }
                catch (Exception ex)
                {
                    problemas.Add($"{nombre}: no se puede abrir ({ex.Message})");
                    continue;
                }

                if (lectura.Aviso is not null)
                {
                    problemas.Add($"{nombre}: {lectura.Aviso}");
                    continue;
                }

                foreach (ConvertidorCuentas.InformeMes informe in lectura.Informes)
                {
                    if (informe.Congregacion is not null && informe.Congregacion != _congreCodigo)
                    {
                        problemas.Add($"{nombre}: es de otra congregación (la {informe.Congregacion})");
                        continue;
                    }

                    informes[informe.Mes] = informes.TryGetValue(informe.Mes, out var antes) ? Juntar(antes, informe) : informe;
                }

                foreach (ConvertidorCuentas.ConciliacionMes conciliacion in lectura.Conciliaciones)
                {
                    conciliaciones[conciliacion.Mes] = conciliacion;
                }
            }

            TxtProblemas.Text = problemas.Count == 0 ? "" : "No se han podido usar: " + string.Join(" · ", problemas.Distinct());
            TxtProblemas.Visibility = problemas.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

            if (informes.Count + conciliaciones.Count == 0)
            {
                MessageBox.Show(this,
                    "No se encuentran cuentas en " + (_rutas.Count == 1 ? "este archivo" : "estos archivos") + ".\n\n" + string.Join("\n", problemas.Distinct()),
                    "Cuentas de la congregación", MessageBoxButton.OK, MessageBoxImage.Warning);
                Close();
                return;
            }

            _filas = informes.Keys
                .Union(conciliaciones.Keys)
                .OrderBy(m => m, StringComparer.Ordinal)
                .Select(mes => new FilaCuentas(
                    mes,
                    DatabaseHelper.ObtenerContabilidad(_congreCodigo, mes),
                    informes.GetValueOrDefault(mes),
                    conciliaciones.GetValueOrDefault(mes)))
                .ToList();
            GridCuentas.ItemsSource = _filas;

            List<string> anios = _filas.Select(f => f.Anio).Distinct().ToList();
            string trae = $"Traen {Meses(_filas.Count)} "
                + (anios.Count == 1 ? $"del año de servicio {anios[0]}" : $"de los años de servicio {string.Join(", ", anios.Take(anios.Count - 1))} y {anios[^1]}")
                + $" ({Meses(informes.Count)} con S-30 y {Meses(conciliaciones.Count)} con S-26)";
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

        // Lo de un archivo más reciente del mismo mes, sobre lo de otro (lo que no trae, del otro).
        private static ConvertidorCuentas.InformeMes Juntar(ConvertidorCuentas.InformeMes antes, ConvertidorCuentas.InformeMes nuevo) =>
            new(
                nuevo.Mes,
                nuevo.Congregacion ?? antes.Congregacion,
                nuevo.Recibido ?? antes.Recibido,
                nuevo.Mantenimiento ?? antes.Mantenimiento,
                nuevo.ObraMundial ?? antes.ObraMundial,
                nuevo.Resolucion ?? antes.Resolucion,
                nuevo.Saldo ?? antes.Saldo);

        private static string Meses(int cuantos) => cuantos == 1 ? "1 mes" : $"{cuantos} meses";

        private void BtnGuardar_Click(object sender, RoutedEventArgs e)
        {
            List<FilaCuentas> cambiadas = _filas.Where(f => f.Cambia).ToList();

            try
            {
                foreach (FilaCuentas fila in cambiadas)
                {
                    DatabaseHelper.GuardarContabilidad(_congreCodigo, fila.Mes, new DatabaseHelper.ContabilidadMes
                    {
                        Gastos = fila.Gastos.Valor,
                        Mantenimiento = fila.Mantenimiento.Valor,
                        ObraMundial = fila.ObraMundial.Valor,
                        ObraResolucion = fila.Resolucion.Valor,
                        Saldo = fila.Saldo.Valor,
                        Conciliacion = fila.Conciliacion.Valor
                    });
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudieron guardar las cuentas:\n{ex.Message}", "Cuentas de la congregación", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            MessageBox.Show(this, $"Guardadas las cuentas de {Meses(cambiadas.Count)}.", "Cuentas de la congregación", MessageBoxButton.OK, MessageBoxImage.Information);
            DialogResult = true;
        }

        private void BtnOmitir_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        /// <summary>Un mes: su año de servicio y cada dato, con lo que había.</summary>
        public sealed class FilaCuentas
        {
            public FilaCuentas(string mes, DatabaseHelper.ContabilidadMes guardada, ConvertidorCuentas.InformeMes? informe, ConvertidorCuentas.ConciliacionMes? conciliacion)
            {
                DateTime fecha = DateTime.ParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture);
                string nombre = fecha.ToString("MMMM yyyy", Es);
                Mes = mes;
                Anio = (fecha.Month >= 9 ? fecha.Year + 1 : fecha.Year).ToString(CultureInfo.InvariantCulture);
                NombreMes = char.ToUpper(nombre[0], Es) + nombre[1..];
                Gastos = new CeldaCuenta(guardada.Gastos, informe?.Recibido);
                Mantenimiento = new CeldaCuenta(guardada.Mantenimiento, informe?.Mantenimiento);
                ObraMundial = new CeldaCuenta(guardada.ObraMundial, informe?.ObraMundial);
                Resolucion = new CeldaCuenta(guardada.ObraResolucion, informe?.Resolucion);
                Saldo = new CeldaCuenta(guardada.Saldo, informe?.Saldo);
                Conciliacion = new CeldaConciliacion(guardada.Conciliacion, conciliacion);
            }

            public string Mes { get; }

            public string Anio { get; }

            public string NombreMes { get; }

            public CeldaCuenta Gastos { get; }

            public CeldaCuenta Mantenimiento { get; }

            public CeldaCuenta ObraMundial { get; }

            public CeldaCuenta Resolucion { get; }

            public CeldaCuenta Saldo { get; }

            public CeldaConciliacion Conciliacion { get; }

            public bool Cambia =>
                Gastos.Cambia || Mantenimiento.Cambia || ObraMundial.Cambia || Resolucion.Cambia || Saldo.Cambia || Conciliacion.Cambia;
        }

        /// <summary>
        /// Una cantidad de un mes: la leída o, si el archivo no la trae, la que había (0 es que
        /// no había nada, como en la tabla).
        /// </summary>
        public sealed class CeldaCuenta
        {
            public CeldaCuenta(double antes, decimal? leida)
            {
                Valor = leida is decimal cifra ? (double)cifra : antes;
                Cambia = leida is not null && Math.Abs(Valor - antes) >= 0.005;
                Nuevo = leida is null && antes == 0 ? "—" : Moneda(Valor);
                Nota = leida is null
                    ? (antes == 0 ? "" : "no viene")
                    : !Cambia ? "sin cambios" : antes == 0 ? "nuevo" : "antes: " + Moneda(antes);
            }

            public double Valor { get; }

            public bool Cambia { get; }

            public string Nuevo { get; }

            public string Nota { get; }

            public static string Moneda(double valor) => valor.ToString("N2", Es) + " €";
        }

        /// <summary>
        /// La conciliación de un mes: la de la S-26 (si se puede saber) o la que había, con el
        /// porqué («el punto 9 está vacío»…).
        /// </summary>
        public sealed class CeldaConciliacion
        {
            public CeldaConciliacion(bool? antes, ConvertidorCuentas.ConciliacionMes? leida)
            {
                Valor = leida?.Cuadra ?? antes;
                Cambia = leida?.Cuadra is bool cuadra && cuadra != antes;
                Nuevo = Valor switch { true => "☑ cuadra", false => "☐ no cuadra", null => "—" };
                Nota = leida is null
                    ? (antes is null ? "" : "no viene")
                    : leida.Cuadra is null
                        ? leida.Motivo + " (se deja como estaba)"
                        : (!Cambia ? "sin cambios: " : antes is bool habia ? $"antes: {(habia ? "cuadraba" : "no cuadraba")}; " : "") + leida.Motivo;
            }

            public bool? Valor { get; }

            public bool Cambia { get; }

            public string Nuevo { get; }

            public string Nota { get; }
        }
    }
}
