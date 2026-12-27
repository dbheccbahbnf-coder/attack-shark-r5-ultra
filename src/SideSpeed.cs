using System;
using System.Collections.Generic;
using System.Linq;
using Map = System.Collections.Generic.Dictionary<string,object>;

public static partial class MacroMemory
{
    // Period is the sum of the programmed delays, not the measured time between events.
    // TURBO MAX uses two complete pairs with no wait opcodes. Zero is only a UI sentinel.
    const int MinSidePeriod=2, MaxSidePeriod=200;
    static readonly byte[] TurboClick={1,1,1,0,1,1,1,0}, TurboSpace={2,44,3,44,2,44,3,44};
    // A button can only operate on the macro already bound to it. A just-detached
    // slot may be restored with the session-only revision issued at detachment.
    sealed class Speed
    {
        internal string Button,Kind,Token,Reason,Binding;
        internal int Id,Period,Hold,Mode,Repeat=1,PriorMode,PriorRepeat;
        internal int SharedCount;
        internal object[] Links=new object[0];
        internal bool Turbo,Resume;
        internal byte[] Data;
        internal object View(int layer) { return new {layer,button=Button,id=Id,kind=Kind,token=Token,period=Period,turbo=Turbo,
            reason=Reason,hold=Hold,mode=Mode,repeat=Repeat,binding=Binding,priorMode=PriorMode,priorRepeat=PriorRepeat,
            links=Links,sharedCount=SharedCount}; }
        internal string Target() { return Mode==0?Button:"macro:"+Id+":"+Mode+":"+Repeat; }
        internal byte[] Action()
        {
            if(Mode==0)return new byte[]{1,MouseHardware.ButtonIds[Button]};
            return Mode==1?new byte[]{16,0,(byte)Id,(byte)Repeat}:new byte[]{(byte)(15+Mode),0,(byte)Id};
        }
        internal byte[] Encode()
        {
            if(Turbo)return Kind=="click"?TurboClick:TurboSpace;
            byte hold=(byte)Hold,gap=(byte)(Period-Hold);
            return Kind=="click"?new byte[]{1,1,32,hold,1,0,32,gap}:new byte[]{2,44,32,hold,3,44,32,gap};
        }
        internal bool Matches(Speed current)
        {
            return current.Reason==null && current.Button==Button && current.Id==Id &&
                   current.Kind==Kind && current.Token==Token;
        }
        internal static Speed Parse(object raw)
        {
            var m=raw as Map;
            string[] keys={"button","kind","id","token","period"};
            string[] optional={"turbo","hold","mode","repeat","resume","sharedCount"};
            Check(m!=null && keys.All(m.ContainsKey) && m.Keys.All(k=>optional.Contains(k) || keys.Contains(k)),
                  "Проверьте параметры скорости.");
            object flag;
            Check(!m.TryGetValue("turbo",out flag) || flag is bool,"Проверьте режим TURBO MAX.");
            bool turbo=true.Equals(flag);
            var s=new Speed {Button=m["button"] as string, Kind=m["kind"] as string, Token=m["token"] as string,
                Id=Number(m["id"],1,LastId,"номер"),Turbo=turbo,
                Period=Number(m["period"],turbo?0:MinSidePeriod,turbo?0:MaxSidePeriod,"период")};
            Check((s.Button=="forward" || s.Button=="back") && (s.Kind=="click" || s.Kind=="space")
                  && s.Token!=null && s.Token.Length==44,"Повторно считайте скорости с мыши.");
            Check(m.ContainsKey("mode")==m.ContainsKey("repeat"),"Укажите режим и число циклов.");
            if(m.ContainsKey("sharedCount"))s.SharedCount=Number(m["sharedCount"],0,24,"назначения общего макроса");
            s.Mode=m.ContainsKey("mode")?Number(m["mode"],0,3,"режим"):-1;
            if(m.ContainsKey("repeat"))s.Repeat=Number(m["repeat"],1,s.Mode==1?255:1,"циклы");
            s.Hold=m.ContainsKey("hold")?Number(m["hold"],turbo?0:1,turbo?0:s.Period-1,"нажатие"):-1;
            Check(!m.TryGetValue("resume",out flag) || flag is bool,"Проверьте возврат назначения.");
            s.Resume=true.Equals(flag);
            Check(!s.Resume || s.Mode>=1,"Проверьте прежний режим.");
            return s;
        }
    }

