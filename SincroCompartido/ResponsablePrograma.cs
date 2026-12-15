namespace SCCosmos.Sincro;

// =========================================================
// DE QUIÉN ES CADA ACTIVIDAD DEL PROGRAMA
// En la base se guarda «SC», «Esposa» o «Ambos» (los programas antiguos, también
// «Joni» y «Rebe»); en pantalla se ven los nombres de Configuración, nunca «SC»
// ni «esposa». Lo usan Windows, la app y el widget.
// =========================================================

public static class ResponsablePrograma
{
    public const string SC = "SC";
    public const string Esposa = "Esposa";
    public const string Ambos = "Ambos";


    /// <summary>«SC», «Esposa» o «Ambos»; otra cosa (vacío, un acompañante, «Comida»…), tal cual.</summary>
    public static string Normalizar(string? responsable, string? nombreSC = "", string? nombreEsposa = "")
    {
        string valor = (responsable ?? "").Trim();

        if (Es(SC) || Es("Joni") || Es(nombreSC))
        {
            return SC;
        }

        if (Es(Esposa) || Es("Rebe") || Es(nombreEsposa))
        {
            return Esposa;
        }

        return Es(Ambos) ? Ambos : valor;

        bool Es(string? otro) =>
            !string.IsNullOrWhiteSpace(otro) && string.Equals(valor, otro.Trim(), StringComparison.OrdinalIgnoreCase);
    }


    /// <summary>El nombre para la pantalla («» si no está puesto en Configuración); «Ambos» y lo demás, tal cual.</summary>
    public static string Nombre(string? responsable, string? nombreSC, string? nombreEsposa) =>
        Normalizar(responsable, nombreSC, nombreEsposa) switch
        {
            SC => (nombreSC ?? "").Trim(),
            Esposa => (nombreEsposa ?? "").Trim(),
            string otro => otro
        };


    /// <summary>Lo que se elige al añadir o editar una actividad: lo que se guarda y lo que se ve.</summary>
    public static (string Valor, string Texto)[] Opciones(string? nombreSC, string? nombreEsposa) =>
        new[]
        {
            (SC, string.IsNullOrWhiteSpace(nombreSC) ? SC : nombreSC.Trim()),
            (Esposa, string.IsNullOrWhiteSpace(nombreEsposa) ? Esposa : nombreEsposa.Trim()),
            (Ambos, Ambos)
        };
}
