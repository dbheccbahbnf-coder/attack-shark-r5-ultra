using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal partial class MainWindow
{
 bool recordingMacro;

 async void Memory(string op, Map m)
 {
    bool speeds=op=="sideRead"||op=="sideSave";
    string channel=speeds?"sideResult":"macroResult";
    bool write=op=="macroPut"||op=="macroDelete"||op=="sideSave";
    string reason=null;
    if(busy||testing||recordingMacro)reason="Завершите текущую операцию.";
    else if(!Connected)reason="Сначала подключите R5 Ultra и обновите данные.";
    else if(write&&CheckDriver())reason="Для записи закройте DriverCore через трей и обновите данные.";
    else if(write&&(m==null||!m.ContainsKey("guard")||!Int("profile").Equals(m["guard"])))reason="Активный профиль изменился. Считайте данные заново.";
    else if(write&&((op=="macroDelete")!=m.ContainsKey("delete")))reason="Некорректная команда памяти.";
    else if(write&&(m.ContainsKey("id")||m.ContainsKey("delete"))&&!m.ContainsKey("token"))reason="Перед изменением откройте макрос заново.";
    else if(write&&m.ContainsKey("button")&&!m.ContainsKey("previous"))reason="Проверьте назначение кнопки.";
    else if(op=="macroPut"&&m.ContainsKey("steps")&&
            !(m.ContainsKey("id")?m.ContainsKey("editToken"):m.ContainsKey("create")&&true.Equals(m["create"])))
        reason="Повторно откройте номер или выберите «Новый».";
    if(reason!=null){Send(channel,new {action=op,info=new {ok=false,error=reason}});return;}
    busy=true; noClose=write;
    Send("busy",write?"write":"read");
    try {
       int id=op=="macroOpen"?(int)m["id"]:0;
       int readLayer=0;
       if(op=="sideRead" && m!=null && m.ContainsKey("layer")){
          if(!(m["layer"] is int))throw new InvalidOperationException("Укажите слой кнопок.");
          readLayer=(int)m["layer"];
       }
       string request=write?json.Serialize(m):null;
#if SMOKE
       if(write)throw new InvalidOperationException("В тестовой сборке доступно только чтение.");
#endif
       string raw=await Task.Run(()=>speeds?MacroMemory.Speeds(request,MouseHardware.Open,readLayer):write?MacroMemory.Apply(request):op=="macroOpen"?MacroMemory.Read(id):MacroMemory.Read());
       if(IsDisposed||quitting)return;
       var info=(Map)json.DeserializeObject(raw);
       if(write&&!speeds) {
          // A separate fresh snapshot reports the actual mapping even on partial failures.
          string response=await Task.Run(()=>MouseHardware.Read());
          if(IsDisposed||quitting)return;
          dev=(Map)json.DeserializeObject(response);
          Send("device",new {state=dev,write=false,automatic=false});
          PublishTray();History();
       }
       Send(channel,new {action=op,info});
    }catch(Exception e){
       if(!IsDisposed&&!quitting)Send(channel,new{action=op,info=new{ok=false,error="Ошибка работы с памятью. "+e.Message}});
    }finally{
       noClose=false; busy=false;rules.Reset();Send("busy",false);
       if(write)refreshAt=DateTime.UtcNow.AddSeconds(Connected?20:7);
    }
 }
}
