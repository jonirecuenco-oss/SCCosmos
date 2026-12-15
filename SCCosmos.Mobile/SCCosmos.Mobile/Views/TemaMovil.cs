namespace SCCosmos.Mobile.Views;


// Los colores del tema (App.xaml) para las páginas hechas en código; si uno
// no estuviera, uno parecido.
internal static class TemaMovil
{
    public static Microsoft.Maui.Graphics.Color Color(
        string clave,
        string porDefecto) =>
        Application.Current?.Resources.TryGetValue(clave, out object? valor) == true
        && valor is Microsoft.Maui.Graphics.Color color
            ? color
            : Microsoft.Maui.Graphics.Color.FromArgb(porDefecto);
}
