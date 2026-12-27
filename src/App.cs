using System;
using System.IO;
using System.Reflection;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Map = System.Collections.Generic.Dictionary<string,object>;
[assembly:AssemblyTitle("ATTACK SHARK R5 ULTRA PRO")]
[assembly:AssemblyProduct("R5 Ultra Pro · Независимое приложение")]
[assembly:AssemblyVersion("5.7.3.0")]
[assembly:AssemblyFileVersion("5.7.3.1")]

public sealed class Preferences {
 public string[] names = {"Основной","Игры","Работа"};
 public string[][] apps = {new string[0],new string[0],new string[0]};
 public bool auto=false, eco=false, alerts=true, closeTray=false, overlay=false;
 public int fallback=1;
 public string corner="tr",motion="full";
 public bool lowBlink=true;
 public int lowBlinkAt=5;
 public ChargePalette chargePalette=new ChargePalette{warm=true};
 public bool blueLamp=true,rememberLamp=true;
 public bool fadeHs=false;
 public bool Valid() {
    if(lowBlinkAt<1||lowBlinkAt>15)return false;
    if(chargePalette==null||!chargePalette.Valid())return false;
    if (!new[]{"full","light","off"}.Contains(motion))return false;
    if (names==null||apps==null||names.Length!=3||apps.Length!=3||fallback<1||fallback>3||!new[]{"tl","tr","bl","br"}.Contains(corner)) return false;
    var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    for(int i=0;i<3;i++){
      if (string.IsNullOrWhiteSpace(names[i])||names[i].Length>24||apps[i]==null||apps[i].Length>30) return false;
      foreach(var s in apps[i]){
        if (String.IsNullOrWhiteSpace(s)||s.Length>255||!s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||s.IndexOfAny(Path.GetInvalidFileNameChars())>=0||!seen.Add(s)) return false;
      }
    }
    return (!auto||seen.Count!=0)&&(!eco||auto);
 }
}

internal partial class MainWindow:Form {
 [DllImport("user32.dll")] static extern bool ReleaseCapture();
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
 static uint reopen=RegisterWindowMessage("ASR5PRO.SHOW.V1.3753");
 const string product="ATTACK SHARK R5 ULTRA PRO 5.7.3";
 static string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"R5UltraPro");
 static string prefsPath=>Path.Combine(dir,"settings.json");
 readonly JavaScriptSerializer json=new JavaScriptSerializer {MaxJsonLength=180000,RecursionLimit=15};
 readonly WebView2 web=new WebView2();
 readonly Timer heartbeat=new Timer { Interval=850 }, fast=new Timer {Interval=125};
 readonly RawDiagnostics diag=new RawDiagnostics();
 readonly PulseInput pulse=new PulseInput();
 readonly Timer pulseClock=new Timer{Interval=120};
 void PulseUpdate(){
    var info=pulse.Snapshot();
    if(!pulse.Active)pulseClock.Stop();
    Send("pulse",info);
 }
 void PulseStop(){
    pulse.Stop();PulseUpdate();
 }
 readonly ForegroundRules rules=new ForegroundRules();
 Companion companion;
 Preferences prefs=new Preferences();
 bool ready,busy,quitting,testing,nativeBusy,driver,starting=true,noClose,editing,editingLight;
 Map dev=new Map();
 DateTime refreshAt=DateTime.MinValue;
 bool Connected=>Bool("connected") && Int("profile")>=1 && Int("profile")<=3;
 int Int(string k){object v;return dev.TryGetValue(k,out v)&&v!=null?Convert.ToInt32(v):0;}
 bool Bool(string k){object v;return dev.TryGetValue(k,out v)&&v is bool&&(bool)v;}
 object Value(string k){object v;return dev.TryGetValue(k,out v)?v:null;}
 object Dpi(){
   try{var a=(object[])Value("dpi");int st=Int("stage");return a!=null&&st>0&&st<=a.Length?a[st-1]:null;}catch{return null;}
 }
 [STAThread] public static void Main(){
   try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }catch{SetProcessDPIAware();}
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
#if SMOKE
   dir=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TestData");
#endif
#if SMOKE
   const string instance="Local\\R5UltraPro.Smoke";
