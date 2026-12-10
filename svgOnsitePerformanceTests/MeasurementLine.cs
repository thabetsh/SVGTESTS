using System.Drawing.Drawing2D;

namespace svgOnsitePerformanceTests;

internal sealed class MeasurementLine : Control
{
    internal const int DiagramHeight = 136;

    public MeasurementLine()
    {
        DoubleBuffered=true;
        ResizeRedraw=true;
        AccessibleName="Grid to loads with SVG";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Draw(e.Graphics,ClientSize);
    }

    internal static void Draw(Graphics g,Size size)
    {
        int Width=size.Width, Height=size.Height;
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if (Height == 0 || Width == 0) return;
        float scale = Math.Min(Height / (float)DiagramHeight, Width / 420f);
        g.TranslateTransform(0, (Height - DiagramHeight * scale) / 2);
        g.ScaleTransform(scale, scale);
        float width = Width / scale;
        float center = width / 2;
        using var wire=new Pen(Ui.Ink,3){LineJoin=LineJoin.Round};
        using var text=new SolidBrush(Ui.Ink);
        using var label=new Font("Segoe UI",21,FontStyle.Bold,GraphicsUnit.Pixel);
        using var face=new SolidBrush(Ui.Pale);
        using var align=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
        const float axis = 38;
        float gridX = width * 0.20f;
        float loadsX = width - gridX;
        g.DrawLine(wire,gridX+32,axis,loadsX-23,axis);
        g.DrawEllipse(wire,gridX-32,axis-23,46,46);
        g.DrawEllipse(wire,gridX-14,axis-23,46,46);
        var motor = new RectangleF(loadsX-23,axis-23,46,46);
        g.FillEllipse(face,motor);
        g.DrawEllipse(wire,motor);
        g.DrawString("M",label,text,motor,align);
        g.DrawString("Grid",label,text,new RectangleF(gridX-48,67,96,30),align);
        g.DrawString("Loads",label,text,new RectangleF(loadsX-48,67,96,30),align);
        g.DrawLine(wire,center,axis,center,72);
        g.FillEllipse(text,center-5,axis-5,10,10);
        var enclosure=new RectangleF(center-88,72,176,49);
        g.FillRoundedRectangle(face,enclosure,new SizeF(6,6));
        g.DrawRoundedRectangle(wire,enclosure,new SizeF(6,6));
        g.DrawString("SVG",label,text,enclosure,align);
    }
}
