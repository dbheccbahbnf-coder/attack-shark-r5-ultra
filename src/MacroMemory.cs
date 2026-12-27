using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

// DriverCore 2.0.7.9 scans global macro IDs 1..29. The OEM capacity getter is empty.
// The device accepts a 16-bit slot, a 32-bit byte count/offset (big-endian)
// and up to 51 data bytes after the seven-byte payload header.
public static partial class MacroMemory
{
    const int LastId=29, Chunk=51, MaxRead=65536;
    static readonly byte[] SessionKey=CreateKey();
    static byte[] CreateKey() { using(var h=new HMACSHA256()) return h.Key; }
    static string Tag(int id, int profile, byte[] raw)
    {
        // Opaque revision for explicit actions in this process only. No raw macro in the tag.
        using (var h=new HMACSHA256(SessionKey))
            return Convert.ToBase64String(h.ComputeHash(new byte[]{(byte)id,(byte)profile}.Concat(raw).ToArray()));
    }

    public static string Read() { return Run(null,null,MouseHardware.Open); }
    public static string Read(int id) { return Run(id,null,MouseHardware.Open); }
    public static string Apply(string json) { return Run(null,json ?? "",MouseHardware.Open); }
    static JavaScriptSerializer Json() { return new JavaScriptSerializer {MaxJsonLength=131072,RecursionLimit=10}; }
    static void Check(bool ok,string text) { if (!ok) throw new InvalidOperationException(text); }
    static int Number(object value, int lo, int hi, string key)
    {
        Check(value is int && (int)value>=lo && (int)value<=hi,"Неверное значение «"+key+"».");
        return (int)value;
    }

    sealed class Request
    {
        internal int Profile,Id,Mode=1,Repeat=1,SharedCount;
        internal string Button,Previous,Token,EditToken;
        internal byte[] Data;
        internal bool Remove;
        internal Request(string text)
        {
            Map m;
            try { m=Json().DeserializeObject(text) as Map; }
            catch { throw new InvalidOperationException("Неверный формат записи макроса."); }
            Check(m!=null && m.ContainsKey("guard"),"Нужен номер активного профиля.");
            Profile=Number(m["guard"],1,3,"профиль");
            if (m.ContainsKey("token"))
            {
                Token=m["token"] as string;
                Check(Token!=null && Token.Length==44,"Прочитайте макрос повторно.");
            }
            if (m.ContainsKey("delete"))
            {
                Check(m.Count==3 && Token!=null,"Перед удалением откройте нужный макрос.");
                Id=Number(m["delete"],1,LastId,"номер"); Remove=true; return;
            }
            if(m.ContainsKey("editToken"))
            {
                EditToken=m["editToken"] as string;
                if(m.ContainsKey("sharedCount"))
                    SharedCount=Number(m["sharedCount"],2,24,"назначения общего макроса");
                Check(m.Count==(SharedCount==0?5:6) && m.ContainsKey("id") && m.ContainsKey("steps") && Token!=null &&
                      EditToken!=null && EditToken.Length==44,"Повторно откройте макрос для правки без копии.");
                Id=Number(m["id"],1,LastId,"номер");
                Data=MacroCodec.Encode(m["steps"]);
                Check(Data.Length<=Chunk,"За одну запись можно обновить до 51 байта.");
                return;
            }
            if(m.ContainsKey("create"))
                Check(true.Equals(m["create"]) && m.ContainsKey("steps") && !m.ContainsKey("id"),
                      "Создание доступно только для нового макроса.");
            string[] keys={"guard","steps","id","mode","repeat","button","previous","token","create"};
            Check(m.Keys.All(k=>keys.Contains(k)) && m.ContainsKey("id")!=m.ContainsKey("steps"),
                  "Выберите существующий макрос или создайте новый.");
            if (m.ContainsKey("steps"))
            {
                Check(Token==null,"Новый макрос сохраняется в свободном месте.");
                Data=MacroCodec.Encode(m["steps"]);
                Check(Data!=null && Data.Length>0 && Data.Length<=MacroCodec.MaxBytes,"Неверный объём записи.");
            }
            else Id=Number(m["id"],1,LastId,"номер");
            if (m.ContainsKey("mode")) Mode=Number(m["mode"],1,3,"режим");
            if (m.ContainsKey("repeat")) Repeat=Number(m["repeat"],1,Mode==1?255:1,"повторы");
            if (m.ContainsKey("button"))
            {
                Button=m["button"] as string;
                Check(Button=="middle" || Button=="back" || Button=="forward" || Button=="dpi",
                      "Для макроса выберите среднюю, боковую кнопку или кнопку DPI.");
                if (m.ContainsKey("previous"))
                {
                    Previous=m["previous"] as string;
                    Check(!String.IsNullOrEmpty(Previous) && Previous.Length<=48, "Проверьте текущее назначение кнопки.");
                }
            }
            else Check(Data!=null && !m.ContainsKey("previous"),"Выберите кнопку для назначения.");
            if (Data!=null && Button!=null) CheckTrigger(Data);
        }

