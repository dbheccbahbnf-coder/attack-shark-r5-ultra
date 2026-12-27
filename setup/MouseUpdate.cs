// R5 Ultra 840 USB updater. Packet layout and timings adapted from
// Dorsal 1.11, Copyright (c) 2025 Luca D. See Dorsal-LICENSE.txt (MIT).
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

internal static class MouseUpdate
{
    internal const int Base = 0x27000, Size = 0x4931c - Base;
    const string HS2 = "dd246e6d275f33c8e4ab0fd027c17a80cbd9db2d7703db1c0ddc55ea28cf8948";
    const string OEM = "26f4499f5bb7b3de77539be59f5a5cc900bc5f93df7ada1894066de1ea617540";
    const string AppStream = "4715cbee0a23ff18a460fdef029b1226ff3178e146010d99efc06ad40b330353";
    const string StockStream = "2658fc95f4f8dc6cd2ee12ac526ebdc981b61354d84442b9804423fac8e8d77b";

    internal static string Hash(byte[] bytes) {
        using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static void Require(bool ok, string error) { if (!ok) throw new InvalidDataException(error); }
    static byte[] Resource(string name) {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var b = new MemoryStream()) {
            Require(s != null && s.Length==Size,"Встроенный образ недоступен.");
            s.CopyTo(b); return b.ToArray();
        }
    }
    internal static void Verify(byte[] stock, byte[] hs) {
        Require(stock.Length==Size && hs.Length==Size && Hash(stock)==OEM && Hash(hs)==HS2,
                "Контрольная сумма образа не совпала. Запись заблокирована.");
        int n=0;
        for(int i=0;i<Size;i++) if(stock[i]!=hs[i]) {
            int a=Base+i;
            Require((a>=0x34fc8 && a<0x3508c) || (a>=0x350e4 && a<0x35152) ||
                    (a>=0x3c2e8 && a<0x3c31a),"Изменения вне областей HS2.");
            n++;
        }
        Require(n==322 && BitConverter.ToUInt32(hs,0x47e98-Base)==0x000c0000,"Неизвестная версия HS2.");
    }
    // All reports include the zero report ID. Never accept a file or address from the UI.
    static byte[] Packet(byte cmd, int addr=0, byte[] image=null) {
        var p=new byte[65]; p[3]=2; p[5]=0xb0; p[6]=cmd;
        switch(cmd) {
            case 0: p[4]=1; p[5]=0; p[7]=0xb0; break; // enter
            case 4: p[4]=1; p[7]=0xb0; break; // restart
            case 0x80: p[4]=6; break;
            case 1: p[4]=8; break;
            case 2: case 0x83:
                Require(addr>=Base && addr<Base+Size && (addr%(cmd==2?32:16))==0,"Недопустимый адрес записи.");
                p[4]=(byte)(cmd==2?37:32); p[7]=32;
                for(int j=0;j<4;j++)p[8+j]=(byte)(addr>>(24-8*j));
                if(cmd==2) for(int j=0;j<32;j++) {
                    int i=addr-Base+j;
                    p[12+j]=(byte)((i<Size?image[i]:255)^0x55);
                }
                break;
            default: throw new InvalidDataException();
        }
        return p;
    }
    internal sealed class Plan {
        internal readonly byte[] Enter=Packet(0), Version=Packet(0x80), Erase=Packet(1), Exit=Packet(4);
        internal readonly byte[][] Write, Check;
        internal readonly bool IsStock;
        internal Plan(bool stock) {
            byte[] original=Resource("oem.bin"), custom=Resource("hs2.bin");
            Verify(original,custom); IsStock=stock;
            byte[] image=stock?original:custom;
            Write=Enumerable.Range(0,4377).Select(i=>Packet(2,Base+i*32,image)).ToArray();
            Check=Enumerable.Range(0,8754).Select(i=>Packet(0x83,Base+i*16)).ToArray();
            Validate();
        }
        internal void Validate() {
            using(var buf=new MemoryStream()) {
                foreach(var p in new[]{Enter,Version,Erase}.Concat(Write).Concat(Check).Concat(new[]{Exit}))
                    buf.Write(p,0,p.Length);
                Require(Hash(buf.ToArray())==(IsStock?StockStream:AppStream),
                        "Команды отличаются от контрольной последовательности R5. Запись заблокирована.");
            }
        }
    }
    internal interface IChannel : IDisposable {
        void Send(byte[] packet);
        byte[] Read();
    }
    sealed class Channel : IChannel {
        readonly SafeFileHandle handle;
        public readonly string Path;
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint mode,uint attrs,IntPtr template);
        [DllImport("hid.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_SetFeature(SafeFileHandle h,[In] byte[] bytes,int n);
        [DllImport("hid.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetFeature(SafeFileHandle h,[In,Out] byte[] bytes,int n);
        public Channel(string path) {
            Path=path;
            handle=CreateFile(path,0xc0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
            if(handle.IsInvalid){ handle.Dispose(); throw new IOException("USB-интерфейс R5 недоступен."); }
        }
        public void Send(byte[] p) {
            if(p.Length!=65 || !HidD_SetFeature(handle,p,65))
                throw new IOException("Ошибка передачи команды USB. Результат записи неизвестен.");
        }
        public byte[] Read() {
            var p=new byte[65]; return HidD_GetFeature(handle,p,65)?p:new byte[0];
        }
        public void Dispose(){handle.Dispose();}
    }
    static Channel AwaitDevice(int pid) {
        string error="";
        for(int i=0;i<75;i++){
            try {return new Channel(R5Check.TransportPath(pid));}
            catch(Exception e) when (e is IOException || e is InvalidOperationException) {error=e.Message;}
            Thread.Sleep(200);
        }
        throw new IOException("Ожидание USB "+pid.ToString("X4")+" завершено. "+error);
    }
    static void Transfer(IChannel bl, byte[][] frames, bool writing, Action<int> pause, Action<int,string> progress) {
        string phase=writing?"Запись":"Проверка";
        for(int i=0;i<frames.Length;i++){
            bool ok=false;
            int status=-1;
            for(int j=0;j<5 && !ok;j++){
                bl.Send(frames[i]);
                pause(writing?((i+1)%128==0?5:1):2);
                for(int poll=0;poll<30;poll++){
                    var ack=bl.Read();
                    // This bootloader announces status at [1]. Do not reuse a version
                    // or erase reply, and poll busy responses before resending.
                    if(ack.Length>=7 && ack[5]==0xb0 && ack[6]==frames[i][6]){
                        status=ack[1];
                        if(status==0xa1 || status==2){ok=true;break;}
                        if(status>0xa1)break;
                    }
                    pause(2);
                }
            }
            if(!ok) throw new IOException(phase+" прервана. Нет подтверждения для блока "+(i+1)+
                ". Статус "+(status<0?"не получен":"0x"+status.ToString("X2"))+".");
            if(i%96==0 || i==frames.Length-1)
                progress((writing?8:40)+(i+1)*(writing?32:53)/frames.Length,
                         phase+"   "+(i+1)+" / "+frames.Length+"    ·    Не отсоединяйте кабель");
        }
    }
    internal static void ProgramBoot(IChannel bl,Plan plan,Action<int> pause,Action<int,string> progress,Action checkEndpoint) {
        // Require the specific bootloader signature observed on the 840 before erasing.
        var expected=new byte[]{0,0xa1,0,2,6,0xb0,0x80,0x37,0x46,0xb0,0,2};
        bool valid=false;
        for(int i=0;i<8;i++){
            bl.Send(plan.Version);pause(100);
            if(bl.Read().Take(expected.Length).SequenceEqual(expected)){valid=true;break;}
        }
        Require(valid,"Ответ загрузчика отличается от R5 Ultra 840. Стирание не начиналось.");
        plan.Validate(); checkEndpoint();
        progress(5,"Подготовка памяти мыши    ·    Не отсоединяйте кабель");
        bl.Send(plan.Erase);pause(1500);
        for(int i=0;i<10;i++)if(bl.Read().Length==0)break;
        Transfer(bl,plan.Write,true,pause,progress);
        Transfer(bl,plan.Check,false,pause,progress);
        progress(94,"Перезапуск R5    ·    Дождитесь сверки профилей");
        bl.Send(plan.Exit);
    }

    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    internal static string Run(Plan plan,string backup,string endpoint,Action<int,string> progress) {
        if(SetThreadExecutionState(0x80000001)==0)throw new IOException("Не удалось заблокировать переход ПК в сон.");
        try {
            progress(1,"Сверка с резервной копией перед записью…");
            R5Check.Compare(backup); R5Check.CheckReady(); plan.Validate();
            Require(endpoint==R5Check.TransportPath(0x46),"Подключение R5 изменилось. Нужна новая проверка.");
            using(var app=new Channel(endpoint))app.Send(plan.Enter);
            progress(3,"Ожидание загрузчика R5    ·    Не отсоединяйте кабель");
            Thread.Sleep(500);
            using(var bl=AwaitDevice(0xb046))
                ProgramBoot(bl,plan,Thread.Sleep,progress,()=>Require(
                    string.Equals(bl.Path,R5Check.TransportPath(0xb046),StringComparison.OrdinalIgnoreCase),
                    "Загрузчик изменился. Стирание не начиналось."));
            Thread.Sleep(1000);
            using(var returned=AwaitDevice(0x46)){}
            progress(96,"R5 вернулась по USB. Повторное чтение настроек…");
            Thread.Sleep(700);
            return R5Check.Compare(backup);
        } finally { SetThreadExecutionState(0x80000000); }
    }
}
