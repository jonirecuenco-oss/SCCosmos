using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using Microsoft.Data.Sqlite;
using SCCosmos.Sincro;

namespace SCCosmos
{
    // =========================================================
    // DESPLAZAR SEMANAS (Calendario)
    //
    // Desde la semana de la fila, hasta otra o hasta el final, una semana
    // más tarde o una antes (SincroCompartido/DesplazarSemanas). Se ve
    // antes lo que se moverá y lo que hay que saber; nada cambia hasta
    // pulsar «Desplazar».
    // =========================================================

    public partial class DesplazarSemanasWindow : Window
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        private readonly DateTime _desde;

        // La de cada opción de «Hasta» (null: hasta el final).
        private readonly List<DateTime?> _hastas = new();

        private readonly bool _listo;

        public DesplazarSemanasWindow(DateTime desde)
        {
            InitializeComponent();

            _desde = DesplazarSemanas.MartesDe(desde);
            TxtDesde.Text = $"Desde la semana del {_desde.ToString("d 'de' MMMM 'de' yyyy", Es)}";

            CmbHasta.Items.Add("Hasta el final del calendario");
            _hastas.Add(null);

            // Cada semana con actividad desde esta.
            using (var conexion = Conectar())
            {
                foreach (var (semana, actividades) in DesplazarSemanas.SemanasConActividad(conexion, _desde))
                {
                    CmbHasta.Items.Add($"Hasta la semana del {semana.ToString("d MMM yyyy", Es)} ({actividades})");
                    _hastas.Add(semana);
                }
            }

            CmbHasta.SelectedIndex = 0;
            _listo = true;
            Actualizar();
        }

        private static SqliteConnection Conectar()
        {
            var conexion = new SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conexion.Open();
            return conexion;
        }

        private int Sentido => RdoAntes.IsChecked == true ? -1 : 1;

        private DateTime? Hasta => CmbHasta.SelectedIndex > 0 ? _hastas[CmbHasta.SelectedIndex] : null;

        private void Opcion_Changed(object sender, RoutedEventArgs e)
        {
            if (_listo)
            {
                Actualizar();
            }
        }

        // Lo que pasaría con lo elegido (sin tocar nada).
        private void Actualizar()
        {
            DesplazarSemanas.Resultado r;

            using (var conexion = Conectar())
            {
                r = DesplazarSemanas.Simular(conexion, _desde, Hasta, Sentido, DateTime.Today);
            }

            BtnDesplazar.IsEnabled = r.Posible;

            if (!r.Posible)
            {
                TxtResumen.Text = "No se puede: " + r.Motivo;
                TxtDetalle.Text = "";
                TxtAvisosTitulo.Visibility = Visibility.Collapsed;
                TxtAvisos.Text = "";
                return;
            }

            TxtResumen.Text = (r.Actividades == 1 ? "Se mueve 1 actividad" : $"Se mueven {r.Actividades} actividades")
                + (Sentido > 0 ? " una semana más tarde:" : " una semana antes:");
            TxtDetalle.Text = string.Join("\n", r.Detalle);
            TxtAvisosTitulo.Visibility = r.Avisos.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtAvisos.Text = string.Join("\n", r.Avisos.Select(a => "• " + a));
        }

        private void BtnDesplazar_Click(object sender, RoutedEventArgs e)
        {
            DesplazarSemanas.Resultado r;

            try
            {
                using var conexion = Conectar();
                r = DesplazarSemanas.Aplicar(conexion, _desde, Hasta, Sentido, DateTime.Today);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "No se ha podido desplazar (no se ha movido nada):\n\n" + ex.Message, "Desplazar semanas", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!r.Posible)
            {
                // Algo ha cambiado mientras tanto (otro dispositivo): se enseña por qué.
                MessageBox.Show(this, r.Motivo, "Desplazar semanas", MessageBoxButton.OK, MessageBoxImage.Information);
                Actualizar();
                return;
            }

            DialogResult = true;
        }
    }
}
