using System.Drawing;
namespace PegasusFDR;
internal static class Theme
{
    public static readonly Color Navy = Color.FromArgb(48,55,62);
    public static readonly Color Dark = Color.FromArgb(42,48,54);
    public static readonly Color Orange = Color.FromArgb(253,176,4);
    public static readonly Color Paper = Color.FromArgb(239,242,245);
    public static readonly Color Line = Color.FromArgb(210,214,218);
    public static readonly Color Ink = Color.FromArgb(35,40,45);
    public static Label Label(string text, bool bold = false) => new() { Text = text, AutoSize = true, ForeColor = Ink, Font = new Font("Segoe UI",10, bold ? FontStyle.Bold : FontStyle.Regular), Margin = new Padding(3,7,3,5) };
    public static Button Button(string text, bool primary = false) {
        var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(116,36), FlatStyle = FlatStyle.Flat, BackColor = primary ? Orange : Color.FromArgb(241,242,243), ForeColor = primary ? Ink : Dark, Margin = new Padding(3,4,3,4) };
        b.FlatAppearance.BorderColor = primary ? Color.FromArgb(214,153,0) : Line; return b;
    }
    // Classic rectangular recorder buttons; enabled state is controlled by FlightForm.
    public static Button FlightButton(string text, bool isStart) {
        var b = Button(text, true);
        b.UseVisualStyleBackColor = false;
        b.BackColor = isStart ? Color.FromArgb(34,117,64) : Color.FromArgb(174,43,45);
        b.ForeColor = Color.White;
        b.FlatAppearance.BorderColor = isStart ? Color.FromArgb(20,82,43) : Color.FromArgb(122,29,31);
        b.FlatAppearance.MouseOverBackColor = isStart ? Color.FromArgb(40,133,74) : Color.FromArgb(194,52,54);
        b.FlatAppearance.MouseDownBackColor = b.FlatAppearance.BorderColor;
        return b;
    }
    public static PictureBox Picture(string name, Size size) {
        var p = new PictureBox { Size = size, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
        var path = Path.Combine(AppContext.BaseDirectory,"Assets",name+".png");
        if (File.Exists(path)) { using var original = Image.FromFile(path); p.Image = new Bitmap(original); p.Disposed += (_,_) => p.Image?.Dispose(); }
        return p;
    }
    public static void SetWindowIcon(Form form) {
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "pegasus.ico");
        if (!File.Exists(path)) return;
        var icon = new Icon(path);
        form.Icon = icon;
        form.Disposed += (_,_) => icon.Dispose();
    }
    public static Panel Header(string subtitle) {
        var p = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Orange };
        var logo = Picture("logo",new Size(310,50)); logo.Location = new Point(18,8); p.Controls.Add(logo);
        var l = Label(subtitle,true); l.ForeColor = Dark; l.Location = new Point(20,59); p.Controls.Add(l);
        p.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Line }); return p;
    }
    public static TableLayoutPanel Grid(int columns) => new() { ColumnCount = columns, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Padding = new Padding(8) };
    public static void Row(TableLayoutPanel grid, string caption, Control control) {
        int r = grid.RowCount++; grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(Label(caption),0,r); control.Anchor = AnchorStyles.Left | AnchorStyles.Right; grid.Controls.Add(control,1,r);
    }
}
