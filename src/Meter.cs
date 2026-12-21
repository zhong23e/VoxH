using System.Runtime.InteropServices;

sealed class Meter {
    public volatile float Level;
    public long Opened=0,Speech,Bytes,LastVoice,LastNonzero;
    // Three low-pass splits at 16 kHz give four independent, low-cost
    // envelopes. Only amplitude values reach the indicator.
    double low,mid,high;
    readonly float[] bands=new float[4];
    public float Band(int i)=>Volatile.Read(ref bands[i]);
    double floor=55;
    int speechFrames;
    long onset;
    public void Observe(ReadOnlySpan<byte> pcm,long now) {
        long energy=0;
        int peak=0;
        Span<double> power=stackalloc double[4];power.Clear();
        foreach(short s in MemoryMarshal.Cast<byte,short>(pcm)) {
            peak=Math.Max(peak,Math.Abs((int)s));
            energy+=(long)s*s;
            low+=.109*(s-low);mid+=.309*(s-mid);high+=.681*(s-high);
            power[0]+=low*low;power[1]+=(mid-low)*(mid-low);
            power[2]+=(high-mid)*(high-mid);power[3]+=(s-high)*(s-high);
        }
        for(int i=0;i<4;i++){
            float amount=(float)Math.Min(1,Math.Sqrt(power[i]/Math.Max(1,energy))*(1.25+.55*i));
            Volatile.Write(ref bands[i],amount);
        }
        Bytes+=pcm.Length;
        double rms=Math.Sqrt(energy/Math.Max(1,pcm.Length/2));
        Level=(float)Math.Clamp((Math.Sqrt(rms/3400)-.095)*1.2,0,1);
        if(peak>2)LastNonzero=now;
        if(rms>=Math.Max(235,floor*2.3)&&peak>=620) {
            if(speechFrames++==0)onset=Math.Max(1,now-pcm.Length/32);
            if(speechFrames>=3){
                if(Speech==0)Volatile.Write(ref Speech,onset);
                Volatile.Write(ref LastVoice,now);
            }
        }else speechFrames=0;
        floor+=(Math.Min(1500,rms)-floor)*(rms<floor?.09:.004);
    }
}
