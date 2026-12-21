using System.Runtime.InteropServices;
using System.Threading.Channels;
using static System.Runtime.InteropServices.Marshal;

sealed class MicFailure(string reason,bool retry=true):IOException(reason){public bool Retry=>retry;}
static class Audio {
    public const int FrameMs=20,FrameBytes=32*FrameMs;
    [StructLayout(LayoutKind.Sequential,Pack=2)] struct Format {public ushort tag,ch;public uint rate,bps;public ushort align,bits,size;}
    [StructLayout(LayoutKind.Sequential)] struct Header {public nint data;public uint length,used;public nuint user;public uint flags,loops;public nint next,res;}
    [DllImport("winmm")]static extern int waveInOpen(out nint h,uint dev,ref Format fmt,nint cb,nint arg,uint flags);
    [DllImport("winmm")]static extern int waveInPrepareHeader(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInUnprepareHeader(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInAddBuffer(nint h,nint b,int size);
    [DllImport("winmm")]static extern int waveInStart(nint h);
    [DllImport("winmm")]static extern int waveInReset(nint h);
    [DllImport("winmm")]static extern int waveInClose(nint h);
    static void Check(int code) {
        if(code!=0)throw new MicFailure("麦克风不可用，请检查默认录音设备和麦克风权限。");
    }
    public static void Capture(ChannelWriter<byte[]> output, Session s) {
        CancellationToken stop=s.mic.Token;
        Exception failure=null;
        try {
            for(int attempt=0;!stop.IsCancellationRequested;attempt++){
                try{CaptureDefault(output,s);return;}
                catch(MicFailure e)when(e.Retry&&s.cfg.RetryMic&&attempt<3&&!stop.IsCancellationRequested){
                    s.changingMic=true;s.reopens++;
                    if(stop.WaitHandle.WaitOne(140+attempt*200))return;
                }
            }
        }catch(Exception ex){if(!stop.IsCancellationRequested){failure=ex;s.FailMic(ex);}}
        finally{s.changingMic=false;output.TryComplete(failure);}
    }
    static void CaptureDefault(ChannelWriter<byte[]> output,Session s) {
        var stop=s.mic.Token;
        var noise=s.cfg.Denoise?new NoiseControl():null;
        Task<CaptureDevice> probe=Task.Run(CaptureDevice.Read);
        string deviceId=null;
        long nextProbe=0;
        bool warned=false;
        var fmt=new Format{tag=1,ch=1,rate=16000,bps=32000,align=2,bits=16};
        List<nint> buffers=new(20);nint handle=0;int size=SizeOf<Header>(),prepared=0;
        using var ready=new AutoResetEvent(false);
        try {
            if(stop.IsCancellationRequested)return;
            int code=waveInOpen(out handle,uint.MaxValue,ref fmt,ready.SafeWaitHandle.DangerousGetHandle(),0,0x50000);
            if(code!=0&&!stop.WaitHandle.WaitOne(120))
                code=waveInOpen(out handle,uint.MaxValue,ref fmt,ready.SafeWaitHandle.DangerousGetHandle(),0,0x50000);
            Check(code);
            for(int i=0;i<20;i++){
                var p=AllocHGlobal(size+FrameBytes);buffers.Add(p);
                StructureToPtr(new Header{data=p+size,length=FrameBytes},p,false);
                Check(waveInPrepareHeader(handle,p,size));prepared++;
                Check(waveInAddBuffer(handle,p,size));
            }
            if(stop.IsCancellationRequested)return;
            Check(waveInStart(handle));
            s.changingMic=false;
            long open=s.clock.ElapsedMilliseconds;
            s.OnCaptureStarted(open);
            int index=0;
            void Drain() {
                for(int j=0;j<buffers.Count;j++) {
                    var p=buffers[index];var h=PtrToStructure<Header>(p);if((h.flags&1)==0)break;
                    if(stop.IsCancellationRequested)return;
                    if(h.used>0&&!s.cancel.IsCancellationRequested) {
                        var b=new byte[h.used];Copy(h.data,b,0,b.Length);
                        noise?.Process(b);
                        s.meter.Observe(b,s.clock.ElapsedMilliseconds);
                        if(!output.TryWrite(b))throw new MicFailure("音频积压过久，已停止听写。",false);
                    }
                    index=(index+1)%buffers.Count;
                    Check(waveInAddBuffer(handle,p,size));
                }
            }
            var waits=new WaitHandle[]{ready,stop.WaitHandle};
            while(!stop.IsCancellationRequested) {
                int i=WaitHandle.WaitAny(waits,s.meter.Bytes==0?3600:1600);
                if(i==1)break;
                if(i==WaitHandle.WaitTimeout)throw new MicFailure("未收到麦克风数据，请检查录音设备。");
                Drain();
                long now=s.clock.ElapsedMilliseconds;
                if(probe?.IsCompletedSuccessfully==true){
                    var info=probe.Result;probe=null;
                    if(s.cfg.RetryMic&&deviceId!=null&&info.Id!=null&&deviceId!=info.Id)
                        throw new MicFailure("默认录音设备改变，正在重新连接。");
                    deviceId??=info.Id;
                    s.muted=info.Muted;nextProbe=now+850;
                }
                if(probe==null&&now>=nextProbe)probe=Task.Run(CaptureDevice.Read);
                bool silent=now-Math.Max(open,s.meter.LastNonzero)>2600;
                if((s.muted||silent)&&!warned){
                    warned=true;s.Notice(s.muted?"麦克风已静音，取消静音后可继续。":"麦克风没有声音，请检查静音键或耳机连接。");
                }else if(!silent&&!s.muted)warned=false;
                if(s.IsQuiet(now)){s.Notice("长时间没有讲话，已结束听写。");s.mic.Cancel();break;}
            }
        }
        finally {
            if(handle!=0){
                waveInReset(handle);
                for(int i=0;i<buffers.Count;i++){
                    if(i<prepared)waveInUnprepareHeader(handle,buffers[i],size);
                    FreeHGlobal(buffers[i]);
                }
                waveInClose(handle);
            }

        }
    }
}
