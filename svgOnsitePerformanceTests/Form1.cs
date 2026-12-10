namespace svgOnsitePerformanceTests;

public partial class Form1 : Form
{
    private readonly RecordStore store;
    private readonly TextBox search = new() { PlaceholderText="Test number, location, panel or date",Width=290,Margin=new Padding(4,8,10,4) };
    private readonly DataGridView grid = Ui.Grid();
    private readonly Label status = new() {Dock=DockStyle.Bottom,Height=32,Padding=new Padding(12,6,0,0)};
    public Form1()
    {
        InitializeComponent();
        store=new RecordStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Energy Eye","SVG Test Records"));
        Text="SVG Test Records";
        Font=new Font("Segoe UI",10);
        StartPosition=FormStartPosition.CenterScreen;
        ClientSize=new Size(1020,660);
        MinimumSize=new Size(730,470);
        var toolbar=Ui.Bar(DockStyle.Top);
        toolbar.Controls.Add(search);
        toolbar.Controls.Add(Ui.Button("New test",()=>Edit(true),true));
        toolbar.Controls.Add(Ui.Button("Open record",()=>Edit(false)));
        toolbar.Controls.Add(Ui.Button("Print preview",Preview));
        toolbar.Controls.Add(Ui.Button("Export PDF",()=>{
            var (record,photos)=store.Load(SelectedId());
            Report.ExportPdf(this,record,photos,store);
        }));
        var delete = Ui.Button("Delete record",DeleteSelected);
        toolbar.Controls.Add(Ui.Button("Export all PDFs",()=>Report.ExportAllPdfs(this,store)));
        delete.ForeColor=Color.DarkRed;
        delete.Enabled=false;
        toolbar.Controls.Add(delete);
        grid.SelectionChanged+=(_,_)=>delete.Enabled=grid.SelectedRows.Count==1;
        grid.ReadOnly=true;
        grid.MultiSelect=false;
        grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
        foreach(var col in new[]{"Test number","Test date / time","Location","Panel ID","Configuration summary","Final result"}) grid.Columns.Add(col,col);
        var summaryColumn=grid.Columns["Configuration summary"]!;
        summaryColumn.FillWeight=240;
        summaryColumn.DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        grid.CellPainting+=(_,e)=>{
            if(e.RowIndex>=0 && e.ColumnIndex==summaryColumn.Index)Ui.PaintConfigurationSummary(e);
        };
        grid.AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCellsExceptHeaders;
        grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Ui.Run(()=>Edit(false));};
        grid.KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true; Ui.Run(()=>Edit(false));}};
        Controls.Add(grid); Controls.Add(status); Controls.Add(toolbar); Controls.Add(Ui.Title("SVG  /  Test records"));
        search.TextChanged+=(_,_)=>Ui.Run(()=>RefreshRows());
        RefreshRows();
    }
    private void RefreshRows(string? selected=null)
    {
        grid.Rows.Clear();
        foreach(var r in store.Search(search.Text))
        {
            var row=grid.Rows[grid.Rows.Add(r.Number,r.Date?.ToString("yyyy-MM-dd HH:mm") ?? "",r.Location,r.Panel,r.Configuration,r.Result==""?"Pending":r.Result)];
            row.Tag=r.Id;
            if(r.Id==selected) grid.CurrentCell=row.Cells[0];
        }
        status.Text=grid.Rows.Count==0 ? (search.TextLength==0?"No tests recorded. Select New test to begin.":"No matching records.") : $"{grid.Rows.Count} record(s)";
    }
    private string SelectedId() => grid.CurrentRow?.Tag as string ?? throw new InvalidOperationException("Select a record first.");
    private void Edit(bool create)
    {
        var (r,photos)=create?(TestRecord.CreateNew(),new List<Photo>()):store.Load(SelectedId());
        using var editor=new RecordEditor(store,r,photos);
        int initialVersion=r.Version;
        editor.ShowDialog(this);
        if(r.Version!=initialVersion) RefreshRows(r.Id);
    }
    private void Preview()
    {
        var (r,photos)=store.Load(SelectedId());
        Report.Preview(this,r,photos,store);
    }
    private void DeleteSelected()
    {
        var (record,attachments)=store.Load(SelectedId());
        var message=$"Permanently delete test '{record.Number}'?";
        if(attachments.Count>0) message+=$"\n\nIts {attachments.Count} saved attachment(s) will also be deleted.";
        if(MessageBox.Show(this,message,"Delete record",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
        try { store.Delete(record); }
        finally { RefreshRows(); }
    }
}

