using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Collections.Generic;
using Map=System.Collections.Generic.Dictionary<string,object>;
internal partial class MainWindow
{
 FullArchive.Plan pendingPlan;
 FullArchive.Document labBaseline;
 bool isSync,isLights,isLatch;
 string pendingId;
 DateTime expires;
 void ClearPlan(){pendingPlan=null;pendingId=null;}
 void Progress(string s){
    if(IsDisposed||quitting)return;
    try{BeginInvoke(new Action(()=>Send("storeProgress",s)));}catch(InvalidOperationException){}
 }
 object MemorySummary(){
    lock(MouseHardware.Gate){
       using(var h=MouseHardware.Open()){
          var session=new MouseHardware.Session(h);
          int active=session.Profile();
          var rows=new List<Map>();
          for(byte i=1;i<=3;i++){
             Progress("Профиль "+i+" из 3");
             rows.Add(session.Snapshot(i));
          }
          if(session.Profile()!=active)throw new IOException("Во время чтения сменился профиль.");
          return new {active,rows};
       }
    }
 }
 async void Archive(string op,string ticket,Map selection=null){
   if(op=="labClear"){labBaseline=null;Send("storeResult",new{kind="labClear"});return;}
   if(busy||testing||recordingMacro||!Connected||editing&&op!="storeList"){Alert("Проверьте подключение и завершите редактирование.");return;}
   bool write=op=="storeApply";
   if((write||op=="storeLights"||op=="storeLatch")&&CheckDriver()){ClearPlan();Alert("Закройте DriverCore и откройте копию повторно.");return;}
   if(!write){ClearPlan();isSync=false;isLights=op=="storeLights";isLatch=op=="storeLatch";}
   string path=null;
   const string filter="Полная копия R5 Ultra|*.r5backup";
   if(op=="storeCreate"||op=="storeOpen"||op=="storeKey"){
     nativeBusy=true;
     try{
       using(FileDialog f=op=="storeCreate"?(FileDialog)new SaveFileDialog{Title="Сохранить оба слоя, профили и макросы",DefaultExt="r5backup",FileName="R5-Ultra-5.7.3-"+DateTime.Now.ToString("yyyy-MM-dd_HHmmss")+".r5backup"}:new OpenFileDialog{Title=op=="storeKey"?"Выберите копию с нужной кнопкой":"Сравнить копию с мышью",CheckFileExists=true}){
         f.Filter=filter;
         if(f.ShowDialog(this)!=DialogResult.OK)return;
         path=f.FileName;
         if(!path.EndsWith(".r5backup",StringComparison.OrdinalIgnoreCase)){Alert("Выберите файл .r5backup.");return;}
       }
     }finally{nativeBusy=false;}
   }
   object outcome=null;
   busy=true; noClose=write;Send("busy",write?"write":"read");
   Send("storeProgress",write?"Проверка перед записью":"Чтение памяти");
   try{
      if(op=="labMark"||op=="labCompare"){
         var doc=await Task.Run(()=>FullArchive.Capture(MouseHardware.Open,Progress));
         if(op=="labMark"){
           labBaseline=doc;
           outcome=new {kind="labMark",count=doc.macros.Length,active=doc.active,wired=doc.wired};
         }else{
           if(labBaseline==null)throw new InvalidOperationException("Сначала считайте исходное состояние.");
           outcome=new {kind="labCompare",info=FullArchive.CompareHardware(labBaseline,doc)};
         }
      }else if(op=="storeList"){
         var info=await Task.Run(()=>MemorySummary());
         outcome=new {kind="list",info};
      }else if(op=="storeCreate"){
         var doc=await Task.Run(()=>{
           var capture=FullArchive.Capture(MouseHardware.Open,Progress);
           FullArchive.Save(path,capture);
           return capture;
         });
         outcome=new {kind="saved",layers=2,count=doc.macros.Length,links=FullArchive.Links(doc),name=Path.GetFileName(path)};
      }else if(op=="storeOpen"||op=="storeSync"||op=="storeKey"||op=="storeLights"||op=="storeLatch"){
         isSync=op=="storeSync";
         var plan=await Task.Run(()=>{
           if(isLatch)return FullArchive.FnLatch(FullArchive.Capture(MouseHardware.Open,Progress),selection);
           if(isLights)return FullArchive.ReceiverLights(FullArchive.Capture(MouseHardware.Open,Progress),selection);
           if(isSync)return FullArchive.Sync(FullArchive.Capture(MouseHardware.Open,Progress),selection);
           var target=FullArchive.Load(path);
           var actual=FullArchive.Capture(MouseHardware.Open,Progress);
           if(op=="storeKey")return FullArchive.SingleKey(actual,target,selection);
           var restore=FullArchive.Prepare(actual,target);
           FullArchive.CheckRestoreSlots(restore);
           return restore;
         });
         if(!plan.HasChanges)outcome=new {kind="equal",latch=isLatch,lights=isLights,single=plan.single,sync=isSync,legacy=plan.legacy,count=plan.desired.macros.Length};
         else{
           pendingPlan=plan;pendingId=Guid.NewGuid().ToString("N");expires=DateTime.UtcNow.AddMinutes(3);
           outcome=new {kind="preview",latch=isLatch,lights=isLights,single=plan.single,previous=plan.before.profiles,sync=isSync,legacy=plan.legacy,id=pendingId,active=plan.desired.active,changes=plan.changes,rows=plan.desired.profiles,added=plan.add.Keys.ToArray(),relocated=0};
         }
      }else if(write){
#if SMOKE
          throw new InvalidOperationException("В тестовой сборке запись отключена.");
#else
          var plan=pendingPlan;
          if(plan==null||pendingId!=ticket||DateTime.UtcNow>expires||plan.before.active!=Int("profile"))throw new InvalidOperationException("Повторите просмотр изменений перед записью.");
          ClearPlan();
          string rollback=Path.Combine(dir,"Backups","Before-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".r5backup");
          await Task.Run(()=>{
             Directory.CreateDirectory(Path.GetDirectoryName(rollback));
             FullArchive.Save(rollback,plan.before);
             FullArchive.Restore(plan,MouseHardware.Open,Progress);
          });
          outcome=new {kind="restored",latch=isLatch,lights=isLights,single=plan.single,sync=isSync,legacy=plan.legacy,active=plan.desired.active};
#endif
      }
   }catch(Exception e){
      ClearPlan();
      outcome=new {kind="error",latch=isLatch,error=e.Message+(write?" Изменения могли сохраниться частично. Проверьте все три профиля перед продолжением.":"")};
   }finally{
      if(write){
         try{
            dev=(Map)json.DeserializeObject(await Task.Run(()=>MouseHardware.Read()));
            Send("device",new {state=dev,write=false,automatic=false});PublishTray();
         }catch{dev=new Map();Send("device",new{state=dev,write=false,automatic=false});}
      }
      busy=false;noClose=false;rules.Reset();refreshAt=DateTime.UtcNow.AddSeconds(Connected?20:7);
      Send("busy",false);Send("storeResult",outcome);
   }
 }
}
