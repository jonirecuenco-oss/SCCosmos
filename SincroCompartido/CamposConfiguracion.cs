namespace SCCosmos.Sincro;

// =========================================================
// CAMPOS DE CONFIGURACIÓN QUE SE GUARDAN SOLOS
// Los datos del circuito (nombres, número…) se guardan al salir de cualquier
// campo, todos a la vez, y se sincronizan: gana lo último escrito. Solo se
// guarda el que se ha cambiado a mano. Si no, en un dispositivo recién
// instalado (sin nada todavía) o con la página abierta desde antes de recibir
// los datos, lo vacío o lo viejo pisaría lo bueno de todos los demás.
// =========================================================

public sealed class CamposConfiguracion
{
    private readonly Func<string, string> _leer;
    private readonly Action<string, string> _guardar;

    // Lo que se puso en cada campo al leerlo o lo último guardado.
    private readonly Dictionary<string, string> _puesto = new();


    public CamposConfiguracion(Func<string, string> leer, Action<string, string> guardar)
    {
        _leer = leer;
        _guardar = guardar;
    }


    /// <summary>El valor guardado, para ponerlo en su campo.</summary>
    public string Leer(string clave)
    {
        string valor = _leer(clave) ?? "";
        _puesto[clave] = valor.Trim();
        return valor;
    }


    /// <summary>Guarda el campo si ya no tiene lo que se puso al leerlo. Dice si lo ha guardado.</summary>
    public bool Guardar(string clave, string? texto)
    {
        string valor = (texto ?? "").Trim();

        if (valor == _puesto.GetValueOrDefault(clave, ""))
        {
            return false;
        }

        _guardar(clave, valor);
        _puesto[clave] = valor;
        return true;
    }
}
