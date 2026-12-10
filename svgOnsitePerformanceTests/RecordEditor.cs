using System.Globalization;

namespace svgOnsitePerformanceTests;

internal sealed class RecordEditor : Form
{
    private readonly RecordStore store;
    private readonly TestRecord record;
    private readonly List<Photo> photos;
    private readonly List<Action> collect = [];
    private readonly TabControl tabs = new() {Dock=DockStyle.Fill, Padding=new Point(12,7)};
    private bool dirty;
    private readonly Label heading;
    private readonly Label savedNotice=Ui.Label("Saved");
    private readonly Label validationNotice=new(){Dock=DockStyle.Bottom,AutoSize=false,AutoEllipsis=true,
        Height=48,Padding=new Padding(12,3,12,3),TextAlign=ContentAlignment.MiddleLeft,
        BackColor=Color.MistyRose,ForeColor=Color.Maroon,Visible=false,AccessibleRole=AccessibleRole.Alert};
    private Action? clearMarker;
    private sealed class InputError(string message):Exception(message);
    private readonly System.Windows.Forms.Timer savedTimer=new(){Interval=1000};
    public RecordEditor(RecordStore store,TestRecord record,List<Photo> photos)
    {
        this.store=store; this.record=record; this.photos=photos;
        Text=record.Version==0?"New test":"Edit test – "+record.Number;
        Font=new Font("Segoe UI",10);
        var workArea=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new Size(Math.Min(1420,workArea.Width-48),Math.Min(1020,workArea.Height-80)); MinimumSize=new Size(700,490);
        StartPosition=FormStartPosition.CenterParent;
        BuildDetails(); BuildConfiguration();
        BuildMeasurements();
        BuildPhotos(); BuildApproval();
        var actions=Ui.Bar(DockStyle.Bottom);
        actions.FlowDirection=FlowDirection.RightToLeft;
        actions.Controls.Add(Ui.Button("Save record",()=>TrySave(),true));
        actions.Controls.Add(Ui.Button("Close",Close));
        savedNotice.ForeColor=Ui.Ink;
        savedNotice.Visible=false;
        actions.Controls.Add(savedNotice);
        savedTimer.Tick+=(_,_)=>{savedTimer.Stop();savedNotice.Visible=false;};
        Disposed+=(_,_)=>savedTimer.Dispose();
        heading=Ui.Title(Text);
        Controls.Add(tabs); Controls.Add(validationNotice); Controls.Add(actions); Controls.Add(heading);
        Watch(this);
        FormClosing+=ConfirmSaveOnClose;
        KeyPreview=true;
        KeyDown+=(_,e)=>{if(e.Control && e.KeyCode==Keys.S){e.SuppressKeyPress=true;Ui.Run(()=>TrySave());}};
    }
    private void ConfirmSaveOnClose(object? sender,FormClosingEventArgs e)
    {
        if(!dirty || e.Cancel)return;
        var choice=MessageBox.Show(this,"Do you want to save your changes before closing?",
            "Save changes",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button1);
        ApplyCloseChoice(choice,e);
    }
    private void ApplyCloseChoice(DialogResult choice,FormClosingEventArgs e)
    {
        e.Cancel=choice!=DialogResult.No;
        if(choice==DialogResult.Yes)Ui.Run(()=>e.Cancel=!TrySave());
    }
    private void Watch(Control c)
    {
        switch(c)
        {
            case TextBox t:t.TextChanged+=(_,_)=>dirty=true;break;
            case ComboBox b:b.SelectedIndexChanged+=(_,_)=>dirty=true;break;
            case NumericUpDown n:n.ValueChanged+=(_,_)=>dirty=true;break;
            case DateTimePicker d:d.ValueChanged+=(_,_)=>dirty=true;break;
            case DataGridView g:g.CellValueChanged+=(_,_)=>dirty=true;g.CurrentCellDirtyStateChanged+=(_,_)=>dirty=true;break;
        }
        foreach(Control child in c.Controls) Watch(child);
    }
    private TabPage Page(string name)
    {
        var page=new TabPage(name){Padding=new Padding(14),BackColor=Color.White,AutoScroll=true};
        tabs.TabPages.Add(page); return page;
    }
    private static TableLayoutPanel Fields(TabPage page)
    {
        var t=new TableLayoutPanel {Dock=DockStyle.Top,AutoSize=true,ColumnCount=2,Padding=new Padding(5)};
        t.ColumnStyles.Add(new(SizeType.Absolute,210));t.ColumnStyles.Add(new(SizeType.Percent,100));
        page.Controls.Add(t);return t;
    }
    private static void Field(TableLayoutPanel t,string label,Control c)
    {
        int row=t.RowCount++;
        t.RowStyles.Add(new(SizeType.AutoSize));
        t.Controls.Add(Ui.Label(label),0,row);c.Dock=DockStyle.Fill;t.Controls.Add(c,1,row);
    }
    private TextBox Input(TableLayoutPanel t,string label,string value,Action<string> assign,bool multiline=false)
    {
        var input=new TextBox {Text=value,Multiline=multiline,Height=multiline?85:28,ScrollBars=multiline?ScrollBars.Vertical:ScrollBars.None};
        Field(t,label,input);collect.Add(()=>assign(input.Text.Trim()));return input;
    }
    private TextBox target = null!;
    private TextBox number = null!;
    private void BuildDetails()
    {
        var t=Fields(Page("Test details"));
        number=Input(t,"Test number",record.Number,x=>record.Number=x);
        const string dateFormat="yyyy-MM-dd  HH:mm";
        var date=new DateTimePicker {Format=DateTimePickerFormat.Custom,ShowCheckBox=true,
            CustomFormat=record.Date.HasValue?dateFormat:" "};
        if(record.Date.HasValue) date.Value=record.Date.Value;
        date.Checked=record.Date.HasValue;
        date.ValueChanged+=(_,_)=>date.CustomFormat=date.Checked?dateFormat:" ";
        Field(t,"Date / time",date);collect.Add(()=>record.Date=date.Checked?date.Value:null);
        Input(t,"Location",record.Location,x=>record.Location=x);Input(t,"Panel ID",record.Panel,x=>record.Panel=x);
        target=Input(t,"Target power factor",record.Target?.ToString() ?? "",value=>{
            if(value==""){record.Target=null;return;}
            if(!TryNumber(value,out var pf)||pf<0||pf>1){
                InvalidField(target,"Target power factor","Enter a number between 0 and 1.");
            }
            record.Target=pf;
        });
        var direction=Ui.Choice(["",..TestRecord.Directions],record.Direction);
        Field(t,"Target direction",direction);collect.Add(()=>record.Direction=direction.Text);
        string[] modes = ["reactive power compensation function", "harmonic compensation function",
            "unbalance compensation function", "manual allocation of capacity"];
        var selectedMode = modes.FirstOrDefault(mode => string.Equals(mode, record.Mode.Trim(), StringComparison.OrdinalIgnoreCase));
        var operatingMode = Ui.Choice(modes, selectedMode ?? "");
        Field(t,"Operating mode",operatingMode);
        if (selectedMode is null && !string.IsNullOrWhiteSpace(record.Mode))
        {
            var originalMode = Ui.Label(record.Mode);
            Field(t,"Previously saved mode",originalMode);
        }
        collect.Add(() => {
            if (operatingMode.SelectedItem is string mode) record.Mode = mode;
        });
        Input(t,"Meter / CT ratio",record.Meter,x=>record.Meter=x);
    }
    private void BuildConfiguration()
    {
        var page=Page("Configuration");
        var board=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1};
        board.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        page.Controls.Add(board);
        var total=Ui.Label("");
        var capacitors=AddGroup(false,0,7);
        var modules=AddGroup(true,7,3);
        board.Controls.Add(total);
        void Totals()
        {
            string Sum(DataGridView grid)
            {
                var rows=grid.Rows.Cast<DataGridViewRow>().ToArray();
                if(rows.All(r=>string.IsNullOrEmpty(r.Cells["operation"].Value?.ToString())))return "—";
                decimal sum=0;
                foreach(var row in rows.Where(r=>Equals(r.Cells["operation"].Value,"Run"))){
                    if(!TryNumber(row.Cells["capacity"].Value?.ToString(),out var capacity)||capacity<0)return "—";
                    sum+=capacity;
                }
                return sum.ToString("0.###");
            }
            total.Text=$"Running nominal capacity      Capacitor bank   {Sum(capacitors)} kVAr       SVG   {Sum(modules)} kVAr";
        }
        Totals();
        capacitors.CellValueChanged+=(_,_)=>Totals();
        modules.CellValueChanged+=(_,_)=>Totals();

