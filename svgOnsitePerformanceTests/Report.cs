using System.Drawing.Drawing2D;
using System.Drawing.Printing;

namespace svgOnsitePerformanceTests;

internal static class Report
{
    public static void Preview(Form owner,TestRecord record,List<Photo> photos,RecordStore store)
    {
        var include=IncludePhotos(owner,photos,"Print preview");
        if(include is null)return;
        using var doc=CreateDocument(record,photos,store,include.Value);
        using var preview=new PrintPreviewDialog{Document=doc,Width=1080,Height=840,StartPosition=FormStartPosition.CenterParent,UseAntiAlias=true};
        preview.ShowDialog(owner);
    }
    private static bool? IncludePhotos(Form owner,List<Photo> photos,string title)
    {
        if(!photos.Any(p=>!p.IsVideo))return false;
        var answer=MessageBox.Show(owner,"Include Before and After photo pages?",title,MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
        return answer==DialogResult.Cancel?null:answer==DialogResult.Yes;
    }
    public static void ExportPdf(Form owner,TestRecord record,List<Photo> photos,RecordStore store)
    {
        var include=IncludePhotos(owner,photos,"Export PDF");
        if(include is null)return;
        using var dialog=new SaveFileDialog{Title="Export test report",Filter="PDF document (*.pdf)|*.pdf",DefaultExt="pdf",FileName=FileStem(record.Number)};
        if(dialog.ShowDialog(owner)!=DialogResult.OK)return;
        WritePdf(record,photos,store,include.Value,dialog.FileName);
    }
    private static string FileStem(string number)
    {
        var invalid=Path.GetInvalidFileNameChars();
        var safe=string.Concat(number.Take(180).Select(c=>invalid.Contains(c)?'_':c)).TrimEnd(' ','.');
        if(safe.Length>0 && char.IsHighSurrogate(safe[^1]))safe=safe[..^1];
        return "SVG SAT - "+safe;
    }
    public static void ExportAllPdfs(Form owner,RecordStore store)
    {
        var records=store.Search("");
        if(records.Count==0){MessageBox.Show(owner,"There are no records to export.","Export all PDFs");return;}
        using var folder=new FolderBrowserDialog{Description="Select a folder for all test reports",UseDescriptionForTitle=true};
        if(folder.ShowDialog(owner)!=DialogResult.OK)return;
        string destination=folder.SelectedPath;
        var answer=MessageBox.Show(owner,"Include Before and After photos in the reports?","Export all PDFs",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question);
        if(answer==DialogResult.Cancel)return;
        using var progress=new Form{Text="Export all PDFs",ClientSize=new Size(420,85),FormBorderStyle=FormBorderStyle.FixedDialog,
            ControlBox=false,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,Padding=new Padding(12)};
        var label=new Label{Dock=DockStyle.Top,Height=32,AutoEllipsis=true};
        var bar=new ProgressBar{Dock=DockStyle.Bottom,Maximum=records.Count};
        progress.Controls.Add(label);progress.Controls.Add(bar);
        var updates=new Progress<(int index,string number)>(item=>{
            if(progress.IsDisposed)return;
            label.Text=$"Exporting {item.index+1} of {records.Count}  ·  {item.number}";
            bar.Value=item.index;
        });
        var failures=new List<string>();
        bool finished=false;
        progress.FormClosing+=(_,e)=>e.Cancel=!finished;
        progress.Shown+=async (_,_)=>{
            try{await Task.Run(()=>WriteAllPdfs(store,records,destination,answer==DialogResult.Yes,updates,failures));}
            finally{finished=true;progress.Close();}
        };
        progress.ShowDialog(owner);
        string message=$"Exported {records.Count-failures.Count} of {records.Count} reports to:\n{destination}";
        if(failures.Count>0)message+="\n\nFailed reports:\n"+string.Join("\n",failures);
        MessageBox.Show(owner,message,"Export all PDFs",MessageBoxButtons.OK,failures.Count==0?MessageBoxIcon.Information:MessageBoxIcon.Warning);
    }
    internal static void WriteAllPdfs(RecordStore store,List<RecordRow> records,string folder,bool include,
        IProgress<(int,string)> progress,List<string> failures)
    {
        for(int i=0;i<records.Count;i++)
        {
            var row=records[i];
            progress.Report((i,row.Number));
            try
            {
                var (record,photos)=store.Load(row.Id);
                WritePdf(record,photos,store,include,Path.Combine(folder,FileStem(record.Number)+".pdf"),keepExisting:true);
            }
            catch(Exception ex){failures.Add(row.Number+" — "+ex.Message);}
        }
    }
    internal static void WritePdf(TestRecord record,List<Photo> photos,RecordStore store,bool include,string destination,bool keepExisting=false)
    {
        string temp=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(destination))!,Guid.NewGuid()+".pdf");
        try
        {
            using var doc=CreateDocument(record,photos,store,include,"Microsoft Print to PDF");
            doc.PrintController=new StandardPrintController();
            doc.PrinterSettings.PrintToFile=true;
            doc.PrinterSettings.PrintFileName=temp;
            doc.Print();
            if(!File.Exists(temp)||new FileInfo(temp).Length==0)throw new IOException("Windows could not create the PDF.");
            if(!keepExisting)File.Move(temp,destination,true);
            else
            {
                string candidate=destination;
                for(int suffix=2;;suffix++){
                    try{File.Move(temp,candidate);break;}
                    catch(IOException) when(File.Exists(candidate)||Directory.Exists(candidate)){
                        candidate=Path.Combine(Path.GetDirectoryName(destination)!,Path.GetFileNameWithoutExtension(destination)+$" ({suffix}).pdf");
                    }
                }
            }
        }
        finally {File.Delete(temp);}
    }
    internal static PrintDocument CreateDocument(TestRecord record,List<Photo> photos,RecordStore store,bool include,string? printer=null)
    {
        var doc=new PrintDocument {DocumentName="SVG SAT – "+record.Number,OriginAtMargins=true};
        if(printer!=null){
            doc.PrinterSettings.PrinterName=printer;
            if(!doc.PrinterSettings.IsValid){doc.Dispose();throw new InvalidOperationException("Enable Microsoft Print to PDF in Windows to export this report.");}
        }
        var a4=doc.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p=>p.Kind==PaperKind.A4);
        doc.DefaultPageSettings.PaperSize=a4??new PaperSize("A4",827,1169);
        doc.DefaultPageSettings.Margins=new Margins(35,35,32,32);
        var appendix=include?photos.Where(p=>!p.IsVideo).OrderBy(p=>p.Group=="Before"?0:1).ToList():[];
        var sections=new List<string>{"Test details and configuration","Measurements Before","Measurements After","Approval"};
        bool extraGrid=record.LovatoValues[2].Any(row=>row.Any(value=>value!=""));
        bool extraLoads=record.FlukeValues[1].Any(row=>row.Any(value=>value!=""));
        if(extraGrid || extraLoads)sections.Add("Additional measurements");
        int page=0,photoIndex=0,sheetIndex=0;
        string remaining="";
        doc.BeginPrint+=(_,_)=>{page=0;photoIndex=0;sheetIndex=0;remaining="";};
        doc.PrintPage+=(_,e)=>{
            var g=e.Graphics!;
            float scale=Math.Min(e.MarginBounds.Width/756f,e.MarginBounds.Height/1095f);
            g.ScaleTransform(scale,scale);
            if(page==0) DrawOverview(g,record);
            else if(remaining.Length>0) remaining=DrawNotes(g,$"{record.Number}  /  {sections[sheetIndex-1]}",remaining);
            else if(sheetIndex<sections.Count) remaining=DrawSheet(g,record,sections[sheetIndex++]);
            else {
                string group=appendix[photoIndex].Group;
                DrawHeader(g,group+" photos",record.Number);
                for(int i=0;i<2 && photoIndex<appendix.Count && appendix[photoIndex].Group==group;i++,photoIndex++)
                {
                    var p=appendix[photoIndex];int y=80+484*i;
                    using var caption=new Font("Segoe UI",11);
                    g.DrawString(p.Name,caption,Brushes.Black,new RectangleF(0,y,756,42));
                    try{
                        using var img=Image.FromFile(store.PathFor(p));
                        g.DrawImage(img,PhotoGallery.Fit(img,new RectangleF(0,y+42,756,420)));
                    }catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException){
                        g.DrawString("Photo unavailable",caption,Brushes.Black,0,y+42);
                    }
                }
            }
            using var foot=new Font("Segoe UI",9);
            g.DrawString($"SVG SAT    /    Page {++page}",foot,Brushes.DimGray,0,1071);
            e.HasMorePages=sheetIndex<sections.Count||remaining.Length>0||photoIndex<appendix.Count;
        };
        return doc;
    }
    private static void DrawOverview(Graphics g,TestRecord r)
    {
        using var ink=new SolidBrush(Ui.Ink);
        using var pale=new SolidBrush(Ui.Pale);
        using var rule=new Pen(Color.FromArgb(190,209,213),1);
        using var title=new Font("Segoe UI",24,FontStyle.Bold);
        using var heading=new Font("Segoe UI",14,FontStyle.Bold);
        using var body=new Font("Segoe UI",11);
        using var small=new Font("Segoe UI",10);
        using var fit=new StringFormat{Trimming=StringTrimming.EllipsisCharacter};
        g.FillRectangle(ink,0,0,756,103);
        g.DrawString("ENERGY EYE CO. LTD.   |   NEOM NRC25",small,Brushes.White,18,13);
        g.DrawString("SVG on-site performance test",title,Brushes.White,16,42);
        g.DrawString("Test No.   "+r.Number,heading,ink,new RectangleF(0,122,490,48),fit);
        g.DrawString(r.Date?.ToString("yyyy-MM-dd  HH:mm")??"",body,ink,new RectangleF(534,125,222,35));
        g.DrawString("Measurement instrument map",heading,ink,0,197);
        g.FillRectangle(pale,0,239,756,358);
        InstrumentMap.DrawReportMap(g,new RectangleF(8,243,740,350));
        g.DrawString("Test summary",heading,ink,0,615);
        void Detail(string label,string value,int x,int y)
        {
            g.DrawString(label,small,ink,x,y);
            g.DrawString(value,body,Brushes.Black,new RectangleF(x,y+24,355,43),fit);
        }
        g.DrawLine(rule,0,654,756,654);
        Detail("Location",r.Location,0,675);Detail("Panel ID",r.Panel,382,675);
        Detail("Operating mode",r.Mode,0,765);Detail("Final result",r.Result,382,765);
        g.DrawLine(rule,0,846,756,846);
    }
    private static string DrawNotes(Graphics g,string number,string text)
    {
        using var body=new Font("Segoe UI",11);
        DrawHeader(g,"Record details",number);
        var bounds=new RectangleF(0,85,756,950);
        using var fmt=new StringFormat {FormatFlags=StringFormatFlags.LineLimit};
        g.MeasureString(text,body,bounds.Size,fmt,out int chars,out _);
        chars=Math.Max(1,chars);g.DrawString(text[..chars],body,Brushes.Black,bounds,fmt);return text[chars..];
    }
    private static void DrawHeader(Graphics g,string title,string context)
    {
        using var ink=new SolidBrush(Ui.Ink);
        using var titleFont=new Font("Segoe UI",18,FontStyle.Bold);
        using var small=new Font("Segoe UI",10);
        g.FillRectangle(ink,0,0,756,70);
        g.DrawString(context,small,Brushes.White,new RectangleF(15,5,726,22));
        g.DrawString(title,titleFont,Brushes.White,13,26);
    }

    private static string DrawSheet(Graphics g,TestRecord r,string section)
    {
        DrawHeader(g,section,"Test number   "+r.Number);
        using var body=new Font("Segoe UI",10);
        using var bold=new Font("Segoe UI",10,FontStyle.Bold);
        using var measurementFont=new Font("Segoe UI",8);
        using var ink=new SolidBrush(Ui.Ink);
        using var border=new Pen(Color.FromArgb(192,208,212),0.8f);
        using var center=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,Trimming=StringTrimming.EllipsisCharacter};
        var notes=new List<string>();
        int y=94;
        void Row(int x,int[] widths,string[] fields,int h,bool header=false,bool phases=false,bool stripe=false)
        {
            for(int i=0;i<fields.Length;i++){
                string value=fields[i];
                var colors=Ui.StateColors(value);
                Color fill=header?Ui.Ink:stripe?Color.FromArgb(245,249,250):Color.White;
                Color text=header?Color.White:Color.Black;
                if(header && phases && i is >=1 and <=3){fill=Ui.PhaseColors[i-1];text=i==2?Color.Black:Color.White;}
                if(colors.HasValue)(fill,text)=colors.Value;
                using var bg=new SolidBrush(fill);
                using var fg=new SolidBrush(text);
                g.FillRectangle(bg,x,y,widths[i],h);
                g.DrawRectangle(border,x,y,widths[i],h);
                var cell=new RectangleF(x+3,y+1,widths[i]-6,h-2);
                var font=header?bold:phases?measurementFont:body;
                if(value.Length>0 && g.MeasureString(value,font,(int)cell.Width).Height>cell.Height)
                    notes.Add(fields[0]+"  /  "+value);
                g.DrawString(value,font,fg,cell,center);
                x+=widths[i];
            }
            y+=h;
        }
        void Band(string label)
        {
            using var background=new SolidBrush(Ui.Pale);
            g.FillRectangle(background,0,y,756,38);
            g.DrawString(label,bold,ink,new RectangleF(10,y,736,38),center);
            y+=38;
        }
        void Meter(Instrument device,string side,string[][] readings,bool after,int x,int top)
        {
            const int width=372;
            y=top;
            using var background=new SolidBrush(Ui.Pale);
            g.FillRectangle(background,x,y,width,44);
            var saved=g.Save();
            g.TranslateTransform(x+6,y+1);
            g.ScaleTransform(.52f,.52f);
            InstrumentButton.DrawIcon(g,device);
            g.Restore(saved);
            g.DrawString(device.DisplayName()+" / "+side,bold,ink,new RectangleF(x+42,y,width-84,44),center);
            y+=44;
            int[] widths=after?[108,56,56,56,37,59]:[124,62,62,62,62];
            Row(x,widths,after?["Parameter","L1","L2","L3","N","TOTAL"]:["Parameter","L1","L2","L3","TOTAL"],34,true,true);
            for(int m=0;m<(after?7:6);m++){
                string name=m switch {0=>"P (kW)",1=>"Q (kVAr)",4=>"Line voltage (V)",5=>"Current (A)",6=>"SVG output (A)",_=>TestRecord.Parameters[m]};
                var fields=new string[widths.Length];
                fields[0]=name;
                for(int i=1;i<fields.Length-1;i++)fields[i]=readings[m].ElementAtOrDefault(i-1)??"";
                fields[^1]=readings[m].ElementAtOrDefault(4)??"";
                Row(x,widths,fields,38,phases:true,stripe:m%2==1);
            }
        }
        if(section=="Test details and configuration"){
            Band("Test details");
            int[] pair=[146,232,146,232];
            Row(0,pair,["Test number",r.Number,"Date / time",r.Date?.ToString("yyyy-MM-dd HH:mm")??""],50);
            Row(0,pair,["Location",r.Location,"Panel ID",r.Panel],50,stripe:true);
            Row(0,pair,["Target power factor",r.Target?.ToString("0.###")??"","Target direction",r.Direction],50);
            Row(0,pair,["Operating mode",r.Mode,"Meter / CT ratio",r.Meter],65,stripe:true);
            y+=30;
            Band("Capacitor bank");
            int[] caps=[240,270,246];
            Row(0,caps,["Step","Rated capacity (kVAr)","Operation"],38,true);
            for(int i=0;i<7;i++)
                Row(0,caps,[$"Capacitor C{i+1}",r.Capacities[i].ToString("0.###"),r.Operations[i]],36,stripe:i%2==1);
            y+=14;
            Band("SVG modules");
            int[] widths=[240,224,146,146];
            Row(0,widths,["Step / module","Rated capacity (kVAr)","Status","Operation"],42,true);
            for(int i=7;i<10;i++)
                Row(0,widths,[$"SVG module M{i-6}",r.Capacities[i].ToString("0.###"),r.Readiness[i],r.Operations[i]],36,stripe:i%2==1);
            y+=20;
            Row(0,pair,["Capacitors running",r.RunningCapacity(0,7)+" kVAr","SVG running",r.RunningCapacity(7,3)+" kVAr"],46);
        }else if(section=="Approval"){
            Band("Test result and approval");
            Row(0,[180,576],["Final result",r.Result],50);
            Row(0,[180,576],["Remarks / alarms",r.Remarks],230,stripe:true);
            Row(0,[378,378],["Tested by","Witnessed by"],44,true);
            Row(0,[378,378],[r.Tester,r.Witness],60);
            Row(0,[378,378],["Signature / date","Signature / date"],38,true);
            Row(0,[378,378],[r.TestSign,r.WitnessSign],70);
        }else if(section=="Additional measurements"){
            if(r.FlukeValues[1].Any(row=>row.Any(v=>v!="")))Meter(Instrument.Fluke,"Loads",r.FlukeValues[1],true,0,150);
            if(r.LovatoValues[2].Any(row=>row.Any(v=>v!="")))Meter(Instrument.Lovato,"Grid",r.LovatoValues[2],true,384,150);
            y=94;Band("After compensation");
        }else{
            bool after=section=="Measurements After";
            Meter(Instrument.Fluke,"Grid",r.FlukeValues[after?2:0],after,0,94);
            Meter(Instrument.Lovato,"Loads",r.LovatoValues[after?1:0],after,384,94);
            var saved=g.Save();
            g.TranslateTransform(0,y+7);
            MeasurementLine.Draw(g,new Size(756,136));
            g.Restore(saved);
            int secondRow=y+152;
            Meter(Instrument.MCGS,"Grid",r.McgsValues[after?2:0],after,0,secondRow);
            Meter(Instrument.MCGS,"Loads",after?r.McgsValues[1]:r.LcdBeforeLoad,after,384,secondRow);
            y+=14;
            Row(0,[756],["Line voltage: L1–L2, L2–L3, L3–L1.   Positive Q: inductive.   Negative Q: capacitive."],35,stripe:true);
            Row(0,[756],["Record stable readings using an independent meter. Keep capacitor states unchanged between paired readings. Record the SVG output convention."],55);
        }
        return string.Join(Environment.NewLine+Environment.NewLine,notes);
    }
}

