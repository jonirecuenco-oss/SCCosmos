#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace SCCosmos.Sincro;

// =============================================================
// LA AGENDA (WORD) DE LA REUNIÓN CON LOS ANCIANOS DE CADA VISITA
//
// Se hace en Windows desde la plantilla de Correspondencia y se guarda en
// Documentos, una por visita: se sincroniza y se ve también en el móvil.
// Hasta la v2.1.146 era un archivo del PC (%LocalAppData%\SCCosmos\Agendas).
// =============================================================

public static class AgendasVisita
{
    public static string Categoria(string codigo, string mes) => $"Agenda de la visita|{codigo}|{mes}";

    /// <summary>La de esa visita; null si no tiene.</summary>
    public static (int Id, string Nombre)? Buscar(SqliteConnection conexion, string codigo, string mes)
    {
        List<(int Id, string Nombre)> agendas = ArchivoCircuitoDatos.DeCategoria(conexion, Categoria(codigo, mes));
        return agendas.Count > 0 ? agendas[^1] : null;
    }

    /// <summary>Guarda la de esa visita, en lugar de la que tuviera. Devuelve su Id en Documentos.</summary>
    public static int Guardar(SqliteConnection conexion, string codigo, string mes, string nombre, byte[] contenido) =>
        ArchivoCircuitoDatos.Sustituir(conexion, Categoria(codigo, mes), Buscar(conexion, codigo, mes)?.Nombre ?? nombre, contenido);

    /// <summary>Los puntos a tratar: los que haya puesto el SC o, si no los ha cambiado, los que escribieron los ancianos en el formulario.</summary>
    public static List<string> Puntos(SqliteConnection conexion, string codigo, string mes)
    {
        try
        {
            string cambiados = ArchivoCircuitoDatos.LeerTexto(conexion, ProgramaWeb.ClaveAgendaPuntos(codigo, mes));

            if (cambiados.Length > 0 && JsonNode.Parse(cambiados) is JsonArray puntos)
            {
                return puntos.Select(p => p?.ToString().Trim() ?? "").Where(p => p.Length > 0).ToList();
            }
        }
        catch (JsonException)
        {
            // No se puede leer: los de los ancianos.
        }

        return ArchivoCircuitoDatos.LeerClave(conexion, ProgramaWeb.ClaveRecibido(codigo, mes))?["datos"] is JsonObject recibido
            ? ProgramaWeb.AEventos(recibido.ToJsonString()).Asuntos
            : new List<string>();
    }
}
