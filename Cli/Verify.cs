using System.Text.Json.Nodes;
using GuildlandsTree.Core;

namespace GuildlandsTree.Cli;

/// <summary>
///   dotnet run --project Cli verify personajes\Helios.json
/// Evalúa el personaje con el motor del juego (Jint) y comprueba que la versión «congelada» (equipo fijo + pasivos
/// de la hoja) da exactamente lo mismo. Compara a mano las cifras impresas con las de la ficha del juego.
/// </summary>
static class Verify
{
    public static int Run(string path)
    {
        var dir = AppContext.BaseDirectory;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var eng = new GameEngine(Path.Combine(dir, "motor_juego.js"), Path.Combine(dir, "defs.json"));
        Console.WriteLine($"Motor cargado en {sw.ElapsedMilliseconds} ms");
        var sheet = GameEngine.LoadSheet(path);
        Console.WriteLine($"{sheet["class"]} nivel {sheet["level"]}");

        sw.Restart();
        var a = eng.Evaluate(sheet);
        Console.WriteLine($"1ª evaluación: {sw.ElapsedMilliseconds} ms");
        var frozen = eng.FreezeGear(sheet);
        var passives = new Dictionary<string, double>();
        if (sheet["passives"] is JsonObject po)
            foreach (var kv in po) if (kv.Value is JsonValue v && v.TryGetValue<double>(out var d)) passives[kv.Key] = d;
        var b = eng.Evaluate(frozen, passives);

        sw.Restart();
        const int N = 50;
        for (int i = 0; i < N; i++) eng.Evaluate(frozen, passives);
        Console.WriteLine($"Evaluación con equipo congelado: {sw.ElapsedMilliseconds / (double)N:F1} ms de media");

        int dif = 0;
        foreach (var k in a.Keys)
            if (Math.Abs(a[k] - b.GetValueOrDefault(k)) > 1e-9) { dif++; Console.WriteLine($"  DIFERENCIA {k}: completa {a[k]} / congelada {b.GetValueOrDefault(k)}"); }
        Console.WriteLine(dif == 0 ? "OK: la evaluación congelada coincide con la completa." : $"¡{dif} diferencias!");
        Console.WriteLine();
        foreach (var k in a.Keys) Console.WriteLine($"  {k,-16} {a[k],10:F2}");
        return dif == 0 ? 0 : 1;
    }
}