        DataGridView AddGroup(bool svg,int start,int count)
        {
            var g=Ui.Grid();
            var header=Ui.Label(svg?"SVG modules":"Capacitor bank");
            header.BackColor=Ui.Pale;
            header.Dock=DockStyle.Fill;
            board.Controls.Add(header);
            g.Columns.Add("unit",svg?"Module":"Step");
            g.Columns[0].ReadOnly=true;
            g.Columns.Add("capacity","Rated capacity (kVAr)");
            void Choice(string name,string title,params string[] items){
                var column=new DataGridViewComboBoxColumn{Name=name,HeaderText=title,FlatStyle=FlatStyle.Flat};
                column.Items.AddRange(items);
                g.Columns.Add(column);
            }
            if(svg)Choice("status","Status","","Ready","Not ready");
            Choice("operation","Operation","","Run","Off");
            foreach(DataGridViewColumn col in g.Columns)col.SortMode=DataGridViewColumnSortMode.NotSortable;
            for(int i=start;i<start+count;i++){
                int row=g.Rows.Add(svg?$"SVG module M{i-start+1}":$"Capacitor C{i+1}",record.Capacities[i].ToString(CultureInfo.CurrentCulture));
                if(svg)g["status",row].Value=record.Readiness[i];
                g["operation",row].Value=record.Operations[i];
            }
            g.CellFormatting+=(_,e)=>{
                if(e.ColumnIndex>=2 && Ui.StateColors(e.Value as string) is {} colors && e.CellStyle is {} style){
                    style.BackColor=style.SelectionBackColor=colors.Fill;
                    style.ForeColor=style.SelectionForeColor=colors.Text;
                }
            };
            g.CurrentCellDirtyStateChanged+=(_,_)=>{if(g.CurrentCell is DataGridViewComboBoxCell && g.IsCurrentCellDirty)g.CommitEdit(DataGridViewDataErrorContexts.Commit);};
            g.Height=g.ColumnHeadersHeight+g.Rows.GetRowsHeight(DataGridViewElementStates.Visible)+4;
            board.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            board.RowStyles.Add(new RowStyle(SizeType.Absolute,g.Height+g.Margin.Vertical));
            board.Controls.Add(g);
            collect.Add(()=>{
                g.EndEdit();
                for(int row=0;row<count;row++){
                    int i=start+row;
                    if(!TryNumber(g["capacity",row].Value?.ToString(),out var capacity)||capacity<0)
                        Invalid(page,g,1,row,"Enter a non-negative rated capacity.");
                    record.Capacities[i]=capacity;
                    if(svg)record.Readiness[i]=g["status",row].Value?.ToString()??"";
                    record.Operations[i]=g["operation",row].Value?.ToString()??"";
                }
            });
            return g;
        }
    }
    private static bool TryNumber(string? text,out decimal value) =>
        decimal.TryParse(text,NumberStyles.Float,CultureInfo.CurrentCulture,out value) ||
        decimal.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out value);
    private void InvalidField(TextBox field,string label,string message)
    {
        tabs.SelectedIndex=0;field.Focus();field.SelectAll();
        var previous=field.BackColor;
        field.BackColor=Color.MistyRose;
        clearMarker=()=>field.BackColor=previous;
        throw new InputError($"Test details  ›  {label} — {message}");
    }
    private void Invalid(TabPage p,DataGridView grid,int col,int row,string message,string? location=null)
    {
        tabs.SelectedTab=p;
        var cell=grid[col,row];grid.CurrentCell=cell;grid.Focus();
        var original=cell.Style.Clone();
        cell.Style.BackColor=cell.Style.SelectionBackColor=Color.MistyRose;
        cell.Style.ForeColor=cell.Style.SelectionForeColor=Color.Maroon;
        cell.ErrorText=message;
        clearMarker=()=>{cell.ErrorText="";cell.Style=original;};
        throw new InputError($"{location??p.Text}  ›  {grid[0,row].Value}  ›  {grid.Columns[col].HeaderText} — {message}");
    }
    private void BuildMeasurements()
    {
        var page=Page("Measurements");
        var phases=new TabControl{Dock=DockStyle.Fill};
        page.Controls.Add(phases);
        foreach(bool after in new[]{false,true})
        {
            var phase=new TabPage(after?"Measurements After":"Measurements Before"){AutoScroll=true,BackColor=Color.White};
            phases.TabPages.Add(phase);
            var board=new TableLayoutPanel {Dock=DockStyle.Top,ColumnCount=2,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink};
            board.ColumnStyles.Add(new(SizeType.Percent,50));board.ColumnStyles.Add(new(SizeType.Percent,50));
            phase.Controls.Add(board);
            void AddTable(Instrument instrument,bool load,int column,int row,string[][] values)
            {
                string title=$"{instrument.DisplayName()} / {(load ? "Loads" : "Grid")}";
                var grid=Ui.Grid();
                grid.Name=title;
                grid.ColumnHeadersHeight=28;
                grid.RowTemplate.Height=26;
                grid.AllowUserToResizeColumns=true;
                grid.ScrollBars=ScrollBars.Horizontal;
                string[] headers=["Parameter","L1","L2","L3","N","TOTAL"];
                foreach(var header in headers) grid.Columns.Add(header,header);
                var phaseColors=Ui.PhaseColors;
                for(int phaseIndex=0;phaseIndex<phaseColors.Length;phaseIndex++){
                    var style=grid.Columns[phaseIndex+1].HeaderCell.Style;
                    style.BackColor=style.SelectionBackColor=phaseColors[phaseIndex];
                    style.ForeColor=style.SelectionForeColor=phaseIndex==1?Color.Black:Color.White;
                }
                grid.Columns[0].FillWeight=220;
                grid.Columns[4].FillWeight=60;grid.Columns[4].Visible=after;
                grid.Columns[0].ReadOnly=true;
                foreach(DataGridViewColumn c in grid.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
                int count=after?TestRecord.Parameters.Length:TestRecord.SvgOutputCurrent;
                for(int m=0;m<count;m++){
                    string label=m switch {0=>"P",1=>"Q",4=>"Line voltage",6=>"SVG output",_=>TestRecord.Parameters[m]};
                    if(TestRecord.Units[m]!="" && m!=2)label+=" ("+TestRecord.Units[m]+")";
                    grid.Rows.Add(label);
                    grid[0,m].ToolTipText=m==4?"Line voltage: L1–L2, L2–L3, L3–L1":TestRecord.Parameters[m];
                    for(int p=0;p<5;p++){
                        if(m==3){
                            var cell=new DataGridViewComboBoxCell{FlatStyle=FlatStyle.Flat,DisplayStyleForCurrentCellOnly=true};
                            cell.Items.Add("");cell.Items.AddRange(TestRecord.Directions);
                            if(p!=3)grid.Rows[m].Cells[p+1]=cell;
                        }
                        grid[p+1,m].Value=values[m].ElementAtOrDefault(p)??"";
                    }
                    if(m!=TestRecord.SvgOutputCurrent){grid[4,m].ReadOnly=true;grid[4,m].Style.BackColor=Color.Gainsboro;}
                }
                var heading=new Label {Text=title,Dock=DockStyle.Top,Height=38,BackColor=Ui.Pale,ForeColor=Ui.Ink,
                    TextAlign=ContentAlignment.MiddleCenter,Padding=new Padding(44,0,44,0)};
                heading.Paint+=(_,e)=>{
                    var g=e.Graphics;
                    var state=g.Save();
                    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    float scale=heading.ClientSize.Height/72f;
                    g.TranslateTransform(4,-4*scale);g.ScaleTransform(scale,scale);
                    InstrumentButton.DrawIcon(g,instrument);
                    g.Restore(state);
                };
                var panel=new Panel{Dock=DockStyle.Fill,Margin=new Padding(4)};
                panel.Controls.Add(grid);panel.Controls.Add(heading);
                board.Controls.Add(panel,column,row);
                collect.Add(()=>{
                    grid.EndEdit();
                    for(int m=0;m<count;m++){
                        var readings=new string[5];
                        for(int p=0;p<readings.Length;p++){
                            var value=grid[p+1,m].Value?.ToString()?.Trim()??"";
                            if(m!=3 && value!=""){
                                if(!TryNumber(value,out var n)||(m==2 && (n<0||n>1))){
                                    tabs.SelectedTab=page;phases.SelectedTab=phase;phase.ScrollControlIntoView(panel);
                                    Invalid(page,grid,p+1,m,m==2?"Enter a power factor between 0 and 1.":"Enter a numeric reading.",$"{phase.Text}  ›  {title}");
                                }
                                value=n.ToString(CultureInfo.InvariantCulture);
                            }
                            readings[p]=value;
                        }
                        values[m]=readings;
                    }
                });
            }
            int source=after?2:0;
            int tableHeight=76+(after?7:6)*26;
            board.RowStyles.Add(new(SizeType.Absolute,tableHeight));
            AddTable(Instrument.Fluke,false,0,0,record.FlukeValues[source]);
            AddTable(Instrument.Lovato,true,1,0,record.LovatoValues[after?1:0]);
            var line=new MeasurementLine{Dock=DockStyle.Fill,Margin=Padding.Empty};
            board.RowStyles.Add(new(SizeType.Absolute,MeasurementLine.DiagramHeight));board.Controls.Add(line,0,1);board.SetColumnSpan(line,2);
            board.RowStyles.Add(new(SizeType.Absolute,tableHeight));
            AddTable(Instrument.MCGS,false,0,2,record.McgsValues[source]);
            AddTable(Instrument.MCGS,true,1,2,after?record.McgsValues[1]:record.LcdBeforeLoad);
            var note=Ui.Label("Line voltage: L1–L2, L2–L3, L3–L1.   Positive Q: inductive.   Negative Q: capacitive.");
            board.Controls.Add(note,0,3);board.SetColumnSpan(note,2);
        }
    }
    private void BuildPhotos()
    {
        var page=Page("Media");var groups=new TabControl{Dock=DockStyle.Fill};page.Controls.Add(groups);
        foreach(var group in new[]{"Before","After"}){
            var p=new TabPage(group);groups.TabPages.Add(p);
            p.Controls.Add(new PhotoGallery(group,photos,store,()=>dirty=true));
        }
    }
    private void BuildApproval()
    {
        var t=Fields(Page("Approval"));
        var result=Ui.Choice(["","PASS","FAIL","RETEST"],record.Result);Field(t,"Final result",result);collect.Add(()=>record.Result=result.Text);
        Input(t,"Remarks / alarms",record.Remarks,x=>record.Remarks=x,true);
        Input(t,"Tested by",record.Tester,x=>record.Tester=x);Input(t,"Signature / date",record.TestSign,x=>record.TestSign=x);
        Input(t,"Witnessed by",record.Witness,x=>record.Witness=x);Input(t,"Signature / date",record.WitnessSign,x=>record.WitnessSign=x);
    }
    private bool TrySave()
    {
        savedTimer.Stop();savedNotice.Visible=false;
        clearMarker?.Invoke();clearMarker=null;validationNotice.Visible=false;
        try
        {
            if(string.IsNullOrWhiteSpace(number.Text))InvalidField(number,"Test number","Enter a test number.");
            foreach(var action in collect)action();
            try { store.Save(record,photos); }
            catch(DuplicateTestNumberException ex){InvalidField(number,"Test number",ex.Message);}
        }
        catch(InputError ex){
            validationNotice.Text=ex.Message;validationNotice.Visible=true;
            return false;
        }
        dirty=false;
        heading.Text=Text="Edit test – "+record.Number;
        savedNotice.Visible=true;
        savedTimer.Start();
        return true;
    }
}