    internal static string Speeds(string json, Func<MouseHardware.ILink> open, int readLayer=0)
    {
        lock(MouseHardware.Gate)
        {
            var result=new Map {{"ok",false},{"error",""},{"rows",new object[0]}};
            Memory d=null;
            try
            {
                int guard=0, layer=Number(readLayer,0,1,"слой");
                Speed[] changes=null;
                if(json!=null)
                {
                    var m=Json().DeserializeObject(json) as Map;
                    Check(m!=null && m.Count==(m.ContainsKey("layer")?3:2) && m.ContainsKey("guard") && m.ContainsKey("changes"),"Не выбран профиль или скорость.");
                    layer=m.ContainsKey("layer") ? Number(m["layer"],0,1,"слой") : 0;
                    guard=Number(m["guard"],1,3,"профиль");
                    var items=m["changes"] as object[];
                    Check(items!=null && items.Length>=1 && items.Length<=2,"Выберите одну или две боковые кнопки.");
                    changes=items.Select(Speed.Parse).ToArray();
                    Check(changes.Select(s=>s.Button).Distinct().Count()==items.Length,"Кнопка указана дважды.");
                }
                result["layer"]=layer;
                using(var link=open())
                {
                    d=new Memory(link){SpeedLayer=(byte)layer};
                    result["profile"]=d.Profile;
                    Check(guard==0 || d.Profile==guard,"Активный профиль изменился. Обновите показания.");
                    d.RequireLayers();
                    var rows=d.SpeedRows(changes?.Where(s=>s.Resume));
                    if(changes!=null) rows=d.ApplySpeeds(rows,changes);
                    d.Guard();
                    result["rows"]=rows.Select(s=>s.View(layer)).ToArray();
                    result["ok"]=true;
                }
            }
            catch(Exception e)
            {
                result["ok"]=false;
                result["error"]=e.Message+((d!=null && d.WriteStarted) ?
                    " Запись могла пройти частично. Считайте скорости заново. Копии не создавались." : "");
            }
            return Json().Serialize(result);
        }
    }

    sealed partial class Memory
    {
        internal byte SpeedLayer;
        // Retain every verified mapping, including non-macro buttons, to detect
        // collateral changes without switching profiles or writing any backups.
        List<Reference> speedMap;
        List<Reference> SpeedMap()
        {
            var all=new List<Reference>();
            for(byte p=1;p<=3;p++)
                for(byte layer=0;layer<=1;layer++)
                    foreach(var button in MouseHardware.ButtonIds)
                    {
                        string value=device.Binding(p,button.Value,layer);
                        if(value==null || value=="custom")return null;
                        int id=value.StartsWith("macro:",StringComparison.Ordinal)?Int32.Parse(value.Split(':')[1]):0;
                        all.Add(new Reference{id=id,profile=p,layer=layer,button=button.Key,binding=value});
                    }
            return all;
        }

        static void CheckSpeedMap(List<Reference> expected,List<Reference> actual)
        {
            Check(expected!=null && actual!=null && expected.Count==actual.Count &&
                  expected.Zip(actual,(a,b)=>a.profile==b.profile && a.layer==b.layer && a.button==b.button &&
                  a.binding==b.binding).All(ok=>ok),"Назначения кнопок изменились. Считайте настройки заново.");
        }

