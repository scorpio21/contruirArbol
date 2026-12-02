namespace GuildlandsTree.App;

/// <summary>Diálogo «Importar del juego»: se pega el JSON de «sheet». El diseño está en ImportarForm.Designer.cs.</summary>
public partial class ImportarForm : Form
{
    public string SheetJson => txtSheet.Text.Trim();
    public int Mazmorras => (int)nudMazmorras.Value;

    public ImportarForm(int mazmorras)
    {
        InitializeComponent();
        txtSheet.MaxLength = int.MaxValue; // por defecto un TextBox corta a 32767 caracteres y la respuesta de hechizos mide ~53 KB
        nudMazmorras.Value = Math.Clamp(mazmorras, (int)nudMazmorras.Minimum, (int)nudMazmorras.Maximum);
    }

    void btnPegar_Click(object? sender, EventArgs e)
    {
        try { if (Clipboard.ContainsText()) txtSheet.Text = Clipboard.GetText(); }
        catch { MessageBox.Show("No se pudo leer el portapapeles.", "Importar del juego"); }
    }

    void btnImportar_Click(object? sender, EventArgs e)
    {
        if (!SheetJson.StartsWith("{"))
        {
            MessageBox.Show("Pega el JSON de la respuesta «sheet» (empieza por una llave «{»).", "Importar del juego");
            return;
        }
        DialogResult = DialogResult.OK;
    }
}
