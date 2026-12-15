using System.Runtime.InteropServices;
namespace Engine.Editor.Bridge;
internal sealed class MotorAudio:IDisposable
{
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format{public ushort Tag,Channels; public uint Hz,Bytes;public ushort Align,Bits,Extra;}
    [StructLayout(LayoutKind.Sequential)]
    struct Header{public IntPtr Data;public uint Size,Recorded;public IntPtr User;public uint Flags,Loops;public IntPtr Next,Reserved;}
    [DllImport("winmm.dll")]static extern uint waveOutOpen(out IntPtr handle,uint id,ref Format format,IntPtr callback,IntPtr instance,uint flags);
    [DllImport("winmm.dll")]static extern uint waveOutPrepareHeader(IntPtr h,IntPtr p,int len);
    [DllImport("winmm.dll")]static extern uint waveOutUnprepareHeader(IntPtr h,IntPtr p,int len);
    [DllImport("winmm.dll")]static extern uint waveOutWrite(IntPtr h,IntPtr p,int len);
    [DllImport("winmm.dll")]static extern uint waveOutReset(IntPtr h);
    [DllImport("winmm.dll")]static extern uint waveOutClose(IntPtr h);
    public volatile float Rpm=850;
    public volatile bool Throttle;
    volatile bool end;
    readonly Thread worker;
    public MotorAudio(){worker=new Thread(Play){IsBackground=true};worker.Start();}
    public void Dispose(){end=true;worker.Join(250);}
    void Play(){
        var format=new Format{Tag=1,Channels=1,Hz=48000,Bytes=96000,Align=2,Bits=16};
        if(waveOutOpen(out var h,uint.MaxValue,ref format,0,0,0)!=0)return;
        int len=Marshal.SizeOf<Header>();
        var buffers=new List<(IntPtr ptr,IntPtr data)>();
        var samples=new short[960];
        var rng=new Random(911);
        double phase=0,rpm=850,boost=0,noise=0;
        try{
            for(int i=0;i<4;i++){
                var p=Marshal.AllocHGlobal(len);var data=Marshal.AllocHGlobal(1920);
                buffers.Add((p,data));Marshal.StructureToPtr(new Header{Data=data,Size=1920},p,false);
                if(waveOutPrepareHeader(h,p,len)!=0)return;
            }
            while(!end){
                foreach(var (ptr,data) in buffers){
                    if((Marshal.PtrToStructure<Header>(ptr).Flags&16)!=0)continue;
                    for(int i=0;i<samples.Length;i++){
                        rpm+=(Rpm-rpm)*.0006;boost+=((Throttle?1:0)-boost)*.00035;
                        phase=(phase+Math.Tau*rpm/2880000)%(4*Math.PI);
                        noise=.93*noise+.07*(rng.NextDouble()*2-1);
                        double pulse=Math.Sin(phase*3)+.43*Math.Sin(phase*6+.3)+.25*Math.Sin(phase*1.5)+.12*Math.Sin(phase*9);
                        samples[i]=(short)(Math.Tanh(pulse+noise*(.4+boost))* (1550+boost*3650+rpm*.3));
                    }
                    Marshal.Copy(samples,0,data,samples.Length);
                    if(waveOutWrite(h,ptr,len)!=0)return;
                }
                Thread.Sleep(4);
            }
        }finally{
            waveOutReset(h);
            foreach(var (ptr,data) in buffers){waveOutUnprepareHeader(h,ptr,len);Marshal.FreeHGlobal(data);Marshal.FreeHGlobal(ptr);}
            waveOutClose(h);
        }
    }
}
