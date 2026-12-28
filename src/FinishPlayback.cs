using System.Buffers.Binary;
using System.Text.Json;
using System.Threading.Channels;

// /finish-playback: fixed synthetic fixtures only. The worker consumes queued PCM at
// full speed after readiness. The pause is in the samples, not a wall-clock delay.
// Measures end-of-input retention, not microphone latency or transcription accuracy.
static class FinishPlayback {
    // First 30 daily/short rows in tools/dictation-cases.csv.
    static readonly int[] Cases=[1,4,7,10,11,14,17,21,24,27,30,31,34,37,41,44,47,50,51,54,57,61,64,67,70,71,74,77,81,84];
    static readonly Options Config=new(Mode:RecognitionMode.Offline,LocalFinish:true,Stable:true,
        Fast:false,Learn:false,KeepHistory:false,SaveStats:false,Polish:false,Spacing:false);

    static byte[] Fixture(int id){
        using var file=File.OpenRead(Path.Combine("synthetic",$"{id:000}.wav"));
        using var reader=new BinaryReader(file);
        if(file.Length is <44 or >640000||reader.ReadUInt32()!=0x46464952||
           reader.ReadUInt32()!=file.Length-8||reader.ReadUInt32()!=0x45564157)throw new InvalidDataException();
        bool pcm=false;
        while(file.Position+8<=file.Length){
            uint chunk=reader.ReadUInt32(),size=reader.ReadUInt32();
            long end=file.Position+size;
            if(end>file.Length)throw new InvalidDataException();
            if(chunk==0x20746D66)pcm=size>=16&&reader.ReadUInt16()==1&&reader.ReadUInt16()==1&&
                reader.ReadUInt32()==16000&&reader.ReadUInt32()==32000&&reader.ReadUInt16()==2&&reader.ReadUInt16()==16;
            if(chunk==0x61746164&&pcm&&size>0&&size%2==0){
                var data=reader.ReadBytes((int)size);
                int n=data.Length;
                while(n>=2&&Math.Abs((int)BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(n-2)))<=32)n-=2;
                if(n==0)throw new InvalidDataException();
                return data[..n];
            }
            file.Position=end+(size&1);
        }
        throw new InvalidDataException();
    }

    // A null editor requests CPU-only decoding even if a GPU model is installed.
    static async Task<(string text,long drainMs)> Play(byte[] pcm,int? pause){
        using var s=new Session(Config){started=true};
        s.cancel.CancelAfter(10000);
        s.PrepareLocal();
        var pipe=Channel.CreateUnbounded<byte[]>(new(){SingleReader=true,SingleWriter=true});
        bool final=false;
        var run=s.Dictate(pipe.Reader,(text,id,done)=>{
            if(!s.Receive(s,text,id,done))return;
            final=done;
            long now=Environment.TickCount64;
            if(s.PlanOutput(s,now) is {} change)s.Wrote(change.text,change.erase,change.add,now);
        },_=>throw new InvalidOperationException(),false,false);
        try{
            while(Volatile.Read(ref s.localReady)==0&&!run.IsCompleted)
                await Task.Delay(10,s.cancel.Token);
            if(run.IsCompleted){await run;throw new InvalidOperationException();}
            foreach(var part in pcm.Chunk(Audio.FrameBytes))pipe.Writer.TryWrite(part);
            // The reference has enough trailing silence to trigger a natural endpoint.
            foreach(var part in new byte[(pause??1500)*32].Chunk(Audio.FrameBytes))pipe.Writer.TryWrite(part);
            long at=s.clock.ElapsedMilliseconds;
            if(pause.HasValue&&(!s.FinishOnToggle()||!s.Finishing))throw new InvalidOperationException();
            pipe.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(4));
            long drain=s.clock.ElapsedMilliseconds-at;
            if(!s.CanWrite(s)||pause.HasValue&&drain>s.finishBudget)throw new TimeoutException();
            if(!s.offline||s.attemptedCloud||s.gpuStarts!=0||!final||string.IsNullOrWhiteSpace(s.shown)||
               s.pending!=s.shown)throw new InvalidDataException();
            return (s.shown,drain);
        }finally{
            pipe.Writer.TryComplete();
            s.Stop(false);
            // Always join the independently owned worker before closing its session.
            try{await run.WaitAsync(TimeSpan.FromSeconds(3));}catch when(run.IsCompleted){}
        }
    }

    static bool Cancelled(int i){
        using var s=new Session(Config){started=true};
        using var next=new Session(Config){started=true};
        if(!s.Receive(s,"已写",1,true))return false;
        s.Wrote("已写",0,"已写",Environment.TickCount64);
        if(!s.FinishOnToggle()||!s.Receive(s,"已写待提交",2))return false;
        switch(i%5){
            case 0:s.Stop(true);break;
            case 1:s.Stop(false);break;
            case 2:s.CloseOutput();break;
            case 3:s.CloseOutput(allowUndo:true,settle:true);break;
            default:s.cancel.Cancel();break;
        }
        return !s.Receive(s,"迟到",2,true)&&!s.Receive(next,"迟到",2,true)&&
            s.PlanOutput(s,Environment.TickCount64+1000)==null&&s.shown=="已写"&&next.pending==null;
    }
    public static async Task<int> Run(){
        var rows=new List<object>();
        int matched=0,cancelled=0;
        try{
            if(!Local.Available())return 201;
            for(int i=0;i<100;i++)if(Cancelled(i))cancelled++;
            foreach(int id in Cases){
                byte[] pcm;
                string reference;
                try{
                    pcm=Fixture(id);
                    reference=(await Play(pcm,null)).text;
                }catch(Exception ex){
                    rows.Add(new{id,referenceFailed=true,failure=ex.GetType().Name});
                    continue;
                }
                foreach(int pause in new[]{0,150,500}){
                    try{
                        var actual=await Play(pcm,pause);
                        bool match=actual.text==reference;
                        if(match)matched++;
                        rows.Add(new{id,pauseMs=pause,actual.drainMs,match});
                    }catch(Exception ex){
                        rows.Add(new{id,pauseMs=pause,match=false,failure=ex.GetType().Name});
                    }
                }
            }
            return matched==Cases.Length*3&&cancelled==100?0:202;
        }catch(Exception ex){
            rows.Add(new{failure=ex.GetType().Name});
            return 203;
        }finally{
            File.WriteAllText("finish-results.json",JsonSerializer.Serialize(new{
                acceleratedAfterReady=true,matched,expected=Cases.Length*3,cancelled,expectedCancelled=100,rows
            },new JsonSerializerOptions{WriteIndented=true}));
        }
    }
}
