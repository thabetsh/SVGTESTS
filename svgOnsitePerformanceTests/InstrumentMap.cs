using System.Drawing.Drawing2D;

namespace svgOnsitePerformanceTests;

internal sealed class InstrumentMap : Panel
{
    private const int DiagramWidth=800, DiagramHeight=360;
    private const int BusY=142, SvgTop=BusY+59, LcdTop=SvgTop+54;
    private readonly Dictionary<Instrument,InstrumentButton> buttons=[];
    private float ScaleFactor => Math.Max(.1f,Math.Min(ClientSize.Width/(float)DiagramWidth,ClientSize.Height/(float)DiagramHeight));
    private PointF Origin => new((ClientSize.Width-DiagramWidth*ScaleFactor)/2,(ClientSize.Height-DiagramHeight*ScaleFactor)/2);

    public event Action<Instrument>? InstrumentSelected;
    public InstrumentMap()
    {
        DoubleBuffered=true;
        BackColor=Color.FromArgb(245,249,249);
        AccessibleName="Measurement instrument map";
        foreach(var instrument in new[]{Instrument.Fluke,Instrument.Lovato,Instrument.MCGS}){
            var button=new InstrumentButton(instrument);
            button.Click+=(_,_)=>InstrumentSelected?.Invoke(instrument);
            buttons.Add(instrument,button);Controls.Add(button);
        }
    }

    public void FocusInstrument(Instrument instrument)=>buttons[instrument].Focus();

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var origin=Origin;float scale=ScaleFactor;
        foreach(var (instrument,button) in buttons){
            var (x,y)=Position(instrument);
            button.SetBounds((int)(origin.X+x*scale),(int)(origin.Y+y*scale),(int)(170*scale),(int)(84*scale));
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        g.TranslateTransform(Origin.X,Origin.Y);g.ScaleTransform(ScaleFactor,ScaleFactor);
        DrawConnections(g);
    }
    private static (int x,int y) Position(Instrument instrument) =>
        instrument switch {Instrument.Fluke=>(151,18),Instrument.Lovato=>(479,18),_=>(315,LcdTop)};

    internal static void DrawReportMap(Graphics g,RectangleF area)
    {
        var saved=g.Save();
        float scale=Math.Min(area.Width/DiagramWidth,area.Height/DiagramHeight);
        g.TranslateTransform(area.X+(area.Width-DiagramWidth*scale)/2,area.Y+(area.Height-DiagramHeight*scale)/2);
        g.ScaleTransform(scale,scale);
        DrawConnections(g);
        foreach(var instrument in Enum.GetValues<Instrument>())
        {
            var state=g.Save();
            var (x,y)=Position(instrument);
            g.TranslateTransform(x,y);
            InstrumentButton.DrawDevice(g,instrument,false,false);
            g.Restore(state);
        }
        g.Restore(saved);
    }
    private static void DrawConnections(Graphics g)
    {
        g.SmoothingMode=SmoothingMode.AntiAlias;
        var wire=Color.FromArgb(41,102,112);
        using var pen=new Pen(wire,2.4f){LineJoin=LineJoin.Round};
        using var signal=new Pen(Color.FromArgb(117,150,156),1.3f){DashStyle=DashStyle.Dash};
        using var dot=new SolidBrush(wire);
        const int bus=BusY;
        g.DrawLine(pen,87,bus,710,bus);
        g.DrawLine(pen,400,bus,400,LcdTop);
        foreach(int x in new[]{236,564})
            g.DrawLine(signal,x,102,x,bus);
        const int lcdPort=LcdTop+52;
        g.DrawLines(signal,[new Point(236,bus),new Point(236,lcdPort),new Point(317,lcdPort)]);
        const int branchTap=(bus+SvgTop)/2;
        g.DrawLines(signal,[new Point(483,lcdPort),new Point(564,lcdPort),new Point(564,branchTap),new Point(400,branchTap)]);
        g.FillEllipse(dot,397,branchTap-3,6,6);
        foreach(int x in new[]{236,400,564})g.FillEllipse(dot,x-4,bus-4,8,8);
        // Transformer windings and load motor at the ends of the supply line.
        g.DrawEllipse(pen,42,126,33,33);g.DrawEllipse(pen,56,126,33,33);
        g.DrawLine(pen,32,bus,42,bus);
        g.DrawEllipse(pen,710,124,36,36);
        g.DrawLines(pen,[new Point(718,149),new Point(718,135),new Point(728,145),new Point(738,135),new Point(738,149)]);
        g.DrawLine(pen,746,bus,759,bus);
        using var font=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
        using var brush=new SolidBrush(Ui.Ink);
        using var center=new StringFormat{Alignment=StringAlignment.Center};
        g.DrawString("Grid",font,brush,65,169,center);
        g.DrawString("Loads",font,brush,729,169,center);
        var svgBox=new Rectangle(344,SvgTop,112,38);
        g.FillRectangle(Brushes.White,svgBox);
        g.DrawRectangle(pen,svgBox);
        center.LineAlignment=StringAlignment.Center;
        g.DrawString("SVG",font,brush,svgBox,center);
    }
}

