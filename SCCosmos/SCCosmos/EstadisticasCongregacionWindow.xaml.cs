using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using SCCosmos.Sincro;

namespace SCCosmos
{
    /// <summary>
    /// Las estadísticas de JW Hub de una congregación (EstadisticasJwHub): el último mes arriba
    /// y todos los meses en la tabla, del más reciente al más antiguo. Un dato que JW Hub no
    /// muestra sale como «—».
    /// </summary>
    public partial class EstadisticasCongregacionWindow : Window
    {
        private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

        public EstadisticasCongregacionWindow(Congregacion congregacion)
        {
            InitializeComponent();

            TxtTitulo.Text = $"{congregacion.Nombre} ({congregacion.Codigo})";

            using var conexion = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={DatabaseHelper.RutaBaseDatos};Pooling=True");
            conexion.Open();

            var meses = EstadisticasJwHub.Leer(conexion, (congregacion.Codigo ?? "").Trim());

            if (meses.Count == 0)
            {
                TablaMeses.Visibility = Visibility.Collapsed;
                TxtVacio.Visibility = Visibility.Visible;
                TxtResumen.Text = "";
                return;
            }

            EstadisticasJwHub.Mes ultimo = meses[0];
            TxtResumen.Text =
                $"Último mes en JW Hub: {NombreMes(ultimo)} · {Numero(ultimo.Publicadores)} publicadores activos · "
                + $"asistencia media del fin de semana: {Numero(ultimo.AsistenciaFinSemana)} · {ultimo.CursosBiblicos} cursos bíblicos · "
                + $"{Numero(ultimo.AuxiliaresInformes)} auxiliares · {Numero(ultimo.RegularesInformes)} regulares";

            TablaMeses.ItemsSource = meses.Select(m => new
            {
                Mes = NombreMes(m),
                Publicadores = Numero(m.Publicadores),
                Asistencia = Numero(m.AsistenciaFinSemana),
                PublicadoresInformes = Numero(m.PublicadoresInformes),
                PublicadoresCursos = Numero(m.PublicadoresCursos),
                AuxiliaresInformes = Numero(m.AuxiliaresInformes),
                AuxiliaresHoras = Numero(m.AuxiliaresHoras),
                AuxiliaresCursos = Numero(m.AuxiliaresCursos),
                RegularesInformes = Numero(m.RegularesInformes),
                RegularesHoras = Numero(m.RegularesHoras),
                RegularesCursos = Numero(m.RegularesCursos),
                Cursos = m.CursosBiblicos.ToString(Es)
            }).ToList();
        }

        private static string NombreMes(EstadisticasJwHub.Mes mes) =>
            mes.Fecha is DateTime fecha
                ? Es.TextInfo.ToTitleCase(fecha.ToString("MMMM yyyy", Es))
                : mes.MesReferencia;

        private static string Numero(int? valor) => valor?.ToString("N0", Es) ?? "—";

        private static string Numero(double? valor) => valor?.ToString(valor % 1 == 0 ? "N0" : "N1", Es) ?? "—";

        private void BtnCerrar_Click(object sender, RoutedEventArgs e) => Close();
    }
}
