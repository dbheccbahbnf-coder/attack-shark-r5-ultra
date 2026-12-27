using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Only complete down/up pairs count. Neither the host nor the meter sends input.
internal sealed class PulseSeries {
    internal const double Pause=800;
    internal int Count,Orphans,Repeats,Series;
    internal double LastEvent=-1,First,Last,Down,Longest;
    internal bool Held;
    readonly Queue<double> intervals=new Queue<double>();
    internal double Span=>Count>=2?Last-First:0;
    internal double Rate=>Span>0?(Count-1)*1000.0/Span:0;
    internal bool Live(double t)=>Held||(LastEvent>=0&&t-LastEvent<Pause);
    internal void Edge(double t,bool down){
        if(down&&!Held&&(LastEvent<0||t-LastEvent>=Pause)){
            Count=Orphans=Repeats=0;First=Last=Down=Longest=0;
            intervals.Clear();Series++;
        }
        LastEvent=t;
        if(down){
            if(Held){Repeats++;return;}
            Down=t;Held=true;return;
        }
        if(!Held){Orphans++;return;}
        Held=false;
        if(Count==0)First=Down;
        else {
            double dt=Math.Max(0,Down-Last);
            Longest=Math.Max(Longest,dt);
            if(intervals.Count>=160)intervals.Dequeue();
            intervals.Enqueue(dt);
        }
        Last=Down;Count++;
    }
    internal object Report(double now){
        var sorted=intervals.OrderBy(t=>t).ToArray();
        Func<double,double> quantile=q=>sorted.Length==0?0:sorted[(int)Math.Round((sorted.Length-1)*q)];
        return new {n=Count,rate=Math.Round(Rate,2),span=Math.Round(Span,1),held=Held,
            run=Series,live=Live(now),stuck=Held&&now-LastEvent>2500,orphans=Orphans,repeats=Repeats,longest=Math.Round(Longest,2),
            p10=quantile(.10),p50=quantile(.50),p90=quantile(.90),dt=intervals.Select(x=>Math.Round(x,2)).ToArray()};
    }
}