#else
   const string instance="Local\\R5UltraPro.Instance.V1";
#endif
   // Keep the cross-version guard. Distinguish an old app with unsaved edits from an active 5.7.3 window.
   while(true){
     using(var guard=new System.Threading.Mutex(false,instance,out bool first)){
       if(first){
         using(var version=new System.Threading.Mutex(false,instance+".5.7.3")){
           try {Directory.CreateDirectory(dir); Application.Run(new MainWindow());}
           catch(Exception e){MessageBox.Show(e.Message,product,MessageBoxButtons.OK,MessageBoxIcon.Error);}
         }
         return;
       }
       PostMessage(new IntPtr(0xffff),(int)reopen,IntPtr.Zero,IntPtr.Zero);
       if(System.Threading.Mutex.TryOpenExisting(instance+".5.7.3",out var running)){running.Dispose();return;}
     }
     if(MessageBox.Show("Уже открыта другая версия R5 Ultra Pro. Проверьте несохранённые правки и закройте её через «Параметры» → «Выход». Затем нажмите «Повторить», чтобы открыть 5.7.3.",
        product,MessageBoxButtons.RetryCancel,MessageBoxIcon.Information)!=DialogResult.Retry)return;
   }
 }
 MainWindow(){
   Text=product;FormBorderStyle=FormBorderStyle.None;AutoScaleMode=AutoScaleMode.None;
   BackColor=Color.FromArgb(13,15,17);StartPosition=FormStartPosition.CenterScreen;
   Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
   using(Graphics g=CreateGraphics()){
      double f=g.DpiX/96.0; Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;
      MinimumSize=new Size(Math.Min((int)(960*f),area.Width),Math.Min((int)(640*f),area.Height));
      Size=new Size(Math.Min((int)(1250*f),area.Width),Math.Min((int)(810*f),area.Height));
      MaximizedBounds=new Rectangle(Point.Empty,area.Size);
   }
   if(File.Exists(prefsPath))try{
       string savedSettings=File.ReadAllText(prefsPath);
       var p=json.Deserialize<Preferences>(savedSettings);
       if(p!=null){
           if(p.chargePalette==null||!p.chargePalette.Valid())p.chargePalette=new ChargePalette{warm=true};
           if(!savedSettings.Contains("\"warm\""))p.chargePalette.warm=true;
           if(p.lowBlinkAt<1||p.lowBlinkAt>15)p.lowBlinkAt=5;
           if(p.Valid())prefs=p;
       }
   }catch{}
   web.Dock=DockStyle.Fill;web.DefaultBackgroundColor=BackColor;Controls.Add(web);
   pulseClock.Tick+=(s,e)=>PulseUpdate();
   heartbeat.Tick+=(s,e)=>Tick();
   fast.Tick+=(s,e)=>{if(ready&&testing)Send("diag",json.DeserializeObject(diag.Snapshot()));};
   Shown+=async (s,e)=>await Init();
   FormClosing+=ClosingApp;
   FormClosing+=ClosePreview;
   FormClosing+=StopLightOnExit;
   FormClosed+=(s,e)=>{ready=false;heartbeat.Stop();fast.Stop();diag.Dispose();pulseClock.Stop();pulseClock.Dispose();pulse.Dispose();companion?.Dispose();};
   Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)StopTest();};
 }
 protected override void WndProc(ref Message m){
    if(reopen!=0&&m.Msg==reopen){Reveal();return;}
    if(m.Msg==0x219 && !starting) refreshAt=DateTime.UtcNow.AddSeconds(1);
    base.WndProc(ref m);
 }
 void Reveal(){
   if(IsDisposed||quitting)return;
   Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
   Activate();BringToFront();
   if(ready){Send("shown",true);refreshAt=DateTime.MinValue;}
 }
 void ClosingApp(object s, FormClosingEventArgs e){
   if(e.CloseReason!=CloseReason.UserClosing)return;
   if(noClose){e.Cancel=true;Alert("Дождитесь окончания записи настроек.");return;}
   if(!quitting&&prefs.closeTray&&ready){e.Cancel=true;StopTest();Hide();return;}
   if((editing||editingLight)&&ready){
     nativeBusy=true;
     try{
       if(MessageBox.Show(this,"Несохранённые правки будут потеряны. Выйти из приложения?",product,
          MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
          e.Cancel=true;quitting=false;Reveal();
       }
     }finally{nativeBusy=false;}
   }
 }
 void Quit(){if(noClose){Alert("Идёт запись. Дождитесь окончания.");return;}quitting=true;Close();}
 async Task Init(){
  try{
   int round=2;try{DwmSetWindowAttribute(Handle,33,ref round,4);}catch{}
   companion=new Companion(this,dir,Reveal,Quit,()=>{prefs.overlay=!prefs.overlay;Save();PublishPrefs();});
   var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(dir,"WebView"),new CoreWebView2EnvironmentOptions(""));
   await web.EnsureCoreWebView2Async(env);
   var core=web.CoreWebView2;var cfg=core.Settings;
   cfg.AreDefaultContextMenusEnabled=false;cfg.AreDevToolsEnabled=false;cfg.AreHostObjectsAllowed=false;
   cfg.IsStatusBarEnabled=false;cfg.IsZoomControlEnabled=false;cfg.AreBrowserAcceleratorKeysEnabled=false;
   cfg.IsSwipeNavigationEnabled=false;cfg.IsPinchZoomEnabled=false;
   core.NewWindowRequested+=(s,e)=>e.Handled=true;
   core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
   core.NavigationStarting+=(s,e)=>{
#if SMOKE
     Log("Start "+e.Uri.Substring(0,Math.Min(40,e.Uri.Length)));
#endif
     if(!starting || !(e.Uri=="about:blank"||e.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))e.Cancel=true;
   };
#if SMOKE
   core.NavigationCompleted+=async(s,e)=>{ Log("Completed "+e.IsSuccess+" "+e.WebErrorStatus); Log(await core.ExecuteScriptAsync("JSON.stringify([typeof native,typeof window.chrome?.webview,typeof render,document.body?.innerText?.slice(0,60)])"));};
#endif
   core.WebMessageReceived+=(s,e)=>{
    if(quitting||IsDisposed||!IsHandleCreated)return;
    string msg=e.WebMessageAsJson;
    BeginInvoke(new Action(()=>{
     if(quitting||IsDisposed)return;
     try{Receive(msg);}catch(Exception ex){
#if SMOKE
      Log(ex.ToString());
#endif
      Alert("Ошибка команды. "+ex.Message);}
    }));
   };
   using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("r5.html"),Encoding.UTF8))
      web.NavigateToString(r.ReadToEnd());
