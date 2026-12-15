using System.Globalization;
using SCCosmos.Mobile.Data;
using SCCosmos.Mobile.Models;
using SCCosmos.Sincro;

namespace SCCosmos.Mobile.Views;


// ============================================================================
// ESTADÍSTICAS DE JW HUB DE UNA CONGREGACIÓN
// ============================================================================
//
// Lo que muestra JW Hub de la congregación (Field Service), una tarjeta por
// mes, del más reciente al más antiguo (EstadisticasJwHub). Lo saca el móvil
// al sincronizar con JW Hub. Un dato que JW Hub no muestra sale como «—».

public sealed class EstadisticasCongregacionPage : ContentPage
{
    private static readonly CultureInfo Es =
        new("es-ES");

    public EstadisticasCongregacionPage(
        Congregacion congregacion)
    {
        Title =
            "Estadísticas de JW Hub";

        BackgroundColor =
            Tema("FondoPagina", "#101216");

        var pila =
            new VerticalStackLayout
            {
                Spacing = 10,
                Padding = new Thickness(16, 14, 16, 24)
            };

        pila.Add(
            new Label
            {
                Text = $"{congregacion.Nombre} ({congregacion.Codigo})",
                FontSize = 20,
                FontAttributes = FontAttributes.Bold,
                TextColor = Tema("TextoPrincipal", "#FFFFFF")
            });

        pila.Add(
            new Label
            {
                Text = "Field Service de JW Hub, mes a mes.",
                FontSize = 13,
                TextColor = Tema("TextoSecundario", "#B0B6BE")
            });

        List<EstadisticasJwHub.Mes> meses =
            DatabaseHelper.ObtenerEstadisticasJwHub(
                congregacion.Codigo);

        if (meses.Count == 0)
        {
            pila.Add(
                new Label
                {
                    Text = "Todavía no hay estadísticas de JW Hub de esta congregación: " +
                           "se sacan al sincronizar con JW Hub.",
                    FontSize = 14,
                    Margin = new Thickness(0, 10, 0, 0),
                    TextColor = Tema("TextoSecundario", "#B0B6BE")
                });
        }

        foreach (EstadisticasJwHub.Mes mes in meses)
        {
            pila.Add(
                Tarjeta(mes));
        }

        Content =
            new ScrollView
            {
                Content = pila
            };
    }


    private static Border Tarjeta(
        EstadisticasJwHub.Mes mes)
    {
        var filas =
            new (string Nombre, string Valor)[]
            {
                ("Publicadores activos", Numero(mes.Publicadores)),
                ("Asistencia media fin de semana", Numero(mes.AsistenciaFinSemana)),
                ("Publicadores: informes", Numero(mes.PublicadoresInformes)),
                ("Publicadores: cursos bíblicos", Numero(mes.PublicadoresCursos)),
                ("Auxiliares: informes", Numero(mes.AuxiliaresInformes)),
                ("Auxiliares: horas", Numero(mes.AuxiliaresHoras)),
                ("Auxiliares: cursos bíblicos", Numero(mes.AuxiliaresCursos)),
                ("Regulares: informes", Numero(mes.RegularesInformes)),
                ("Regulares: horas", Numero(mes.RegularesHoras)),
                ("Regulares: cursos bíblicos", Numero(mes.RegularesCursos)),
                ("Cursos bíblicos (todos)", mes.CursosBiblicos.ToString(Es))
            };

        var contenido =
            new VerticalStackLayout
            {
                Spacing = 4
            };

        contenido.Add(
            new Label
            {
                Text = mes.Fecha is DateTime fecha
                    ? Es.TextInfo.ToTitleCase(fecha.ToString("MMMM yyyy", Es))
                    : mes.MesReferencia,
                FontSize = 15,
                FontAttributes = FontAttributes.Bold,
                TextColor = Tema("TextoPrincipal", "#FFFFFF"),
                Margin = new Thickness(0, 0, 0, 4)
            });

        foreach ((string nombre, string valor) in filas)
        {
            var fila =
                new Grid
                {
                    ColumnDefinitions =
                    {
                        new ColumnDefinition(GridLength.Star),
                        new ColumnDefinition(GridLength.Auto)
                    }
                };

            fila.Add(
                new Label
                {
                    Text = nombre,
                    FontSize = 13,
                    TextColor = Tema("TextoSecundario", "#B0B6BE")
                },
                0);

            fila.Add(
                new Label
                {
                    Text = valor,
                    FontSize = 13,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Tema("TextoPrincipal", "#FFFFFF")
                },
                1);

            contenido.Add(fila);
        }

        return new Border
        {
            BackgroundColor = Tema("Superficie", "#1B1F26"),
            Stroke = Tema("Borde", "#2C323C"),
            StrokeThickness = 1,
            Padding = 13,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 11 },
            Content = contenido
        };
    }


    private static string Numero(int? valor) =>
        valor?.ToString("N0", Es) ?? "—";

    private static string Numero(double? valor) =>
        valor?.ToString(valor % 1 == 0 ? "N0" : "N1", Es) ?? "—";

    private static Color Tema(
        string clave,
        string porDefecto) =>
        TemaMovil.Color(
            clave,
            porDefecto);
}
