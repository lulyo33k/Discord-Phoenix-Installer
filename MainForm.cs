using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DiscordPhoenixInstaller;

public sealed class MainForm : Form
{
    private static readonly Color Bg = Color.FromArgb(30, 31, 34);
    private static readonly Color Panel = Color.FromArgb(43, 45, 49);
    private static readonly Color Accent = Color.FromArgb(88, 101, 242);
    private static readonly Color TextMain = Color.FromArgb(242, 243, 245);
    private static readonly Color TextDim = Color.FromArgb(148, 155, 164);
    private static readonly Color ErrorRed = Color.FromArgb(237, 66, 69);

    private readonly InstallerConfig _cfg;
    private readonly Label _status = new();
    private readonly Label _percent = new();
    private readonly Label _error = new();
    private readonly Panel _bar = new();
    private readonly CheckBox _desktop = new();
    private readonly Button _install = new();
    private readonly Button _cancel = new();
    private readonly Button _pickZip = new();
    private string? _localZip;

    private int _value;
    private bool _busy;
    private CancellationTokenSource? _cts;

    public MainForm(InstallerConfig cfg, string? startupError)
    {
        _cfg = cfg;

        Text = "Discord Phoenix – Installation";
        ClientSize = new Size(520, 340);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 9.5f);
        DoubleBuffered = true;

        var title = new Label
        {
            Text = "Discord Phoenix",
            Font = new Font("Segoe UI Semibold", 22f),
            ForeColor = TextMain,
            AutoSize = true,
            Location = new Point(28, 22)
        };
        var subtitle = new Label
        {
            Text = "Installateur pour Windows",
            ForeColor = TextDim,
            AutoSize = true,
            Location = new Point(31, 66)
        };

        _status.Text = "Prêt à installer.";
        _status.AutoSize = false;
        _status.Size = new Size(380, 24);
        _status.Location = new Point(30, 110);

        _percent.Text = "0 %";
        _percent.AutoSize = false;
        _percent.TextAlign = ContentAlignment.MiddleRight;
        _percent.Size = new Size(80, 24);
        _percent.Location = new Point(410, 110);
        _percent.ForeColor = TextDim;

        _bar.Size = new Size(460, 14);
        _bar.Location = new Point(30, 140);
        _bar.BackColor = Panel;
        _bar.Paint += PaintBar;

        _desktop.Text = "Ajouter un raccourci sur le Bureau";
        _desktop.AutoSize = true;
        _desktop.Checked = true;
        _desktop.ForeColor = TextMain;
        _desktop.Location = new Point(30, 172);

        _error.AutoSize = false;
        _error.Size = new Size(460, 70);
        _error.Location = new Point(30, 205);
        _error.ForeColor = ErrorRed;

        StyleButton(_install, "Installer", new Point(300, 285), true);
        StyleButton(_cancel, "Annuler", new Point(405, 285), false);
        StyleButton(_pickZip, "Choisir un ZIP...", new Point(30, 285), false);
        _pickZip.Width = 200;
        _pickZip.Click += OnPickZip;
        _install.Click += OnInstall;
        _cancel.Click += OnCancel;
        AcceptButton = _install;

        Controls.AddRange(new Control[] { title, subtitle, _status, _percent, _bar, _desktop, _error, _install, _cancel, _pickZip });

        string? problem = startupError ?? _cfg.Validate();
        if (problem != null)
        {
            _error.Text = problem + "\nVous pouvez aussi choisir un ZIP déjà téléchargé.";
            _install.Enabled = false;
            _status.Text = "Choisissez un ZIP ou configurez l'URL.";
        }

        FormClosing += OnFormClosing;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = 1; // barre de titre sombre (Windows 10 20H1+ / 11)
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }
        catch { /* purement cosmétique */ }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private static void StyleButton(Button b, string text, Point loc, bool primary)
    {
        b.Text = text;
        b.Size = new Size(95, 34);
        b.Location = loc;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = primary ? Accent : Panel;
        b.ForeColor = Color.White;
        b.Cursor = Cursors.Hand;
    }

    private void PaintBar(object? sender, PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int w = _bar.Width * _value / 100;
        if (w > 0)
        {
            using var brush = new SolidBrush(Accent);
            e.Graphics.FillRectangle(brush, 0, 0, w, _bar.Height);
        }
    }

    private void SetProgress(int percent, string step)
    {
        _value = Math.Clamp(percent, 0, 100);
        _percent.Text = _value + " %";
        _status.Text = step;
        _bar.Invalidate();
    }

    private void OnPickZip(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Choisir l'archive ZIP de Discord Phoenix",
            Filter = "Archive ZIP (*.zip)|*.zip",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        _localZip = dlg.FileName;
        string name = Path.GetFileName(_localZip);
        _pickZip.Text = name.Length > 24 ? name[..21] + "..." : name;
        _status.Text = "ZIP sélectionné : " + name;
        _error.Text = "";
        _install.Enabled = true;
    }

    private void ShowError(string message) => _error.Text = message;

    private async void OnInstall(object? sender, EventArgs e)
    {
        _error.Text = "";
        _busy = true;
        _install.Enabled = false;
        _desktop.Enabled = false;
        _pickZip.Enabled = false;
        _cancel.Text = "Annuler";
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var progress = new Progress<ProgressInfo>(p => SetProgress(p.Percent, p.Step));

        try
        {
            var installer = new PhoenixInstaller(_cfg);
            bool desktop = _desktop.Checked;
            await Task.Run(() => installer.RunAsync(desktop, _localZip, progress, token));

            SetProgress(100, "Installation terminée !");
            try
            {
                PhoenixInstaller.Launch();
                _status.Text = "Installation terminée ! Discord Phoenix démarre...";
            }
            catch (Exception ex)
            {
                ShowError("L'installation est terminée, mais Discord Phoenix n'a pas pu démarrer automatiquement.\n" + ex.Message);
            }
            _cancel.Text = "Fermer";
        }
        catch (OperationCanceledException)
        {
            SetProgress(0, "Installation annulée.");
            _install.Text = "Installer";
            _install.Enabled = true;
            _desktop.Enabled = true;
            _pickZip.Enabled = true;
        }
        catch (Exception ex)
        {
            SetProgress(_value, "Échec de l'installation.");
            ShowError(ex.Message);
            _install.Text = "Réessayer";
            _install.Enabled = true;
            _desktop.Enabled = true;
            _pickZip.Enabled = true;
        }
        finally
        {
            _busy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OnCancel(object? sender, EventArgs e)
    {
        if (_busy) _cts?.Cancel();
        else Close();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_busy) return;
        var r = MessageBox.Show(this, "Une installation est en cours. Voulez-vous l'annuler ?",
            "Discord Phoenix", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        e.Cancel = true;
        if (r == DialogResult.Yes) _cts?.Cancel();
    }
}