        internal void CheckTrigger(byte[] data)
        {
            VerifyTrigger(data,Button);
        }
        internal static void VerifyTrigger(byte[] data,string button)
        {
            var steps=MacroCodec.Decode(data);
            int trigger=MouseHardware.ButtonIds[button];
            foreach (Map step in steps)
                Check((string)step["kind"]!="mouse" || (int)step["code"]!=trigger,
                      "Макрос не должен нажимать собственную кнопку запуска.");
        }
    }

    internal static Dictionary<int,byte[]> Dump(MouseHardware.ILink link)
    {
        lock(MouseHardware.Gate) return new Memory(link).ReadAll();
    }

    // The two button maps contain references to the same global macro bank.
    // Inspect only the requested slot. Binding a key must never allocate or edit data.
    internal static void VerifyBinding(MouseHardware.ILink link,int profile,string button,int id)
    {
        Check(id>=1 && id<=LastId,"Неверный номер макроса.");
        Check(button=="middle" || button=="back" || button=="forward" || button=="dpi",
              "На эту кнопку нельзя назначить макрос.");
        lock(MouseHardware.Gate)
        {
            var d=new Memory(link);
            Check(d.Profile==profile,"Активный профиль изменился. Обновите показания.");
            d.VerifySlot(button,id);
            d.Guard();
        }
    }

    internal static string Run(int? readId, string json, Func<MouseHardware.ILink> open, int requestedSlot=0)
    {
        lock(MouseHardware.Gate)
        {
            var result=new Map {{"ok",false},{"error",""},{"items",new object[0]},{"free",new int[0]},{"unknown",new int[0]}};
            Memory d=null;
            try
            {
                if (readId.HasValue) Number(readId.Value,1,LastId,"номер");
                Request req=json==null ? null : new Request(json);
                using(var link=open())
                {
                    d=new Memory(link);
                    result["profile"]=d.Profile;
                    if (req!=null) Check(d.Profile==req.Profile,"Активный профиль изменился. Обновите показания.");
                    if (req!=null) d.RequireLayers();
                    d.Scan(result);
                    try
                    {
                        if (req!=null){
                            d.Change(req,result,requestedSlot);
                            if(!req.Remove && req.EditToken==null)d.UpdateLinks((int)result["id"],result);
                            if(req.Remove)d.UpdateLinks(0,result);
                        }
                        else if (readId.HasValue) d.Detail(readId.Value,result);
                        else d.UpdateLinks(0,result);
                        d.Guard();
                        result["ok"]=true;
                    }
                    catch
                    {
                        // Never retry a write, roll back by deleting, or expose unverified bytes.
                        if (d.MutatedSlot!=0)
                        {
                            try { d.Refresh(d.MutatedSlot,result); } catch { }
                        }
                        throw;
                    }
                }
            }
            catch(Exception e)
            {
                result["ok"]=false;
                result["uncertain"]=d!=null && d.WriteStarted;
                result["error"]=e.Message+((d!=null && d.WriteStarted) ?
                    " Операция могла выполниться частично. Обновите список и назначения кнопок." : "");
            }
            return Json().Serialize(result);
        }
    }

