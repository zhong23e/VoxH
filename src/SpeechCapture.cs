using System.Runtime.InteropServices;
using static System.Runtime.InteropServices.Marshal;

// Shared, capture-only WASAPI. Speech requests the endpoint's voice processing
// without marking the session as a call or opening a speaker loopback stream.
internal static class SpeechCapture {
    internal const int FrameBytes=640;
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    internal struct Format {public ushort tag,ch;public uint rate,bps;public ushort align,bits,size;}
    internal static Format Pcm=>new(){tag=1,ch=1,rate=16000,bps=32000,align=2,bits=16};
    internal static bool CanFallBack(Exception ex)=>ex is COMException or InvalidCastException or
        NotSupportedException or ArgumentException or InvalidDataException or TimeoutException;
    const uint EventCallback=0x40000,ConvertPcm=0x80000000,DefaultQuality=0x08000000;
    const uint Discontinuity=1,Silent=2;
    const int Speech=9;
    [StructLayout(LayoutKind.Sequential)]
    struct Properties {public int Size,Offload,Category,Options;}
    [ComImport,Guid("726778CD-F60A-4eda-82DE-E47610CD78AA"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient2 {
        void Initialize(int shared,uint flags,long duration,long period,ref Format format,nint session);
        void SkipSize();void SkipLatency();void SkipPadding();void SkipSupport();void SkipMix();void SkipPeriod();
        void Start();void Stop();void SkipReset();
        void SetEventHandle(nint handle);
        void GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
        void SkipOffload();
        void SetClientProperties(ref Properties properties);
    }
    [ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPackets {
        [PreserveSig] int GetBuffer(out nint data,out uint count,out uint flags,nint position,nint timestamp);
        void ReleaseBuffer(uint count);
        void GetNextPacketSize(out uint count);
    }
    // The audio engine need not return 20 ms packets. Never publish partial
    // frames, reuse a buffer already sent, or dereference SILENT data.
    internal sealed class Frames {
        byte[] frame=new byte[FrameBytes];
        int used;
        // A deliberate finish may fall between two 20 ms blocks. Flush only
        // already-copied samples, padding the rest so the frame stays aligned.
        internal void Finish(Action<byte[]> tail){
            if(used==0||tail==null)return;
            Array.Clear(frame,used,frame.Length-used);
            var pending=frame;used=0;frame=new byte[FrameBytes];
            tail(pending);
        }
        internal void Push(nint data,int bytes,bool silent,bool gap,Action<byte[]> send,CancellationToken stop) {
            if(gap)used=0;
            while(bytes>0&&!stop.IsCancellationRequested){
                int take=Math.Min(bytes,frame.Length-used);
                if(silent)Array.Clear(frame,used,take);
                else {Copy(data,frame,used,take);data+=take;}
                bytes-=take;used+=take;
                if(used==frame.Length){
                    send(frame);
                    frame=new byte[FrameBytes];used=0;
                }
            }
        }
    }
    internal static void Run(CancellationToken stop,Action<string> opened,Action<byte[]> send,string preferred,bool speech,Action<byte[]> tail=null,Action complete=null){
        if(stop.IsCancellationRequested)return;
        using var ready=new AutoResetEvent(false);
        object device=null,service=null;
        bool started=false;
        var frames=new Frames();
        try {
            device=CaptureDevice.ActivateCapture(typeof(IClient2).GUID,out var id,preferred);
            var client=(IClient2)device;
            var properties=new Properties{Size=SizeOf<Properties>(),Category=Speech};
            if(speech)client.SetClientProperties(ref properties);
            var format=Pcm;
            client.Initialize(0,EventCallback|ConvertPcm|DefaultQuality,1000000,0,ref format,0);
            client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle());
            var iid=typeof(IPackets).GUID;
            client.GetService(ref iid,out service);
            var packets=(IPackets)service;
            WaitHandle[] waits={stop.WaitHandle,ready};
            if(stop.IsCancellationRequested)return;
            client.Start();started=true;
            opened(id);
            long last=Environment.TickCount64;
            while(!stop.IsCancellationRequested){
                int signal=WaitHandle.WaitAny(waits,1000);
                if(signal==0)return;
                if(signal==WaitHandle.WaitTimeout||Environment.TickCount64-last>=1000)throw new TimeoutException();
                while(!stop.IsCancellationRequested){
                    packets.GetNextPacketSize(out uint pending);
                    if(pending==0)break;
                    int hr=packets.GetBuffer(out var data,out uint count,out uint flags,0,0);
                    if(hr<0)ThrowExceptionForHR(hr);
                    if(count==0)break;
                    try {
                        if(count>16000||data==0&&(flags&Silent)==0)throw new InvalidDataException();
                        frames.Push(data,(int)count*2,(flags&Silent)!=0,(flags&Discontinuity)!=0,send,stop);
                        last=Environment.TickCount64;
                    }finally{packets.ReleaseBuffer(count);}
                }
            }
        }finally{
            // Publish only the samples already copied before cancellation.
            // Closing the channel lets the recognizer drain even if Stop blocks.
            try{
                if(started&&stop.IsCancellationRequested){
                    frames.Finish(tail);
                    complete?.Invoke();
                }
            }finally{
                if(started)try{((IClient2)device).Stop();}catch(COMException){}
                if(service!=null)ReleaseComObject(service);
                if(device!=null)ReleaseComObject(device);
            }
        }
    }
}
