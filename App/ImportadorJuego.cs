using System.Globalization;
using System.Text.Json;

namespace GuildlandsTree.App;

/// <summary>
/// Convierte la respuesta «sheet» del juego (el JSON que ves en DevTools → Red) en un archivo de personaje
/// de esta aplicación (formato «guildlands-personaje-1»). No hace ninguna petición al juego: solo lee el texto pegado.
/// Datos: carpeta «datos_juego» junto al .exe (defs.json, nombres_es.json, pools.json).
/// Réplica de la fórmula de bonos del juego: bonos base + bonos del set. «rolledMods» son TIERS (1-3), no valores.
/// No modelado: temple (temper), engarces (sockets) y tintes.
/// </summary>
static class ImportadorJuego
{
    static Dictionary<int, JsonElement>? _defs;
    static JsonElement _nombres, _pools;
    static JsonDocument? _d1, _d2, _d3;

    static readonly string[] Atributos = { "strength", "agility", "intelligence", "charisma", "stamina" };
    static readonly Dictionary<string, string> Rareza = new()
    {
        ["common"] = "Común", ["uncommon"] = "Poco común", ["rare"] = "Raro", ["epic"] = "Épico", ["unique"] = "Único", ["legendary"] = "Legendario"
    };
    static readonly Dictionary<string, string> TipoRanura = new()
    {
        ["helm"] = "Casco", ["weapon"] = "Arma", ["shield"] = "Escudo", ["ring1"] = "Anillo",
        ["amulet"] = "Amuleto", ["chest"] = "Torso", ["cape"] = "Capa"
    };
    static readonly Dictionary<string, string> TipoArma = new()
    {
        ["sword"] = "Espada", ["axe"] = "Hacha", ["dagger"] = "Daga", ["bow"] = "Arco", ["crossbow"] = "Ballesta",
        ["staff"] = "Bastón", ["wand"] = "Vara", ["claw"] = "Garra", ["flask"] = "Frasco", ["arrow"] = "Flechas"
    };
    static readonly Dictionary<string, string> Atlas = new()
    {
        ["helm"] = "helm", ["weapon"] = "weapon", ["shield"] = "shield", ["chest"] = "armor"
    };