    sealed partial class Memory
    {
        readonly MouseHardware.ILink link;
        readonly MouseHardware.Session device;
        readonly int[] sizes=Enumerable.Repeat(-1,LastId+1).ToArray();
        internal readonly int Profile;
        internal bool WriteStarted;
        internal int MutatedSlot;

        internal Memory(MouseHardware.ILink transport)
        {
            link=transport;
            device=new MouseHardware.Session(link);
            Profile=device.Profile();
        }
        internal void Guard()
        {
            Check(device.Profile()==Profile,"Активный профиль изменился. Операция остановлена.");
        }
        internal void RequireLayers()
        {
            Check(device.SupportsLayers(),"Не удалось подтвердить поддержку обоих слоёв. Обновите данные с мыши.");
        }
        internal void VerifySlot(string button,int id)
        {
            RequireLayers();
            sizes[id]=Size(id);
            Check(sizes[id]>0 && sizes[id]<=MacroCodec.MaxBytes,
                  "Не удалось проверить макрос №"+id+". Обновите список макросов.");
            var data=ReadBytes(id);
            Request.VerifyTrigger(data,button);
            Check(MacroCodec.Encode(MacroCodec.Decode(data)).SequenceEqual(data),
                  "Неподдерживаемый формат макроса №"+id+".");
        }
        static byte[] Header(int id,int value)
        {
            return new byte[]{0,(byte)id,(byte)((value>>24)&255),(byte)((value>>16)&255),
                              (byte)((value>>8)&255),(byte)(value&255)};
        }
        static int Value(byte[] r)
        {
            return (r[9]<<24)|(r[10]<<16)|(r[11]<<8)|r[12];
        }
        static bool Match(byte[] r, int command, int id)
        {
            return r!=null && r.Length==65 && r[0]==0 && r[5]==4 && r[6]==command && r[7]==0 && r[8]==id;
        }
        // Only a matching A2/zero reply is a confirmed free slot. Silence, errors
        // and malformed responses are always unknown, never writable.
        int Size(int id)
        {
            var q=MouseHardware.Frame(4,0x81,6,0,(byte)id);
            for (int attempt=0;attempt<3;attempt++)
            {
                var r=link.Exchange(q);
                if (!Match(r,0x81,id) || r[4]!=6) continue;
                int n=Value(r);
                if (r[1]==0xA1 && n>0) return n;
                if (r[1]==0xA2 && n==0) return 0;
            }
            return -1;
        }
        internal void Scan(Map result)
        {
            for(int i=1;i<=LastId;i++) sizes[i]=Size(i);
            Publish(result);
            Check(sizes.Skip(1).Any(s=>s>=0),"Нет ответа на запрос списка макросов.");
            Guard();
        }
        internal Dictionary<int,byte[]> ReadAll()
        {
            Scan(new Map());
            Check(sizes.Skip(1).All(s=>s>=0),"Не все номера макросов ответили. Повторите чтение.");
            var bank=new Dictionary<int,byte[]>();
            for(int id=1;id<=LastId;id++) if(sizes[id]>0) bank.Add(id,ReadBytes(id));
            Guard();
            return bank;
        }
        void Publish(Map result)
        {
            var ids=Enumerable.Range(1,LastId);
            result["items"]=ids.Where(i=>sizes[i]>0).Select(i=>new {id=i,size=sizes[i]}).ToArray();
            result["unknown"]=ids.Where(i=>sizes[i]<0).ToArray();
            result["free"]=ids.Where(i=>sizes[i]==0).ToArray();
        }
        internal void Refresh(int id,Map result)
        {
            sizes[id]=-1;
            try {sizes[id]=Size(id);}
            finally {Publish(result);}
        }

