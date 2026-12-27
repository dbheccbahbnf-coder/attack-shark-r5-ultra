using System;
using System.IO;
using System.Windows.Forms;
using System.Text;
using System.Threading.Tasks;
internal partial class MainWindow {
 object lastRx;
 string rxTime;
 bool catalogBusy;
 async void ReadReceiver(){
   if(busy||testing||recordingMacro||pendingPlan!=null||CheckDriver()){
      lastRx=null;rxTime=null;Send("receiver",new {error=driver?"Сначала закройте DriverCore.":"Завершите текущую операцию.",ok=false});return;
   }
   busy=true;Send("busy","read");lastRx=null;
   try{
      lastRx=await Task.Run(()=>ReceiverProbe.Read(MouseHardware.Open));
      rxTime=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
      Send("receiver",lastRx);
   }catch(Exception ex){Send("receiver",new{error=ex.Message,ok=false});}
   finally{busy=false;Send("busy",false);}
 }
 async void CheckCatalog(){
   if(catalogBusy)return;
   catalogBusy=true;
   try{Send("firmwareFiles",await FirmwareCatalog.Online());}
   catch(Exception){Send("firmwareFiles",new{kind="networkError",error="Нет подтверждённого ответа каталога R5 Ultra. Повторите проверку позже."});}
   finally{catalogBusy=false;}
 }
 void CheckFirmwareFiles(){
   if(busy||testing||recordingMacro||nativeBusy||catalogBusy)return;
   nativeBusy=true;
   try{
     using(var f=new OpenFileDialog{Title="Сверить файл с эталоном R5 Ultra",Filter="Intel HEX|*.hex",CheckFileExists=true,Multiselect=false}){
       if(f.ShowDialog(this)==DialogResult.OK)Send("firmwareFiles",FirmwareCatalog.Inspect(f.FileName));
     }
   }catch(Exception){Send("firmwareFiles",new{kind="error",error="Не удалось проверить файл. Выберите локальный файл HEX размером до 2 МБ."});}
   finally{nativeBusy=false;}
 }
 void ExportReceiverReport(){
   if(lastRx==null||busy||testing||recordingMacro||nativeBusy){Alert("Обновите данные приёмника.");return;}
   nativeBusy=true;
   try{
     using(var f=new SaveFileDialog{Title="Сохранить проверку приёмника",Filter="JSON|*.json",DefaultExt="json",FileName="R5-Receiver-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json"}){
       if(f.ShowDialog(this)!=DialogResult.OK)return;
       if(!String.Equals(Path.GetExtension(f.FileName),".json",StringComparison.OrdinalIgnoreCase))throw new IOException();
       var data=json.Serialize(new{schema="R5-Receiver/1",product,atLocal=rxTime,probe=lastRx});
       File.WriteAllText(f.FileName,data,new UTF8Encoding(false));
       Send("notice","Данные приёмника сохранены.");
     }
   }catch(Exception){Alert("Ошибка сохранения отчёта. Выберите доступную папку и расширение .json.");}
   finally{nativeBusy=false;}
 }
}