using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Web.Script.Serialization;

// A single acquired mouse handle per session. The only write here is mouse/02/01,
// a 6-colour DPI palette. No stage switch, sleep changes, receiver or firmware commands.
internal sealed class Lamp {
    public sealed class Journal {
        public int format=1;
        public string fw;
        public int profile;
        public int[] original;
        public int[] expected;
    }
    readonly string file;
    readonly MouseHardware.ILink link;
    readonly MouseHardware.Session session;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2048,RecursionLimit=6};
    Journal record;
    int[] current;
    bool owns;
    readonly byte slot;
    internal Lamp(MouseHardware.ILink link,string file,int profile) {
        Require(profile>=1 && profile<=3,"Профиль недоступен.");
        this.link=link; this.file=file; slot=(byte)profile;
        session=new MouseHardware.Session(link);
        Require(session.SupportsLayers(),"Нужна мышь R5 Ultra 00.00.12.00.");
        Profile();
    }
    static void Require(bool ok,string message){
        if(!ok) throw new InvalidOperationException(message);
    }
    byte[] Read(byte group,byte command,int n,params byte[] arg) {
        var request=MouseHardware.Frame(group,command,n,arg);
        var r=link.Exchange(request);
        // Retry an unanswered read once on 2.4 GHz. Never replay a write.
        if(r==null && !link.Wired)r=link.Exchange(request);
        Require(r!=null && r.Length==65 && r[0]==0 && r[1]==0xA1 && r[3]==2 &&
                r[4]==n && r[5]==group && r[6]==command && (arg.Length==0 || r[7]==arg[0]),
                "Нет однозначного ответа R5. Проверьте подключение.");
        return r;
    }
    void Profile() {
        Require(Read(0,0x85,1)[7]==slot,"Выберите на мыши исходный профиль "+slot+".");
    }
    int[] Colors() {
        int[] rgb=session.DpiColors(slot);
        Require(rgb!=null && rgb.Length==6,"Не удалось считать шесть цветов DPI.");
        return rgb;
    }
    internal int Battery(out bool charging,out int stage){
        Profile();
        var battery=Read(0,0x83,2);
        Require(battery[8]<=100 && battery[7]<=1,"Заряд неизвестен. Подвигайте мышь.");
        charging=battery[7]==1;
        stage=Read(1,0x82,2,slot)[8];
        Require(stage>=1 && stage<=6,"Не удалось проверить ступень DPI.");
        return battery[8];
    }
    static bool Legal(int n){return n>=0 && n<=0xffffff;}
    static bool Equal(int[] a,int[] b){return a!=null && b!=null && a.SequenceEqual(b);}
    static int[] All(int c){return Enumerable.Repeat(c,6).ToArray();}
    internal static int Color(ChargePalette palette,int percent) {
        var rgb=palette.Rgb(percent);
        if(percent<=15)return 0xff0000;
        var full=rgb.Select(c=>(c*255+31)/63).ToArray();
        return full[0]<<16 | full[1]<<8 | full[2];
    }
    internal static int BlueRed(int percent) => ChargePalette.BlueRed(percent);
    internal static int BlueRed(int percent,bool fadeHs) => ChargePalette.BlueRed(percent,fadeHs);
    internal static bool Low(int percent){return percent>=0 && percent<=5;}
    internal static int Signal(int percent,int color,bool dark){
        return Low(percent)?(dark?0:0xff0000):color;
    }
    internal void Begin(int[] seen) {
        Require(!File.Exists(file),"Сначала верните исходные цвета DPI.");
        current=Colors();
        Require(Equal(seen,current),"Цвета DPI изменились. Обновите показания.");
        record=new Journal {fw=MouseHardware.LayerFirmware,profile=slot,original=(int[])current.Clone()};
        owns=true;
    }
    // Commit the recovery data BEFORE any on-device change. Both blink phases are
    // covered by one journal update. A communication error never retries a write.
    void Prepare(int[] targets){
        int[] permitted=targets.Distinct().ToArray();
        Require(permitted.Length>=1 && permitted.Length<=6 && permitted.All(Legal),
                "Не удалось сформировать копию цветов. Настройки не записаны.");
        if(Equal(record.expected,permitted))return;
        var staged=new Journal{original=record.original,profile=record.profile,fw=record.fw,expected=permitted};
        string tmp=file+".tmp";
        var data=new UTF8Encoding(false).GetBytes(json.Serialize(staged));
        using(var f=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
            f.Write(data,0,data.Length);f.Flush(true);
        }
        if(File.Exists(file)) File.Replace(tmp,file,null);
        else File.Move(tmp,file);
        record=staged;
    }
    internal void Show(int color,params int[] phases){
        Require(owns && Legal(color) && phases.All(Legal),"Цвет недоступен.");
        int[] next=All(color);
        Require(Equal(current,Colors()),"Палитра DPI изменена извне. Управление остановлено.");
        if(Equal(current,next))return;
        int[] set=phases.Concat(new[]{color}).Distinct().ToArray();
        if(!Equal(current,record.original) && !set.Contains(current[0]))set=set.Concat(new[]{current[0]}).ToArray();
        Prepare(set);
        Write(next);
    }
    void Write(int[] rgb){
        byte[] data=new byte[19];data[0]=slot;
        for(int i=0;i<6;i++){
            data[1+i*3]=(byte)(rgb[i]>>16);
            data[2+i*3]=(byte)(rgb[i]>>8);
            data[3+i*3]=(byte)rgb[i];
        }
        Profile();
        var r=link.Exchange(MouseHardware.Frame(2,1,19,data));
        Require(r!=null && r.Length==65 && r[0]==0 && r[1]==0xA1 && r[3]==2 &&
                r[5]==2 && r[6]==1,"Подтверждение цвета не получено.");
        Require(Equal(rgb,Colors()),"Считанные с мыши цвета не совпадают.");
        current=rgb;
    }
    // Recovery only. The first Fade desktop build included both the dim 15%
    // red and the full warning red in the same journal. Recognise that exact
    // old test sequence, including its order. New journals never exceed six.
    static bool LegacyFadeRun(int[] values){
        return values.Length==7 && values.SequenceEqual(new[]{
            0x0000ff,0x1c00b4,0x370069,0x4d002d,0x5e0000,0,0xff0000});
    }
    static Journal Load(string path){
        Require(new FileInfo(path).Length<=2048,"Неверный размер копии цветов.");
        var copy=new JavaScriptSerializer{MaxJsonLength=2048,RecursionLimit=6}
            .Deserialize<Journal>(File.ReadAllText(path));
        Require(copy!=null && copy.format==1 && copy.fw==MouseHardware.LayerFirmware &&
            copy.profile>=1 && copy.profile<=3 && copy.original!=null && copy.original.Length==6 &&
            copy.original.All(Legal) && copy.expected!=null && copy.expected.Length>0 &&
            (copy.expected.Length<=6 || LegacyFadeRun(copy.expected)) && copy.expected.All(Legal),"Не удалось проверить копию цветов.");
        return copy;
    }
    internal static int SavedSlot(string path){return Load(path).profile;}
    internal void Restore(bool explicitRecovery=false){
        if(!explicitRecovery && !owns)return;
        if(!File.Exists(file)){
            Require(!explicitRecovery && Equal(record.original,current),"Копия цветов недоступна.");
            owns=false;return;
        }
        var copy=Load(file);
        Require(copy.profile==slot && (explicitRecovery || Equal(copy.original,record.original)),
            "Копия цветов относится к другому профилю.");
        Profile();
        var live=Colors();
        if(!Equal(copy.original,live)){
            Require(live.All(x=>x==live[0]) && copy.expected.Contains(live[0]),
                "На мыши другая палитра. Она сохранена без изменений.");
            Write(copy.original);
        }
        File.Delete(file);owns=false;
    }

    // A single, verified green exposure. The caller restores the same journal
    // after timeout, cancellation, exit or any exception, just as for Drive.
    internal void GreenTest(ManualResetEventSlim stop,Func<bool> conflict,
                            Action<int,bool,int,int,string> publish){
        if(stop.IsSet)return;
        Require(!conflict(),"Закройте DriverCore и Dorsal, затем запустите тест.");
        int level=Battery(out bool charging,out int stage);
        if(stop.IsSet)return;
        const int green=0x00ff00;
        Show(green);
        publish(level,charging,stage,green,"Тест зелёного · 6 с");
        stop.Wait(6000);
    }

    // The test is deliberately independent of the UI's preview slider.
    internal void Drive(bool test,Func<ChargePalette> palette,ManualResetEventSlim stop,
                        Func<bool> conflict,Action<int,bool,int,int,string> publish,bool blueRed=false,bool fadeHs=false){
        var watch=Stopwatch.StartNew();
        var paletteForTest=palette();
        bool fade=blueRed && fadeHs;
        int halfCycle=fade?500:300;
        Func<int,int> demo=n=>blueRed ? BlueRed(n,fade) : Color(paletteForTest,n);
        var steps=new[]{demo(100),demo(75),demo(50),demo(30),demo(15),0};
        int previous=-1;
        long nextRead=0,nextChange=0,lastWrite=-1;
        int level=-1,stage=0,baseColor=-1,frame=0,late=0;
        bool charging=false,blink=false;
        int blinkFrame=0;
        while(!stop.IsSet){
            long start=watch.ElapsedMilliseconds;
            bool poll=start>=nextRead;
            if(poll){
                Require(!conflict(),"Закройте DriverCore и Dorsal, затем включите индикацию.");
                int p=Battery(out charging,out stage);
                blink=Low(p);
                level=p;nextRead=start+(blink?3500:12000);
            }
            if(test && frame>=(fade?24:28))break;
            int color;
            if(!blink)blinkFrame=0;
            bool dark=test ? frame%2==1 : blink && blinkFrame++%2==1;
            if(test) {
                color=frame<20 ? steps[frame/4] : Signal(5,0,dark);
            } else {
                int desired=blueRed ? BlueRed(level,fade) : Color(palette(),level);
                // Ignore short-lived battery jitter. Never delay a critical warning.
                if(baseColor<0 || blink || (fade && baseColor==0xff0000) || start>=nextChange && desired!=baseColor){
                    baseColor=desired;nextChange=start+30000;
                }
                color=Signal(level,baseColor,dark);
            }
            if(stop.IsSet)break;
            if(!test && blink && lastWrite>=0 && start-lastWrite>halfCycle+180 && ++late>=2)
                throw new IOException("Слишком большие задержки для безопасного мигания.");
            // On the last phase preserve only the two blink states and the
            // previously confirmed colour. Show() adds that colour if needed.
            if(test && frame>=20)Show(color,0xff0000,0);
            else if(test)Show(color,steps);
            else if(blink)Show(color,0xff0000,0);
            else Show(color);
            lastWrite=blink?start:-1;
            if(poll||color!=previous||frame==0)
                publish(level,charging,stage,color,test?"Тест цветов":blink?"Красное мигание":"Цвет по заряду");
            previous=color;
            frame++;
            int interval=test ? (frame<=20?300:halfCycle) : blink?halfCycle:12000;
            stop.Wait((int)Math.Max(0,start+interval-watch.ElapsedMilliseconds));
        }
    }
}
