using System.Text.Json;
using System.Text.Json.Nodes;
using Jint;

namespace GuildlandsTree.Core;

/// <summary>
/// Motor de estadísticas del juego (motor_juego.js, extraído del bundle) ejecutado dentro de .NET con Jint.
/// Única fuente de verdad: si el juego cambia sus fórmulas, se regenera motor_juego.js y no se toca C#.
/// Entrada = el bloque «juego» de un personaje guardado (o la respuesta «sheet» del juego).
/// </summary>
public sealed class GameEngine
{
    readonly Engine _js = new();

    public GameEngine(string motorJsPath, string defsJsonPath)
    {
        _js.Execute("var window = globalThis;");
        _js.Execute(File.ReadAllText(motorJsPath));
        _js.Execute("function __cargar(j){GLMotor.cargarDefs(j);} function __ev(j){return GLMotor.evaluarJson(j);} function __mods(j){return GLMotor.modsEquipo(j);}");
        _js.Invoke("__cargar", File.ReadAllText(defsJsonPath));
    }

    /// <summary>Todas las estadísticas finales (clave del motor → valor), con el equipo y los pasivos tal cual vienen en la hoja.</summary>
    public Dictionary<string, double> Evaluate(JsonNode sheet)
    {
        var r = _js.Invoke("__ev", sheet.ToJsonString()).ToString();
        return JsonSerializer.Deserialize<Dictionary<string, double>>(r)!;
    }

    /// <summary>
    /// Congela el equipo de una hoja (suma de modificadores, bonos de set, arma) para poder evaluar muchas veces
    /// cambiando solo los pasivos del árbol y los atributos repartidos, sin volver a procesar los objetos.
    /// </summary>
    public JsonObject FreezeGear(JsonNode sheet)
    {
        var m = JsonNode.Parse(_js.Invoke("__mods", sheet.ToJsonString()).ToString())!;
        var b = JsonNode.Parse(sheet.ToJsonString())!.AsObject();
        b["equipped"] = new JsonArray();
        b["extraMods"] = m["mods"]!.DeepClone();
        b["entradaExtra"] = m["extra"]!.DeepClone();
        b["armaDefId"] = m["armaDefId"]?.DeepClone();
        return b;
    }

    /// <summary>Evalúa una hoja congelada con otros pasivos (suma de los efectos de los nodos) y/o atributos base+reparto.</summary>
    public Dictionary<string, double> Evaluate(JsonObject frozen, IReadOnlyDictionary<string, double>? passives, IReadOnlyList<double>? attrs = null)
    {
        var s = JsonNode.Parse(frozen.ToJsonString())!.AsObject();
        if (passives != null)
        {
            var po = new JsonObject();
            foreach (var kv in passives) po[kv.Key] = kv.Value;
            s["passives"] = po;
        }
        if (attrs != null)
            for (int i = 0; i < 5 && i < attrs.Count; i++) s[StatModel.AttrOrder[i]] = attrs[i];
        return Evaluate(s);
    }

    /// <summary>Lee el bloque «juego» de un personaje guardado por la app; si el fichero ya es una hoja cruda del juego, la usa tal cual.</summary>
    public static JsonNode LoadSheet(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        return root["juego"] ?? root;
    }
}
