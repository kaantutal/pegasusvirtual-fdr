namespace PegasusFDR;
internal sealed class LoginForm : Form
{
    private readonly ApiClient api;
    private readonly TextBox identity = new() { Width=240, MaxLength=190 };
    private readonly TextBox password = new() { Width=240, UseSystemPasswordChar=true, MaxLength=256 };
    private readonly CheckBox remember = new() { Text="Remember me", AutoSize=true, Margin=new Padding(3,6,3,6) };
    private readonly Label simulator = Theme.Label("Waiting for simulator...");
    private readonly System.Windows.Forms.Timer detectionTimer = new() { Interval=2000 };
    private readonly Label status = Theme.Label("Ready • HTTPS authentication");
    private readonly Button login = Theme.Button("LOGIN",true);
    private bool busy;
    private readonly ToolStripStatusLabel updates = new("Check for updates") { IsLink = true };
    private readonly ToolStripProgressBar updateProgress = new() { Visible = false, Minimum = 0, Maximum = 100, Width = 85 };
    private readonly ToolStripStatusLabel cancelUpdate = new("Cancel") { IsLink = true, Visible = false };
    private CancellationTokenSource? updateCancellation;
    internal string? UpdateInstaller { get; private set; }
    internal PilotInfo? Pilot {get;private set;}
    public LoginForm(ApiClient api)
    {
        this.api=api; Text="PegasusFDR"; Theme.SetWindowIcon(this);
        Font=new Font("Segoe UI",9); BackColor=Theme.Paper; ClientSize=new Size(740,450); MinimumSize=new Size(756,489);
        StartPosition=FormStartPosition.CenterScreen; MaximizeBox=false; FormBorderStyle=FormBorderStyle.FixedDialog; AutoScaleMode=AutoScaleMode.Dpi;
        var body=new TableLayoutPanel {Dock=DockStyle.Fill, ColumnCount=2, RowCount=1, Padding=new Padding(20,22,20,12)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,43)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,57));
        var left=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(8)};
        left.RowStyles.Add(new RowStyle(SizeType.Percent,20)); left.RowStyles.Add(new RowStyle(SizeType.Percent,50)); left.RowStyles.Add(new RowStyle(SizeType.Percent,30));
        var wings=Theme.Picture("wings",new Size(280,120)); wings.Dock=DockStyle.Fill; left.Controls.Add(wings,0,1);
        var note=Theme.Label("PegasusFDR",true); note.TextAlign=ContentAlignment.MiddleCenter; note.Dock=DockStyle.Fill; left.Controls.Add(note,0,2); body.Controls.Add(left,0,0);
        var group=new GroupBox { Text="Pilot authentication",Dock=DockStyle.Fill,Padding=new Padding(10),ForeColor=Theme.Dark };
        var g=Theme.Grid(2); g.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,105));g.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        simulator.MaximumSize=new Size(240,0);
        UpdateSimulator();
        detectionTimer.Tick+=(_,_)=>UpdateSimulator();
        detectionTimer.Start();
        FormClosed+=(_,_)=>{detectionTimer.Stop();detectionTimer.Dispose();};
        Theme.Row(g,"Pilot ID / Email",identity); Theme.Row(g,"Password",password);
        int rememberRow=g.RowCount++;g.RowStyles.Add(new RowStyle(SizeType.AutoSize));g.Controls.Add(remember,1,rememberRow);
        Theme.Row(g,"Auto detect",simulator);
        var buttons=new FlowLayoutPanel {AutoSize=true,Dock=DockStyle.Fill,WrapContents=false}; var exit=Theme.Button("Exit"); exit.Click+=(_,_)=>Close(); buttons.Controls.Add(login);buttons.Controls.Add(exit);
        int r=g.RowCount++;g.RowStyles.Add(new RowStyle(SizeType.AutoSize));g.Controls.Add(buttons,0,r);g.SetColumnSpan(buttons,2);
        group.Controls.Add(g); body.Controls.Add(group,1,0);
        var strip=new StatusStrip {SizingGrip=false}; var state=new ToolStripStatusLabel {Spring=true,TextAlign=ContentAlignment.MiddleLeft,Text=status.Text};status.TextChanged+=(_,_)=>state.Text=status.Text;strip.Items.Add(state);strip.Items.Add(updateProgress); strip.Items.Add(cancelUpdate); strip.Items.Add(updates); strip.Items.Add(new ToolStripStatusLabel("Beta " + UpdateService.InstalledVersion));
        Controls.Add(body);Controls.Add(strip);Controls.Add(Theme.Header("PegasusFDR")); AcceptButton=login;
        var saved=RememberedLogin.Load();
        if(saved is not null) { identity.Text=saved.Identity; password.Text=saved.Password; remember.Checked=true; }
        remember.CheckedChanged+=(_,_)=>{
            if(!remember.Checked && !RememberedLogin.Forget())
                status.Text="Could not remove saved login. Check local file permissions.";
        };
        login.Click+=async (_,_)=>await SignIn(); FormClosing+=(_,e)=>{if(busy)e.Cancel=true;};
        updates.Click += async (_,_) => await CheckUpdates(true);
        cancelUpdate.Click += (_,_) => updateCancellation?.Cancel();
        Shown += async (_,_) => await CheckUpdates(false);
    }
    private async Task CheckUpdates(bool manual)
    {
        if (busy) return;
        busy = true;
        login.Enabled = updates.Enabled = identity.Enabled = password.Enabled = remember.Enabled = false;
        status.Text = "Checking for updates...";
        bool launch = false;
        try
        {
            var manifest = await UpdateService.CheckAsync();
            if (manifest is null) { status.Text = "PegasusFDR is up to date."; return; }
            status.Text = $"Update available: {manifest.Version}";
            var message = $"Installed: {UpdateService.InstalledVersion}\nLatest: {manifest.Version}\nDownload: {manifest.Size / 1048576.0:F1} MB\n\n{manifest.Notes}\n\nDownload the update and open the installer?\nOnly continue if you trust this Virtual Pegasus release. Windows security prompts still apply.";
            if (MessageBox.Show(this, message, "PegasusFDR • Update available", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            { status.Text = "Update postponed. You can continue to login."; return; }
            updateCancellation = new CancellationTokenSource();
            updateProgress.Value = 0;
            updateProgress.Visible = cancelUpdate.Visible = true;
            status.Text = "Downloading update...";
            var progress = new Progress<int>(value => { if (!IsDisposed && updateProgress.Visible) { updateProgress.Value = value; status.Text = $"Downloading update... {value}%"; } });
            UpdateInstaller = await UpdateService.DownloadAsync(manifest, progress, updateCancellation.Token);
            status.Text = "Installer verified. Opening setup...";
            launch = true;
        }
        catch (Exception ex)
        {
            status.Text = updateCancellation?.IsCancellationRequested == true ? "Update cancelled." : "Update unavailable. You can continue to login.";
            if (manual || updateCancellation is not null)
                MessageBox.Show(this, ex is InvalidDataException ? ex.Message : status.Text, "PegasusFDR • Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            updateCancellation?.Dispose(); updateCancellation = null;
            updateProgress.Visible = cancelUpdate.Visible = false;
            busy = false;
            login.Enabled = updates.Enabled = identity.Enabled = password.Enabled = remember.Enabled = true;
            if (launch) { DialogResult = DialogResult.Cancel; Close(); }
        }
    }
    private void UpdateSimulator() {
        var detected=SimulatorDetection.Detect();
        simulator.Text=detected.Found ? detected.Label+" / "+detected.InterfaceName+" (detected)" : detected.Label;
        simulator.ForeColor=Theme.Dark;
    }
    private async Task SignIn() {
        if(busy)return; if(string.IsNullOrWhiteSpace(identity.Text)||password.Text.Length==0){status.Text="Enter your pilot ID / email and password.";return;}
        busy=true;login.Enabled=false;identity.Enabled=password.Enabled=remember.Enabled=false;status.Text="Connecting to Virtual Pegasus Airlines...";
        try {
            Pilot=await api.LoginAsync(identity.Text.Trim(),password.Text);
            bool stored=remember.Checked ? RememberedLogin.Save(identity.Text.Trim(),password.Text) : RememberedLogin.Forget();
            password.Clear();
            if(!stored) MessageBox.Show(this,"Login succeeded, but the Remember me preference could not be saved or cleared. Check your local file permissions.","PegasusFDR",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            busy=false;DialogResult=DialogResult.OK;Close();
        }
        catch(Exception ex) {status.Text=ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException ? "Cannot connect. Check HTTPS and server installation." : ex.Message;password.Clear();}
        finally {busy=false;login.Enabled=identity.Enabled=password.Enabled=remember.Enabled=true;}
    }
}
