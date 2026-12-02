using System.Globalization;
using System.Text;
using GuildlandsTree.Core;

namespace GuildlandsTree.App;

// El diseño (controles, posiciones, tamaños) está en MainForm.Designer.cs: se edita en el diseñador de Visual Studio.
public partial class MainForm : Form
{
    sealed record ClassItem(string Key, string Text) { public override string ToString() => Text; }

    readonly TreeData _tree = null!;
    CancellationTokenSource? _cts;
    readonly NumericUpDown[] nudAlloc;          // FUE, AGI, INT, CAR, VIT (puntos repartidos)
    readonly NumericUpDown[] nudGearAttr;       // FUE, AGI, INT, CAR, VIT de equipo
    readonly CheckBox[] chkGlyph;               // vapor, agua, brasa, luz
    readonly Dictionary<string, NumericUpDown> _w;   // pesos del objetivo por clave
    TreeCanvas? _canvas;
    string _clase = "wizard";                   // clase del último enlace/árbol mostrado
    bool _loading = true;

    public MainForm()
    {
        InitializeComponent();
        nudAlloc = new[] { nudFue, nudAgi, nudInt, nudCar, nudVit };
        nudGearAttr = new[] { nudGFue, nudGAgi, nudGInt, nudGCar, nudGVit };
        chkGlyph = new[] { chkVapor, chkAgua, chkBrasa, chkLuz };
        _w = new Dictionary<string, NumericUpDown>
        {
            ["phys"] = nudWPhys, ["magic"] = nudWMagic, ["hp"] = nudWHp, ["armor"] = nudWArmor, ["mana"] = nudWMana,
            ["regen"] = nudWRegen, ["heal"] = nudWHeal, ["evasion"] = nudWEvasion, ["cast"] = nudWCast,
            ["cdr"] = nudWCdr, ["cost"] = nudWCost, ["slots"] = nudWSlot
        };

        // En tiempo de diseño no hay datos ni gráficos: solo se cargan al ejecutar.
        if (System.ComponentModel.LicenseManager.UsageMode == System.ComponentModel.LicenseUsageMode.Designtime) return;

        var dir = AppContext.BaseDirectory;
        var json = Path.Combine(dir, "guildlands_tree_v5.json");
        var cls = Path.Combine(dir, "guildlands_classes.json");
        if (!File.Exists(json) || !File.Exists(cls))
        { MessageBox.Show("Faltan guildlands_tree_v5.json o guildlands_classes.json junto al .exe"); Environment.Exit(1); }
        _tree = TreeData.Load(json);
        var cd = ClassData.Load(cls);

        cmbClass.Items.Clear();
        foreach (var kv in cd.Classes.OrderBy(k => k.Value.Name))
            cmbClass.Items.Add(new ClassItem(kv.Key, $"{kv.Value.Name} — {kv.Value.Role}"));
        cmbRace.SelectedItem = "gnome";
        SelectClass("wizard");
        _loading = false;
        ApplyDefaultWeights();

        var render = Path.Combine(dir, "guildlands_render.json");
        if (File.Exists(render))
        {
            _canvas = new TreeCanvas(render, _tree.Combat, TooltipFor) { Dock = DockStyle.Fill };
            _canvas.StartRaces = _tree.Meta.RaceStart.ToDictionary(kv => kv.Value, kv => kv.Key);
            pnlArbol.Controls.Add(_canvas);
            if (_canvas.Mensaje.Length > 0) lblStatus.Text = _canvas.Mensaje;
        }
        else lblStatus.Text = "Falta guildlands_render.json: no se dibujará el árbol.";
        CheckAlloc();
    }

    string? TooltipFor(int id)
    {
        if (!_tree.Nodes.TryGetValue(id, out var n)) return null;
        return string.IsNullOrEmpty(n.Name) ? $"[{id}] {n.Text}" : $"{n.Name}  [{id}]\n{n.Text}";
    }

    string CurrentClass => (cmbClass.SelectedItem as ClassItem)?.Key ?? "wizard";
    void SelectClass(string key)
    {
        for (int i = 0; i < cmbClass.Items.Count; i++)
            if (cmbClass.Items[i] is ClassItem ci && ci.Key == key) { cmbClass.SelectedIndex = i; return; }
    }

    void ApplyDefaultWeights()
    {
        var w = StatModel.DefaultWeights(CurrentClass);
        foreach (var kv in _w) kv.Value.Value = (decimal)(w.TryGetValue(kv.Key, out var v) ? v : 0);
    }

    // ---- eventos (enlazados desde el diseñador) ----
    void MainForm_Load(object? sender, EventArgs e) { }

    /// <summary>Rellena todos los campos con el personaje de la solapa «Ejemplo»: Scorpio, paladín humano nivel 38.</summary>
    void mnuEjemplo_Click(object? sender, EventArgs e)
    {
        _loading = true;
        cmbRace.SelectedItem = "human"; SelectClass("paladin");
        nudLevel.Value = 38; nudDungeons.Value = 5;
        int[] reparto = { 45, 3, 0, 2, 24 };                 // FUE AGI INT CAR VIT puestos (suman 2·(38−1) = 74)
        for (int i = 0; i < 5; i++) nudAlloc[i].Value = reparto[i];
        int[] eq = { 5, 8, 5, 11, 5 };                       // atributos de equipo de la ficha (base + equipo)
        for (int i = 0; i < 5; i++) nudGearAttr[i].Value = eq[i];
        nudGPhys.Value = 38; nudGMagic.Value = 29; nudGMana.Value = 58; nudGHp.Value = 176;
        nudGArmorPct.Value = 18; nudGDefPct.Value = 9; nudGCritPct.Value = 4;
        _loading = false;
        ApplyDefaultWeights();
        PushFicha();
        tabMain.SelectedTab = tabResumen;
        MessageBox.Show("Cargado: Scorpio (Paladín humano, nivel 38, 5 mazmorras) con su equipo.\nPulsa «Generar árbol» para calcular el árbol.", "Personaje de ejemplo");
    }