        byte[] ReadBytes(int id)
        {
            int length=sizes[id];
            Check(length>0,"Не найден подтверждённый макрос с этим номером.");
            Check(length<=MaxRead,"Макрос превышает лимит безопасного чтения.");
            byte[] data=new byte[length];
            for(int offset=0;offset<length;offset+=Chunk)
            {
                int n=Math.Min(Chunk,length-offset);
                byte[] q=MouseHardware.Frame(4,0x83,7+n,Header(id,offset));
                q[13]=(byte)n;
                bool received=false;
                for(int attempt=0;attempt<3;attempt++)
                {
                    var r=link.Exchange(q);
                    if (!Match(r,0x83,id) || r[1]!=0xA1 || Value(r)!=offset || r[13]!=n || r[4]!=7+n) continue;
                    Buffer.BlockCopy(r,14,data,offset,n);
                    received=true; break;
                }
                Check(received,"Не подтверждён фрагмент макроса со смещением "+offset+".");
            }
            Check(Size(id)==length,"Размер макроса изменился во время чтения.");
            return data;
        }

        // All eight known physical inputs on BOTH layers of each profile.
        // Never change the active profile to inspect links.
        sealed class Reference
        {
            public int id,profile,layer;
            public string button,binding;
        }
        List<Reference> References()
        {
            if(!device.SupportsLayers())return null;
            var refs=new List<Reference>();
            for(byte p=1;p<=3;p++)
            {
                for(byte layer=0;layer<=1;layer++)
                foreach(var pair in MouseHardware.ButtonIds)
                {
                    string value=device.Binding(p,pair.Value,layer);
                    if (value==null || value=="custom") return null;
                    if (value.StartsWith("macro:",StringComparison.Ordinal))
                        refs.Add(new Reference {id=Int32.Parse(value.Split(':')[1]),profile=p,layer=layer,button=pair.Key,binding=value});
                }
            }
            return refs;
        }
        internal void Detail(int id,Map result)
        {
            result["id"]=id; result["size"]=sizes[id];
            var bytes=ReadBytes(id);
            result["token"]=Tag(id,Profile,bytes);
            try
            {
                var parsed=MacroCodec.Decode(bytes);
                Check(MacroCodec.Encode(parsed).SequenceEqual(bytes),"Данные не удалось точно восстановить. Макрос защищён от изменения.");
                result["steps"]=parsed;
                result["editable"]=true;
            }
            catch(InvalidOperationException e)
            {
                result["editable"]=false;
                result["reason"]=e.Message;
            }
            UpdateLinks(id,result);
        }
        internal void UpdateLinks(int id,Map result)
        {
            List<Reference> refs;
            try { refs=References(); }catch { refs=null; }
            PublishLinks(id,result,refs);
        }

