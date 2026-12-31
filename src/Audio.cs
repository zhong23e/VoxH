using System.Runtime.InteropServices;
using System.Threading.Channels;
using static System.Runtime.InteropServices.Marshal;
using Format=SpeechCapture.Format;

sealed class MicFailure(string reason,bool retry=true):IOException(reason){public bool Retry=>retry;}
static class Audio {
    public const int FrameMs=20,FrameBytes=SpeechCapture.FrameBytes;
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
    public static void Capture(ChannelWriter<byte[]> output,Session s)=>
        CaptureWith(output,s,CaptureDevice.DefaultId,CaptureDefault);
    internal static void CaptureWith(ChannelWriter<byte[]> output,Session s,Func<string> current,
        Action<ChannelWriter<byte[]>,Session,bool,MicPreset,string,CancellationToken> open) {
        using var capture=CancellationTokenSource.CreateLinkedTokenSource(s.mic.Token,s.finishCapture.Token);
        CancellationToken stop=capture.Token;
        Exception failure=null;
        try {
            var baseline=s.routing;
            string Device()=>baseline.CaptureId.Length>0?baseline.CaptureId:current();
            var selected=Device();
            var preset=MicPreset.Find(baseline,selected);
            bool speech=preset?.Speech??baseline.SpeechCapture;
            for(int attempt=0;!stop.IsCancellationRequested;attempt++){
                try{
                    s.activeDistance=preset==null?baseline.MicMode:(CaptureMode)preset.Distance;
                    open(output,s,speech,preset,selected,stop);
                    return;
                }
                catch(Exception ex)when(speech&&SpeechCapture.CanFallBack(ex)){
                    if(stop.IsCancellationRequested)return;
                    // A device change can surface as a driver error before the next poll.
                    string next=Device();
                    bool changed=next!=selected;
                    if(changed){
                        if(!baseline.RetryMic||attempt>=3)throw new MicFailure("默认录音设备改变，请重新开始听写。",false);
                        selected=next;preset=MicPreset.Find(baseline,next);
                    }
                    speech=changed&&(preset?.Speech??baseline.SpeechCapture);s.changingMic=true;s.reopens++;
                    if(!changed)attempt--; // Driver compatibility is independent of device retries.
                }
                catch(Exception e)when((e is MissingMicrophone||baseline.CaptureId.Length>0&&SpeechCapture.CanFallBack(e))&&
                    CanReopen(baseline,attempt,stop)){
                    // A pinned USB/Bluetooth device may temporarily disappear. Retry
                    // that exact ID only. Never switch to the default microphone.
                    s.changingMic=true;s.reopens++;
                    if(stop.WaitHandle.WaitOne(350+attempt*350))return;
                    speech=preset?.Speech??baseline.SpeechCapture;
                }
                catch(MissingMicrophone e){throw new MicFailure(e.Message,false);}
                catch(Exception ex)when(s.cfg.CaptureId.Length>0&&SpeechCapture.CanFallBack(ex)){
                    throw new MicFailure("所选麦克风不可用。请重新连接，或在设备与用量中更换麦克风。",false);
                }
                catch(MicFailure e)when(e.Retry&&CanReopen(baseline,attempt,stop)){
                    s.changingMic=true;s.reopens++;
                    if(stop.WaitHandle.WaitOne(140+attempt*200))return;
                    selected=Device();preset=MicPreset.Find(baseline,selected);speech=preset?.Speech??baseline.SpeechCapture;
                }
            }
        }catch(Exception ex){if(!stop.IsCancellationRequested){failure=ex;s.FailMic(ex);}}
        finally{s.changingMic=false;output.TryComplete(failure);}
    }
    internal static bool CanReopen(Options o,int attempt,CancellationToken stop)=>o.RetryMic&&attempt<3&&!stop.IsCancellationRequested;
    static void CaptureDefault(ChannelWriter<byte[]> output,Session s,bool speech,MicPreset preset,string selected,CancellationToken stop) {
        var noise=new FrameFilter(s.routing.Denoise,preset);
        Task<CaptureDevice> probe=null;
        string deviceId=null;
        long nextProbe=0;
        bool warned=false;
        long open=0;
        void Opened(string id){
            s.capturePath=speech?CapturePath.Speech:(preset?.Speech??s.routing.SpeechCapture)?CapturePath.Compatibility:CapturePath.Standard;
            probe=Task.Run(()=>CaptureDevice.Read(s.cfg.CaptureId));
            if(selected!=null&&id!=null&&selected!=id)throw new MicFailure("默认录音设备改变，正在重新连接。");
            deviceId=id??selected;
            s.changingMic=false;
            open=s.clock.ElapsedMilliseconds;
            s.OnCaptureStarted(open);
        }
        void Send(byte[] b){
            if(stop.IsCancellationRequested){Tail(b);return;}
            if(s.cancel.IsCancellationRequested)return;
            noise?.Process(b);
            s.meter.Observe(b,s.clock.ElapsedMilliseconds);
            if(!s.QueueAudio(output,b))throw new MicFailure("音频积压过久，已停止听写。",false);
            CheckState();
        }
        void Tail(byte[] b){
            // Only an explicit finish can submit a buffered tail.
            if(!s.Finishing||s.mic.IsCancellationRequested||s.cancel.IsCancellationRequested)return;
            noise?.Process(b);
            s.meter.Observe(b,s.clock.ElapsedMilliseconds);
            if(!s.QueueAudio(output,b))s.tailWarning=true;
        }
        void Complete(){if(s.Finishing)output.TryComplete();}
        if(speech||s.cfg.CaptureId.Length>0)SpeechCapture.Run(stop,Opened,Send,s.cfg.CaptureId,speech,Tail,Complete);
        else CaptureLegacy(stop,Opened,Send,Tail,Complete);
        void CheckState(){
            long now=s.clock.ElapsedMilliseconds;
            if(probe?.IsCompleted==true){
                var completed=probe;probe=null;nextProbe=now+850;
                if(completed.IsCompletedSuccessfully){
                    var info=completed.Result;
                    if(s.cfg.CaptureId.Length>0&&info.Id==null)throw new MissingMicrophone();
                    if(deviceId!=null&&deviceId!=info.Id)
                        throw new MicFailure(s.routing.RetryMic?"默认录音设备改变，正在重新连接。":"默认录音设备改变，请重新开始听写。");
                    deviceId??=info.Id;
                    s.muted=info.Muted;
                }
            }
            if(probe==null&&now>=nextProbe)probe=Task.Run(()=>CaptureDevice.Read(s.cfg.CaptureId));
            bool silent=now-Math.Max(open,s.meter.LastNonzero)>2600;
            if((s.muted||silent)&&!warned){
                warned=true;s.Notice(s.muted?"麦克风已静音，取消静音后可继续。":"麦克风没有声音，请检查静音键或耳机连接。");
            }else if(!silent&&!s.muted)warned=false;
            if(s.IsQuiet(now,preset?.Quiet??s.routing.QuietSeconds)){s.quietEnded=true;s.Notice("长时间没有讲话，已结束听写。");s.mic.Cancel();}
        }
    }
    internal static byte[] LegacyTail(nint data,uint used){
        if(data==0||used is 0 or >FrameBytes||(used&1)!=0)return null;
        var result=new byte[FrameBytes];
        Copy(data,result,0,(int)used);
        return result;
    }
    static void CaptureLegacy(CancellationToken stop,Action<string> opened,Action<byte[]> send,Action<byte[]> tail,Action complete){
        var fmt=SpeechCapture.Pcm;
        List<nint> buffers=new(20);nint handle=0;int size=SizeOf<Header>(),prepared=0;
        bool reset=false;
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
            opened(null);
            int index=0;
            void Drain() {
                for(int j=0;j<buffers.Count;j++) {
                    var p=buffers[index];var h=PtrToStructure<Header>(p);if((h.flags&1)==0)break;
                    if(stop.IsCancellationRequested)return;
                    if(h.used>0) {
                        var b=new byte[h.used];Copy(h.data,b,0,b.Length);
                        send(b);
                    }
                    index=(index+1)%buffers.Count;
                    Check(waveInAddBuffer(handle,p,size));
                }
            }
            var waits=new WaitHandle[]{ready,stop.WaitHandle};
            while(!stop.IsCancellationRequested) {
                int i=WaitHandle.WaitAny(waits,1600);
                if(i==1)break;
                if(i==WaitHandle.WaitTimeout)throw new MicFailure("未收到麦克风数据，请检查录音设备。");
                Drain();
            }
            // Reset returns queued headers in capture order, including the
            // partially filled one. Only copy recorded samples, never capacity.
            reset=waveInReset(handle)==0;
            if(reset){
                for(int i=0;i<buffers.Count;i++){
                    var h=PtrToStructure<Header>(buffers[(index+i)%buffers.Count]);
                    if((h.flags&1)==0||LegacyTail(h.data,h.used) is not {} frame)break;
                    tail(frame);
                }
            }
            complete();
        }
        finally {
            if(handle!=0){
                if(!reset)waveInReset(handle);
                for(int i=0;i<buffers.Count;i++){
                    if(i<prepared)waveInUnprepareHeader(handle,buffers[i],size);
                    FreeHGlobal(buffers[i]);
                }
                waveInClose(handle);
            }

        }
    }
}
