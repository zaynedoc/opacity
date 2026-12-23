namespace Opal;
internal partial class Shell {
    partial void DialogChecks(Action<string> capture);
    partial void SettingsChecks(Action<string> capture);
    partial void VisualCheck(){
        if(!args.Contains("--capture"))return;
        Dispatcher.InvokeAsync(()=>{
            var root=(Grid)Content;
            var log=Path.Combine(Program.Root,"checks.txt");
            try{
                File.WriteAllText(log,$"{songs.Count} tracks, {songs.Sum(x=>x.Plays)} plays\n");
                var en=Find(songs,"Dramaturgy");var jp=Find(songs,"ドラマツルギー");
                var clock=System.Diagnostics.Stopwatch.StartNew();
                for(int i=0;i<50;i++)SortSongs(songs,"Most played");
                File.AppendAllText(log,$"Same bilingual match: {en.Intersect(jp).Any()}, 50 sorts in {clock.ElapsedMilliseconds} ms\n");
                foreach(int width in new[]{1920,1000,1280}){
                    int height=width==1920?1080:720;
                    Width=width;Height=height;root.Width=width;root.Height=height;UpdateLayout();
                    void Layout(){root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();}
                    Layout();
                    void Capture(string name){
                        Layout();
                        double scale=width==1280?1.5:1;
                        var target=new RenderTargetBitmap((int)(width*scale),(int)(height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
                        var surface=new DrawingVisual();
                        using(var ctx=surface.RenderOpen()){
                            var rect=new Rect(0,0,width,height);
                            ctx.DrawRectangle(Background,null,rect);
                            ctx.DrawRectangle(new VisualBrush(root){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=rect},null,rect);
                        }
                        target.Render(surface);
                        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
                        using var file=File.Create(Path.Combine(Program.Root,width+"-"+name+".png"));png.Save(file);
                    }
                    if(songs.Count==0){Render();Capture("Empty");Navigate("Settings");Capture("Settings");continue;}
                    song=en.FirstOrDefault()??songs[0];queue=AlbumSongs(song.AlbumKey).Take(10).ToList();
                    foreach(var name in new[]{"Home","Now","Queue","Albums","Tracks","Search","Album","Artists","Genres"}){
                        if(name=="Search"){search.Text=song.AlbumArtist;typing.Stop();query=search.Text;}
                        Navigate(name,name=="Album"?song.AlbumKey:name=="Artists"?song.AlbumArtist:"");Capture(name);
                    }
                    DialogChecks(Capture);SettingsChecks(Capture);
                    File.AppendAllText(log,width+" OK\n");
                }
            }catch(Exception ex){File.AppendAllText(log,ex.ToString());Environment.ExitCode=1;}
            Close();
        },DispatcherPriority.ApplicationIdle);
    }
}