        string EditRevision(int id,string token,List<Reference> refs)
        {
            // A slot's contents, physical trigger (including mode and repeat count),
            // active profile and transport must still match the opened revision.
            string bindings=String.Join("|",refs.Where(x=>x.id==id).Select(x=>x.profile+"/"+x.layer+"/"+x.button+"/"+x.binding));
            string data="edit/"+(link.Wired?"usb":"radio")+"/"+token+"/"+bindings;
            return Tag(id,Profile,System.Text.Encoding.UTF8.GetBytes(data));
        }
        void PublishLinks(int id,Map result,List<Reference> refs)
        {
            result["usage"]=refs==null?null:refs.Select(x=>new{x.id,x.profile,x.layer,x.button,x.binding}).ToArray();
            if(id==0)return;
            result["links"]=refs==null ? null : refs.Where(x=>x.id==id).Select(x=>new{x.profile,x.layer,x.button,x.binding}).ToArray();
            if(refs!=null && result.ContainsKey("token") && sizes[id]>0 && sizes[id]<=Chunk &&
               (!result.ContainsKey("editable") || true.Equals(result["editable"])))
                result["editToken"]=EditRevision(id,(string)result["token"],refs);
        }
        List<Reference> CheckEditLinks(Request req)
        {
            var refs=References();
            Check(refs!=null,"Проверьте назначения во всех трёх профилях.");
            var uses=refs.Where(x=>x.id==req.Id).ToArray();
            // The edit revision includes all profile, layer, launch-mode and repeat values.
            // A stale or incomplete acknowledgement cannot modify a shared sequence.
            Check(req.SharedCount==(uses.Length>1?uses.Length:0),
                  "Перед сохранением подтвердите все назначения общего номера.");
            if(uses.Length==1)Check(uses[0].profile==Profile,"Откройте профиль, в котором назначен макрос.");
            foreach(var use in uses)
            {
                Check(new[]{"forward","back","middle","dpi"}.Contains(use.button),"Неизвестная кнопка запуска. Правка заблокирована.");
                Request.VerifyTrigger(req.Data,use.button);
            }
            Check(req.EditToken==EditRevision(req.Id,req.Token,refs),
                  "Изменились назначение, режим или подключение. Откройте номер заново.");
            return refs;
        }
        void Edit(Request req,Map result)
        {
            // Never allocate, delete, rebind or partially rewrite a long sequence here.
            // A single data packet replaces a whole slot, then we re-read it and the links.
            int id=req.Id;
            Check(sizes[id]==req.Data.Length && sizes[id]>0 && sizes[id]<=Chunk,
                  "Для правки без копии сохраните прежний размер макроса (до 51 байта).");
            CheckEditLinks(req);
            var prior=ReadBytes(id);
            Check(req.Token==Tag(id,Profile,prior),"Содержимое макроса изменилось. Откройте номер заново.");
            Check(MacroCodec.Encode(MacroCodec.Decode(prior)).SequenceEqual(prior),
                  "Исходный формат защищён от изменения.");
            if(!prior.SequenceEqual(req.Data))
            {
                int n=req.Data.Length;
                var block=new byte[7+n];
                Buffer.BlockCopy(Header(id,0),0,block,0,6); block[6]=(byte)n;
                Buffer.BlockCopy(req.Data,0,block,7,n);
                Write(id,3,block);
            }
            var stored=ReadBytes(id);
            Check(stored.SequenceEqual(req.Data),"Мышь не подтвердила содержимое макроса №"+id+".");
            var refs=CheckEditLinks(req);
            result["id"]=id; result["size"]=stored.Length; result["edited"]=true;
            result["token"]=Tag(id,Profile,stored);
            PublishLinks(id,result,refs);
        }

        void Write(int id,byte command,byte[] payload)
        {
            Guard();
            WriteStarted=true;
            MutatedSlot=id;
            byte[] r=link.Exchange(MouseHardware.Frame(4,command,payload.Length,payload));
            Check(r!=null && r.Length==65 && r[0]==0 && r[1]==0xA1 && r[5]==4 && r[6]==command,
                  "Мышь не подтвердила изменение макроса №"+id+".");
        }

        string ButtonState(Request req)
        {
            var buttonId=MouseHardware.ButtonIds[req.Button];
            string current=device.Binding((byte)Profile,buttonId);
            Check(current!=null && current!="custom","Не удалось проверить исходное назначение кнопки.");
            Check(req.Previous==null || current==req.Previous,"Назначение кнопки изменилось. Обновите показания.");
            if (current=="left" || current=="right")
                Check(device.Binding((byte)Profile,MouseHardware.ButtonIds[current])==current,
                      "Сначала восстановите основной щелчок.");
            return current;
        }

