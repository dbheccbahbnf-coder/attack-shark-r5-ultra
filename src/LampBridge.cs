using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Windows.Forms;

internal partial class MainWindow {
    string lampFile=>Path.Combine(dir,"DpiLight-original.json");
    string lampResumeFile=>Path.Combine(dir,"DpiLight-start.json");
    bool checkedResume;
    sealed class Recall {
        public int slot;
        public int[] colors;
        public bool blueMode;
        public bool fadeHs;
    }
    void ForgetLamp(){
        checkedResume=true;
        try{if(File.Exists(lampResumeFile))File.Delete(lampResumeFile);}
        catch{Alert("Не удалось отключить повторный запуск LED в AppData.");}
    }
    void RememberLamp(int slot,int[] original,bool blueMode){
        if(!prefs.rememberLamp)return;
        try {
            var recall=new Recall{slot=slot,colors=original,blueMode=blueMode,fadeHs=blueMode && prefs.fadeHs};
            var tmp=lampResumeFile+".tmp";
            File.WriteAllText(tmp,json.Serialize(recall));
            if(File.Exists(lampResumeFile))File.Replace(tmp,lampResumeFile,null);
            else File.Move(tmp,lampResumeFile);
        }catch{Alert("Светодиод включён на текущий сеанс. Сохранить автозапуск LED не удалось.");}
    }
    void TryResumeLamp(){
#if !SMOKE
        if(checkedResume||lampStop!=null||busy||!prefs.rememberLamp||!File.Exists(lampResumeFile)||
           File.Exists(lampFile)||editing||editingLight||driver||testing||recordingMacro||pulse.Active||
           Environment.GetCommandLineArgs().Skip(1).Any(a=>a!="--battery"))return;
        if(!Equals(Value("mouseFw"),MouseHardware.LayerFirmware)||!(Value("battery") is int)||
           !(Value("dpiColors") is object[] values)||values.Length!=6)return;
        checkedResume=true;
        try{
            var match=json.Deserialize<Recall>(File.ReadAllText(lampResumeFile));
            if(match==null||match.slot!=Int("profile")||match.blueMode!=prefs.blueLamp||
               match.fadeHs!=(prefs.blueLamp && prefs.fadeHs)||
               match.colors==null||!values.Select(v=>Convert.ToInt32(v)).SequenceEqual(match.colors)){
                ForgetLamp();PublishLamp("","Профиль или цвета DPI изменились. Включите режим вручную.",true);
                return;
            }
            StartLamp("lampOn");
        }catch{ForgetLamp();PublishLamp("","Проверьте параметры повторного запуска LED.",true);}
#endif
    }
    ManualResetEventSlim lampStop;
    Task<string> lampTask;
    volatile ChargePalette lampPalette;
    int? confirmedLed57;
    static bool LampConflict(){
        try{
            foreach(string name in new[]{"DriverCore","Dorsal"}){
                var tasks=Process.GetProcessesByName(name);
                foreach(var p in tasks)p.Dispose();
                if(tasks.Length!=0)return true;
            }
            return false;
        }catch{return true;}
    }
    void PublishLamp(string operation="",string message="",bool problem=false,int? color=null){
        bool running=lampStop!=null;
        bool pending=!running && File.Exists(lampFile);
        int slot=Int("profile");
        if(pending)try { slot=Lamp.SavedSlot(lampFile); }
        catch(Exception) {
            if(string.IsNullOrWhiteSpace(message))
                message="Копию цветов DPI прочитать не удалось. Файл сохранён без изменений.";
            problem=true;
        }
        Send("lamp",new {running,pending,slot,operation,message,problem,color});
    }
    void StopLightOnExit(object sender,FormClosingEventArgs e){
        if(e.Cancel || lampStop==null)return;
        lampStop.Set();
        // Completion does not depend on the UI thread, including all readbacks.
        if(lampTask==null || !lampTask.Wait(3200)){
            if(e.CloseReason==CloseReason.UserClosing){
                quitting=false;e.Cancel=true;Reveal();
                Alert("Дождитесь возврата цветов DPI и повторите выход.");
            }
        }
    }
    async void StartLamp(string command){
        if(lampStop!=null)return;
#if SMOKE && !LAMP_MOCK
        PublishLamp("","Проверочная сборка. Управление устройством отключено.",true);
        return;
#else
        bool recovery=command=="lampRestore",greenTest=command=="lampGreen";
        bool testMode=greenTest||command=="lampTest";
        if(!Connected||busy||testing||pulse.Active||pendingPlan!=null||recordingMacro||editing||editingLight||
           LampConflict()|| File.Exists(lampFile)!=recovery){
            PublishLamp("","Проверьте связь, закройте другие драйверы и завершите редактирование.",true);
            return;
        }
        var values=Value("dpiColors") as object[];
        int[] seen=values==null?null:values.Select(x=>Convert.ToInt32(x)).ToArray();
        int slot=Int("profile");bool cable=Bool("wired");
        if(!recovery && (seen==null||seen.Length!=6||!(Value("battery") is int))){
            PublishLamp("","Обновите данные о заряде и шести цветах DPI.",true);return;
        }
        if(recovery){
            int saved;
            try { saved=Lamp.SavedSlot(lampFile); }
            catch(Exception) {
                const string warning="Копию цветов DPI прочитать не удалось. Файл сохранён. Проверьте копию в «Памяти» перед восстановлением.";
                PublishLamp("",warning,true);
                Alert(warning);
                return;
            }
            if(saved!=slot){
                PublishLamp("","Сначала выберите исходный профиль кнопкой на мыши.",true);return;
            }
        }
        bool blueMode=prefs.blueLamp,remembered=false;
        bool fadeHs=blueMode && prefs.fadeHs;
        checkedResume=true;
        if(recovery)ForgetLamp();
        var stop=lampStop=new ManualResetEventSlim(false);
        lampPalette=prefs.chargePalette;
        string path=lampFile;
        rules.Reset();
        PublishLamp(command,recovery?"Проверяю исходную палитру…":"Проверяю связь и исходные цвета…");
        var progress=new Progress<Tuple<int,bool,int,int,string>>(v=>{
            if(lampStop!=stop||stop.IsSet||quitting||IsDisposed)return;
            if(!remembered && !testMode && !recovery){
                remembered=true;
                RememberLamp(slot,seen,blueMode);
            }
            bool meterChanged=!Equals(Value("battery"),v.Item1)||!Equals(Value("charging"),v.Item2)||Int("stage")!=v.Item3;
            dev["battery"]=v.Item1;dev["charging"]=v.Item2;dev["stage"]=v.Item3;
            // The dark half of a warning is not a new battery colour. Screen and
            // tray have their own accessible pulse and reduced-motion handling.
            int? stable=!testMode && blueMode ? (int?)(Lamp.Low(v.Item1)?0xff0000:v.Item4) : null;
            bool colorChanged=confirmedLed57!=stable;
            confirmedLed57=stable;
            if(!testMode && (meterChanged||colorChanged))PublishTray();
            if(meterChanged)Send("lampReading",new{battery=v.Item1,charging=v.Item2,stage=v.Item3});
            PublishLamp(command,v.Item5,false,v.Item4);
        });
        lampTask=Task.Run(()=>{
            string error="";
            try{
                using(var link=MouseHardware.Open()){
                    if(link==null || link.Wired!=cable)throw new IOException("Подключение изменилось. Обновите показания.");
                    var lamp=new Lamp(link,path,slot);
                    if(recovery){lamp.Restore(true);return "";}
                    lamp.Begin(seen);
                    try{
                        Action<int,bool,int,int,string> report=(b,c,s,rgb,msg)=>
                          ((IProgress<Tuple<int,bool,int,int,string>>)progress).Report(Tuple.Create(b,c,s,rgb,msg));
                        if(greenTest)lamp.GreenTest(stop,LampConflict,report);
                        else lamp.Drive(testMode,()=>lampPalette,stop,LampConflict,report,blueMode,fadeHs);
                    }catch(Exception e){error=e.Message;}
                    try{lamp.Restore();}
                    catch(Exception e){error=(error+" "+e.Message+" Проверьте копию цветов DPI.").Trim();}
                }
            }catch(Exception e){error=e.Message;}
            return error;
        });
        string failure=await lampTask;
        lampTask=null;lampStop=null;stop.Dispose();rules.Reset();
        if(quitting||IsDisposed)return;
        if(confirmedLed57.HasValue){confirmedLed57=null;PublishTray();}
        PublishLamp("",failure!=""?failure:(testMode?"Тест завершён. ":"")+"Исходные цвета DPI проверены.",failure!="");
        if(failure!=""){ForgetLamp();Alert(failure);if(!Visible)Reveal();}
        refreshAt=DateTime.MinValue;Tick();
#endif
    }
}