        // A detached button stores its regular Forward/Back action. Its previous
        // macro ID is offered only for the current edit session, never guessed.
        Speed InspectSpeed(string button,List<Reference> refs,Speed detached=null)
        {
            var s=new Speed {Button=button};
            string binding=s.Binding=device.Binding((byte)Profile,MouseHardware.ButtonIds[button],SpeedLayer);
            if(binding==null){s.Reason="Не удалось считать назначение.";return s;}
            int id;
            if(detached!=null)
            {
                if(binding!=button){s.Reason="Назначение уже изменено.";return s;}
                id=detached.Id;s.PriorMode=detached.Mode;s.PriorRepeat=detached.Repeat;
                if(refs==null||refs.Any(r=>r.id==id)){s.Reason="Нельзя вернуть общее назначение.";return s;}
            }
            else
            {
                if(!binding.StartsWith("macro:",StringComparison.Ordinal)){s.Reason="На кнопке нет макроса.";return s;}
                var parts=binding.Split(':');id=Int32.Parse(parts[1]);
                s.Mode=Int32.Parse(parts[2]);s.Repeat=Int32.Parse(parts[3]);
                if(id<1||id>LastId||s.Mode<1||s.Mode>3||s.Repeat<1||s.Repeat>(s.Mode==1?255:1))
                    {s.Reason="Неизвестный режим запуска.";return s;}
                if(refs==null || !refs.Any(r=>r.id==id && r.button==button && r.profile==Profile &&
                       r.layer==SpeedLayer && r.binding==binding))
                    {s.Reason="Не удалось проверить все назначения.";return s;}
            }

            var uses=refs.Where(r=>r.id==id).ToArray();
            s.Links=uses.Select(r=>new{r.profile,r.layer,r.button,r.binding}).ToArray();
            s.SharedCount=uses.Length>1?uses.Length:0;
            if(uses.Any(r=>!new[]{"forward","back","middle","dpi"}.Contains(r.button)))
                {s.Reason="Макрос используется на защищённой кнопке. Изменение скорости недоступно.";return s;}
            sizes[id]=Size(id);
            if(sizes[id]<=0){s.Reason="Не удалось прочитать макрос №"+id+".";return s;}
            s.Reason="Поддерживаются обычный повтор и TURBO MAX для ЛКМ или пробела.";
            if(sizes[id]!=8)return s;
            byte[] b=ReadBytes(id);
            if(b.SequenceEqual(TurboClick)){s.Kind="click";s.Turbo=true;}
            else if(b.SequenceEqual(TurboSpace)){s.Kind="space";s.Turbo=true;}
            else
            {
                int period=b[3]+b[7];
                if(b[2]!=0x20 || b[6]!=0x20 || b[3]==0 || b[7]==0 || period<MinSidePeriod || period>MaxSidePeriod)return s;
                if(b[0]==1 && b[1]==1 && b[4]==1 && b[5]==0)s.Kind="click";
                else if(b[0]==2 && b[1]==44 && b[4]==3 && b[5]==44)s.Kind="space";
                else return s;
                s.Period=period;s.Hold=b[3];
            }
            s.Id=id;s.Data=b;s.Reason=null;
            var context=new byte[]{MouseHardware.ButtonIds[button],SpeedLayer,(byte)(link.Wired?1:0),
                (byte)s.Mode,(byte)s.Repeat,(byte)s.PriorMode,(byte)s.PriorRepeat};
            // Include the other profiles, layers, trigger modes and burst counts
            // in the revision even when two rows point to the same eight bytes.
            s.Token=EditRevision(id,Tag(id,Profile,context.Concat(b).ToArray()),refs);
            return s;
        }

        internal Speed[] SpeedRows(IEnumerable<Speed> detached=null)
        {
            var refs=speedMap=SpeedMap();
            var rows=new[]{"forward","back"}.Select(k=>
                InspectSpeed(k,refs,detached?.SingleOrDefault(x=>x.Button==k))).ToArray();
            Guard();
            return rows;
        }

