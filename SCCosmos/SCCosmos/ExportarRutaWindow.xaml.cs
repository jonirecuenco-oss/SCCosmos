using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SCCosmos
{
    // =========================================================
    // EXPORTAR LA RUTA EN PDF: QUÉ MESES (RutaPdf)
    //
    // Del primer mes con actividad (o este) al último. Los meses ya
    // pasados salen sin marcar; de este en adelante, marcados los que
    // tienen alguna actividad.
    // =========================================================

    public partial class ExportarRutaWindow : Window
    {
        private readonly List<(DateTime Mes, int Actividades, CheckBox Casilla)> _meses = new();

        private readonly DateTime _mesActual;

        /// <summary>Los marcados (su día 1), al aceptar.</summary>
        public List<DateTime> MesesElegidos { get; } = new();

        public ExportarRutaWindow(IEnumerable<SemanaCalendario> guardadas)
        {
            InitializeComponent();

            _mesActual = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

            // Actividades por mes (el de su lunes, como en la tabla).
            Dictionary<DateTime, int> porMes = guardadas
                .Where(s => !string.IsNullOrWhiteSpace(s.Actividad))
                .GroupBy(RutaPdf.MesDe)
                .ToDictionary(g => g.Key, g => g.Count());

            DateTime primero = porMes.Count > 0 && porMes.Keys.Min() < _mesActual ? porMes.Keys.Min() : _mesActual;
            DateTime ultimo = porMes.Count > 0 && porMes.Keys.Max() > _mesActual ? porMes.Keys.Max() : _mesActual;

            for (DateTime mes = primero; mes <= ultimo; mes = mes.AddMonths(1))
            {
                int actividades = porMes.TryGetValue(mes, out int n) ? n : 0;

                var casilla = new CheckBox
                {
                    Content = $"{RutaPdf.NombreMes(mes)} · "
                        + (actividades == 0 ? "sin actividad" : actividades == 1 ? "1 actividad" : $"{actividades} actividades"),
                    Margin = new Thickness(0, 2, 0, 2)
                };

                casilla.Checked += (_, _) => ActualizarBoton();
                casilla.Unchecked += (_, _) => ActualizarBoton();

                ListaMeses.Children.Add(casilla);
                _meses.Add((mes, actividades, casilla));
            }

            MarcarPorDefecto();

            // Que se vea este mes (los pasados quedan arriba).
            Loaded += (_, _) => _meses.FirstOrDefault(m => m.Mes == _mesActual).Casilla?.BringIntoView();
        }

        // Los meses ya pasados, no; de este en adelante, los que tienen actividad.
        private void MarcarPorDefecto()
        {
            foreach (var (mes, actividades, casilla) in _meses)
            {
                casilla.IsChecked = mes >= _mesActual && actividades > 0;
            }

            ActualizarBoton();
        }

        private void ActualizarBoton() =>
            BtnExportar.IsEnabled = _meses.Any(m => m.Casilla.IsChecked == true);

        private void BtnPorDefecto_Click(object sender, RoutedEventArgs e) => MarcarPorDefecto();

        private void BtnNinguno_Click(object sender, RoutedEventArgs e)
        {
            foreach (var (_, _, casilla) in _meses)
            {
                casilla.IsChecked = false;
            }
        }

        private void BtnExportar_Click(object sender, RoutedEventArgs e)
        {
            MesesElegidos.Clear();
            MesesElegidos.AddRange(_meses.Where(m => m.Casilla.IsChecked == true).Select(m => m.Mes));

            if (MesesElegidos.Count > 0)
            {
                DialogResult = true;
            }
        }
    }
}
