using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

// The full snapshot stays in the native process. Only counts and profile differences go to the GUI.
internal static class FullArchive
{
    internal const string Schema="r5-ultra-archive/3",LegacySchema="r5-ultra-archive/2";
    static readonly byte[] Prefix=Encoding.ASCII.GetBytes("R5PRO3\r\n"),LegacyPrefix=Encoding.ASCII.GetBytes("R5PRO2\r\n");
    static readonly string[] Fields={"dpi","stage","hz","debounce","sleep","lod","sync","angle","ripple","dpiColors","receiverLed","buttons","dpiY","fnButtons"};
    static readonly string[] Layers={"buttons","fnButtons"};
    static string GuardKey(string layer)=>layer=="buttons"?"previous":"previousFn";
    static JavaScriptSerializer Serializer()=>new JavaScriptSerializer{MaxJsonLength=180000,RecursionLimit=14};
    static string Serialize(object o)=>Serializer().Serialize(o);
    static Map Read(string s)=>(Map)Serializer().DeserializeObject(s);
    static void Check(bool test,string msg){if(!test)throw new InvalidOperationException(msg);}
    internal sealed class Entry {public int id; public string bytes;}
    internal sealed class Document
    {
        public string format=Schema;
        public int active;
        public bool wired;
        public string mouseFw,receiverFw;
        public Map[] profiles;
        public Entry[] macros;
    }
    static string[] Names(bool wired,bool legacy=false)=>Fields.Where(k=>(!wired||k!="receiverLed")&&(!legacy||k!="fnButtons")).ToArray();
    static byte[] Raw(Entry x)=>Convert.FromBase64String(x.bytes);
    static string Get(Map m,string k){object o;return m.TryGetValue(k,out o)?o as string:null;}
    static bool Equal(object a,object b){
        if(a is Map x&&b is Map y)return x.Count==y.Count&&x.All(q=>y.ContainsKey(q.Key)&&Equal(q.Value,y[q.Key]));
        if(a is Map[] m&&b is Map[] n)return m.Length==n.Length&&m.Zip(n,(p,q)=>Equal(p,q)).All(v=>v);
        return Serialize(a)==Serialize(b);
    }
    internal static bool Same(Document a,Document b)=>a.format==b.format&&a.active==b.active&&a.wired==b.wired&&
        a.mouseFw==b.mouseFw&&a.receiverFw==b.receiverFw&&Equal(a.profiles,b.profiles)&&Equal(a.macros,b.macros);
    static int[] Macro(string str){
        var s=str.Split(':');
        int n,m,r;
        Check(s.Length==4&&s[0]=="macro","Некорректное назначение.");
        Check(Int32.TryParse(s[1],out n)&&n>=1&&n<=29,"Неверный номер.");
        Check(Int32.TryParse(s[2],out m)&&m>=1&&m<=3,"Неверный режим повтора.");
        Check(Int32.TryParse(s[3],out r)&&r>=1&&r<=(m==1?255:1),"Неверное число повторов.");
        Check(str=="macro:"+n+":"+m+":"+r,"Некорректное назначение.");
        return new[]{n,m,r};
    }
    static void Validate(Document d){
        Check(d!=null&&(d.format==Schema||d.format==LegacySchema)&&d.active>=1&&d.active<=3&&d.profiles?.Length==3&&
            d.macros!=null&&d.macros.Length<=29,"Неверный формат копии R5 Ultra.");
        bool legacy=d.format==LegacySchema;
        Check(legacy||d.mouseFw==MouseHardware.LayerFirmware,"Для обоих слоёв требуется подтверждённая версия прошивки "+MouseHardware.LayerFirmware+".");
        var ids=new Dictionary<int,object[]>();
        foreach(var x in d.macros){
            Check(x!=null&&x.id>=1&&x.id<=29&&!ids.ContainsKey(x.id),"Повторяющийся или неизвестный номер макроса.");
            var raw=Raw(x);
            Check(x.bytes==Convert.ToBase64String(raw),"Некорректный формат данных макроса №"+x.id+".");
            var steps=MacroCodec.Decode(raw);
            Check(raw.SequenceEqual(MacroCodec.Encode(steps)),"Формат макроса №"+x.id+" нельзя восстановить без потерь.");
            ids.Add(x.id,steps);
        }
        foreach(Map p in d.profiles){
            // Archives through 2.3 only accepted matching X/Y tables.
            if(legacy&&p!=null&&p.ContainsKey("dpi")&&!p.ContainsKey("dpiY"))p["dpiY"]=p["dpi"];
            var names=Names(d.wired,legacy);
            Check(p!=null&&p.Count==names.Length&&names.All(k=>p.ContainsKey(k)&&p[k]!=null),"Считаны не все поля профиля. Обновите показания.");
            var normalize=new Map(p){{"guard",d.active}};
            foreach(string layer in Layers.Where(p.ContainsKey)){
                var a=p[layer] as Map;
                Check(a!=null&&a.Count==MouseHardware.ButtonIds.Count&&Get(a,"left")=="left"&&Get(a,"right")=="right","Для полной копии нужны штатные ЛКМ и ПКМ на каждом слое.");
                var keys=new Map();
                foreach(var pair in MouseHardware.ButtonIds){
                    string k=pair.Key,v=Get(a,k);
                    Check(!String.IsNullOrEmpty(v)&&v!="custom","Неизвестное назначение. Проверьте кнопки обоих слоёв.");
                    if(k=="left"||k=="right")continue;
                    keys.Add(k,v);
                    if(!v.StartsWith("macro:",StringComparison.Ordinal))continue;
                    var b=Macro(v);
                    Check(!k.StartsWith("wheel",StringComparison.Ordinal)&&ids.ContainsKey(b[0]),"Кнопка ссылается на отсутствующий или неподдерживаемый макрос.");
                    foreach(Map s in ids[b[0]])Check((string)s["kind"]!="mouse"||(int)s["code"]!=pair.Value,"Макрос вызывает собственную кнопку.");
                }
                normalize[layer]=keys;
                normalize[GuardKey(layer)]=keys;
            }
            MouseHardware.Parse(Serialize(normalize));
        }
    }
    internal static Document Capture(Func<MouseHardware.ILink> open,Action<string> progress=null){
        lock(MouseHardware.Gate)using(var h=open()){
            var dev=new MouseHardware.Session(h);
            var doc=new Document{active=dev.Profile(),wired=h.Wired,profiles=new Map[3]};
            for(byte p=1;p<=3;p++){
                progress?.Invoke("Профиль "+p+" из 3 · оба слоя");
                Map s=dev.Snapshot(p);
                Check((int)s["profile"]==p&&dev.Profile()==doc.active,"Активный профиль сменился. Повторите чтение.");
                Check(Get(s,"mouseFw")==MouseHardware.LayerFirmware&&s.ContainsKey("fnButtons")&&s["fnButtons"] is Map,
                    "Не удалось подтвердить прошивку "+MouseHardware.LayerFirmware+" и прочитать слой Fn. Проверьте подключение.");
                doc.profiles[p-1]=Names(h.Wired).ToDictionary(k=>k,k=>s[k]);
                if(p==1){doc.mouseFw=Get(s,"mouseFw");doc.receiverFw=Get(s,"receiverFw");}
            }
            progress?.Invoke("Чтение памяти макросов");
            doc.macros=MacroMemory.Dump(h).OrderBy(x=>x.Key).Select(x=>new Entry{id=x.Key,bytes=Convert.ToBase64String(x.Value)}).ToArray();
            Check(dev.Profile()==doc.active,"Профиль сменился во время проверки.");
            Validate(doc);
            return doc;
        }
    }
    internal static void Save(string path,Document doc){
        Validate(doc);
        Check(doc.format==Schema,"Для новой копии считайте оба слоя с мыши.");
        byte[] raw=Encoding.UTF8.GetBytes(Serialize(doc));
        byte[] blob;
        try{blob=ProtectedData.Protect(raw,Prefix,DataProtectionScope.CurrentUser);}
        finally{Array.Clear(raw,0,raw.Length);}
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,Prefix.Concat(blob).ToArray());
            Check(Same(doc,Load(tmp)),"Не удалось проверить сохранённую копию.");
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static Document Load(string path){
        Check(new FileInfo(path).Length<400000,"Неверный размер резервной копии.");
        var b=File.ReadAllBytes(path);
        bool legacy=b.Take(LegacyPrefix.Length).SequenceEqual(LegacyPrefix);
        var prefix=legacy?LegacyPrefix:Prefix;
        Check(b.Take(prefix.Length).SequenceEqual(prefix),"Откройте файл .r5backup из R5 Ultra PRO 2.0–5.7.2.");
        byte[] raw;
        try{raw=ProtectedData.Unprotect(b.Skip(prefix.Length).ToArray(),prefix,DataProtectionScope.CurrentUser);}
        catch(CryptographicException){throw new InvalidDataException("Копия повреждена или создана в другой учётной записи Windows.");}
        try{
            var doc=Serializer().Deserialize<Document>(Encoding.UTF8.GetString(raw));
            Check(doc!=null&&doc.format==(legacy?LegacySchema:Schema),"Заголовок и формат резервной копии не совпадают.");
            Validate(doc); return doc;
        }finally{Array.Clear(raw,0,raw.Length);}
    }
    internal static int Links(Document d){
        int count=0;
        foreach(var p in d.profiles)
            foreach(string layer in Layers.Where(p.ContainsKey))
                count+=((Map)p[layer]).Values.Count(v=>((string)v).StartsWith("macro:",StringComparison.Ordinal));
        return count;
    }
    internal sealed class Plan{
        internal Document before,desired;
        internal bool legacy,single;
        internal int latchTarget;
        internal Dictionary<int,int> slots=new Dictionary<int,int>();
        internal SortedDictionary<int,byte[]> add=new SortedDictionary<int,byte[]>();
        internal List<string>[] changes={new List<string>(),new List<string>(),new List<string>()};
        internal bool HasChanges=>add.Count>0||changes.Any(c=>c.Count!=0)||before.active!=desired.active;
    }
    internal static Plan Prepare(Document actual,Document target){
        Validate(actual);Validate(target);
        Check(actual.format==Schema,"Сначала считайте текущее состояние обоих слоёв.");
        Check(actual.wired==target.wired,"Подключите мышь так же, как при создании копии.");
        var plan=new Plan{before=actual,desired=Serializer().Deserialize<Document>(Serialize(target)),legacy=target.format==LegacySchema};
        // A 2.0–3.0 archive did not record Fn. Carry the live layer unchanged into the preview.
        if(plan.legacy){
            plan.desired.format=Schema;
            plan.desired.mouseFw=actual.mouseFw;
            plan.desired.receiverFw=actual.receiverFw;
            for(int i=0;i<3;i++)plan.desired.profiles[i]["fnButtons"]=new Map((Map)actual.profiles[i]["fnButtons"]);
        }
        var taken=actual.macros.ToDictionary(m=>m.id,m=>m.bytes);
        // Global slot identities are shared across all profiles and layers. Do not remap a conflict.
        foreach(var m in target.macros){
            Check(!taken.ContainsKey(m.id)||taken[m.id]==m.bytes,
                "Номер "+m.id+" занят другим содержимым. Для защиты макросов восстановление остановлено.");
            plan.slots[m.id]=m.id;
            if(!taken.ContainsKey(m.id)){plan.add.Add(m.id,Raw(m));taken.Add(m.id,m.bytes);}
        }
        CheckRestoreSlots(plan);
        plan.desired.macros=taken.OrderBy(x=>x.Key).Select(x=>new Entry{id=x.Key,bytes=x.Value}).ToArray();
        for(int i=0;i<3;i++){
            Map to=plan.desired.profiles[i],from=actual.profiles[i];
            foreach(string layer in Layers){
                var dest=(Map)to[layer];
                foreach(string k in dest.Keys)
                    if(!Equals(dest[k],((Map)from[layer])[k]))plan.changes[i].Add(layer+"."+k);
            }
            foreach(string k in Names(actual.wired).Except(Layers))
                if(!Equal(from[k],to[k]))plan.changes[i].Add(k);
            if(actual.wired&&plan.changes[i].Contains("hz"))Check((int)to["hz"]<=1000,"Подключите приёмник для высокой частоты.");
        }
        Validate(plan.desired);return plan;
    }
    // A user-requested restore can fill missing IDs. Never silently allocate
    // another slot to resolve a conflicting number or repeat existing contents.
    internal static void CheckRestoreSlots(Plan plan){
        var seen=new HashSet<string>(plan.before.macros.Select(m=>m.bytes));
        foreach(var x in plan.add){
            Check(plan.slots.ContainsKey(x.Key)&&plan.slots[x.Key]==x.Key&&!plan.before.macros.Any(m=>m.id==x.Key),
                "Номер из копии уже занят другим макросом. Автоматический перенос на новый номер отключён. Настройки не менялись.");
            Check(seen.Add(Convert.ToBase64String(x.Value)),
                "Такая последовательность уже есть в памяти. Восстановление потребовало бы создания дубликата.");
        }
    }
    // Only report categories and IDs to WebView2. Never send complete macros.
    internal static object CompareHardware(Document a,Document b){
        Validate(a);Validate(b);
        Check(a.wired==b.wired,"Проверьте R5 через тот же тип подключения, что и перед отключением.");
        bool legacy=a.format==LegacySchema||b.format==LegacySchema;
        var differences=Enumerable.Range(0,3).Select(i=>Names(a.wired,legacy).Where(k=>!Equal(a.profiles[i][k],b.profiles[i][k])).ToArray()).ToArray();
        var from=a.macros.ToDictionary(x=>x.id,x=>x.bytes);
        var to=b.macros.ToDictionary(x=>x.id,x=>x.bytes);
        var ids=from.Keys.Union(to.Keys).Where(k=>!from.ContainsKey(k)||!to.ContainsKey(k)||from[k]!=to[k]).OrderBy(k=>k).ToArray();
        return new {differences,ids,legacy,was=a.active,active=b.active,count=b.macros.Length,firmware=a.mouseFw!=b.mouseFw||a.receiverFw!=b.receiverFw};
    }
    internal static Plan ReceiverLights(Document before,Map request){
        Validate(before);
        Check(before.format==Schema && !before.wired,"Для индикатора нужен приёмник 2,4 ГГц.");
        Check(request!=null&&request.Count==3&&request.ContainsKey("guard")&&request.ContainsKey("was")&&request.ContainsKey("next")&&
            Equals(request["guard"],before.active),"Профиль сменился. Обновите показания приёмника.");
        var was=request["was"] as object[];
        var next=request["next"] as object[];
        Check(was?.Length==3&&next?.Length==3&&was.Concat(next).All(v=>v is bool),"Нужны состояния всех трёх индикаторов профилей.");
        var desired=Serializer().Deserialize<Document>(Serialize(before));
        for(int i=0;i<3;i++){
            Check(Equals(was[i],before.profiles[i]["receiverLed"]),"Значение индикатора уже изменилось. Обновите показания.");
            desired.profiles[i]["receiverLed"]=next[i];
        }
        var plan=Prepare(before,desired);
        Check(plan.add.Count==0&&plan.changes.SelectMany(list=>list).All(k=>k=="receiverLed")&&
              Equal(before.macros,plan.desired.macros)&&plan.desired.active==before.active,"Несовпадение плана записи индикатора.");
        return plan;
    }
    // Restore precisely one binding at the same profile and layer. No call to
    // Prepare with the source archive: unrelated differences must stay on the device.
    internal static Plan SingleKey(Document before,Document archive,Map request){
        Validate(before);Validate(archive);
        Check(before.format==Schema&&request!=null&&request.Count==4&&
              new[]{"guard","profile","layer","button"}.All(request.ContainsKey),
              "Выберите профиль, слой и кнопку.");
        Check(request["guard"] is int && (int)request["guard"]==before.active,
              "Сменился активный профиль. Считайте данные заново.");
        Check(request["profile"] is int&&(int)request["profile"]>=1&&(int)request["profile"]<=3,
              "Выберите один из трёх профилей.");
        string layer=Get(request,"layer"),key=Get(request,"button");
        int index=(int)request["profile"]-1;
        Check(Layers.Contains(layer),"Выберите основной слой или Fn.");
        Check(key!=null&&MouseHardware.ButtonIds.ContainsKey(key)&&key!="left"&&key!="right",
              "ЛКМ и ПКМ защищены. Выберите другую кнопку.");
        Check(archive.profiles[index].ContainsKey(layer),
              "В этой копии нет слоя Fn. Для второго слоя нужна копия PRO 3.1 или новее.");
        string source=Get((Map)archive.profiles[index][layer],key);
        if(source.StartsWith("macro:",StringComparison.Ordinal)){
            int id=Macro(source)[0];
            var slot=before.macros.SingleOrDefault(x=>x.id==id);
            Check(slot!=null,"Макроса №"+id+" нет на мыши. Восстановление одной кнопки не создаёт макросы.");
            Check(slot.bytes==archive.macros.Single(x=>x.id==id).bytes,
                  "Содержимое макроса №"+id+" изменилось. Восстановление кнопки остановлено.");
        }
        var desired=Serializer().Deserialize<Document>(Serialize(before));
        ((Map)desired.profiles[index][layer])[key]=source;
        var plan=Prepare(before,desired);
        Check(plan.add.Count==0&&plan.desired.active==before.active&&Equal(plan.desired.macros,before.macros)&&
              Enumerable.Range(0,3).All(i=>plan.changes[i].All(k=>i==index&&k==layer+"."+key)),
              "Изменения затрагивают другие назначения. Повторите проверку.");
        plan.single=true;
        return plan;
    }
    // Two ordinary profile actions, not a persistent Fn bit. The destination
    // holds a snapshot of the source's Fn actions on its primary layer.
    internal static Plan FnLatch(Document before,Map request){
        Check(before!=null&&before.format==Schema&&before.mouseFw==MouseHardware.LayerFirmware,
              "Для переключения Fn нужны оба слоя R5 Ultra с прошивкой "+MouseHardware.LayerFirmware+".");
        Validate(before);
        Check(request!=null&&request.Count==4&&
              !request.Keys.Except(new[]{"guard","target","button","match"},StringComparer.Ordinal).Any(),
              "Выберите профиль, кнопку и режим переноса настроек.");
        Check(request["guard"] is int&&(int)request["guard"]==before.active,
              "Сменился активный профиль. Обновите показания мыши.");
        Check(request["target"] is int&&(int)request["target"]>=1&&(int)request["target"]<=3&&
              (int)request["target"]!=before.active&&request["match"] is bool,
              "Выберите другой профиль и укажите, переносить ли настройки сенсора.");
        string key=Get(request,"button");
        Check(new[]{"middle","dpi","forward","back"}.Contains(key),
              "Для переключения Fn выберите нажатие колеса, DPI или боковую кнопку.");
        int source=before.active-1,target=(int)request["target"]-1;
        bool next=(source+1)%3==target,match=(bool)request["match"];
        var keys=new[]{"middle","dpi","forward","back","wheelUp","wheelDown"};
        var sensor=new[]{"dpi","dpiY","stage","hz","lod","sync","angle","ripple","debounce"};
        var desired=Serializer().Deserialize<Document>(Serialize(before));
        var from=desired.profiles[source];
        var to=desired.profiles[target];
        // A wired archive can only be restored over that same transport.
        // Both directions of a changed polling rate must be writable.
        Check(!match||!before.wired||Equals(from["hz"],to["hz"])||
              ((int)from["hz"]<=1000&&(int)to["hz"]<=1000),
              "Для смены или возврата частоты выше 1000 Гц нужен приёмник 2,4 ГГц. Можно перенести только кнопки.");
        var fn=(Map)from["fnButtons"];
        var primary=(Map)to["buttons"];
        ((Map)from["buttons"])[key]=next?"profileNext":"profilePrev";
        foreach(string button in keys)
            primary[button]=button==key?(next?"profilePrev":"profileNext"):fn[button];
        if(match)foreach(string field in sensor)to[field]=from[field];

        var plan=Prepare(before,desired);
        var allowed=new HashSet<string>(keys.Select(k=>"buttons."+k),StringComparer.Ordinal);
        if(match)allowed.UnionWith(sensor);
        Check(plan.add.Count==0&&plan.slots.All(p=>p.Key==p.Value)&&Equal(before.macros,plan.desired.macros)&&
              plan.desired.active==before.active&&Enumerable.Range(0,3).All(i=>plan.changes[i].All(k=>
                  i==source?k=="buttons."+key:i==target&&allowed.Contains(k))),
              "Изменения затрагивают другие назначения или макросы. Запись отменена.");
        plan.latchTarget=target+1;
        return plan;
    }