        internal Speed[] ApplySpeeds(Speed[] rows,Speed[] changes)
        {
            const string stale="Назначение или макрос изменились. Считайте настройки заново.";
            var expected=new Dictionary<int,byte[]>();
            var bindings=speedMap;
            var detached=new List<Speed>();
            // Preflight both sides completely before the first write.
            foreach(var s in changes)
            {
                var old=rows.SingleOrDefault(s.Matches);
                Check(old!=null && s.Resume==(old.Mode==0),stale);
                Check(s.SharedCount==old.SharedCount,"Подтвердите все назначения общего макроса №"+s.Id+".");
                if(s.Mode<0){s.Mode=old.Mode;s.Repeat=old.Repeat;}
                Check(s.Mode!=0 || old.SharedCount==0,"Общее назначение нельзя снять через настройку скорости.");
                if(s.Hold<0)s.Hold=s.Period==old.Period?old.Hold:s.Period/2;
                var next=s.Encode();
                if(s.Mode==0 || s.Resume)Check(old.Data.SequenceEqual(next),"Отделите изменение скорости от снятия или возврата макроса.");
                if(s.Mode==0)detached.Add(old);
                if(expected.ContainsKey(s.Id))
                    Check(expected[s.Id].SequenceEqual(next),"У общего номера на обеих кнопках должна быть одна скорость и одинаковые паузы.");
                else expected.Add(s.Id,next);
            }
            // All rows for a shared ID agree on the bytes before any write.
            // Modes are local to the individual binding, not to the slot.
            foreach(var group in changes.GroupBy(s=>s.Id))
            {
                int id=group.Key;
                var next=expected[id];
                var refs=SpeedMap();
                CheckSpeedMap(bindings,refs);
                foreach(var s in group)
                    Check(s.Matches(InspectSpeed(s.Button,refs,s.Resume?s:null)),stale);
                Guard();
                bool verify= !rows.Single(group.First().Matches).Data.SequenceEqual(next);
                if(verify)
                {
                    // Exactly one eight-byte block at offset zero. No allocation, deletion or write retry.
                    var block=new byte[15];
                    Buffer.BlockCopy(Header(id,0),0,block,0,6); block[6]=8;
                    Buffer.BlockCopy(next,0,block,7,8);
                    Write(id,3,block);
                    Check(ReadBytes(id).SequenceEqual(next),"Мышь не подтвердила скорость макроса №"+id+".");
                    Guard();
                }
                foreach(var s in group)
                {
                    var old=rows.Single(s.Matches);
                    if(s.Target()==old.Binding)continue;
                    if(verify)
                    {
                        CheckSpeedMap(bindings,SpeedMap());
                        Check(ReadBytes(id).SequenceEqual(next),stale);
                    }
                    Check(device.Binding((byte)Profile,MouseHardware.ButtonIds[s.Button],SpeedLayer)==old.Binding,stale);
                    Guard();
                    WriteStarted=true;
                    device.Assign((byte)Profile,s.Button,s.Action(),SpeedLayer);
                    Check(device.Binding((byte)Profile,MouseHardware.ButtonIds[s.Button],SpeedLayer)==s.Target(),
                        "Мышь не подтвердила режим запуска.");
                    bindings.Single(x=>x.profile==Profile && x.layer==SpeedLayer && x.button==s.Button).binding=s.Target();
                    verify=true;
                    Guard();
                }
            }
            var final=SpeedRows(detached);
            CheckSpeedMap(bindings,speedMap);
            foreach(var s in changes)
                Check(final.Any(r=>r.Button==s.Button && r.Id==s.Id && r.Kind==s.Kind && r.Reason==null &&
                      r.Binding==s.Target() && r.Mode==s.Mode && r.Repeat==s.Repeat && r.Data.SequenceEqual(expected[s.Id])),
                      "Не удалось подтвердить настройки макроса №"+s.Id+".");
            return final;
        }
    }
}
