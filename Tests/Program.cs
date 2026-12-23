using Opal;
var lib=new Library(args[0]);
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
if(args.Length>1){
    Console.WriteLine(lib.Import(args[1],args.Contains("live"),"",s=>{if(s.Contains("500"))Console.WriteLine(s);}));
    var tracks=lib.Load();
    Console.WriteLine($"tracks {tracks.Count}, plays {tracks.Sum(x=>x.Imported)}, missing {tracks.Count(x=>x.Missing)}, covers {tracks.Count(x=>x.Cover.Length>0)}, albums {tracks.Select(x=>x.AlbumKey).Distinct().Count()}, moves {lib.Links().Count}, playlists {lib.Get("wmpLists",new Dictionary<string,string[]>()).Count}");
    if(!args.Contains("live")){
        Check(tracks.Count==1599&&tracks.Sum(x=>x.Imported)==9832,"archive totals");
        Check(lib.Links().Count==492,"move detection");
        var old=lib.Links()[0].Old;lib.Link(old,false);
        var song=tracks.First(x=>x.Title=="Clark");
        lib.Complete(song.Id,"one",DateTime.UtcNow.Ticks);
        Check(!lib.Complete(song.Id,"one",DateTime.UtcNow.Ticks),"deduplicate");
        lib.Import(args[1],false,"",_=>{});
        Check(lib.Load().First(x=>x.Id==song.Id).Plays==61,"refresh");
        Check(!lib.Links().Single(x=>x.Old==old).Accepted,"remember undo");
        lib.Link(old,true);
        try{lib.Import("missing-folder",false,"",_=>{});}catch(System.IO.DirectoryNotFoundException){}
        Check(lib.Load().Sum(x=>x.Plays)==9833,"preserve on failure");
    }
}
var half=new Listen();half.Seek(2);half.Sample(3);half.Sample(4);
Check(half.Finish(4,true)&&!half.Finish(4,true),"50% once");
var less=new Listen();less.Seek(2.1);less.Sample(4);
Check(!less.Finish(4,true),"under half");
var skip=new Listen();skip.Sample(2);Check(!skip.Finish(4,false),"manual skip");
if(args.Length==1&&System.IO.Directory.Exists(System.IO.Path.Combine(args[0],"audio")))Console.WriteLine(lib.Import("",false,System.IO.Path.Combine(args[0],"audio"),_=>{}));
