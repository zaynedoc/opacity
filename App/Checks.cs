namespace Opal;
internal partial class Shell{
    partial void VisualCheck();
    async partial void Verify(){
        if(Environment.GetEnvironmentVariable("OPACITY_PROFILE")==null)return;
        if(args.Contains("--check-player")){
            player.IsMuted=true;
            var path=Path.Combine(Program.Root,"result.txt");
            try{
                var items=songs.OrderBy(s=>s.Path).ToArray();
                Play(items);Navigate("Now");
                for(int j=0;j<65;j++){
                    if(j==5)Navigate("Queue");
                    await Task.Delay(200);
                    File.AppendAllText(path,$"{song?.Title} {player.PlaybackSession.PlaybackState} {Position:F2} {songs.Sum(s=>s.Local)}\n");
                    if(active==null)break;
                }
                File.AppendAllText(path,"Recorded: "+db.Load().Sum(s=>s.Local));
            }catch(Exception x){File.AppendAllText(path,x.ToString());}
            Close();
        }
        VisualCheck();
    }
}