    // ---- Solapa «Ejemplo del personaje»: ficha.html (HTML/CSS original del juego) dentro de un WebView2 ----
    bool _fichaListo, _fichaIniciando, _fichaCargada;
    TaskCompletionSource? _navTcs;
    string _nombrePj = "";
    string? _juegoJson;   // datos del juego (sheet) del personaje importado: alimentan el panel de Estadísticas de la ficha
    const double FichaAncho = 1400, FichaAlto = 830;      // tamaño de referencia con el que se ve entera

    void tabMain_SelectedIndexChanged(object? sender, EventArgs e)
    {
        if (tabMain.SelectedTab == tabFicha && !_fichaListo && !_fichaIniciando) _ = IniciarFichaAsync();
    }

    static string? BuscarRaizFicha()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "ficha.html")) && Directory.Exists(Path.Combine(d.FullName, "guildlands_assets")))
                return d.FullName;
        return null;
    }

    async Task IniciarFichaAsync()
    {
        _fichaIniciando = true;
        try
        {
            var raiz = BuscarRaizFicha();
            if (raiz == null)
            {
                MessageBox.Show("No encuentro 'ficha.html' junto a la carpeta 'guildlands_assets' (la busco subiendo desde el .exe).", "Ejemplo del personaje");
                return;
            }
            var env = await Microsoft.Web.WebView2.Core.CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetTempPath(), "GuildlandsTreeOptimizer_WebView2"));
            await wvFicha.EnsureCoreWebView2Async(env);
            var cw = wvFicha.CoreWebView2;
            cw.SetVirtualHostNameToFolderMapping("guildlands.local", raiz, Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow);
            cw.Settings.AreDefaultContextMenusEnabled = false;
            cw.Settings.AreDevToolsEnabled = false;
            cw.Settings.IsZoomControlEnabled = false;
            cw.Settings.IsStatusBarEnabled = false;
            cw.WebMessageReceived += cw_WebMessageReceived;
            cw.NavigationCompleted += (_, _) => { _fichaCargada = true; _navTcs?.TrySetResult(); PushFicha(); if (chkEquipoFicha.Checked) _ = RellenarDesdeFicha(false, true); };
            cw.Navigate("https://guildlands.local/ficha.html");
            _fichaListo = true;
            AjustarZoomFicha();
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo iniciar el visor de la ficha (WebView2).\n\n" + ex.Message +
                "\n\nInstala el «WebView2 Runtime» de Microsoft: https://go.microsoft.com/fwlink/p/?LinkId=2124703", "Ejemplo del personaje");
        }
        finally { _fichaIniciando = false; }
    }

    static string NombreRaza(string r) => r switch
    {
        "human" => "Humano", "elf" => "Elfo", "orc" => "Orco", "drow" => "Drow", "dwarf" => "Enano", "gnome" => "Gnomo", _ => r
    };

    /// <summary>Carga la ficha si aún no se ha abierto (hace falta para leer/escribir el equipo).</summary>
    async Task<bool> AsegurarFichaAsync()
    {
        if (_fichaCargada && wvFicha.CoreWebView2 != null) return true;
        tabMain.SelectedTab = tabFicha;                                   // normalmente dispara IniciarFichaAsync
        if (!_fichaListo && !_fichaIniciando) _ = IniciarFichaAsync();    // por si la solapa ya estaba seleccionada
        // Espera sondeando (máx. 20 s). Antes se esperaba a un TaskCompletionSource que IniciarFichaAsync podía
        // sustituir, y entonces la app se quedaba colgada los 20 s completos.
        for (int i = 0; i < 200 && !(_fichaCargada && wvFicha.CoreWebView2 != null); i++) await Task.Delay(100);
        return _fichaCargada && wvFicha.CoreWebView2 != null;
    }

    async void mnuGuardarPj_Click(object? sender, EventArgs e)
    {
        if (!await AsegurarFichaAsync()) { MessageBox.Show("No se pudo cargar la ficha (WebView2), que es donde está el equipo.", "Guardar personaje"); return; }
        using var dlg = new SaveFileDialog { Filter = "Personaje de Guildlands (*.json)|*.json", FileName = _nombrePj.Length > 0 ? _nombrePj : "personaje", Title = "Guardar personaje" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            string raw = await wvFicha.CoreWebView2.ExecuteScriptAsync("GLGetItems()");
            string itemsJson = System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? "{}";
            var obj = new Dictionary<string, object?>
            {
                ["formato"] = "guildlands-personaje-1",
                ["nombre"] = _nombrePj.Length > 0 ? _nombrePj : Path.GetFileNameWithoutExtension(dlg.FileName),   // nombre del personaje (no del archivo): la ficha busca la figura con él
                ["raza"] = (string)cmbRace.SelectedItem!, ["clase"] = CurrentClass,
                ["nivel"] = (int)nudLevel.Value, ["mazmorras"] = (int)nudDungeons.Value,
                ["reparto"] = nudAlloc.Select(n => (int)n.Value).ToArray(),
                ["equipo"] = System.Text.Json.JsonDocument.Parse(itemsJson).RootElement.Clone()
            };
            if (_juegoJson != null) obj["juego"] = System.Text.Json.JsonDocument.Parse(_juegoJson).RootElement.Clone();
            File.WriteAllText(dlg.FileName, System.Text.Json.JsonSerializer.Serialize(obj, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            if (_nombrePj.Length == 0) _nombrePj = Path.GetFileNameWithoutExtension(dlg.FileName);
            PushFicha();
        }
        catch (Exception ex) { MessageBox.Show("No se pudo guardar el personaje.\n\n" + ex.Message, "Guardar personaje"); }
    }

    async void mnuAbrirPj_Click(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog { Filter = "Personaje de Guildlands (*.json)|*.json", Title = "Abrir personaje" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        await AbrirPersonajeAsync(File.ReadAllText(dlg.FileName), "Abrir personaje");
    }

    /// <summary>Importar del juego: pegar el JSON de «sheet» → se convierte y se carga como un personaje abierto.</summary>
    async void mnuImportarJuego_Click(object? sender, EventArgs e)
    {
        using var dlg = new ImportarForm((int)nudDungeons.Value);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        // Se pueden pegar varias respuestas seguidas (sheet, spells, prayer, food, items): se reparten solas, el sheet primero.
        var partes = ImportadorJuego.SepararJson(dlg.SheetJson);
        if (partes.Count == 0) partes.Add(dlg.SheetJson);
        var sheets = partes.Where(p => ImportadorJuego.Tipo(p) == "sheet").ToList();
        var extras = partes.Where(p => ImportadorJuego.Tipo(p) != "sheet").ToList();
        if (sheets.Count > 1) { MessageBox.Show("Has pegado más de un «sheet». Importa un personaje cada vez.", "Importar del juego"); return; }

        var hechos = new List<string>(); var fallos = new List<string>(); var graves = new List<string>(); bool sinIcono = false;
        if (sheets.Count == 1)
        {
            try
            {
                string json = ImportadorJuego.Convertir(sheets[0], dlg.Mazmorras, out var avisos);
                await AbrirPersonajeAsync(json, "Importar del juego");
                hechos.Add("sheet");
                sinIcono = avisos.Any(a => a.Contains("sin icono"));
                graves = avisos.Where(a => !a.Contains("sin icono") && !a.StartsWith("Mascota:")).ToList();
            }
            catch (Exception ex) { MessageBox.Show("No se pudo importar.\n\n" + ex.Message, "Importar del juego"); return; }
        }
        else if (_juegoJson == null && extras.Count > 0)
        {
            MessageBox.Show("Primero importa el «sheet» del personaje (puedes pegarlo junto con los demás).", "Importar del juego"); return;
        }

        // Orden fijo para que el resultado no dependa del orden de pegado.
        foreach (var tipo in new[] { "hechizos", "plegaria", "comida", "inventario" })
            foreach (var x in extras.Where(p => ImportadorJuego.Tipo(p) == tipo))
            {
                try
                {
                    _juegoJson = tipo switch
                    {
                        "hechizos" => ImportadorJuego.AgregarHechizos(_juegoJson!, x),
                        "plegaria" => ImportadorJuego.AgregarPlegaria(_juegoJson!, x),
                        "comida" => ImportadorJuego.AgregarComida(_juegoJson!, x),
                        _ => ImportadorJuego.AgregarInventario(_juegoJson!, x),
                    };
                    hechos.Add(tipo);
                }
                catch (Exception ex) { fallos.Add(tipo + ": " + ex.Message); }
            }

        if (extras.Count > 0 && _juegoJson != null && wvFicha.CoreWebView2 != null)
            await wvFicha.CoreWebView2.ExecuteScriptAsync("GLSetSheet(" + System.Text.Json.JsonSerializer.Serialize(_juegoJson) + ")");

        lblStatus.Text = (hechos.Count > 0 ? "Importado: " + string.Join(", ", hechos) + (sheets.Count == 1 ? " · " + _nombrePj : "") + ". Usa Archivo → Guardar personaje para conservarlo." : "Nada que importar.")
            + (sinIcono ? " (Hay objetos sin icono: elígelos en la ficha.)" : "");
        if (graves.Count > 0) MessageBox.Show("Importado, con avisos:\n\n• " + string.Join("\n• ", graves), "Importar del juego");
        if (fallos.Count > 0) MessageBox.Show("No se pudo importar:\n\n• " + string.Join("\n• ", fallos), "Importar del juego");
    }

    async Task AbrirPersonajeAsync(string textoJson, string titulo)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(textoJson);
            var r = doc.RootElement;
            if (!r.TryGetProperty("formato", out var f) || f.GetString() != "guildlands-personaje-1") throw new InvalidDataException("No es un archivo de personaje de esta aplicación.");
            if (!await AsegurarFichaAsync()) throw new InvalidOperationException("No se pudo cargar la ficha (WebView2).");
            _nombrePj = r.TryGetProperty("nombre", out var nm) ? nm.GetString() ?? "" : "";
            _loading = true;
            cmbRace.SelectedItem = r.GetProperty("raza").GetString(); SelectClass(r.GetProperty("clase").GetString()!);
            nudLevel.Value = r.GetProperty("nivel").GetInt32(); nudDungeons.Value = r.GetProperty("mazmorras").GetInt32();
            if (r.TryGetProperty("reparto", out var rep) && rep.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                int i = 0; foreach (var x in rep.EnumerateArray()) { if (i < 5) nudAlloc[i].Value = x.GetInt32(); i++; }
            }
            else if (r.TryGetProperty("atributos_juego", out var ag) && ag.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                // archivo importado del juego: reparto = atributos de la hoja (sin equipo) − base de clase/raza
                for (int k = 0; k < 5; k++) nudAlloc[k].Value = 0;
                var ba = GuildlandsTree.Core.StatModel.BaseAttrs(BuildParams());
                int i = 0;
                foreach (var x in ag.EnumerateArray())
                {
                    if (i < 5) nudAlloc[i].Value = Math.Clamp((int)Math.Round(x.GetInt32() - ba[i]), (int)nudAlloc[i].Minimum, (int)nudAlloc[i].Maximum);
                    i++;
                }
            }
            _loading = false;
            ApplyDefaultWeights(); CheckAlloc();
            await wvFicha.CoreWebView2.ExecuteScriptAsync("GLSetItems(" + System.Text.Json.JsonSerializer.Serialize(r.GetProperty("equipo").GetRawText()) + ")");
            _juegoJson = r.TryGetProperty("juego", out var jg) && jg.ValueKind == System.Text.Json.JsonValueKind.Object ? jg.GetRawText() : null;
            await wvFicha.CoreWebView2.ExecuteScriptAsync("GLSetSheet(" + (_juegoJson == null ? "null" : System.Text.Json.JsonSerializer.Serialize(_juegoJson)) + ")");
            PushFicha();
            chkEquipoFicha.Checked = true;                    // el equipo de la ficha rellena los campos
            if (chkEquipoFicha.Checked) _ = RellenarDesdeFicha(false, true);
        }
        catch (Exception ex) { _loading = false; MessageBox.Show("No se pudo abrir el personaje.\n\n" + ex.Message, titulo); }
    }

    bool _fichaSync;   // evita el bucle ficha → campos → ficha

    /// <summary>App → ficha: base de clase/raza, puntos repartidos y nivel actuales.</summary>
    void PushFicha()
    {
        if (!_fichaListo || _fichaSync || _loading || wvFicha.CoreWebView2 == null) return;
        try
        {
            var bp = BuildParams(); var ba = GuildlandsTree.Core.StatModel.BaseAttrs(bp);
            string js = string.Format(CultureInfo.InvariantCulture, "GLInit({{base:[{0}],alloc:[{1}],nivel:{2},clase:'{3}',raza:'{4}'{5}}})",
                string.Join(",", Enumerable.Range(0, 5).Select(i => (ba[i] - bp.Alloc[i]).ToString(CultureInfo.InvariantCulture))),
                string.Join(",", bp.Alloc), (int)nudLevel.Value,
                GuildlandsTree.Core.ClassData.Current.Classes[bp.Class].Name.Replace("'", ""), NombreRaza(bp.Race),
                _nombrePj.Length > 0 ? ",nombre:'" + _nombrePj.Replace("'", "").Replace("\\", "") + "'" : "");
            _ = wvFicha.CoreWebView2.ExecuteScriptAsync(js);
            var raiz = BuscarRaizFicha();                       // capas disponibles para el selector de iconos
            var dirCapas = raiz == null ? null : Path.Combine(raiz, "guildlands_assets", "items", "cape-icons");
            if (dirCapas != null && Directory.Exists(dirCapas))
            {
                var capas = Directory.GetFiles(dirCapas, "*.png").Select(f => Path.GetFileName(f)).OrderBy(f => f);
                _ = wvFicha.CoreWebView2.ExecuteScriptAsync("GLCapes(" + System.Text.Json.JsonSerializer.Serialize(capas) + ")");
            }
        }
        catch { /* combinación raza/clase aún sin elegir */ }
    }

    /// <summary>Ficha → app: al pulsar +/− en un atributo, los «Puntos repartidos» se actualizan solos.</summary>
    void cw_WebMessageReceived(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson);
            if (doc.RootElement.TryGetProperty("equipo", out _))
            {
                if (chkEquipoFicha.Checked) _ = RellenarDesdeFicha(false, true);     // el equipo cambió en la ficha
                return;
            }
            var arr = doc.RootElement.GetProperty("alloc");
            _fichaSync = true;
            int i = 0;
            foreach (var x in arr.EnumerateArray())
            {
                if (i < 5) nudAlloc[i].Value = Math.Clamp(x.GetInt32(), (int)nudAlloc[i].Minimum, (int)nudAlloc[i].Maximum);
                i++;
            }
        }
        catch { }
        finally { _fichaSync = false; }
        CheckAlloc();
    }

    void btnFichaAEquipo_Click(object? sender, EventArgs e) => _ = RellenarDesdeFicha(true, false);

    /// <summary>Lee la ficha (objetos + atributos) y rellena Equipo; con conAlloc también deduce el reparto de puntos.</summary>
    async Task RellenarDesdeFicha(bool conAlloc, bool silencioso)
    {
        if (!_fichaListo || wvFicha.CoreWebView2 == null) { if (!silencioso) MessageBox.Show("La ficha aún no está cargada.", "Pasar a Equipo"); return; }
        try
        {
            string raw = await wvFicha.CoreWebView2.ExecuteScriptAsync("JSON.stringify(window.GLEquipo())");
            using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Deserialize<string>(raw)!);
            var r = doc.RootElement; var a = r.GetProperty("attrs");
            decimal D(System.Text.Json.JsonElement x, string n) => x.GetProperty(n).GetDecimal();
            _loading = true;
            // orden de los campos: FUE AGI INT CAR VIT
            string[] k = { "fue", "agi", "int", "car", "vit" };
            for (int i = 0; i < 5; i++) nudGearAttr[i].Value = Math.Clamp(D(a, k[i]), nudGearAttr[i].Minimum, nudGearAttr[i].Maximum);
            nudGPhys.Value = Math.Clamp(D(r, "phys"), nudGPhys.Minimum, nudGPhys.Maximum);
            nudGMagic.Value = Math.Clamp(D(r, "magic"), nudGMagic.Minimum, nudGMagic.Maximum);
            nudGMana.Value = Math.Clamp(D(r, "mana"), nudGMana.Minimum, nudGMana.Maximum);
            nudGHp.Value = Math.Clamp(D(r, "hp"), nudGHp.Minimum, nudGHp.Maximum);
            nudGArmorPct.Value = Math.Clamp(D(r, "armorPct"), nudGArmorPct.Minimum, nudGArmorPct.Maximum);
            nudGDefPct.Value = Math.Clamp(D(r, "defPct"), nudGDefPct.Minimum, nudGDefPct.Maximum);
            nudGCritPct.Value = Math.Clamp(D(r, "critPct"), nudGCritPct.Minimum, nudGCritPct.Maximum);
            // puntos repartidos = valor mostrado en la hoja − equipo − base de clase/raza
            if (!conAlloc) { _loading = false; if (silencioso) return; }
            var tot = r.GetProperty("tot");
            var bp = BuildParams(); var ba = GuildlandsTree.Core.StatModel.BaseAttrs(bp);
            var alloc = new int[5]; int sumA = 0;
            for (int i = 0; i < 5; i++)
            {
                double baseI = ba[i] - bp.Alloc[i];
                alloc[i] = Math.Max(0, (int)Math.Round((double)D(tot, k[i]) - (double)D(a, k[i]) - baseI));
                sumA += alloc[i];
            }
            for (int i = 0; i < 5; i++) nudAlloc[i].Value = Math.Clamp(alloc[i], (int)nudAlloc[i].Minimum, (int)nudAlloc[i].Maximum);
            _loading = false;
            CheckAlloc();
            var av = new List<string>();
            if (sumA != 2 * ((int)nudLevel.Value - 1)) av.Add($"• Reparto deducido = {sumA}, el juego espera {2 * ((int)nudLevel.Value - 1)}: comprueba que Raza, Clase y Nivel coinciden con la ficha.");
            foreach (var x in r.GetProperty("avisos").EnumerateArray()) av.Add("• " + x.GetString());
            if (D(r, "resPct") > 0) av.Add($"• Resistencia elemental +{D(r, "resPct")} %: el generador no la usa.");
            if (!silencioso) MessageBox.Show("Cargados el reparto de puntos y el equipo de la ficha." +
                (av.Count > 0 ? "\n\nAvisos:\n" + string.Join("\n", av) : ""), "Pasar a Equipo");
        }
        catch (Exception ex) { _loading = false; if (!silencioso) MessageBox.Show("No se pudo leer el equipo de la ficha.\n\n" + ex.Message, "Pasar a Equipo"); }
    }

    IEnumerable<NumericUpDown> CamposEquipo => nudGearAttr.Concat(new[] { nudGPhys, nudGMagic, nudGMana, nudGHp, nudGArmorPct, nudGDefPct, nudGCritPct });

    void chkEquipoFicha_CheckedChanged(object? sender, EventArgs e)
    {
        foreach (var n in CamposEquipo) n.Enabled = !chkEquipoFicha.Checked;
        if (!chkEquipoFicha.Checked) return;
        if (_fichaListo) _ = RellenarDesdeFicha(false, true);
        else tabMain.SelectedTab = tabFicha;               // al cargar la ficha se rellena sola (NavigationCompleted)
    }

    void wvFicha_SizeChanged(object? sender, EventArgs e) => AjustarZoomFicha();

    void AjustarZoomFicha()
    {
        if (!_fichaListo || wvFicha.Width < 50 || wvFicha.Height < 50) return;
        wvFicha.ZoomFactor = Math.Clamp(Math.Min(wvFicha.Width / FichaAncho, wvFicha.Height / FichaAlto), 0.3, 2.0);
    }
    void nudAlloc_ValueChanged(object? sender, EventArgs e) => CheckAlloc();
    void cmbRace_SelectedIndexChanged(object? sender, EventArgs e)
    {
        bool gnome = (string?)cmbRace.SelectedItem == "gnome";
        chkForce.Enabled = gnome;
        if (!gnome) chkForce.Checked = false;
        PushFicha();
    }
    void cmbClass_SelectedIndexChanged(object? sender, EventArgs e) { if (!_loading) ApplyDefaultWeights(); PushFicha(); }
    void btnPesos_Click(object? sender, EventArgs e) => ApplyDefaultWeights();
    async void btnGo_Click(object? sender, EventArgs e) => await GenerateAsync();
    void btnCancel_Click(object? sender, EventArgs e) => _cts?.Cancel();
    void btnEval_Click(object? sender, EventArgs e) => EvaluateLink();
    void mnuSalir_Click(object? sender, EventArgs e) => Close();
    void mnuComoUsarlo_Click(object? sender, EventArgs e) { using var f = new ManualForm(); f.ShowDialog(this); }
    void mnuAcercaDe_Click(object? sender, EventArgs e) => MessageBox.Show(
        "Guildlands · Optimizador del árbol de pasivas\n" +
        $"Datos del árbol: versión {_tree.Meta.Version} ({_tree.Nodes.Count} nodos), {ClassData.Current.Classes.Count} clases\n" +
        "Compilación: 2026-11-29 · estadísticas reales\n" +
        "Herramienta no oficial. Las ponderaciones del score son suposiciones editables, no datos del juego.",
        "Acerca de", MessageBoxButtons.OK, MessageBoxIcon.Information);
    void btnAbrir_Click(object? sender, EventArgs e)
    {
        var url = txtUrlOut.Text.Trim();
        if (url.Length == 0) { MessageBox.Show("Todavía no hay enlace generado. Pulsa «Generar árbol» o «Evaluar enlace» primero."); return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show("No pude abrir el navegador: " + ex.Message); }
    }
    void btnCopy_Click(object? sender, EventArgs e) { if (txtUrlOut.Text.Length > 0) Clipboard.SetText(txtUrlOut.Text); }

    void CheckAlloc()
    {
        int sum = nudAlloc.Sum(n => (int)n.Value), expect = 2 * ((int)nudLevel.Value - 1);
        lblAllocCheck.Text = sum == expect ? $"Reparto: {sum} / {expect} ✓" : $"Reparto: {sum} / {expect} (el juego espera {expect})";
        lblAllocCheck.ForeColor = sum == expect ? Color.DarkGreen : Color.Firebrick;
        PushFicha();
    }

    Params BuildParams()
    {
        var p = new Params
        {
            Class = CurrentClass, Race = (string)cmbRace.SelectedItem!, Level = (int)nudLevel.Value, Dungeons = (int)nudDungeons.Value,
            Alloc = nudAlloc.Select(n => (int)n.Value).ToArray(),
            GearAttr = nudGearAttr.Select(n => (double)n.Value).ToArray(),
            AllowKeys = chkKeys.Checked, TimeLimitSeconds = (int)nudTime.Value,
            Glyphs = chkGlyph.Where(c => c.Checked).Select(c => c.Text).ToList(),
            Force = chkForce.Checked ? new HashSet<int> { 564 } : new HashSet<int>(),
            W = _w.ToDictionary(kv => kv.Key, kv => (double)kv.Value.Value)
        };
        p.GearFlat["physicalDamage"] = (double)nudGPhys.Value; p.GearFlat["magicDamage"] = (double)nudGMagic.Value;
        p.GearFlat["maxMana"] = (double)nudGMana.Value; p.GearFlat["maxHp"] = (double)nudGHp.Value;
        p.GearPct["armorPct"] = (double)nudGArmorPct.Value; p.GearPct["defensePct"] = (double)nudGDefPct.Value;
        p.GearPct["critChancePct"] = (double)nudGCritPct.Value;
        foreach (var part in txtElem.Text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=');
            if (kv.Length == 2 && double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                p.ElemShare[kv[0].Trim()] = v;
        }
        return p;
    }

    async Task GenerateAsync()
    {
        var p = BuildParams();
        btnGo.Enabled = false; btnCancel.Enabled = true;
        _cts = new CancellationTokenSource();
        lblStatus.Text = "Optimizando… (puede tardar hasta el tiempo máximo por iteración)";
        try
        {
            var ct = _cts.Token;
            var sol = await Task.Run(() => Optimizer.Optimize(_tree, p, null, 5,
                msg => BeginInvoke(new Action(() => lblStatus.Text = msg)), ct), ct);
            var (ev, gl) = Optimizer.BestGlyphs(_tree, p, sol.Ids);
            _clase = p.Class;
            ShowResult(p, sol.Ids, ev, gl, null);
            lblStatus.Text = sol.ProvenOptimal ? "Hecho (óptimo del modelo lineal)." : "Hecho (mejor solución encontrada en el tiempo dado; sin prueba de optimalidad).";
        }
        catch (OperationCanceledException) { lblStatus.Text = "Cancelado."; }
        catch (Exception ex) { lblStatus.Text = "Error: " + ex.Message; }
        finally { btnGo.Enabled = true; btnCancel.Enabled = false; }
    }

    void EvaluateLink()
    {
        // Dos enlaces pegados (separados por espacio o salto de línea) → comparación A (primero) frente a B (segundo).
        var enlaces = System.Text.RegularExpressions.Regex.Matches(txtUrlIn.Text, @"https?://\S+").Select(m => m.Value).ToList();
        if (enlaces.Count >= 2) { txtCmpA.Text = enlaces[0]; txtCmpB.Text = enlaces[1]; CompararEnlaces(enlaces[0], enlaces[1]); return; }
        try
        {
            var u = UrlCodec.ParseUrl(txtUrlIn.Text.Trim());
            if (!ClassData.Current.Classes.ContainsKey(u.Class)) throw new InvalidDataException($"clase desconocida «{u.Class}»");
            bool cambia = CurrentClass != u.Class;
            _loading = true; SelectClass(u.Class); _loading = false;
            if (cambia) ApplyDefaultWeights();          // los pesos deben corresponder a la clase del enlace
            cmbRace.SelectedItem = u.Race; nudLevel.Value = u.Level; nudDungeons.Value = u.Dungeons;
            if (u.Alloc is { Length: 5 }) for (int i = 0; i < 5; i++) nudAlloc[i].Value = u.Alloc[i];
            var p = BuildParams();
            if (u.Version != _tree.Meta.Version)
                MessageBox.Show($"El enlace es de la versión {u.Version} del árbol y los datos son de la {_tree.Meta.Version}. Los IDs pueden no coincidir.");
            _clase = u.Class;
            var (ev, gl) = Optimizer.BestGlyphs(_tree, p, u.Ids);
            ShowResult(p, u.Ids, ev, gl, _tree.IsValid(p, u.Ids));
            lblStatus.Text = "Enlace evaluado.";
        }
        catch (Exception ex) { lblStatus.Text = "No pude leer el enlace: " + ex.Message; }
    }

    void btnComparar_Click(object sender, EventArgs e)
    {
        string a = txtCmpA.Text.Trim(), b = txtCmpB.Text.Trim();
        if (a.Length == 0 || b.Length == 0) { lblStatus.Text = "Pega los dos enlaces (A y B) en la pestaña «Comparar árboles»."; return; }
        CompararEnlaces(a, b);
    }

    /// <summary>Evalúa dos enlaces con el MISMO personaje, equipo y pesos (los del primero) y los enfrenta.</summary>
    void CompararEnlaces(string urlA, string urlB)
    {
        try
        {
            var a = UrlCodec.ParseUrl(urlA); var b = UrlCodec.ParseUrl(urlB);
            if (!ClassData.Current.Classes.ContainsKey(a.Class)) throw new InvalidDataException($"clase desconocida «{a.Class}»");
            var avisos = new List<string>();
            if (a.Class != b.Class || a.Race != b.Race || a.Level != b.Level || a.Dungeons != b.Dungeons)
                avisos.Add("Los dos enlaces no son del mismo personaje (clase, raza, nivel o mazmorras): la comparación no es justa.");
            if (a.Alloc != null && b.Alloc != null && !a.Alloc.SequenceEqual(b.Alloc))
                avisos.Add("El reparto de atributos es distinto entre los dos enlaces; se usa el del primero para ambos.");
            if (a.Version != _tree.Meta.Version || b.Version != _tree.Meta.Version)
                avisos.Add($"Algún enlace es de otra versión del árbol (datos: {_tree.Meta.Version}); los IDs pueden no coincidir.");

            bool cambia = CurrentClass != a.Class;
            _loading = true; SelectClass(a.Class); _loading = false;
            if (cambia) ApplyDefaultWeights();
            cmbRace.SelectedItem = a.Race; nudLevel.Value = a.Level; nudDungeons.Value = a.Dungeons;
            if (a.Alloc is { Length: 5 }) for (int i = 0; i < 5; i++) nudAlloc[i].Value = a.Alloc[i];
            var p = BuildParams();
            _clase = a.Class;
            var (ea, ga) = Optimizer.BestGlyphs(_tree, p, a.Ids);
            var (eb, gb) = Optimizer.BestGlyphs(_tree, p, b.Ids);
            bool va = _tree.IsValid(p, a.Ids), vb = _tree.IsValid(p, b.Ids);
            double m = ClassData.Current.Constants["globalDamageMult"];

            var filas = new List<(string n, double x, double y, string f, bool menorEsMejor)>
            {
                ("Score (propio, no del juego)", ea.Score, eb.Score, "F3", false),
                ("Daño físico", ea.S("physicalDamage") * m, eb.S("physicalDamage") * m, "F0", false),
                ("Daño mágico", ea.S("magicDamage") * m, eb.S("magicDamage") * m, "F0", false),
                ("Vida", ea.S("maxHp"), eb.S("maxHp"), "F0", false),
                ("Maná", ea.S("maxMana"), eb.S("maxMana"), "F0", false),
                ("Armadura", ea.S("armor"), eb.S("armor"), "F1", false),
                ("Crítico %", ea.S("critChance"), eb.S("critChance"), "F1", false),
                ("Daño crítico %", ea.S("critDamage"), eb.S("critDamage"), "F0", false),
                ("Vel. ataque", ea.S("attackSpeed"), eb.S("attackSpeed"), "F0", false),
                ("Vel. lanzamiento", ea.S("castSpeed"), eb.S("castSpeed"), "F0", false),
                ("Regen. maná", ea.S("manaRegen"), eb.S("manaRegen"), "F2", false),
                ("Curación hecha %", ea.S("healIncrease"), eb.S("healIncrease"), "F1", false),
                ("Evasión", ea.S("evasion"), eb.S("evasion"), "F1", false),
                ("Bloqueo", ea.S("block"), eb.S("block"), "F0", false),
                ("Enfriamiento −%", ea.S("cooldownPct"), eb.S("cooldownPct"), "F0", false),
                ("Coste de maná −%", ea.S("manaCostPct"), eb.S("manaCostPct"), "F0", false),
                ("Ranuras de hechizo", ea.Sums.GetValueOrDefault("spellSlots"), eb.Sums.GetValueOrDefault("spellSlots"), "F0", false),
            };

            var sb = new StringBuilder();
            sb.AppendLine($"COMPARACIÓN · {ClassData.Current.Classes[_clase].Name} · {p.Race} · nivel {p.Level} · {p.Budget} puntos");
            sb.AppendLine("A = primer enlace (el tuyo)   ·   B = segundo enlace");
            foreach (var s in avisos) sb.AppendLine("⚠ " + s);
            sb.AppendLine();
            sb.AppendLine($"{"",-20}{"A",12}{"B",12}{"B − A",12}");
            foreach (var (n, x, y, f, _) in filas)
            {
                if (Math.Abs(x) < 1e-9 && Math.Abs(y) < 1e-9) continue;
                double d = y - x;
                sb.AppendLine($"{n,-20}{x.ToString(f),12}{y.ToString(f),12}{(Math.Abs(d) < 1e-9 ? "=" : (d > 0 ? "+" : "") + d.ToString(f)),12}");
            }
            sb.AppendLine($"{"Nodos usados",-20}{a.Ids.Count,12}{b.Ids.Count,12}{b.Ids.Count - a.Ids.Count,12}");
            sb.AppendLine($"{"Build válido",-20}{(va ? "sí" : "NO"),12}{(vb ? "sí" : "NO"),12}");
            sb.AppendLine();

            var mejoresB = filas.Skip(1).Where(f => f.y - f.x > 1e-9).Select(f => f.n).ToList();
            var mejoresA = filas.Skip(1).Where(f => f.x - f.y > 1e-9).Select(f => f.n).ToList();
            string quien = mejoresA.Count == 0 && mejoresB.Count == 0 ? "empatan" : mejoresA.Count == 0 ? "B mejora" : mejoresB.Count == 0 ? "A mejora" : "mixto";
            sb.AppendLine("B supera a A en: " + (mejoresB.Count == 0 ? "—" : string.Join(", ", mejoresB)));
            sb.AppendLine("A supera a B en: " + (mejoresA.Count == 0 ? "—" : string.Join(", ", mejoresA)));
            sb.AppendLine("No hay un «ganador» único: depende de qué te importe (daño, aguante…). El «score» es una medida propia del optimizador, no del juego.");
            sb.AppendLine();

            string Lista(IEnumerable<int> ids)
            {
                var l = ids.Select(i => _tree.Nodes[i]).ToList();
                var mayores = l.Where(n => n.Type is "notable" or "key" or "choice").OrderBy(n => n.Name).Select(n => $"  · {n.Name} ({n.Type})");
                int menores = l.Count - l.Count(n => n.Type is "notable" or "key" or "choice");
                return string.Join("\n", mayores) + (menores > 0 ? $"\n  · + {menores} nodos menores/otros" : "");
            }
            var soloA = a.Ids.Except(b.Ids).ToList(); var soloB = b.Ids.Except(a.Ids).ToList();
            sb.AppendLine($"Solo en A ({soloA.Count} nodos):\n{Lista(soloA)}");
            sb.AppendLine();
            sb.AppendLine($"Solo en B ({soloB.Count} nodos):\n{Lista(soloB)}");
            if (ga.Count > 0 || gb.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Glifos A: " + (ga.Count == 0 ? "—" : string.Join(", ", ga.Select(kv => $"nexo {kv.Key} = {kv.Value}"))));
                sb.AppendLine("Glifos B: " + (gb.Count == 0 ? "—" : string.Join(", ", gb.Select(kv => $"nexo {kv.Key} = {kv.Value}"))));
            }
            rtbCmp.Text = sb.ToString();
            if (_canvas != null)
            {
                var shown = new HashSet<int>(a.Ids) { _tree.Meta.RaceStart[p.Race] };
                _canvas.Race = p.Race; _canvas.SetChosen(shown);
            }
            tabMain.SelectedTab = tabComparar;
            lblStatus.Text = $"Comparados dos enlaces: {quien}. (El árbol dibujado es el de A.)";
        }
        catch (Exception ex) { lblStatus.Text = "No pude comparar los enlaces: " + ex.Message; }
    }

    void ShowResult(Params p, HashSet<int> ids, Eval e, Dictionary<int, string> gl, bool? valid)
    {
        double m = ClassData.Current.Constants["globalDamageMult"];
        var sb = new StringBuilder();
        sb.AppendLine($"Clase: {ClassData.Current.Classes[_clase].Name}   ·   Raza: {p.Race}   ·   Nivel {p.Level}");
        sb.AppendLine($"Nodos: {ids.Count} / {p.Budget} puntos" + (valid == null ? "" : valid.Value ? "   (build válido)" : "   (¡build NO válido con las reglas!)"));
        sb.AppendLine($"Atributos  FUE {e.Attr["strength"]:F0}  AGI {e.Attr["agility"]:F0}  INT {e.Attr["intelligence"]:F0}  CAR {e.Attr["charisma"]:F0}  VIT {e.Attr["stamina"]:F0}");
        sb.AppendLine($"Daño físico {e.S("physicalDamage") * m,8:F0}   Daño mágico {e.S("magicDamage") * m,8:F0}   (incluye ×{m:0.00} supuesto)");
        sb.AppendLine($"Vida {e.S("maxHp"),8:F0}   Maná {e.S("maxMana"),8:F0}   Armadura {e.S("armor"),7:F1}");
        sb.AppendLine($"Crítico {e.S("critChance"),6:F1}% (x{e.S("critDamage"):F0})   Vel. ataque {e.S("attackSpeed"):F0}   Vel. lanzamiento {e.S("castSpeed"):F0}");
        sb.AppendLine($"Regen. maná {e.S("manaRegen"):F2}   Curación hecha {e.S("healIncrease"):F1}%   Evasión {e.S("evasion"):F1}   Bloqueo {e.S("block"):F0}");
        sb.AppendLine($"Enfriamiento −{e.S("cooldownPct"):F0}%   Coste de maná −{e.S("manaCostPct"):F0}%   Ranuras +{e.Sums.GetValueOrDefault("spellSlots"):F0}");
        sb.AppendLine("Pesos usados: " + string.Join("  ", p.W.Where(kv => kv.Value > 0).Select(kv => $"{kv.Key} {kv.Value:0.##}")));
        sb.AppendLine($"Equipo: FUE {p.GearAttr[0]:0} AGI {p.GearAttr[1]:0} INT {p.GearAttr[2]:0} CAR {p.GearAttr[3]:0} VIT {p.GearAttr[4]:0}, daño fís. +{p.GearFlat.GetValueOrDefault("physicalDamage"):0}, vida +{p.GearFlat.GetValueOrDefault("maxHp"):0}");
        sb.AppendLine($"Score del modelo: {e.Score:F3}  (solo sirve para comparar builds con los mismos pesos)");
        if (gl.Count > 0) sb.AppendLine("Glifos: " + string.Join(", ", gl.Select(kv => $"nexo {kv.Key} = {kv.Value}")));
        rtb.Text = sb.ToString();
        if (_canvas != null)
        {
            var shown = new HashSet<int>(ids) { _tree.Meta.RaceStart[p.Race] };
            _canvas.Race = p.Race;
            _canvas.SetChosen(shown);
            tabMain.SelectedTab = tabArbol;
        }
        txtUrlOut.Text = UrlCodec.BuildUrl(p, _clase, ids, _tree.Meta.Version);
        lv.Items.Clear();
        foreach (var i in ids.OrderBy(i => i))
        {
            var n = _tree.Nodes[i];
            if (n.Type is "notable" or "key" or "choice" or "socket")
                lv.Items.Add(new ListViewItem(new[] { i.ToString(), n.Type, n.Name ?? "", n.Text + (gl.TryGetValue(i, out var g) ? $"  [glifo {g}]" : "") }));
        }
    }
}