        internal void Change(Request req,Map result,int requestedSlot)
        {
            int id=req.Id;
            if (req.EditToken!=null)
            {
                Check(requestedSlot==0,"Проверьте режим записи.");
                Edit(req,result); return;
            }
            if (req.Remove)
            {
                result["id"]=id;
                var all=References();
                Check(all!=null,"Не удалось проверить назначения во всех трёх профилях. Удаление отменено.");
                Check(!all.Any(r=>r.id==id),"Макрос назначен на кнопку. Сначала снимите его с обоих слоёв во всех профилях.");
                var old=ReadBytes(id);
                Check(req.Token==Tag(id,Profile,old),"Содержимое макроса изменилось. Откройте его заново.");
                Write(id,2,new byte[]{0,(byte)id});
                Refresh(id,result);
                Check(sizes[id]==0,"Удаление макроса не подтверждено.");
                result["deleted"]=true;
                return;
            }

            string oldBinding=req.Button==null ? null : ButtonState(req);
            byte[] bytes;
            if (req.Data!=null)
            {
                // A stale link in any profile would make a new macro run unexpectedly.
                var all=References();
                Check(all!=null,"Не удалось проверить привязки трёх профилей. Обновите список.");
                // Repeat the no-duplicate check even during restore. The slot map may
                // have changed since the user reviewed the archive preview.
                Check(sizes.Skip(1).All(s=>s>=0),"Не все номера ответили. Обновите список для проверки совпадений.");
                for(int i=1;i<=LastId;i++)
                    if(sizes[i]==req.Data.Length)
                        Check(!ReadBytes(i).SequenceEqual(req.Data),"Такой макрос уже записан под №"+i+". Откройте его и назначьте на кнопку.");
                id=Enumerable.Range(1,LastId).FirstOrDefault(i=>(requestedSlot==0||requestedSlot==i) && sizes[i]==0 && !all.Any(r=>r.id==i));
                Check(id!=0,"Нет подтверждённых свободных номеров без привязок.");
                result["id"]=id;
                if (req.Button!=null) Check(ButtonState(req)==oldBinding,"Назначение кнопки изменилось.");
                Check(Size(id)==0,"Номер макроса больше не свободен. Обновите список.");
                Write(id,1,Header(id,req.Data.Length));
                for (int offset=0;offset<req.Data.Length;offset+=Chunk)
                {
                    int n=Math.Min(Chunk,req.Data.Length-offset);
                    var block=new byte[7+n];
                    Buffer.BlockCopy(Header(id,offset),0,block,0,6); block[6]=(byte)n;
                    Buffer.BlockCopy(req.Data,offset,block,7,n);
                    Write(id,3,block);
                }
                Refresh(id,result);
                Check(sizes[id]==req.Data.Length,"Не подтверждён размер нового макроса.");
                bytes=ReadBytes(id);
                Check(bytes.SequenceEqual(req.Data),"Содержимое макроса не совпало. Кнопка не изменена.");
                result["created"]=true;
            }
            else
            {
                result["id"]=id;
                bytes=ReadBytes(id);
                Check(req.Token==null || req.Token==Tag(id,Profile,bytes),"Макрос изменился. Откройте его заново.");
            }
            result["size"]=bytes.Length;
            result["token"]=Tag(id,Profile,bytes);
            if (req.Button==null) return;
            req.CheckTrigger(bytes);
            string expected="macro:"+id+":"+req.Mode+":"+req.Repeat;
            Check(ButtonState(req)==oldBinding,"Назначение кнопки изменилось. Обновите показания.");
            if (oldBinding!=expected)
            {
                byte[] action=req.Mode==1 ? new byte[]{16,0,(byte)id,(byte)req.Repeat}
                                           : new byte[]{(byte)(15+req.Mode),0,(byte)id};
                Guard();
                WriteStarted=true;
                device.Assign((byte)Profile,req.Button,action);
            }
            Check(device.Binding((byte)Profile,MouseHardware.ButtonIds[req.Button])==expected,
                  "Не удалось подтвердить назначение макроса на кнопку.");
            result["binding"]=expected;
        }
    }
}
