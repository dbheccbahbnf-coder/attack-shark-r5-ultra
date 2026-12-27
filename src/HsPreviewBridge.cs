using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal partial class MainWindow {
    ManualResetEventSlim hsStop;
    Task<string> hsJob;
    void SendPreview(string phase,int percent,int rgb,string message) {
        if(Environment.GetCommandLineArgs().Contains("--preview-log"))try {
            string filename=Path.Combine(dir,"HS2-preview-last.log");
            string row=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")+" "+phase+" "+percent+" "+(rgb<0?"---":"#"+rgb.ToString("X6"))+" "+(phase=="error"?message:"")+Environment.NewLine;
            if(phase=="waiting")File.WriteAllText(filename,row);
            else File.AppendAllText(filename,row);
        } catch { }
        if(!IsDisposed && ready && !quitting) Send("hsPreview", new {phase,percent,rgb,message});
    }
    void ClosePreview(object sender,System.Windows.Forms.FormClosingEventArgs e) {
        if(hsStop==null)return;
        hsStop.Set();
        if(e.CloseReason==System.Windows.Forms.CloseReason.UserClosing) {
            e.Cancel=true; quitting=false;
            SendPreview("restore",-1,-1,"Завершаю проверку. После возврата цветов можно закрыть окно.");
        } else if(hsJob!=null) {
            try{hsJob.Wait(5000);}catch{}
        }
    }
    async void StartPreview(Map args) {
        if(hsStop!=null) return;
        int n=-1;
        string error="";
        try{
            if(args==null || args.Count!=1 || !args.TryGetValue("percent",out var a) || !(a is int val) || val < -1 || val>100)
                throw new IOException("Недопустимый процент заряда.");
            n=val;
            if(!Connected||Bool("wired")||Bool("charging")||!Equals(Value("mouseFw"),MouseHardware.LayerFirmware))
                throw new IOException("Нужна мышь R5 Ultra 840 с HS2 в режиме 2,4 ГГц без зарядного кабеля.");
            if(lampStop!=null||File.Exists(lampFile))throw new IOException("Сначала выключите управление LED с ПК и верните цвета DPI.");
            if(nativeBusy||busy||testing||pulse.Active||pendingPlan!=null||recordingMacro||editing||editingLight||
               LampConflict()||!prefs.blueLamp)
                throw new IOException("Завершите другие действия, закройте драйверы и выберите палитру R5. Повторите проверку.");
            int profile=Int("profile"), stage=Int("stage");
            if(!(Value("dpiColors") is object[] values)||values.Length!=6||!(Value("battery") is int b)||b<=15)
                throw new IOException("Требуются шесть цветов DPI и заряд выше 15 %. Обновите показания.");
            var colors=values.Select(x=>Convert.ToInt32(x)).ToArray();
            var path=lampFile;
            bool fadeHs=prefs.blueLamp && prefs.fadeHs;
            checkedResume=true;
            var token=hsStop=new ManualResetEventSlim(false);
            rules.Reset();
            var progress=new Progress<Tuple<string,int,int,string>>(v=>{
                if(hsStop!=token||IsDisposed||quitting)return;
                SendPreview(v.Item1,v.Item2,v.Item3,v.Item4);
            });
            hsJob=Task.Run(()=>{
                try{
                    using(var link=MouseHardware.Open()){
                        if(link.Wired)throw new IOException("Обнаружен кабель. Оставьте только приёмник.");
                        HsPreview.Run(link,path,profile,colors,stage,n,token,LampConflict,(phase,percent,rgb,message)=>
                           ((IProgress<Tuple<string,int,int,string>>)progress).Report(Tuple.Create(phase,percent,rgb,message)),fadeHs);
                    }
                    return "";
                }catch(Exception e){return e.Message;}
            });
            error=await hsJob;
        }catch(Exception e){error=e.Message;}
        finally{
            hsJob=null;
            hsStop?.Dispose();hsStop=null;
            rules.Reset();
        }
        if(IsDisposed||quitting)return;
        if(File.Exists(lampFile))error=(error+" Проверьте подключение и нажмите «Вернуть цвета».").Trim();
        if(error.Length>0)SendPreview("error",n,-1,error);
        else SendPreview("done",n,-1,"Проверка завершена. Цвета и ступень DPI восстановлены и сверены.");
        PublishLamp();
        refreshAt=DateTime.MinValue;
        Tick();
    }
}
