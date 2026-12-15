using System.Text.RegularExpressions;

namespace SCCosmos.Sincro;

// =============================================================
// DE QUIÉN ES CADA REGISTRO DE TERRITORIO
//
// «NombreVinculado» (TerritoriosVisitaV3): la persona de la congregación,
// vacío (sin revisar: se propone la que más se parece) o «Sin asignar»,
// elegido a propósito porque ya no está en la congregación, fue una campaña
// o por otra razón. Antes «Sin asignar» se guardaba vacío y, al volver a
// abrir la página, se ponía otra vez la persona que más se parecía.
// =============================================================

public static class VinculoTerritorio
{
    /// <summary>Lo que se guarda (lo que las versiones anteriores ya enseñan como «sin asignar»).</summary>
    public const string SinAsignar = "-- Sin Asignar --";

    /// <summary>Lo que se ve.</summary>
    public const string TextoSinAsignar = "Sin asignar";


    public static bool EsSinAsignar(string? vinculo) =>
        string.Equals((vinculo ?? "").Trim(), SinAsignar, StringComparison.OrdinalIgnoreCase)
        || string.Equals((vinculo ?? "").Trim(), TextoSinAsignar, StringComparison.OrdinalIgnoreCase);


    /// <summary>
    /// Si en «Asignado a» pone que fue una campaña («CAMPAÑA», «Campaña de la Conmemoración»), y no
    /// una persona (hay quien se apellida Campaña).
    /// </summary>
    public static bool EsCampana(string? asignadoA) =>
        Regex.IsMatch(
            (asignadoA ?? "").Trim(),
            @"^campa[ñn]as?( (de|del|especial|conmemoraci[oó]n|memorial|invitaci[oó]n|asamblea)\b.*| \d+)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