    static void Cargar()
    {
        if (_defs != null) return;
        string dir = Path.Combine(AppContext.BaseDirectory, "datos_juego");
        foreach (var n in new[] { "defs.json", "nombres_es.json", "pools.json" })
            if (!File.Exists(Path.Combine(dir, n)))
                throw new FileNotFoundException("Falta el archivo de datos: " + Path.Combine(dir, n));
        _d1 = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "defs.json")));
        _d2 = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "nombres_es.json")));
        _d3 = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "pools.json")));
        _nombres = _d2.RootElement; _pools = _d3.RootElement;
        var defs = new Dictionary<int, JsonElement>();
        foreach (var e in _d1.RootElement.EnumerateArray()) defs[e.GetProperty("id").GetInt32()] = e;
        _defs = defs;
    }

    static string? Txt(JsonElement e, string k) =>
        e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static string Nombre(string grupo, string clave, string alternativa) =>
        _nombres.GetProperty(grupo).TryGetProperty(clave, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : alternativa;

    static bool TieneNombre(string grupo, string clave) => _nombres.GetProperty(grupo).TryGetProperty(clave, out _);

    static string Fmt(string clave, double v) =>
        (v >= 0 ? "+" : "") + v.ToString("0.##", CultureInfo.InvariantCulture) + (clave.EndsWith("Pct") ? "%" : "");

    /// <summary>Bonos reales del objeto: base + bonos del set (el tier sale de rolledMods; 1 si no figura).</summary>
    static (Dictionary<string, double> mods, Dictionary<string, int> tier) CalcularMods(JsonElement def, JsonElement eq)
    {
        var mods = new Dictionary<string, double>();
        var tier = new Dictionary<string, int>();
        if (def.TryGetProperty("baseMods", out var bm))
            foreach (var p in bm.EnumerateObject()) mods[p.Name] = p.Value.GetDouble();

        var rolled = new Dictionary<string, int>();
        if (eq.TryGetProperty("rolledMods", out var rm) && rm.ValueKind == JsonValueKind.Object)
            foreach (var p in rm.EnumerateObject()) rolled[p.Name] = p.Value.GetInt32();

        string? set = Txt(def, "set");
        if (set != null)
        {
            var pool = new List<string>();
            if (def.TryGetProperty("modPool", out var mp) && mp.ValueKind == JsonValueKind.Array)
            {
                var lista = mp.EnumerateArray().Select(x => x.GetString()!).ToList();
                if (rolled.Count > 0) pool.Add(lista.FirstOrDefault(n => rolled.ContainsKey(n)) ?? lista[0]);
                else pool.AddRange(lista);
            }
            else
            {
                var xT = _pools.GetProperty("xT");
                string clave = xT.TryGetProperty(set, out _) ? set : (set.Contains('_') ? set[..set.IndexOf('_')] : set);
                if (xT.TryGetProperty(clave, out var arr))
                {
                    string rar = Txt(eq, "rarity") ?? "common";
                    int cuantos = _pools.GetProperty("o6").TryGetProperty(rar, out var c) ? c.GetInt32() : 1;
                    pool.AddRange(arr.EnumerateArray().Take(cuantos).Select(x => x.GetString()!));
                }
            }
            foreach (var st in pool)
            {
                int t = Math.Clamp(rolled.TryGetValue(st, out var r) ? r : 1, 1, 3);
                tier[st] = t;
                if (_pools.GetProperty("tiers").TryGetProperty(st, out var tt))
                    mods[st] = (mods.TryGetValue(st, out var b) ? b : 0) + tt[t - 1].GetDouble();
            }
        }
        if (eq.TryGetProperty("excellent", out var ex) && ex.ValueKind == JsonValueKind.True)
        {
            double k = _pools.GetProperty("Kfe").GetDouble();
            foreach (var clave in mods.Keys.ToList())
                if (mods[clave] > 0) mods[clave] = Math.Ceiling(mods[clave] * (1 + k));
        }
        return (mods, tier);
    }

    /// <summary>Icono del juego → ficha: «helm27» = celda del atlas (16 columnas de 32 px); «cape/cape_wolf» = items/cape-icons/cape_wolf.png.</summary>
    static Dictionary<string, object>? Arte(JsonElement def, string raza)
    {
        string? nombre = null;
        if (def.TryGetProperty("spriteByRace", out var sr) && sr.ValueKind == JsonValueKind.Object && sr.TryGetProperty(raza, out var s))
            nombre = s.GetString();
        nombre ??= Txt(def, "icon");
        if (string.IsNullOrEmpty(nombre)) return null;
        var c = System.Text.RegularExpressions.Regex.Match(nombre, @"^cape/(.+)$");
        if (c.Success) return new Dictionary<string, object> { ["cape"] = c.Groups[1].Value + ".png" };
        var m = System.Text.RegularExpressions.Regex.Match(nombre, @"^(armor|weapon|shield|helm|misc|jewel)(\d+)");
        if (!m.Success) return null;
        int i = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        return new Dictionary<string, object> { ["a"] = m.Groups[1].Value, ["c"] = i % 16, ["r"] = i / 16 };
    }

    /// <summary>Solo lo necesario para el motor de estadísticas (sin posición, ids de cuenta, etc.).</summary>
    static Dictionary<string, object?> DatosJuego(JsonElement sh)
    {
        var d = new Dictionary<string, object?>();
        foreach (var k in new[] { "id", "class", "race", "level", "exp", "energy", "strength", "agility", "intelligence", "charisma", "stamina", "equipped", "passives", "skills", "inClan" })
            if (sh.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Undefined) d[k] = v.Clone();
        // Hechizos y plegaria cambian poco: si ya se importaron antes para este personaje, se recuperan (se sobrescriben si pegas otros nuevos).
        if (d.TryGetValue("id", out var idv) && idv is JsonElement ide)
        {
            var cache = LeerCache(ide.ToString());
            if (cache != null)
                foreach (var k in new[] { "hechizos", "plegaria" })
                    if (cache.TryGetPropertyValue(k, out var n) && n != null) d[k] = n.DeepClone();
        }
        return d;
    }

    /// <summary>JSON de «sheet» → JSON de personaje de la app. «avisos» recoge lo que no se pudo importar.</summary>
    static string CarpetaCache => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GuildlandsTreeOptimizer", "cache");

    static System.Text.Json.Nodes.JsonObject? LeerCache(string id)
    {
        try
        {
            string f = System.IO.Path.Combine(CarpetaCache, id + ".json");
            return System.IO.File.Exists(f) ? System.Text.Json.Nodes.JsonNode.Parse(System.IO.File.ReadAllText(f))?.AsObject() : null;
        }
        catch { return null; }
    }

    /// <summary>Recuerda los hechizos y la plegaria de este personaje (por su id del juego) para reimportar solo el sheet.</summary>
    static void GuardarCache(System.Text.Json.Nodes.JsonObject juego)
    {
        try
        {
            string? id = juego["id"]?.ToString();
            if (string.IsNullOrEmpty(id)) return;
            var c = LeerCache(id) ?? new System.Text.Json.Nodes.JsonObject();
            foreach (var k in new[] { "hechizos", "plegaria" })
                if (juego[k] is { } n) c[k] = n.DeepClone();
            System.IO.Directory.CreateDirectory(CarpetaCache);
            System.IO.File.WriteAllText(System.IO.Path.Combine(CarpetaCache, id + ".json"), c.ToJsonString());
        }
        catch { /* la caché es una comodidad: si falla, no pasa nada */ }
    }

    /// <summary>Separa varios JSON pegados uno detrás de otro en objetos de primer nivel (respeta cadenas y escapes).</summary>
    public static List<string> SepararJson(string texto)
    {
        var res = new List<string>();
        int prof = 0, ini = -1; bool cad = false, esc = false;
        for (int i = 0; i < texto.Length; i++)
        {
            char ch = texto[i];
            if (cad) { if (esc) esc = false; else if (ch == '\\') esc = true; else if (ch == '"') cad = false; continue; }
            if (ch == '"') { if (prof > 0) cad = true; continue; }
            if (ch == '{') { if (prof == 0) ini = i; prof++; }
            else if (ch == '}' && prof > 0 && --prof == 0 && ini >= 0) { res.Add(texto.Substring(ini, i - ini + 1)); ini = -1; }
        }
        return res;
    }

    /// <summary>Qué respuesta del juego es: "hechizos", "plegaria", "comida", "inventario" o "sheet".</summary>
    public static string Tipo(string json) =>
        EsHechizos(json) ? "hechizos" : EsPlegaria(json) ? "plegaria" : EsComida(json) ? "comida" : EsInventario(json) ? "inventario" : "sheet";

    /// <summary>¿El texto pegado es la respuesta de hechizos ({"slots":…,"spells":[…]}) y no el sheet?</summary>
    public static bool EsHechizos(string json) => json.Contains("\"spells\"") && json.Contains("\"maxSlots\"");

    /// <summary>Añade al bloque «juego» del personaje los hechizos equipados (known + slot) de la respuesta de hechizos.</summary>
    public static string AgregarHechizos(string juegoJson, string hechizosJson)
    {
        var juego = System.Text.Json.Nodes.JsonNode.Parse(juegoJson)!.AsObject();
        using var doc = JsonDocument.Parse(hechizosJson);
        var r = doc.RootElement;
        var equipados = new System.Text.Json.Nodes.JsonArray();
        foreach (var s in r.GetProperty("spells").EnumerateArray())
        {
            if (!s.TryGetProperty("known", out var k) || k.ValueKind != JsonValueKind.True) continue;
            if (!s.TryGetProperty("slot", out var sl) || sl.ValueKind != JsonValueKind.Number) continue;
            equipados.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = s.GetProperty("id").GetString(),
                ["ranura"] = sl.GetInt32(),
                ["nivel"] = s.GetProperty("minLevel").GetInt32(),
                ["coste"] = s.GetProperty("cost").GetDouble(),
                ["tipoCoste"] = s.GetProperty("costKind").GetString(),
                ["recarga"] = s.GetProperty("cooldown").GetDouble(),
                ["potencia"] = s.GetProperty("power").GetDouble(),
            });
        }
        juego["hechizos"] = new System.Text.Json.Nodes.JsonObject
        {
            ["ranuras"] = r.GetProperty("slots").GetInt32(),
            ["max"] = r.GetProperty("maxSlots").GetInt32(),
            ["equipados"] = equipados,
        };
        GuardarCache(juego);
        return juego.ToJsonString();
    }

    /// <summary>¿El texto pegado es la respuesta de plegaria ({"level":…,"prayer":"…","faith":…,"faithMax":…})?</summary>
    public static bool EsPlegaria(string json) => json.Contains("\"faithMax\"") && json.Contains("\"prayer\"");

    /// <summary>Añade al bloque «juego» la plegaria elegida y la fe actual.</summary>
    public static string AgregarPlegaria(string juegoJson, string plegariaJson)
    {
        var juego = System.Text.Json.Nodes.JsonNode.Parse(juegoJson)!.AsObject();
        using var doc = JsonDocument.Parse(plegariaJson);
        var r = doc.RootElement;
        juego["plegaria"] = new System.Text.Json.Nodes.JsonObject
        {
            ["id"] = r.TryGetProperty("prayer", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null,
            ["fe"] = r.GetProperty("faith").GetDouble(),
            ["max"] = r.GetProperty("faithMax").GetDouble(),
            ["nivel"] = r.TryGetProperty("level", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetInt32() : 0,
        };
        GuardarCache(juego);
        return juego.ToJsonString();
    }

    /// <summary>¿El texto pegado es la respuesta de comida ({"buffs":…,"auto":…,"autoOn":…})?</summary>
    public static bool EsComida(string json) => json.Contains("\"autoOn\"") && json.Contains("\"buffs\"");

    /// <summary>Añade al bloque «juego» el plato de la ranura de comida (auto: {dishId, units}); sin plato lo deja vacío.</summary>
    public static string AgregarComida(string juegoJson, string comidaJson)
    {
        var juego = System.Text.Json.Nodes.JsonNode.Parse(juegoJson)!.AsObject();
        using var doc = JsonDocument.Parse(comidaJson);
        var r = doc.RootElement;
        juego.Remove("comida");
        juego.Remove("vip");
        if (r.TryGetProperty("vip", out var vp) && (vp.ValueKind == JsonValueKind.True || vp.ValueKind == JsonValueKind.False))
            juego["vip"] = vp.GetBoolean();
        if (r.TryGetProperty("auto", out var a) && a.ValueKind == JsonValueKind.Object)
        {
            juego["comida"] = new System.Text.Json.Nodes.JsonObject
            {
                ["id"] = a.GetProperty("dishId").GetInt32(),
                ["unidades"] = a.TryGetProperty("units", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetInt32() : 0,
            };
        }
        return juego.ToJsonString();
    }

    /// <summary>¿El texto pegado es el inventario de la cuenta ({"items":[{holderId,equippedSlot,defId,quantity…}]})?</summary>
    public static bool EsInventario(string json) => json.Contains("\"holderId\"") && json.Contains("\"equippedSlot\"");

    /// <summary>Guarda en «juego» las cantidades (poción, munición…) de los objetos equipados por este personaje.</summary>
    public static string AgregarInventario(string juegoJson, string inventarioJson)
    {
        var juego = System.Text.Json.Nodes.JsonNode.Parse(juegoJson)!.AsObject();
        string? id = juego["id"]?.ToString();
        if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("Este personaje no trae el identificador del juego. Vuelve a importar su «sheet» con la versión nueva del programa.");
        using var doc = JsonDocument.Parse(inventarioJson);
        var arr = new System.Text.Json.Nodes.JsonArray();
        foreach (var it in doc.RootElement.GetProperty("items").EnumerateArray())
        {
            if (!it.TryGetProperty("holderId", out var h) || h.ToString() != id) continue;
            if (!it.TryGetProperty("equippedSlot", out var sl) || sl.ValueKind != JsonValueKind.String || sl.GetString() == "none") continue;   // "none" = en la mochila, no equipado
            arr.Add(new System.Text.Json.Nodes.JsonObject
            {
                ["defId"] = it.GetProperty("defId").GetInt32(),
                ["ranura"] = sl.GetString(),
                ["cantidad"] = it.TryGetProperty("quantity", out var q) && q.ValueKind == JsonValueKind.Number ? q.GetInt32() : 1,
            });
        }
        juego["cantidades"] = arr;
        return juego.ToJsonString();
    }

    public static string Convertir(string sheetJson, int mazmorras, out List<string> avisos)
    {
        Cargar();
        avisos = new List<string>();
        using var doc = JsonDocument.Parse(sheetJson);
        var sh = doc.RootElement;
        if (sh.ValueKind != JsonValueKind.Object || !sh.TryGetProperty("equipped", out var equipped)
            || !sh.TryGetProperty("class", out var clase) || !sh.TryGetProperty("level", out var nivel))
            throw new InvalidDataException("Esto no parece la respuesta «sheet» del juego (faltan «equipped», «class» o «level»).");

        string raza = Txt(sh, "race") ?? throw new InvalidDataException("Falta «race» en el sheet.");
        var equipo = new Dictionary<string, object?>
        {
            ["helm"] = null, ["weapon"] = null, ["shield"] = null, ["chest"] = null,
            ["ring1"] = null, ["ring2"] = null, ["amulet"] = null, ["cape"] = null
        };

        var mascota = new Dictionary<string, double>();
        foreach (var e in equipped.EnumerateArray())
        {
            int id = e.GetProperty("defId").GetInt32();
            if (!_defs!.TryGetValue(id, out var def)) { avisos.Add("Objeto desconocido (defId " + id + "): se ignora."); continue; }
            string slot = Txt(def, "slot") ?? "none";
            if (slot == "none")
            {
                // La mascota da bonos (como pieza de equipo); pociones, monturas, bolsas y munición no.
                if (Txt(def, "category") == "pet" && def.TryGetProperty("baseMods", out var pm))
                    foreach (var p in pm.EnumerateObject())
                        mascota[p.Name] = (mascota.TryGetValue(p.Name, out var acc) ? acc : 0) + p.Value.GetDouble();
                continue;
            }
            if (slot == "ring1" && equipo["ring1"] != null) slot = "ring2";
            if (!equipo.ContainsKey(slot)) { avisos.Add("Ranura no soportada: " + slot); continue; }

            string? tipoArma = Txt(def, "weaponType");
            string baseSlot = slot == "ring2" ? "ring1" : slot;
            string nombre = Nombre("noun", tipoArma != null ? "weapon." + tipoArma : baseSlot, TipoRanura.GetValueOrDefault(baseSlot, baseSlot));
            string? set = Txt(def, "set");
            if (set != null)
            {
                string claveSet = TieneNombre("set", set) ? set : (set.Contains('_') ? set[..set.LastIndexOf('_')] : set);
                nombre += " de " + Nombre("set", claveSet, set);
            }

            var (mods, tier) = CalcularMods(def, e);
            var lista = mods.Where(kv => kv.Value != 0)
                .Select(kv => new[] { Nombre("mod", kv.Key, kv.Key), Fmt(kv.Key, kv.Value), tier.TryGetValue(kv.Key, out var t) ? "T" + t : "" })
                .ToList();

            var it = new Dictionary<string, object?>
            {
                ["nombre"] = nombre,
                ["tipo"] = TipoRanura.GetValueOrDefault(baseSlot, baseSlot),
                ["rareza"] = Rareza.GetValueOrDefault(Txt(e, "rarity") ?? "common", "Común"),
                ["nivel"] = def.TryGetProperty("minLevel", out var ml) ? ml.GetInt32() : 1,
                ["mods"] = lista
            };
            if (tipoArma != null) it["tipoArma"] = TipoArma.GetValueOrDefault(tipoArma, tipoArma);
            var art = Arte(def, raza);
            if (art != null) it["art"] = art;
            else avisos.Add(nombre + ": sin icono (elígelo en la ficha).");
            if (e.TryGetProperty("excellent", out var ex) && ex.ValueKind == JsonValueKind.True) it["nota"] = "Excelente";
            equipo[slot] = it;
        }
        // «Otros bonos»: aquí van los de la mascota (los de ficha se suman con el equipo).
        equipo["otros"] = new Dictionary<string, object?>
        {
            ["mods"] = mascota.Where(kv => kv.Value != 0)
                .Select(kv => new[] { Nombre("mod", kv.Key, kv.Key), Fmt(kv.Key, kv.Value), "" }).ToList()
        };
        if (mascota.Count > 0) avisos.Add("Mascota: sus bonos (" + string.Join(", ", mascota.Select(kv => Nombre("mod", kv.Key, kv.Key) + " " + Fmt(kv.Key, kv.Value))) + ") se han puesto en «Otros bonos». Si tienes la pasiva de mascotas, el juego los multiplica y aquí no.");

        var atributos = Atributos.Select(k => sh.TryGetProperty(k, out var v) ? v.GetInt32() : 0).ToArray();
        var pj = new Dictionary<string, object?>
        {
            ["formato"] = "guildlands-personaje-1",
            ["nombre"] = Txt(sh, "name") ?? "Personaje",
            ["raza"] = raza,
            ["clase"] = clase.GetString(),
            ["nivel"] = nivel.GetInt32(),
            ["mazmorras"] = mazmorras,
            ["reparto"] = null,                                   // la app lo deduce de atributos_juego − base de clase/raza
            ["atributos_juego"] = atributos,
            ["puntos_sin_gastar"] = sh.TryGetProperty("unspentPoints", out var up) ? up.GetInt32() : 0,
            ["equipo"] = equipo,
            ["juego"] = DatosJuego(sh)                            // datos del sheet para calcular las estadísticas reales en la ficha
        };
        return JsonSerializer.Serialize(pj, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }
}
