#nullable disable
namespace GuildlandsTree.App;

partial class ImportarForm
{
    private System.ComponentModel.IContainer components = null;
    private Label lblInstr, lblMazmorras;
    private TextBox txtSheet;
    private NumericUpDown nudMazmorras;
    private LaVolpe.Buttons.Net.LaVolpeButton btnImportar, btnPegar, btnCancelar;

    protected override void Dispose(bool disposing)
    {
        if (disposing && components != null) components.Dispose();
        base.Dispose(disposing);
    }

    private void InitializeComponent()
    {
        lblInstr = new Label(); lblMazmorras = new Label(); txtSheet = new TextBox(); nudMazmorras = new NumericUpDown();
        btnImportar = new LaVolpe.Buttons.Net.LaVolpeButton(); btnPegar = new LaVolpe.Buttons.Net.LaVolpeButton(); btnCancelar = new LaVolpe.Buttons.Net.LaVolpeButton();
        ((System.ComponentModel.ISupportInitialize)nudMazmorras).BeginInit();
        SuspendLayout();
        // 
        // lblInstr
        // 
        lblInstr.Location = new Point(12, 9);
        lblInstr.Name = "lblInstr";
        lblInstr.Size = new Size(616, 64);
        lblInstr.Text = "En el juego, con el personaje elegido: DevTools → Red → filtro Fetch/XHR → «sheet» (el de ~1,3 kB) → pestaña Respuesta → copia todo el JSON y pégalo aquí.\r\nNo pegues cabeceras, cookies ni tokens: solo el cuerpo de la respuesta.";
        // 
        // txtSheet
        // 
        txtSheet.AcceptsReturn = true;
        txtSheet.Font = new Font("Consolas", 9F);
        txtSheet.Location = new Point(12, 76);
        txtSheet.Multiline = true;
        txtSheet.Name = "txtSheet";
        txtSheet.ScrollBars = ScrollBars.Both;
        txtSheet.Size = new Size(616, 300);
        txtSheet.WordWrap = false;
        // 
        // lblMazmorras
        // 
        lblMazmorras.AutoSize = true;
        lblMazmorras.Location = new Point(12, 392);
        lblMazmorras.Name = "lblMazmorras";
        lblMazmorras.Text = "Mazmorras completadas (el juego no lo da):";
        // 
        // nudMazmorras
        // 
        nudMazmorras.Location = new Point(262, 389);
        nudMazmorras.Maximum = new decimal(new int[] { 999, 0, 0, 0 });
        nudMazmorras.Name = "nudMazmorras";
        nudMazmorras.Size = new Size(70, 23);
        // 
        // btnPegar
        // 
        btnPegar.Caption = "Pegar del portapapeles";
        btnPegar.ButtonStyle = LaVolpe.Buttons.Net.BackStyle.WindowsXp;
        btnPegar.Location = new Point(12, 426);
        btnPegar.Name = "btnPegar";
        btnPegar.Size = new Size(170, 32);
        btnPegar.Click += btnPegar_Click;
        // 
        // btnImportar
        // 
        btnImportar.Caption = "Importar";
        btnImportar.ButtonStyle = LaVolpe.Buttons.Net.BackStyle.WindowsXp;
        btnImportar.Location = new Point(402, 426);
        btnImportar.Name = "btnImportar";
        btnImportar.Size = new Size(110, 32);
        btnImportar.Click += btnImportar_Click;
        // 
        // btnCancelar
        // 
        btnCancelar.Caption = "Cancelar";
        btnCancelar.ButtonStyle = LaVolpe.Buttons.Net.BackStyle.WindowsXp;
        btnCancelar.DialogResult = DialogResult.Cancel;
        btnCancelar.Location = new Point(518, 426);
        btnCancelar.Name = "btnCancelar";
        btnCancelar.Size = new Size(110, 32);
        // 
        // ImportarForm
        // 
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnCancelar;
        ClientSize = new Size(640, 470);
        Controls.Add(lblInstr); Controls.Add(txtSheet); Controls.Add(lblMazmorras); Controls.Add(nudMazmorras);
        Controls.Add(btnPegar); Controls.Add(btnImportar); Controls.Add(btnCancelar);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        Name = "ImportarForm";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Importar del juego";
        ((System.ComponentModel.ISupportInitialize)nudMazmorras).EndInit();
        ResumeLayout(false); PerformLayout();
    }
}