// Foreground Raw Input only, on request. Only R5 LMB and R5 Space transitions
// are retained in RAM. No global hooks, suppression, registration at startup or log.
internal sealed class PulseInput:NativeWindow,IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Reg { public ushort page,usage;public uint flags;public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)] struct Device {public IntPtr handle;public uint type;}
    [StructLayout(LayoutKind.Explicit,Size=48)]
    struct Packet {
        [FieldOffset(0)] public uint type;
        [FieldOffset(4)] public uint size;
        [FieldOffset(8)] public IntPtr handle;
        [FieldOffset(26)] public ushort keyFlags;
        [FieldOffset(28)] public ushort buttons;
        [FieldOffset(30)] public ushort vk;
    }
    [DllImport("user32.dll",SetLastError=true)]static extern bool RegisterRawInputDevices(Reg[] list,uint count,uint size);
    [DllImport("user32.dll")]static extern uint GetRegisteredRawInputDevices([Out]Reg[] data,ref uint count,uint size);
    [DllImport("user32.dll")]static extern uint GetRawInputDeviceList([Out]Device[] list,ref uint count,uint size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern uint GetRawInputDeviceInfoW(IntPtr dev,uint what,StringBuilder path,ref uint len);
    [DllImport("user32.dll")]static extern uint GetRawInputData(IntPtr h,uint what,out Packet data,ref uint len,uint header);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern bool IsIconic(IntPtr hwnd);
    static readonly uint regSize=(uint)Marshal.SizeOf(typeof(Reg));
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Dictionary<IntPtr,int> sources=new Dictionary<IntPtr,int>();
    PulseSeries[] readings;
    IntPtr[] selected;
    bool mouse,keyboard,registered,lost;
    int pid;
    double ready;
    string error="";
    internal bool Active=>registered;
    bool Focused=>Handle!=IntPtr.Zero&&GetForegroundWindow()==Handle&&!IsIconic(Handle);
    double Now=>clock.Elapsed.TotalMilliseconds;

    void Scan(){
        var list=new Device[512];
        uint count=(uint)list.Length;
        uint n=GetRawInputDeviceList(list,ref count,(uint)Marshal.SizeOf(typeof(Device)));
        if(n>list.Length)throw new InvalidOperationException("Не удалось получить список устройств.");
        sources.Clear();mouse=keyboard=false;pid=0;
        for(int i=0;i<n;i++){
            if(list[i].type>1)continue;
            var path=new StringBuilder(1024);uint length=1024;
            if(GetRawInputDeviceInfoW(list[i].handle,0x20000007,path,ref length)==uint.MaxValue)continue;
            string name=path.ToString().ToUpperInvariant();
            int found=name.Contains("VID_373E&PID_0047")?47:name.Contains("VID_373E&PID_0046")?46:0;
            if(found==0)continue;
            if(pid!=0&&pid!=found)throw new InvalidOperationException("Оставьте одно подключение R5 — USB или приёмник.");
            pid=found;
            sources[list[i].handle]=(int)list[i].type;
            if(list[i].type==0)mouse=true;else keyboard=true;
        }
        if(!mouse&&!keyboard)throw new InvalidOperationException("Подключите R5 Ultra по USB или через приёмник 2,4 ГГц.");
    }
    Reg[] Registrations(){
        var regs=new Reg[64];uint size=(uint)regs.Length;
        uint n=GetRegisteredRawInputDevices(regs,ref size,regSize);
        if(n>regs.Length)throw new InvalidOperationException("Не удалось проверить регистрацию Raw Input.");
        return regs.Take((int)n).Where(x=>x.page==1&&(x.usage==2||x.usage==6)).ToArray();
    }
    internal void Start(IntPtr hwnd){
        Stop();error="";lost=false;
        readings=new[]{new PulseSeries(),new PulseSeries()};selected=new IntPtr[2];
        try{
            if(IntPtr.Size!=8)throw new InvalidOperationException("Нужна версия для Windows x64.");
            Scan();
            if(Registrations().Length!=0)throw new InvalidOperationException("Завершите другую диагностику в этом окне.");
            AssignHandle(hwnd);
            if(!Focused)throw new InvalidOperationException("Откройте окно теста и повторите запуск.");
            var list=new[]{new Reg{page=1,usage=2,flags=0x2000,target=hwnd},new Reg{page=1,usage=6,flags=0x2000,target=hwnd}};
            if(!RegisterRawInputDevices(list,2,regSize))throw new InvalidOperationException("Не удалось начать подсчёт событий R5.");
            registered=true;ready=Now+500;
        }catch(Exception e){error=e.Message;Stop();}
    }
    void Unregister(){
        if(!registered)return;
        registered=false;
        try{
            var list=Registrations().Where(x=>x.target==Handle).Select(x=>new Reg{page=1,usage=x.usage,flags=1}).ToArray();
            if(list.Length>0&&!RegisterRawInputDevices(list,(uint)list.Length,regSize))error="Закройте окно теста для завершения диагностики.";
        }catch(Exception e){error=e.Message;}
    }
    internal void Stop(){
        Unregister();if(Handle!=IntPtr.Zero)ReleaseHandle();
    }
    public void Dispose(){Stop();}
    void Read(IntPtr h){
        if(lost||!Focused||Now<ready)return;
        Packet packet;uint len=48;
        uint got=GetRawInputData(h,0x10000003,out packet,ref len,24);
        if(got==uint.MaxValue || got<40 || got<packet.size){error="Не все события удалось прочитать. Повторите замер.";return;}
        int c;
        if(!sources.TryGetValue(packet.handle,out c)||packet.type!=c)return;
        bool down=false,up=false;
        if(c==0&&got>=48){down=(packet.buttons&1)!=0;up=(packet.buttons&2)!=0;}
        else if(c==1&&packet.vk==32){up=(packet.keyFlags&1)!=0;down=!up;}
        if(!down&&!up)return;
        if(selected[c]==IntPtr.Zero)selected[c]=packet.handle;
        if(selected[c]!=packet.handle)return;
        double t=Now;
        if(down)readings[c].Edge(t,true);
        if(up)readings[c].Edge(t,false);
    }
    protected override void WndProc(ref Message m){
        if(registered)try{
            if(m.Msg==0xff&&m.WParam==IntPtr.Zero)Read(m.LParam);
            else if(m.Msg==6&&(m.WParam.ToInt64()&65535)==0)lost=true;
            else if(m.Msg==0xfe){lost=true;error="Подключение изменилось. Начните новый замер.";}
            else if(m.Msg==0x82)Unregister();
        }catch(Exception){lost=true;error="Ошибка счётчика. Повторите замер.";}
        base.WndProc(ref m);
    }
    internal object Snapshot(){
        double t=Now;
        if(registered&&(lost||!Focused)){
            if(error=="")error="Замер прерван при смене окна.";
            Stop();
        }
        return new{active=registered,ready=registered&&t>=ready,mouse,keyboard,source=pid==47?"2,4 ГГц":pid==46?"USB":"—",error,
                   rows=readings?.Select(r=>r.Report(t)).ToArray()};
    }
}