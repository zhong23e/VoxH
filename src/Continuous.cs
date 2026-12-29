using System.Net.WebSockets;
using System.Threading.Channels;

sealed partial class Session {
    const int PartLimit=285000;
    internal int partNumber;
    long segmentStart,rotateAt,waitingSince;
    volatile bool rotate,finishingPart,messageRotation;
    void AdvanceMessage(RecoveryAudio replay){
        messageRotation=false;
        replay?.NextPart("");
        outputMessage++;
    }
    internal volatile bool noTextTimeout;
    internal static bool ShouldRotate(long elapsed,long gap,int limit)=>
        elapsed>=limit||elapsed>=limit-25000&&gap>=650;
    public bool WaitingForText {
        get {
            long since=Volatile.Read(ref waitingSince);
            return !offline&&!finishingPart&&!discard&&since>=Volatile.Read(ref progress)&&CloudWait.ShowWait(clock.ElapsedMilliseconds,since);
        }
    }
    internal static string AppendPart(string prefix,string tail,Options options=null){
        if(prefix.Length==0||tail.Length==0)return prefix+tail;
        // No overlap is sent. Never collapse an intentionally repeated word.
        if(prefix[^1]==tail[0]&&"，。？！,.?!".Contains(tail[0]))tail=tail[1..];
        return tail.Length>0&&StreamText.NeedsSpace(prefix[^1],tail[0],options?.English()??true,options?.Spacing??true)
            ?prefix+" "+tail:prefix+tail;
    }
    // Capture continues into the bounded queue while the previous socket drains.
    // Each frame belongs to one cloud task only. A rollover stays on that account.
    internal async Task Continuous(ChannelReader<byte[]> input,Action<string,int,bool> emit,Func<CancellationToken,Task<WebSocket>> connect,RecoveryAudio replay){
        string prefix="",last="";
        long firstReady=0,firstConnected=0;
        bool firstReuse=false;
        Usage prior=null;
        bool completeUsage=true;
        void Deliver(string part,int id,bool final){
            if(discard||mic.IsCancellationRequested)return;
            int sentenceId=unchecked(id+partNumber*10000);
            last=AppendPart(prefix,part,cfg);
            emit(last,sentenceId,final);
        }
        try{
            while(!discard&&!mic.IsCancellationRequested){
                rotate=finishingPart=false;
                if(partNumber==0)await RunChain(input,Deliver,connect,replay);
                else await Transport(input,Deliver,connect,true,replay);
                if(usage==null)completeUsage=false;
                else if(prior!=null)usage=new(prior.Input+usage.Input,prior.Output+usage.Output);
                if(!completeUsage)usage=null;
                // No next frame means no new task. Preserve the receipt on a stop
                // or a channel ending exactly at the boundary.
                if(!rotate||discard||mic.IsCancellationRequested)return;
                try{
                    if(messageRotation){
                        prefix=last="";
                        AdvanceMessage(replay);
                        // Several presses can queue while the first receipt is in flight.
                        // Never open a cloud task for an already abandoned message.
                        while(!IsCurrentMessage(outputMessage)&&!discard){
                            if(!await input.WaitToReadAsync(mic.Token))return;
                            if(input.TryRead(out var old)&&ReferenceEquals(old,MessageBreak))outputMessage++;
                        }
                    }else{
                        prefix=last;replay?.NextPart(prefix);
                    }
                    if(!await input.WaitToReadAsync(mic.Token))return;
                }
                catch(OperationCanceledException)when(mic.IsCancellationRequested){return;}
                if(discard||mic.IsCancellationRequested)return;
                if(partNumber++==0){firstConnected=connected;firstReady=ready;firstReuse=reused;}
                prior=usage;usage=null;
                // Speech captured while draining belongs to this next task.
                segmentStart=rotateAt;
                connected=ready=progress=0;
            }
        }finally{
            if(partNumber>0){ready=firstReady;connected=firstConnected;reused=firstReuse;}
        }
    }
}