#if SMOKE
   await Task.Delay(32000);if(!IsDisposed&&!quitting){Log("Smoke timeout");Quit();}
#endif
  }catch(Exception e){MessageBox.Show("Не удалось открыть интерфейс. Проверьте Microsoft Edge WebView2 Runtime и комплект файлов приложения.\n\n"+e.Message,product);Quit();}
 }
 void Send(string op,object data){
   if(ready&&!IsDisposed&&!quitting)web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new {op,data}));
 }
 void Alert(string msg){Send("error",msg);}
 bool Save(){
   try{
    string tmp=prefsPath+".new";File.WriteAllText(tmp,json.Serialize(prefs),new UTF8Encoding(false));
    if(File.Exists(prefsPath))File.Replace(tmp,prefsPath,null);else File.Move(tmp,prefsPath);
     return true;
   }catch{Alert("Не удалось сохранить параметры в AppData.");return false;}
 }
 void PublishPrefs(){Send("prefs",prefs);PublishTray();}
 void PublishTray(){
   if(companion==null)return;
   try{companion.Update(json.Serialize(new{connected=Connected,wired=Bool("wired"),profile=Value("profile"),battery=Value("battery"),charging=Value("charging"),hz=Value("hz"),dpi=Dpi(),prefs.overlay,prefs.corner,prefs.alerts,prefs.chargePalette,prefs.lowBlink,prefs.lowBlinkAt,prefs.motion,prefs.blueLamp,prefs.fadeHs,ledColor=confirmedLed57}));}
   catch{Alert("Не удалось обновить состояние в трее.");}
 }
 void History(){Send("history",json.DeserializeObject(companion.History()));}
 bool CheckDriver(){
    bool found=false;
    try{var processes=Process.GetProcessesByName("DriverCore");found=processes.Length!=0;foreach(var p in processes)p.Dispose();}catch{found=true;}
    if(driver!=found){driver=found;Send("driver",driver);rules.Reset();}
    return driver;
 }
 void Tick(){
   if(hsStop!=null||lampStop!=null||busy||testing||pulse.Active||nativeBusy||quitting||recordingMacro)return;
   if(pendingPlan!=null){if(DateTime.UtcNow<expires)return;ClearPlan();}
   if(DateTime.UtcNow>=refreshAt){CheckDriver();Hardware(null,false);return;}
   if(!File.Exists(lampFile)&&prefs.auto&&Connected&&!driver&&!editing&&!editingLight){
      int target=rules.Tick(prefs.apps,prefs.fallback,Int("profile"),Handle);
      if(target>0&&target!=Int("profile")&&!CheckDriver())Hardware(new Map{{"profile",target},{"guard",Int("profile")}},true);
   }
 }
 async void Hardware(Map patch,bool automatic){
   if(busy||testing){if(patch!=null)Alert("Сначала завершите текущую операцию.");return;}
   bool write=patch!=null;
   if(write&&(!Connected||CheckDriver())){Alert(driver?"Перед записью закройте DriverCore через трей.":"Сначала проверьте подключение мыши.");Send("busy",false);return;}
   if(write && (!patch.ContainsKey("guard") || Convert.ToInt32(patch["guard"])!=Int("profile"))){Alert("Сменился профиль. Считайте настройки ещё раз.");return;}
   string request=write?json.Serialize(patch):null;
   busy=true; noClose=write;Send("busy",write?"write":"read");
   bool before=Connected;
   try{
#if SMOKE
     if(write)throw new InvalidOperationException("Сборка проверки не записывает данные.");
#endif
     string response=await Task.Run(()=>write?MouseHardware.Apply(request):MouseHardware.Read());
     if(IsDisposed||quitting)return;
     var info=(Map)json.DeserializeObject(response);
     dev=info;
     bool ok=Bool("ok");
     if(!ok&&write&&automatic){prefs.auto=false;prefs.eco=false;Save();PublishPrefs();}
     if(before!=Connected||write&&!automatic)rules.Reset();
     Send("device",new {state=dev,write,automatic});
     PublishTray();History();
     if(!ok&&write&&!Visible)Reveal();
   }catch(Exception e){
     if(quitting||IsDisposed)return;
     dev=new Map{{"connected",false},{"ok",false},{"error","Ошибка обмена с мышью. "+e.Message}};
     Send("device",new {state=dev,write,automatic});PublishTray();
     if(automatic){prefs.auto=false;prefs.eco=false;Save();PublishPrefs();}
   }finally{
     busy=false;noClose=false;refreshAt=DateTime.UtcNow.AddSeconds(Connected?20:7);
     // Publish LED ownership before the browser schedules secondary reads.
     if(!quitting && !IsDisposed && !write && Connected && Bool("ok"))TryResumeLamp();
     Send("busy",false);
   }
 }
 void StopTest(){
   if(!testing)return;
   testing=false;fast.Stop();diag.Stop();Send("diag",json.DeserializeObject(diag.Snapshot()));rules.Reset();
 }
 // TrackingMode has its own profile-scoped HID transaction. It is not part
 // of a sensor preset, a legacy archive, or the firmware update session.
 async void TrackingMode(bool write, Map data){
   int id=0;
   bool acquired=false;
   try{
     if(data==null||!data.TryGetValue("id",out var token)||!(token is int)|| (id=(int)token)<1||
        !data.TryGetValue("profile",out var p)||!(p is int)||!data.TryGetValue("wired",out var w)||!(w is bool))
       throw new InvalidOperationException("Проверьте параметры запроса.");
     int profile=(int)p;bool wired=(bool)w;
     if(!ready||busy||testing||pulse.Active||nativeBusy||quitting||recordingMacro||hsStop!=null||
         lampStop!=null||File.Exists(lampFile)||pendingPlan!=null)
       throw new InvalidOperationException("Завершите текущую операцию с мышью.");
     if(!Connected||!Bool("ok")||Int("profile")!=profile||Bool("wired")!=wired)
       throw new InvalidOperationException("Профиль или подключение изменились. Обновите данные.");
     if(CheckDriver())throw new InvalidOperationException("Закройте DriverCore через трей.");
     bool from=false,to=false;
     if(write){
       if(editing||editingLight)throw new InvalidOperationException("Сначала сохраните или отмените правки.");
       if(!data.TryGetValue("previous",out var old)||!(old is bool)||
          !data.TryGetValue("enabled",out var value)||!(value is bool)||(bool)old==(bool)value)
         throw new InvalidOperationException("Проверьте состояние режима.");
       from=(bool)old;to=(bool)value;
     }
#if SMOKE
     throw new InvalidOperationException("Тестовая сборка не управляет сенсором.");
#else
     acquired=true;busy=true;noClose=write;
     Send("busy",write?"trackWrite":"trackRead");
     var result=await Task.Run(()=>write?MouseHardware.SetTrackMode(profile,wired,from,to):
                                       MouseHardware.ReadTrackMode(profile,wired));
     if(!quitting&&!IsDisposed)Send("trackResult",new {id,result});
#endif
   }catch(Exception e){
     if(!quitting&&!IsDisposed)Send("trackResult",new {id,result=new{ok=false,error=e.Message}});
   }finally{
     if(acquired){busy=false;noClose=false;rules.Reset();Send("busy",false);}
   }
 }
 void Receive(string msg){
    if(msg.Length>120000)return;
    Map m=(Map)json.DeserializeObject(msg);string op=m["op"] as string;object data=m.ContainsKey("data")?m["data"]:null;
    if(op=="init"&&!ready){
       ready=true;starting=false;PublishPrefs();CheckDriver();History();PublishLamp();heartbeat.Start();Tick();
      if(Environment.GetCommandLineArgs().Skip(1).Contains("--battery"))Send("showBattery",true);
      if(Environment.GetCommandLineArgs().Skip(1).Contains("--buttons"))Send("showButtons",true);
      if(Environment.GetCommandLineArgs().Skip(1).Contains("--receiver"))Send("showReceiver",true);
      if(Environment.GetCommandLineArgs().Skip(1).Contains("--lab"))Send("showLab",true);
#if SMOKE
       Smoke();
#endif
       return;
    }
   if(ready && (op=="trackRead"||op=="trackSet")){TrackingMode(op=="trackSet",data as Map);return;}
   if(ready && op=="hsPreviewStop"){hsStop?.Set();return;}
   if(ready && op=="hsPreview"){StartPreview(data as Map);return;}
   if(hsStop!=null){
      if(op=="quit"||op=="close"){hsStop.Set();SendPreview("restore",-1,-1,"Сначала завершу проверку цвета. После возврата DPI окно можно закрыть.");return;}
      if(!new[]{"drag","min","max","resize","history","editing","editingLight"}.Contains(op))return;
   }
   if(!ready||nativeBusy&&op!="editing"&&op!="editingLight")return;
   if(op=="lampStop"){ForgetLamp();lampStop?.Set();return;}
   if(op=="lampOn"||op=="lampTest"||op=="lampGreen"||op=="lampRestore"){StartLamp(op);return;}
   // The LED session keeps exclusive access to device commands. Local file
   // dialogs, editor events and Windows input counters do not open a HID link.
   if(lampStop!=null && !new[]{"min","max","drag","resize","close","quit","history","prefs","editing","editingLight","uiMotion","paletteExport","storeCancel",
     "start","stop","reset","pulseStart","pulseStop","recording","select","macroImport","macroExport"}.Contains(op)){
     Alert("Сначала выключите светодиод в разделе «Аккумулятор».");return;
   }
   if(File.Exists(lampFile) && new[]{"apply","storeCreate","storeSync","storeLights","storeLatch","storeApply","storeKey","sideSave","macroPut","macroDelete","backup","restore"}.Contains(op)){
     Alert("Сначала верните исходные цвета DPI в разделе «Аккумулятор».");Send("busy",false);return;
   }
   if(op=="pulseStop"){PulseStop();return;}
   if(pulse.Active)return;
   if(op=="pulseStart"){
      if(busy||testing||recordingMacro){
         Send("pulse",new {active=false,error="Дождитесь окончания другой операции."});return;
      }
      pulse.Start(Handle);
      pulseClock.Start();PulseUpdate();return;
   }
    switch(op){
      case "close":Close();break;
      case "quit":Quit();break;
      case "min":WindowState=FormWindowState.Minimized;break;
      case "max":Maximize();break;
      case "drag":if(WindowState!=FormWindowState.Maximized){ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}break;
      case "resize":if(WindowState==FormWindowState.Normal){ReleaseCapture();SendMessage(Handle,0x112,new IntPtr(0xf008),IntPtr.Zero);}break;
      case "refresh":CheckDriver();Hardware(null,false);break;
      case "apply":if(data is Map)Hardware((Map)data,false);break;
      case "storeCreate":case "storeOpen":case "storeApply":case "storeList":Archive(op,data as string);break;
      case "storeSync":case "storeLatch":case "storeLights":case "storeKey":Archive(op,null,data as Map);break;
      case "labMark":case "labCompare":case "labClear":Archive(op,null);break;
      case "storeCancel":ClearPlan();break;
      case "sideRead":case "sideSave":case "macroList":case "macroOpen":case "macroPut":case "macroDelete":Memory(op,data as Map);break;
      case "macroExport":if(data is Map)Export(data,true);break;
      case "macroImport":Import(true);break;
      case "recording":recordingMacro=true.Equals(data);rules.Reset();break;
      case "editingLight":editingLight=true.Equals(data);rules.Reset();break;
      case "editing":editing=true.Equals(data);rules.Reset();break;
      case "receiverCatalog":CheckCatalog();break;
      case "receiverRead":ReadReceiver();break;
      case "checkFirmwareFiles":CheckFirmwareFiles();break;
      case "receiverReport":ExportReceiverReport();break;
      case "uiMotion":
        if(data is Map option && option.ContainsKey("mode") && option["mode"] is string level && new[]{"full","light","off"}.Contains(level)){
           prefs.motion=level;Save();PublishPrefs();
        }
        break;
      case "paletteExport":ExportPalette(data);break;
      case "prefs":
       if(data is Map fadeOptions && fadeOptions.TryGetValue("fadeHs",out var fade) && !(fade is bool)){
         Alert("Проверьте выбор палитры HS2.");PublishPrefs();break;
       }
       if(data is Map bp && (
           (bp.TryGetValue("blueLamp",out var blue) && !(blue is bool)) ||
           (bp.TryGetValue("rememberLamp",out var restart) && !(restart is bool)) ||
           (bp.TryGetValue("lowBlink",out var blink) && !(blink is bool)) ||
           (bp.TryGetValue("lowBlinkAt",out var threshold) && (!(threshold is int v)||v<1||v>15)))){
         Alert("Укажите целый порог предупреждения от 1 до 15%.");PublishPrefs();break;
       }
       if(data is Map proposed && proposed.ContainsKey("chargePalette")){
         try{ChargePalette.Parse(proposed["chargePalette"]);}catch{Alert("Проверьте этапы и проценты палитры.");PublishPrefs();break;}
       }
       var p=json.Deserialize<Preferences>(json.Serialize(data));
       if(!p.Valid()){Alert("Проверьте имена профилей и приложений. Имена EXE не должны повторяться.");PublishPrefs();break;}
       if(lampStop!=null && (p.blueLamp!=prefs.blueLamp || p.fadeHs!=prefs.fadeHs || p.rememberLamp!=prefs.rememberLamp)){
         Alert("Сначала выключите режим светодиода.");PublishPrefs();break;
       }
       var priorPrefs=prefs;
       prefs=p;
       if(!Save())prefs=priorPrefs;
       else if(lampStop!=null && !prefs.blueLamp && json.Serialize(priorPrefs.chargePalette)!=json.Serialize(prefs.chargePalette))
          Send("notice","Палитра сохранена. Светодиод обновится при следующей проверке заряда.");
       else if(priorPrefs.lowBlink!=prefs.lowBlink || priorPrefs.lowBlinkAt!=prefs.lowBlinkAt)
          Send("notice","Настройки индикации сохранены на этом ПК. Мышь не изменена.");
       else if(json.Serialize(priorPrefs.chargePalette)!=json.Serialize(prefs.chargePalette))
          Send("notice","Палитра сохранена на этом ПК. Настройки мыши не менялись.");
       if(!prefs.rememberLamp || prefs.blueLamp!=priorPrefs.blueLamp || prefs.fadeHs!=priorPrefs.fadeHs)ForgetLamp();
       lampPalette=prefs.chargePalette;rules.Reset();PublishPrefs();break;
      case "history":History();break;
      case "start":
       if(busy){Alert("Дождитесь чтения настроек.");break;}
       diag.Start(Handle);var first=(Map)json.DeserializeObject(diag.Snapshot());testing=true.Equals(first["active"]);
       if(testing)fast.Start();Send("diag",first);break;
      case "stop":StopTest();break;
      case "reset":diag.Reset();Send("diag",json.DeserializeObject(diag.Snapshot()));break;
      case "select":Pick();break;
      case "backup":Export(data);break;
      case "restore":Import();break;
    }
 }
 void Maximize(){
   if(WindowState==FormWindowState.Maximized){WindowState=FormWindowState.Normal;return;}
   var a=Screen.FromControl(this).WorkingArea;
   MaximizedBounds=new Rectangle(Point.Empty,a.Size);
   WindowState=FormWindowState.Maximized;
 }
 void Pick(){
   nativeBusy=true;
   try{using(var box=new OpenFileDialog{Title="Приложение для профиля",Filter="Приложение Windows|*.exe",CheckFileExists=true}){
     if(box.ShowDialog(this)==DialogResult.OK)Send("picked",Path.GetFileName(box.FileName));
   }}finally{nativeBusy=false;}
 }
 void ExportPalette(object obj){
   if(nativeBusy)return;
   nativeBusy=true;
   try{
     var value=ChargePalette.Parse(obj);
     using(var dialog=new SaveFileDialog { Title="Модель палитры заряда для эмулятора",DefaultExt="json",
              Filter="Модель RGB (*.json)|*.json",OverwritePrompt=true,AddExtension=true,
              FileName="R5-RGB-"+DateTime.Now.ToString("yyyy-MM-dd_HHmmss")+".json"}){
       if(dialog.ShowDialog(this)!=DialogResult.OK)return;
       var file=dialog.FileName;
       if(!file.EndsWith(".json",StringComparison.OrdinalIgnoreCase)||string.Equals(Path.GetFullPath(file),Path.GetFullPath(prefsPath),StringComparison.OrdinalIgnoreCase))
          throw new InvalidOperationException("Выберите отдельный файл модели .json.");
       string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
       try{
         File.WriteAllText(tmp,value.ToJson(),new UTF8Encoding(false));
         if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
       }finally{if(File.Exists(tmp))File.Delete(tmp);}
       Send("notice","Модель сохранена на ПК. В мышь ничего не записано.");
     }
   }catch(Exception e){Alert("Экспорт палитры не выполнен. "+e.Message);}
   finally{nativeBusy=false;}
 }
 void Export(object obj,bool macro=false){
   nativeBusy=true;
   try{using(var d=new SaveFileDialog{Title=macro?"Экспорт макроса":"Сохранить профиль R5 Ultra",Filter=macro?"Макрос R5 Ultra|*.json":"Профиль R5 Ultra|*.json",DefaultExt="json",AddExtension=true,FileName=(macro?"R5-Macro-":"R5-Ultra-")+DateTime.Now.ToString("yyyy-MM-dd_HHmm")+".json"}){
    if(d.ShowDialog(this)==DialogResult.OK){
      if(!d.FileName.EndsWith(".json",StringComparison.OrdinalIgnoreCase))throw new Exception("Выберите формат JSON.");
      string data=macro?json.Serialize(new {format="r5-ultra-macro/1",steps=((Map)obj)["steps"]}):json.Serialize(new {format="r5-ultra-pro/1",profile=obj});
      File.WriteAllText(d.FileName,data,new UTF8Encoding(false));
      Send("notice","Копия сохранена.");
    }
   }}finally{nativeBusy=false;}
 }
 void Import(bool macro=false){
   nativeBusy=true;
   try{using(var box=new OpenFileDialog{Title=macro?"Открыть файл макроса":"Загрузить настройки профиля",Filter=macro?"Макрос R5 Ultra|*.json":"Профиль R5 Ultra|*.json",CheckFileExists=true}){
      if(box.ShowDialog(this)!=DialogResult.OK)return;
      if(new FileInfo(box.FileName).Length>60000)throw new Exception("Слишком большой файл.");
      var d=(Map)json.DeserializeObject(File.ReadAllText(box.FileName));
      if((string)d["format"]!=(macro?"r5-ultra-macro/1":"r5-ultra-pro/1"))throw new Exception("Неизвестный формат.");
      if(macro){MacroCodec.Encode(d["steps"]);Send("macroFile",d["steps"]);}
      else Send("import",d["profile"]);
   }}catch{Alert(macro?"Неверный формат или недопустимые шаги макроса.":"Не удалось прочитать файл профиля R5 Ultra Pro.");}finally{nativeBusy=false;}
 }
