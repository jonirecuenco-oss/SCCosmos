#nullable enable

namespace SCCosmos.Sincro;

// ============================================================
// LOS PRIVILEGIOS QUE SE TOMAN DE JW HUB
//
// Al leer a cada persona solo se guardan los privilegios que contienen
// alguno de estos (por eso «Coordinador» trae también «Coordinador de
// alojamiento…»), y al comparar con la ficha solo cuentan estos. Una sola
// lista para el PC (SincronizadorJWHub) y el móvil (JwHubExtractorAndroid,
// JwHubSyncAnalysisService, JwHubSyncConflictPage). Los instructores de
// idioma, de la EER y de la Escuela para Ancianos, desde la v2.1.132 (para
// «Instructores» de Inicio: ResumenActividadInicio).
// ============================================================

public static class PrivilegiosJwHub
{
    public static readonly string[] Permitidos =
    {
        "Instructor de la Escuela del Servicio de Precursor",
        "Instructor de idioma",
        "Instructor de la EER",
        "Instructor de la Escuela para Ancianos de Congregación",
        "Superintendente de circuito sustituto",
        "Miembro del CEH",
        "Superintendente de asamblea",
        "Coordinador",
        "Secretario",
        "Miembro del GVP",
        "Persona que pertenece a una entidad del LDC",
        "Superintendente auxiliar de asamblea"
    };
}
