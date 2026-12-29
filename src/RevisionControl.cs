using System.Globalization;

// UI thread only. A pending revision never schedules input on its own.
// It goes through the same checks for focus, composition and session ownership on every tick.
sealed class RevisionControl {
    internal const int Gap=350,TailWait=100,Limit=8,Settle=160;
    readonly int gap,tailWait;
    long lastCorrection=-10000,received,rewriteSince=-1;
    int sentence=-1,protectedThrough=-1;
    bool final;
    string preview;
    public int Corrections {get;private set;}
    public RevisionControl(int interval=Gap,int tail=TailWait){gap=interval;tailWait=tail;}
    public void NextMessage(){
        sentence=protectedThrough=-1;lastCorrection=-10000;rewriteSince=-1;
        preview=null;final=false;
    }
    public bool SameSentence(int id)=>sentence==id;
    public bool Locked=>protectedThrough>=0&&sentence<=protectedThrough;
    public void Protect(string shown){
        if(sentence>=0&&shown.Length>0)protectedThrough=Math.Max(protectedThrough,sentence);
    }
    public void Accept(string text,string shown,int id,bool done,long now,bool stable){
        if(id!=sentence){lastCorrection=-10000;rewriteSince=-1;}
        if(done||text.StartsWith(shown,StringComparison.Ordinal))rewriteSince=-1;
        else if(rewriteSince<0)rewriteSince=now;
        sentence=id;final=done;received=now;preview=null;
        if(stable&&!done&&text.Length>1&&text.StartsWith(shown,StringComparison.Ordinal)){
            var offsets=StringInfo.ParseCombiningCharacters(text);
            if(offsets.Length>1&&offsets[^1]>=shown.Length){
                preview=text[..offsets[^1]];
                // Never expose a separator alone while its following word is held.
                int keep=preview.Length;
                while(keep>shown.Length&&preview[keep-1] is ' ' or '，' or ',')keep--;
                if(keep<preview.Length)preview=preview[..keep];
            }
        }
    }
    public string Candidate(string pending,long now,bool pause=false)=>
        preview!=null&&now-received<(pause?Math.Min(35,tailWait):tailWait)?preview:pending;
    public bool PendingTail(string pending,string shown,long now)=>!final&&pending!=null&&pending!=shown&&now-received>=45;
    public bool Wait(int erase,long now)=>!final&&erase>0&&
        (now-lastCorrection<gap||erase>Limit&&now-received<Settle);
    public void Applied(int erase,long now){
        rewriteSince=-1;
        if(erase>0){lastCorrection=now;Corrections++;}
    }
    // A shortened partial can be immediately followed by the original words.
    // Keep the old virtual cursor in that case, so those words cannot reappear.
    public bool HoldRewrite(string before,string after,long now){
        if(final)return false;
        if(after.Length<before.Length&&before.StartsWith(after,StringComparison.Ordinal))
            return Locked||now-received<120;
        // Wait briefly for unstable substitutions. Never delay an append or
        // restart the entire wait on every packet of continuous speech.
        return !Locked&&rewriteSince>=0&&now-received<65&&now-rewriteSince<150;
    }
}
