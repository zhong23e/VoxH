using System.Reflection;
using System.Media;

// Scale only our own PCM samples. System and other apps' volumes stay untouched.
static class Cue {
    static readonly object gate=new();
    static (bool soft,int volume) stamp;
    static SoundPlayer start,end;
    static byte[] Samples(bool begin,bool soft) {
        if(!soft) {
            using var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(begin?"start":"end");
            using var data=new MemoryStream();
            input.CopyTo(data);
            return data.ToArray();
        }
        // Short two-tone chime for users who want less acoustic feedback.
        const int rate=24000;
        int length=begin?3600:4320;
        using var stream=new MemoryStream();
        using var w=new BinaryWriter(stream);
        w.Write("RIFF"u8);w.Write(36+length*2);w.Write("WAVEfmt "u8);w.Write(16);
        w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
        w.Write("data"u8);w.Write(length*2);
        for(int i=0;i<length;i++) {
            double t=i/(double)rate, u=i/(double)length;
            double env=Math.Min(1,t*145)*Math.Pow(1-u,2);
            double phase=2*Math.PI*(begin?718*t+660*t*t:685*t-440*t*t);
            w.Write((short)(env*6300*(Math.Sin(phase)+.28*Math.Sin(phase*1.5))));
        }
        return stream.ToArray();
    }
    internal static byte[] Wave(bool begin,bool soft,int volume) {
        var bytes=Samples(begin,soft);
        for(int p=12;p+8<=bytes.Length;) {
            int n=BitConverter.ToInt32(bytes,p+4);
            if(n<0||n>bytes.Length-p-8)break;
            if(bytes.AsSpan(p,4).SequenceEqual("data"u8)){
                for(int j=p+8;j+1<p+8+n;j+=2) {
                    int s=BitConverter.ToInt16(bytes,j);
                    BitConverter.TryWriteBytes(bytes.AsSpan(j,2),(short)(s*volume/100));
                }
                return bytes;
            }
            p+=8+n+(n&1);
        }
        throw new InvalidDataException();
    }
    static SoundPlayer Load(bool begin,Options cfg) {
        var player=new SoundPlayer(new MemoryStream(Wave(begin,cfg.SoftCue,cfg.Volume),false));
        player.Load();
        return player;
    }
    static void Ensure(Options cfg) {
        if(start!=null && end!=null && stamp==(cfg.SoftCue,cfg.Volume))return;
        start?.Dispose();end?.Dispose();
        start=Load(true,cfg);end=Load(false,cfg);
        stamp=(cfg.SoftCue,cfg.Volume);
    }
    public static void Validate(){
        lock(gate) {
            Ensure(new());
            if(!start.IsLoadCompleted||!end.IsLoadCompleted)throw new InvalidDataException();
        }
    }
    public static void Play(bool begin,Options cfg=null) {
        cfg??=Local.Current;
        if(!cfg.Chime||cfg.Volume==0)return;
        try{
            lock(gate){Ensure(cfg);(begin?start:end).Play();}
        }catch{ /* A missing output device must not disable dictation. */ }
    }
}