    internal static Plan Sync(Document before,Map request){
        Validate(before);
        Check(before.format==Schema&&request!=null&&request.Count==(request.ContainsKey("onlyKey")?6:5)&&
            new[]{"guard","source","targets","groups","standard"}.All(request.ContainsKey),"Проверьте параметры переноса.");
        Check(request["guard"] is int&&(int)request["guard"]==before.active,"Сменился активный профиль.");
        Check(request["source"] is int&&(int)request["source"]>=1&&(int)request["source"]<=3&&request["standard"] is bool,"Не выбран профиль.");
        int source=(int)request["source"];
        var targets=request["targets"] as object[];
        var groups=request["groups"] as object[];
        bool reset=(bool)request["standard"];
        Check(targets!=null&&targets.Length>=1&&targets.Length<=2&&targets.Distinct().Count()==targets.Length&&
            targets.All(x=>x is int&&(int)x>=1&&(int)x<=3&&(int)x!=source),"Сначала выберите другие профили.");
        var available=new Dictionary<string,string[]>{
            {"levels",new[]{"dpi","dpiY","stage"}},{"poll",new[]{"hz"}},{"surface",new[]{"lod","sync","angle","ripple"}},
            {"click",new[]{"debounce"}},{"idle",new[]{"sleep"}},{"palette",new[]{"dpiColors"}},
            {"baseKeys",new[]{"buttons"}},{"fnKeys",new[]{"fnButtons"}}
        };
        Check(groups!=null&&(groups.Length>0||reset)&&groups.Distinct().Count()==groups.Length&&
            groups.All(g=>g is string&&available.ContainsKey((string)g)),"Проверьте категории синхронизации.");
        bool copyKeys=groups.Contains("baseKeys")||groups.Contains("fnKeys");
        Check(!reset||!copyKeys,"Выберите перенос кнопок или сброс к стандартным назначениям.");
        string onlyKey=Get(request,"onlyKey");
        if(request.ContainsKey("onlyKey"))
            Check(copyKeys&&new[]{"middle","back","forward","dpi"}.Contains(onlyKey),"Укажите кнопку для переноса.");
        var desired=Serializer().Deserialize<Document>(Serialize(before));
        var from=before.profiles[source-1];
        foreach(int id in targets){
            var dest=desired.profiles[id-1];
            foreach(string g in groups)foreach(var field in available[g]){
                if(Layers.Contains(field)){
                    var src=(Map)from[field];
                    if(onlyKey!=null)((Map)dest[field])[onlyKey]=src[onlyKey];
                    else dest[field]=new Map(src);
                }else dest[field]=from[field];
            }
            if(reset)foreach(string layer in Layers){
                var bindings=(Map)dest[layer];
                foreach(string k in MouseHardware.ButtonIds.Keys)
                    bindings[k]=k=="dpi"?"dpiUp":k=="wheelUp"?"scrollUp":k=="wheelDown"?"scrollDown":k;
            }
        }
        var plan=Prepare(before,desired);
        Check(plan.add.Count==0&&plan.slots.All(x=>x.Key==x.Value)&&Equal(before.macros,plan.desired.macros),"Перенос не должен менять содержимое макросов.");
        return plan;
    }
    static Map Verify(string result){
        var response=Read(result);Check((bool)response["ok"],(string)response["error"]);return response;
    }
    static int Switch(Func<MouseHardware.ILink> open,int from,int to){
        if(from!=to)Verify(MouseHardware.Run(Serialize(new{guard=from,profile=to}),open));
        return to;
    }
    internal static void Restore(Plan plan,Func<MouseHardware.ILink> open,Action<string> progress=null){
        lock(MouseHardware.Gate){
            CheckRestoreSlots(plan);
            var fresh=Capture(open,progress);
            Check(Same(plan.before,fresh),"После просмотра параметры изменились. Повторите сравнение.");
            if(!plan.HasChanges)return;
            int active=fresh.active;
            var target=plan.desired;
            foreach(var item in plan.add){
                progress?.Invoke("Восстановление макроса №"+item.Key);
                var result=Verify(MacroMemory.Run(null,Serialize(new{guard=active,steps=MacroCodec.Decode(item.Value)}),open,item.Key));
                Check((int)result["id"]==item.Key,"Не совпал номер макроса.");
            }
            // Confirm the target profile (including its return action) before
            // assigning the entry button. Other plans keep the original order.
            foreach(int i in Enumerable.Range(0,3).OrderBy(n=>n+1==plan.latchTarget?0:1)){
                if(plan.changes[i].Count==0)continue;
                progress?.Invoke("Восстановление профиля "+(i+1));
                active=Switch(open,active,i+1);
                var p=target.profiles[i];
                var patch=new Map{{"guard",active}};
                foreach(string key in plan.changes[i].Where(p.ContainsKey))patch[key]=p[key];
                var linked=new HashSet<int>();
                foreach(string layer in Layers){
                    var prev=(Map)fresh.profiles[i][layer];
                    var buttons=(Map)p[layer];
                    var keys=new Map();var previous=new Map();
                    foreach(string k in buttons.Keys.Where(k=>plan.changes[i].Contains(layer+"."+k))){
                        string v=(string)buttons[k];
                        keys.Add(k,v);previous.Add(k,prev[k]);
                        if(v.StartsWith("macro:",StringComparison.Ordinal))linked.Add(Macro(v)[0]);
                    }
                    if(keys.Count!=0){patch[layer]=keys;patch[GuardKey(layer)]=previous;}
                }
                if(linked.Count!=0){
                    using(var h=open()){
                        var slots=MacroMemory.Dump(h);
                        foreach(int id in linked)Check(slots.ContainsKey(id)&&slots[id].SequenceEqual(Raw(target.macros.Single(e=>e.id==id))),
                            "Содержимое макроса №"+id+" изменилось. Повторите сравнение.");
                    }
                }
                if(patch.ContainsKey("dpi")||patch.ContainsKey("dpiY")){
                    patch["dpi"]=p["dpi"];patch["dpiY"]=p["dpiY"];patch["stage"]=p["stage"];
                    // Avoid an invalid stage if power is lost after shortening
                    // the target's DPI table but before the final stage write.
                    if(plan.latchTarget==i+1&&(int)fresh.profiles[i]["stage"]>((System.Collections.IList)p["dpi"]).Count)
                        Verify(MouseHardware.Run(Serialize(new{guard=active,stage=p["stage"]}),open));
                }
                if(patch.Count>1)Verify(MouseHardware.Run(Serialize(patch),open));
            }
            Switch(open,active,target.active);
            var check=Capture(open,progress);
            Check(check.active==target.active&&Equal(check.profiles,target.profiles)&&Equal(check.macros,target.macros),
                "Повторное чтение обнаружило расхождение. Сверьте настройки перед продолжением.");
        }
    }
}
