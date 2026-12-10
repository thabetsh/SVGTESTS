namespace svgOnsitePerformanceTests;

internal sealed class PhotoGallery : UserControl
{
    private const int PageSize=24;
    private static readonly string[] ImageExtensions=[".jpg",".jpeg",".png",".bmp",".gif",".tif",".tiff"];
    private readonly string group;
    private readonly List<Photo> photos;
    private readonly RecordStore store;
    private readonly Action changed;
    private readonly ListView list=new(){Dock=DockStyle.Fill,MultiSelect=true,View=View.LargeIcon,HideSelection=false};
    private readonly ImageList thumbnails=new(){ImageSize=new Size(112,84),ColorDepth=ColorDepth.Depth32Bit};
    private readonly Label position=Ui.Label("");
    private readonly Button previous,next;
    private int page;
    public PhotoGallery(string group,List<Photo> photos,RecordStore store,Action changed)
    {
        this.group=group;this.photos=photos;this.store=store;this.changed=changed;Dock=DockStyle.Fill;
        list.LargeImageList=thumbnails;
        list.AllowDrop=true;
        list.DragEnter+=OnFilesEnter;
        list.DragDrop+=OnFilesDropped;
        var bar=Ui.Bar(DockStyle.Top);
        bar.Controls.Add(Ui.Button("Add photos or videos…",Add,true));
        bar.Controls.Add(Ui.Button("Remove selected",Remove));
        bar.Controls.Add(Ui.Button("Open",ViewPhoto));
        bar.Controls.Add(Ui.Label("Drop photos or videos into the list below."));
        var pages=Ui.Bar(DockStyle.Bottom);
        previous=Ui.Button("Previous",()=>{page--;RefreshPage();});
        next=Ui.Button("Next",()=>{page++;RefreshPage();});
        pages.Controls.Add(previous);pages.Controls.Add(position);pages.Controls.Add(next);
        list.DoubleClick+=(_,_)=>Ui.Run(ViewPhoto);
        Controls.Add(list);Controls.Add(bar);Controls.Add(pages);RefreshPage();
    }
    private void Add()
    {
        string images=string.Join(";",ImageExtensions.Select(ext=>"*"+ext));
        string videos=string.Join(";",Photo.VideoExtensions.Select(ext=>"*"+ext));
        using var dialog=new OpenFileDialog {Multiselect=true,Title="Add "+group.ToLowerInvariant()+" photos or videos",
            Filter=$"Photos and videos|{images};{videos}|Photos|{images}|Videos|{videos}"};
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        AddFiles(dialog.FileNames);
    }
    private static bool IsMediaFile(string path)
    {
        string extension=Path.GetExtension(path);
        return ImageExtensions.Contains(extension,StringComparer.OrdinalIgnoreCase)
            || Photo.VideoExtensions.Contains(extension,StringComparer.OrdinalIgnoreCase);
    }
    private static void OnFilesEnter(object? sender,DragEventArgs e)
    {
        e.Effect=(e.AllowedEffect & DragDropEffects.Copy)!=0 &&
            e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Any(IsMediaFile)
            ? DragDropEffects.Copy : DragDropEffects.None;
    }
    private void OnFilesDropped(object? sender,DragEventArgs e)
    {
        if((e.AllowedEffect & DragDropEffects.Copy)!=0 && e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
            Ui.Run(()=>AddFiles(paths));
    }
    private void AddFiles(IEnumerable<string> paths)
    {
        var added=new List<Photo>();
        var skipped=new List<string>();
        foreach(string path in paths)
        {
            if(!IsMediaFile(path) || !File.Exists(path)){skipped.Add(Path.GetFileName(path));continue;}
            string id=Guid.NewGuid().ToString("N");
            var item=new Photo(id,group,Path.GetFileName(path),id+Path.GetExtension(path),path);
            if(!item.IsVideo)
            {
                try { using var img=Image.FromFile(path); }
                catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException or UnauthorizedAccessException)
                {
                    skipped.Add(item.Name);continue;
                }
            }
            added.Add(item);
        }
        if(added.Count>0)
        {
            photos.AddRange(added);changed();page=(photos.Count(p=>p.Group==group)-1)/PageSize;RefreshPage();
        }
        if(skipped.Count>0)
            MessageBox.Show(this,"Unsupported or unreadable files: "+string.Join(", ",skipped),
                "Files skipped",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    private void Remove()
    {
        var ids=list.SelectedItems.Cast<ListViewItem>().Select(x=>((Photo)x.Tag!).Id).ToHashSet();
        if(ids.Count==0)return;
        photos.RemoveAll(p=>ids.Contains(p.Id));changed();RefreshPage();
    }
    private void RefreshPage()
    {
        var all=photos.Where(p=>p.Group==group).ToList();
        int last=Math.Max(0,(all.Count-1)/PageSize);
        page=Math.Clamp(page,0,last);previous.Enabled=page>0;next.Enabled=page<last;
        position.Text=all.Count==0?"No attachments":$"{page*PageSize+1}–{Math.Min(all.Count,(page+1)*PageSize)} of {all.Count}";
        list.BeginUpdate();
        try
        {
            list.Items.Clear();thumbnails.Images.Clear();
            foreach(var p in all.Skip(page*PageSize).Take(PageSize)){
                using var thumb=new Bitmap(112,84);
                using(var canvas=Graphics.FromImage(thumb)){
                    canvas.Clear(Ui.Pale);
                    if(p.IsVideo){
                        canvas.FillPolygon(Brushes.Teal,[new Point(48,14),new Point(48,47),new Point(73,30)]);
                        canvas.DrawString("Video",Font,Brushes.Black,34,52);
                    }else try{
                        using var img=Image.FromFile(store.PathFor(p));
                        canvas.DrawImage(img,Fit(img,new RectangleF(0,0,112,84)));
                    }catch(Exception ex) when(ex is IOException or ArgumentException or OutOfMemoryException){
                        canvas.DrawString("Unavailable",Font,Brushes.Black,4,30);
                    }
                }
                // ImageList may create its native handle lazily. Materialize before disposing thumbnails.
                _=thumbnails.Handle;
                thumbnails.Images.Add(thumb);
                list.Items.Add(new ListViewItem(p.Name,thumbnails.Images.Count-1){Tag=p});
            }
        }
        finally{list.EndUpdate();}
    }
    public static RectangleF Fit(Image img,RectangleF area)
    {
        float scale=Math.Min(area.Width/img.Width,area.Height/img.Height);
        float w=img.Width*scale,h=img.Height*scale;
        return new(area.X+(area.Width-w)/2,area.Y+(area.Height-h)/2,w,h);
    }
    private void ViewPhoto()
    {
        if(list.SelectedItems.Count==0)return;
        var selected=(Photo)list.SelectedItems[0].Tag!;
        var photo=photos.First(p=>p.Id==selected.Id);
        if(photo.IsVideo)
        {
            string path=store.PathFor(photo);
            if(!File.Exists(path)) throw new FileNotFoundException("The video file is unavailable.",path);
            using var player=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});
            return;
        }
        using var img=Image.FromFile(store.PathFor(photo));
        using var viewer=new Form {Text=photo.Name,ClientSize=new Size(850,600),StartPosition=FormStartPosition.CenterParent};
        viewer.Controls.Add(new PictureBox{Dock=DockStyle.Fill,Image=img,SizeMode=PictureBoxSizeMode.Zoom,BackColor=Ui.Ink});
        viewer.ShowDialog(this);
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)thumbnails.Dispose();base.Dispose(disposing);
    }
}