internal sealed class InstrumentButton : Button
{
    private readonly Instrument instrument;
    private bool hover;
    public InstrumentButton(Instrument instrument)
    {
        this.instrument=instrument;
        Text=instrument.DisplayName();AccessibleName=Text+" measurements";
        Cursor=Cursors.Hand;FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e)
    {
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor??Color.White);
        g.ScaleTransform(Width/170f,Height/84f);
        DrawDevice(g,instrument,hover||Focused,true);
        if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(6,6,158,72));
    }
    internal static void DrawDevice(Graphics g,Instrument instrument,bool active,bool interactive)
    {
        using var surface=new SolidBrush(active?Color.FromArgb(224,241,242):Color.White);
        using var outline=new Pen(active?Ui.Ink:Color.FromArgb(160,186,191),active?2:1);
        var bounds=new RectangleF(2,2,166,80);
        g.FillRoundedRectangle(surface,bounds,new SizeF(9,9));g.DrawRoundedRectangle(outline,bounds,new SizeF(9,9));
        DrawIcon(g,instrument);
        using var label=new Font("Segoe UI",instrument==Instrument.MCGS?14:16,FontStyle.Bold,GraphicsUnit.Pixel);
        using var align=new StringFormat{LineAlignment=StringAlignment.Center};
        using var text=new SolidBrush(Ui.Ink);
        g.DrawString(instrument.DisplayName(),label,text,new RectangleF(62,12,94,60),align);
        if(interactive){
            using var arrow=new Pen(Ui.Ink,2);
            g.DrawLines(arrow,[new Point(155,38),new Point(159,42),new Point(155,46)]);
        }
    }
    internal static void DrawIcon(Graphics g,Instrument instrument)
    {
        using var ink=new Pen(Ui.Ink,2){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round};
        using var dark=new SolidBrush(Ui.Ink);
        using var glass=new SolidBrush(Color.FromArgb(191,225,224));
        if(instrument is Instrument.Fluke or Instrument.Lovato){
            bool analyzer=instrument==Instrument.Fluke;
            var body=analyzer ? new RectangleF(5,16,54,50) : new RectangleF(3,20,57,42);
            using var casing=new SolidBrush(Color.FromArgb(255,191,22));
            g.FillRoundedRectangle(casing,body,new SizeF(6,6));
            g.DrawRoundedRectangle(ink,body,new SizeF(6,6));
            if(analyzer){
                g.FillRoundedRectangle(dark,new RectangleF(9,21,46,35),new SizeF(3,3));
                g.FillRectangle(glass,12,24,40,27);
                using var trace=new Pen(Color.FromArgb(14,103,135),2);
                g.DrawLines(trace,[new Point(14,39),new Point(20,39),new Point(25,29),new Point(32,46),new Point(39,32),new Point(44,39),new Point(50,39)]);
                for(int i=0;i<4;i++)g.FillRectangle(dark,14+i*10,59,6,3);
            }else{
                g.FillRoundedRectangle(dark,new RectangleF(6,25,51,32),new SizeF(3,3));
                g.FillRectangle(glass,10,29,30,19);
                for(int i=0;i<4;i++){
                    int bar=5+i*3;
                    g.FillRectangle(dark,13+i*6,46-bar,4,bar);
                    g.FillRectangle(glass,11+i*7,51,4,2);
                }
                g.FillEllipse(glass,44,34,10,10);
                g.FillEllipse(dark,47,37,4,4);
            }
        }else{
            g.FillRoundedRectangle(dark,new RectangleF(9,22,48,36),new SizeF(4,4));
            g.FillRectangle(glass,13,26,40,25);
            g.DrawLines(ink,[new Point(17,41),new Point(24,41),new Point(28,34),new Point(34,44),new Point(39,37),new Point(48,37)]);
            g.DrawLine(ink,33,58,33,63);g.DrawLine(ink,24,63,42,63);
        }
    }
}