#if SMOKE
 static void Log(string message){File.AppendAllText(Path.Combine(dir,"debug.txt"),message+Environment.NewLine);}
 async void Smoke(){
    try{
     for(int i=0;i<120&&busy;i++)await Task.Delay(150);
     await Task.Delay(1000);
     File.WriteAllText(Path.Combine(dir,"device.json"),json.Serialize(dev));
     foreach(var page in new[]{"home","sensor","buttons","macros","profiles","storage","lab","calibrate","receiver","pulse","battery","diag","settings"}){
       await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-page="+page+"]').click()");
       await Task.Delay(490);
       if(page=="storage"||page=="buttons"){
         for(int i=0;i<100&&busy;i++)await Task.Delay(100);
         await Task.Delay(200);
       }
       if(page=="macros"){
         for(int i=0;i<100&&busy;i++)await Task.Delay(100);
         await Task.Delay(350);
         Log("Macro status "+await web.CoreWebView2.ExecuteScriptAsync("JSON.stringify([bank?.items?.length,bank?.free?.length,bank?.unknown?.length])"));
#if VERIFY_READ
         // Optional development check. Inspect only metadata, never save a sequence.
         await web.CoreWebView2.ExecuteScriptAsync("if(bank?.items.some(i=>i.id===1))macroAction('mc-open:1')");
         await Task.Delay(320);
         for(int i=0;i<100&&busy;i++)await Task.Delay(100);
         await Task.Delay(300);
         Log("Read check "+await web.CoreWebView2.ExecuteScriptAsync("JSON.stringify([mcRead?.editable,mcSteps.length,mcStats().bytes,mcRead?.links?.length,macroDirty()])"));
         await web.CoreWebView2.ExecuteScriptAsync("resetEditor();render()");
#endif
       }
       using(var f=File.Create(Path.Combine(dir,page+".png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,f);
       if(page=="diag"){
         await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-a=start]').click()");
         await Task.Delay(950);File.WriteAllText(Path.Combine(dir,"raw.json"),diag.Snapshot());StopTest();
       }
     }
     await web.CoreWebView2.ExecuteScriptAsync("command('pref:alerts')");
     await Task.Delay(320);
     if(prefs.alerts||!File.Exists(prefsPath))throw new Exception("Test preference was not saved");
     await web.CoreWebView2.ExecuteScriptAsync("command('pref:alerts')");
     await Task.Delay(320);
     if(!json.Deserialize<Preferences>(File.ReadAllText(prefsPath)).alerts)throw new Exception("Test preference was not restored");
     if(Connected&&Int("stage")>0){
       await web.CoreWebView2.ExecuteScriptAsync("navigate('sensor');command('field:hz:'+(dev.hz===1000?500:1000))");
       await Task.Delay(200);
       bool paused=editing;
       await web.CoreWebView2.ExecuteScriptAsync("command('discard')");
       await Task.Delay(200);
       if(!paused||editing)throw new Exception("Draft state");
     }
     Log("UI completed; preferences and draft state OK");
    }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"smoke-error.txt"),ex.ToString());}
    finally{editing=false;Quit();}
 }
#endif
}


