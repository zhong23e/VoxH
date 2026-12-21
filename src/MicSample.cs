using System.Runtime.InteropServices;
using static System.Runtime.InteropServices.Marshal;
using Format=SpeechCapture.Format;
static class MicSample {
    public const int FrameMs=20,FrameBytes=32*FrameMs;
    [StructLayout(LayoutKind.Sequential)] struct Header {public nint data;public uint length,used;public nuint user;public uint flags,loops;public nint next,res;}
    [DllImport("winmm")]static extern int waveInOpen(out nint h,uint dev,ref Format fmt,nint cb,nint arg,uint flags);
    [DllImport("winmm")]static extern int waveInPrepareHeader(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInUnprepareHeader(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInAddBuffer(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInStart(nint h);
    [DllImport("winmm")]static extern int waveInReset(nint h);
    [DllImport("winmm")]static extern int waveInClose(nint h);

    // User-triggered level meter only. One bounded buffer, never passed to a recognizer.
    public static bool Measure(Action<float> report,CancellationToken stop,string preferred,bool speech,FrameFilter filter=null){
        if(speech||preferred.Length>0){
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(4200);
            var sample=new Meter();
            void Run(bool enhance)=>SpeechCapture.Run(limit.Token,_=>{},b=>{
                    filter?.Process(b);
                    sample.Observe(b,sample.Bytes/32+20);
                    if(sample.Bytes%(3*SpeechCapture.FrameBytes)==0)report(sample.Level);
                },preferred,enhance);
            try{Run(speech);return sample.Speech>0;}
            catch(Exception e)when(speech&&SpeechCapture.CanFallBack(e)&&sample.Bytes==0&&!limit.IsCancellationRequested){
                if(preferred.Length>0){Run(false);return sample.Speech>0;}
            }
        }
        using var ready=new AutoResetEvent(false);
        var fmt=SpeechCapture.Pcm;
        int size=SizeOf<Header>();nint handle=0,mem=0;bool prepared=false;
        var meter=new Meter();
        void Check(int code){if(code!=0)throw new IOException();}
        try{
            stop.ThrowIfCancellationRequested();
            Check(waveInOpen(out handle,uint.MaxValue,ref fmt,ready.SafeWaitHandle.DangerousGetHandle(),0,0x50000));
            mem=AllocHGlobal(size+FrameBytes*3);
            StructureToPtr(new Header{data=mem+size,length=FrameBytes*3},mem,false);
            Check(waveInPrepareHeader(handle,mem,size));prepared=true;
            Check(waveInAddBuffer(handle,mem,size));Check(waveInStart(handle));
            var bytes=new byte[FrameBytes*3];
            var waits=new WaitHandle[]{ready,stop.WaitHandle};
            var watch=System.Diagnostics.Stopwatch.StartNew();
            while(watch.ElapsedMilliseconds<4200&&!stop.IsCancellationRequested){
                if(WaitHandle.WaitAny(waits,700)!=0)break;
                var h=PtrToStructure<Header>(mem);
                if((h.flags&1)==0)continue;
                int n=Math.Min((int)h.used,bytes.Length);
                if(n>0){Copy(h.data,bytes,0,n);filter?.Process(bytes.AsSpan(0,n));meter.Observe(bytes.AsSpan(0,n),watch.ElapsedMilliseconds);report(meter.Level);}
                Check(waveInAddBuffer(handle,mem,size));
            }
            return meter.Speech>0;
        }finally{
            if(handle!=0){waveInReset(handle);if(prepared)waveInUnprepareHeader(handle,mem,size);waveInClose(handle);}
            if(mem!=0)FreeHGlobal(mem);
        }
    }
}
