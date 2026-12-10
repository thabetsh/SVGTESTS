namespace svgOnsitePerformanceTests;

internal static class Ui
{
    internal static readonly Color[] PhaseColors=[Color.FromArgb(176,40,48),Color.FromArgb(249,208,64),Color.FromArgb(30,87,161)];
    public static (Color Fill,Color Text)? StateColors(string? state) => state switch
    {
        "Ready" => (Color.FromArgb(211,241,221),Color.FromArgb(18,89,47)),
        "Not ready" => (Color.FromArgb(255,224,221),Color.FromArgb(151,37,37)),
        "Run" => (Color.FromArgb(213,234,255),Color.FromArgb(18,71,130)),
        "Off" => (Color.FromArgb(232,235,239),Color.FromArgb(66,73,83)),
        _ => null
    };
    internal static void PaintConfigurationSummary(DataGridViewCellPaintingEventArgs e)
    {
        if(e.Graphics is not Graphics g || e.CellStyle?.Font is not Font font || e.FormattedValue is not string text)return;
        e.Paint(e.ClipBounds,e.PaintParts & ~DataGridViewPaintParts.ContentForeground);
        var bounds=Rectangle.Inflate(e.CellBounds,-3,-1);
        var flags=TextFormatFlags.WordBreak|TextFormatFlags.HorizontalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
        bool selected=e.State.HasFlag(DataGridViewElementStates.Selected);
        var lines=text.Split(Environment.NewLine);
        var heights=lines.Select(line=>TextRenderer.MeasureText(g,line,font,new Size(Math.Max(1,bounds.Width),int.MaxValue),flags).Height).ToArray();
        int y=bounds.Top+Math.Max(0,(bounds.Height-heights.Sum())/2);
        for(int i=0;i<lines.Length;i++){
            var rect=new Rectangle(bounds.X,y,bounds.Width,heights[i]);
            var part=lines[i].Split(": ",2).Last();
            var state=part.Contains("Not ready ",StringComparison.Ordinal)?"Not ready":part.Split(' ',2)[0];
            var palette=StateColors(state);
            if(palette.HasValue){using var brush=new SolidBrush(palette.Value.Fill);g.FillRectangle(brush,rect);}
            TextRenderer.DrawText(g,lines[i],font,rect,palette?.Text??(selected?e.CellStyle.SelectionForeColor:e.CellStyle.ForeColor),flags);
            y+=heights[i];
        }
        e.Handled=true;
    }
    public static readonly Color Ink = Color.FromArgb(23,70,90);
    public static readonly Color Pale = Color.FromArgb(234,244,247);
    public static Label Label(string text) => new() { Text=text,AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(6,8,6,8) };
    public static Label Title(string text) => new() { Text=text, Dock=DockStyle.Top, Height=62,
        TextAlign=ContentAlignment.MiddleLeft, Padding=new Padding(18,0,0,0),BackColor=Ink,ForeColor=Color.White,
        Font=new Font("Segoe UI",17,FontStyle.Bold) };
    public static Button Button(string label,Action click,bool primary=false)
    {
        var button = new Button {Text=label,AutoSize=true,Height=34,MinimumSize=new Size(92,34),Padding=new Padding(8,0,8,0),
            BackColor=primary?Ink:Color.White,ForeColor=primary?Color.White:Ink,FlatStyle=FlatStyle.Flat};
        button.FlatAppearance.BorderColor=primary?Ink:Color.LightGray;
        button.Click+=(_,_)=>Run(click);
        return button;
    }
    public static void Run(Action action)
    {
        try { action(); }
        catch(Exception ex) { MessageBox.Show(Form.ActiveForm,ex.Message,"SVG Test Records",MessageBoxButtons.OK,MessageBoxIcon.Error); }
    }
    public static FlowLayoutPanel Bar(DockStyle dock) => new() {Dock=dock,AutoSize=true,Padding=new Padding(8),WrapContents=true,BackColor=Pale};
    public static ComboBox Choice(string[] items,string value)
    {
        var box=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill};
        box.Items.AddRange(items);
        box.SelectedItem=value;
        return box;
    }
    public static DataGridView Grid() => new() { Dock=DockStyle.Fill,AllowUserToAddRows=false,AllowUserToDeleteRows=false,
        AllowUserToResizeRows=false,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,
        AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill,ColumnHeadersHeight=38,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
        DefaultCellStyle=new DataGridViewCellStyle {Alignment=DataGridViewContentAlignment.MiddleCenter},
        EnableHeadersVisualStyles=false,ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle {BackColor=Ink,ForeColor=Color.White,Alignment=DataGridViewContentAlignment.MiddleCenter},
        AlternatingRowsDefaultCellStyle=new DataGridViewCellStyle {BackColor=Color.FromArgb(245,249,250)},RowTemplate={ Height=34 }};
}

