using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Standalone Windows HID transport for the R5 Ultra only (DriverCore 2.0.7.9, NewProtocol=1).
// No global hooks, registry, driver installation, firmware or pairing operations.
public static class MouseHardware
{
    internal static readonly object Gate = new object();
    internal const string LayerFirmware="00.00.12.00";
    static readonly Dictionary<int, byte> Rates = new Dictionary<int, byte> {
        {125,8}, {250,4}, {500,2}, {1000,1}, {2000,32}, {4000,64}, {8000,128}
    };
    internal static readonly Dictionary<string, byte> ButtonIds = new Dictionary<string, byte> {
        {"left",1}, {"right",2}, {"middle",3}, {"back",4}, {"forward",5}, {"dpi",20},
        {"wheelUp",16}, {"wheelDown",17}
    };
    // Each array contains one function type followed by its data, in device order.
    static readonly Dictionary<string, byte[]> Actions = new Dictionary<string, byte[]> {
        {"left",new byte[]{1,1}}, {"right",new byte[]{1,2}}, {"middle",new byte[]{1,3}},
        {"back",new byte[]{1,4}}, {"forward",new byte[]{1,5}},
        {"scrollUp",new byte[]{1,16}}, {"scrollDown",new byte[]{1,17}},
        {"dpiUp",new byte[]{7,6}}, {"dpiDown",new byte[]{7,7}}, {"off",new byte[]{0}},
        // The OEM v0.00.12.00 dispatch table has a momentary Fn flag (no
        // parameter), both profile cycles and a conditional polling cycle.
        {"fn",new byte[]{9}}, {"profileNext",new byte[]{8,3}},
        {"profilePrev",new byte[]{8,4}}, {"rateNext",new byte[]{13,3}},
        {"mute",new byte[]{5,0,226}}, {"volUp",new byte[]{5,0,233}}, {"volDown",new byte[]{5,0,234}},
        {"play",new byte[]{5,0,205}}, {"next",new byte[]{5,0,181}}, {"prev",new byte[]{5,0,182}},
        {"copy",new byte[]{5,2,27}}, {"cut",new byte[]{5,2,28}}, {"paste",new byte[]{5,2,29}},
        {"dblLeft",new byte[]{2,1,1,2,0,100}}, {"mediaPlayer",new byte[]{5,1,131}},
        {"mediaStop",new byte[]{5,0,183}}, {"calc",new byte[]{5,1,146}},
        {"computer",new byte[]{5,1,148}}, {"homepage",new byte[]{5,2,35}},
        {"mail",new byte[]{5,1,138}}, {"brightPlus",new byte[]{5,0,111}}, {"brightMinus",new byte[]{5,0,112}}
    };

    static MouseHardware()
    {
        // The OEM dialog supports one modifier and a single keyboard usage.
        foreach (byte modifier in new byte[]{0,1,2,4,8})
            for (byte usage=4; usage<=101; usage++)
                Actions.Add("key:"+modifier+":"+usage, new byte[]{4,modifier,usage});
        for(int dpi=50; dpi<=42000; dpi+=50){
            byte hi=(byte)(dpi>>8),lo=(byte)(dpi&255);
            Actions.Add("lock:"+dpi,new byte[]{7,5,hi,lo,hi,lo});
        }
    }

    public static string Read() { return Run(null, Native.Open); }
    public static string Apply(string json) { return Run(json ?? "", Native.Open); }
    internal static ILink Open() { return Native.Open(); }

    // Explicit, per-profile TrackingMode transactions. Snapshot, Apply, setup
    // probes and existing archive formats must not infer or change this flag.
    internal static Map ReadTrackMode(int profile, bool wired)
    {
        return RunTrackMode(profile,wired,null,null,Native.Open);
    }

    internal static Map SetTrackMode(int profile, bool wired, bool previous, bool enabled)
    {
        return RunTrackMode(profile,wired,previous,enabled,Native.Open);
    }

    internal static Map RunTrackMode(int profile, bool wired, bool? previous, bool? enabled, Func<ILink> open)
    {
        lock (Gate)
        {
            Session device=null;
            var result=new Map {{"profile",profile},{"wired",wired},{"ok",false},
                                {"trackMode",null},{"changed",false},{"error",""}};
            try
            {
                Check(profile>=1 && profile<=3,"Выберите профиль от 1 до 3.");
                Check(previous.HasValue==enabled.HasValue,"Сначала прочитайте состояние режима «Охота на акул».");
                bool value;
                using (ILink link=open())
                {
                    device=new Session(link);
                    value=device.TrackMode((byte)profile,wired,previous,enabled);
                }
                result["trackMode"]=value;
                result["changed"]=device.WriteStarted;
                result["ok"]=true;
            }
            catch (Exception e)
            {
                result["error"]=e.Message + (device!=null && device.WriteStarted
                    ? " Результат записи неизвестен. Обновите показания." : "");
            }
            return result;
        }
    }

    // Injectable only within this assembly for offline packet tests.
    internal interface ILink : IDisposable
    {
        bool Wired { get; }
        byte[] Exchange(byte[] request);
    }
    static JavaScriptSerializer Serializer() { return new JavaScriptSerializer {MaxJsonLength=8192, RecursionLimit=6}; }

    static void Check(bool valid, string error)
    {
        if (!valid) throw new InvalidOperationException(error);
    }

    static int Number(object value, int lo, int hi, string key)
    {
        Check(value is int && (int)value >= lo && (int)value <= hi, "Недопустимое значение «" + key + "».");
        return (int)value;
    }

    static bool LayerAction(string v) {
        return v=="fn"||v=="profileNext"||v=="profilePrev"||v=="rateNext";
    }
    static bool IsMacro(string v) { return v!=null && v.StartsWith("macro:",StringComparison.Ordinal); }

    // References only. Changing a button never allocates or rewrites a macro.
    static byte[] ActionData(string value)
    {
        byte[] basic;
        if(value!=null && Actions.TryGetValue(value,out basic))return basic;
        Check(IsMacro(value),"Назначение кнопки не поддерживается.");
        string[] fields=value.Split(':');
        int id=0,mode=0,count=0;
        Check(fields.Length==4 && Int32.TryParse(fields[1],out id) &&
              Int32.TryParse(fields[2],out mode) && Int32.TryParse(fields[3],out count) &&
              id>=1 && id<=29 && mode>=1 && mode<=3 && count>=1 && count<=255 &&
              (mode==1 || count==1) && value=="macro:"+id+":"+mode+":"+count,
              "Недопустимый номер или режим макроса.");
        return mode==1 ? new byte[]{16,0,(byte)id,(byte)count}
                       : new byte[]{(byte)(15+mode),0,(byte)id};
    }

    // Validate the complete change set before opening any handle.
    internal static Map Parse(string json)
    {
        Map patch = null;
        try { patch = Serializer().DeserializeObject(json) as Map; }
        catch (Exception) { throw new InvalidOperationException("Ошибка формата настроек."); }
        Check(patch != null && patch.Count > 0, "Нет настроек для записи.");
        foreach (var key in patch.Keys.ToArray())
        {
            object v = patch[key];
            switch (key)
            {
                case "guard": case "profile": Number(v,1,3,key); break;
                case "stage": Number(v,1,6,key); break;
                case "debounce": Number(v,0,15,key); break;
                case "hz":
                    Check(Rates.ContainsKey(Number(v,125,8000,key)), "Частота опроса не поддерживается.");
                    break;
                case "sleep":
                    int seconds = Number(v,15,65535,key);
                    Check(seconds <= 1800 || seconds == 65535, "Таймер сна допускает 15–1800 секунд или отключение.");
                    break;
                case "sync": case "angle": case "ripple": case "receiverLed":
                    Check(v is bool, "Ожидается переключатель «" + key + "».");
                    break;
                case "dpiColors":
                    var colors=v as IList;
                    Check(colors!=null && colors.Count==6,"Укажите шесть цветов ступеней DPI.");
                    int[] rgb=new int[6];
                    for (int i=0;i<rgb.Length;i++) rgb[i]=Number(colors[i],0,0xFFFFFF,key);
                    patch[key]=rgb;
                    break;
                case "lod":
                    Check(v is decimal || v is int || v is double, "Некорректная высота отрыва.");
                    decimal lod = Convert.ToDecimal(v, CultureInfo.InvariantCulture);
                    Check(lod == 0.7m || lod == 1m || lod == 2m, "Некорректная высота отрыва.");
                    patch[key] = lod;
                    break;
                case "dpi": case "dpiY":
                    var a = v as IList;
                    Check(a != null && a.Count >= 1 && a.Count <= 6, "Выберите от одной до шести ступеней DPI.");
                    int[] dpi = new int[a.Count];
                    for (int i=0; i<a.Count; i++)
                    {
                        dpi[i] = Number(a[i],50,42000,key);
                        Check(dpi[i] % 50 == 0, "DPI задаётся с шагом 50.");
                    }
                    patch[key] = dpi;
                    break;
                case "previous": case "previousFn":
                    Check(v is Map && ((Map)v).Count>0, "Не указаны исходные назначения.");
                    break;
                case "buttons": case "fnButtons":
                    Map buttons = v as Map;
                    Check(buttons != null && buttons.Count > 0, "Не выбраны кнопки.");
                    foreach (var item in buttons)
                    {
                        Check(ButtonIds.ContainsKey(item.Key) && item.Key != "left" && item.Key != "right",
                              "Основные кнопки защищены. Можно менять среднюю и боковые кнопки, DPI и направления прокрутки.");
                        string action=item.Value as string;
                        ActionData(action);
                        Check(!item.Key.StartsWith("wheel",StringComparison.Ordinal) ||
                              !(LayerAction(action)||IsMacro(action)||action.StartsWith("key:",StringComparison.Ordinal)),
                              "Для прокрутки выберите обычное действие.");
                        Check(action!="fn" || key=="buttons","Fn можно назначить только на основном слое.");
                    }
                    break;
                default: throw new InvalidOperationException("Неизвестный параметр в настройках.");
            }
        }
        Check(patch.Count!=1 || !patch.ContainsKey("guard"), "Нет настроек для записи.");
        foreach(string key in new[]{"buttons","fnButtons"})
        {
            string previous=key=="buttons"?"previous":"previousFn";
            if(patch.ContainsKey(previous)){
                Check(patch.ContainsKey(key) && patch.ContainsKey("guard") && !patch.ContainsKey("profile"),
                      "Для проверки назначений укажите кнопки и активный профиль.");
                foreach(var old in (Map)patch[previous])
                    Check(((Map)patch[key]).ContainsKey(old.Key) && old.Value is string &&
                          ((string)old.Value).Length<=48, "Неверное исходное назначение.");
            }
        }
        if(patch.ContainsKey("dpiY"))
            Check(patch.ContainsKey("dpi") && ((int[])patch["dpiY"]).Length==((int[])patch["dpi"]).Length,
                  "Для X и Y укажите одинаковое число ступеней.");
        if (patch.ContainsKey("dpi") && patch.ContainsKey("stage"))
            Check((int)patch["stage"] <= ((int[])patch["dpi"]).Length, "Активная ступень вне списка DPI.");
        return patch;
    }

    internal static string Run(string json, Func<ILink> open)
    {
        lock (Gate)
        {
            var result = new Map {{"ok",false},{"connected",false},{"error",""}};
            Session device = null;
            try
            {
                Map patch = json == null ? null : Parse(json);
                if(patch!=null){
                    foreach(string k in new[]{"buttons","fnButtons"}){
                        if(!patch.ContainsKey(k))continue;
                        string prev=k=="buttons"?"previous":"previousFn";
                        foreach(var entry in (Map)patch[k]){
                            if(k=="fnButtons" || IsMacro((string)entry.Value) || LayerAction((string)entry.Value))
                                Check(patch.ContainsKey(prev)&&((Map)patch[prev]).ContainsKey(entry.Key),
                                      "Обновите назначения этого слоя перед записью.");
                        }
                    }
                }
                using (ILink link = open())
                {
                    device = new Session(link);
                    result["wired"] = link.Wired;
                    int target=0;
                    if (patch != null)
                    {
                        int original=device.Profile();
                        target=patch.ContainsKey("profile") ? (int)patch["profile"] : original;
                        try
                        {
                            if (patch.ContainsKey("guard"))
                            {
                                Check(original==(int)patch["guard"], "Профиль изменился. Обновите показания перед записью.");
                                patch.Remove("guard");
                            }
                            device.Apply(patch,original);
                            patch.Remove("previous");patch.Remove("previousFn");
                        }
                        catch
                        {
                            // Never replay an unacknowledged write. Report whatever can be read back.
                            try { result=device.Snapshot(); } catch { }
                            throw;
                        }
                    }
                    var current = device.Snapshot();
                    result = current;
                    if (patch != null)
                    {
                        Check((int)current["profile"]==target, "Активный профиль сменился. Проверьте показания.");
                        foreach (var change in patch)
                            Check(Same(current,change.Key,change.Value), "Не подтверждён параметр «" + change.Key + "». Обновите показания.");
                    }
                    result["ok"] = true;
                }
            }
            catch (Exception e)
            {
                result["ok"] = false;
                result["error"] = e.Message + ((device != null && device.WriteStarted)
                    ? " Настройки могли сохраниться частично. Проверьте показания мыши." : "");
            }
            return Serializer().Serialize(result);
        }
    }

    static bool Same(Map current, string key, object expected)
    {
        object actual;
        if (!current.TryGetValue(key,out actual) || actual == null) return false;
        if (expected is int[]) return actual is int[] && ((int[])actual).SequenceEqual((int[])expected);
        if (key=="buttons" || key=="fnButtons") return ((Map)expected).All(p => Same((Map)actual,p.Key,p.Value));
        return object.Equals(actual,expected);
    }

    internal static byte[] Frame(byte group, byte command, int length, params byte[] data)
    {
        // Feature report ID 0, mouse target 2. Requests reserve response space in byte 4.
        byte[] b = new byte[65];
        b[3]=2; b[4]=(byte)length; b[5]=group; b[6]=command;
        Buffer.BlockCopy(data,0,b,7,data.Length);
        return b;
    }

    internal sealed class Session
    {
        readonly ILink link;
        internal bool WriteStarted {get; private set;}
        internal Session(ILink link) { this.link=link; }

        byte[] Query(byte group, byte command, int len, params byte[] data)
        {
            Check((command & 128) != 0, "Неверная команда чтения.");
            byte[] q = Frame(group,command,len,data);
            // A concurrent OEM session can leave a stale packet or consume a reply.
            // Retry only reads. Never replay a write after losing its acknowledgement.
            for(int i=0;i<2;i++)
            {
                byte[] r = link.Exchange(q);
                if (r == null || r.Length != 65 || r[0] != 0 || r[5] != group || r[6] != command ||
                    (data.Length > 0 && data[0] != r[7]) || (group == 3 && (data[1]!=r[8] || data[2]!=r[9]))) continue;
                return r[1]==0xA1 ? r : null;
            }
            return null;
        }

        void Write(byte group, byte command, params byte[] data)
        {
            WriteTarget(2,group,command,data);
        }

        void WriteTarget(byte target, byte group, byte command, params byte[] data)
        {
            Check(command < 128, "Неверная команда записи.");
            Check(target==2 || (target==0 && !link.Wired && group==2 && command==4),
                  "Индикатор приёмника доступен только при подключении через 2,4 ГГц.");
            var request=Frame(group,command,data.Length,data);
            request[3]=target;
            WriteStarted=true;
            byte[] r=link.Exchange(request);
            Check(r != null && r.Length == 65 && r[0] == 0 && r[1] == 0xA1 &&
                  r[5] == group && r[6] == command &&
                  (!(group==2 || (group==1 && command==0x13)) || r[3]==target),
                  "Мышь не подтвердила команду. Повторная запись не выполнялась.");
        }

        // Firmware queries share a command across both targets. Stale replies from
        // the other target must not be mistaken for a second firmware version.
        byte[] ReadTarget(byte target,byte group,byte command,int length,params byte[] args)
        {
            Check(command>=0x80 && (target==2 || target==0 && !link.Wired),"Неверный запрос HID.");
            byte[] request=Frame(group,command,length,args);
            request[3]=target;
            for(int i=0;i<2;i++)
            {
                var r=link.Exchange(request);
                if (r==null || r.Length!=65 || r[0]!=0 || r[3]!=target || r[5]!=group ||
                    r[6]!=command || (args.Length>0 && r[7]!=args[0])) continue;
                bool firmware=group==0 && command==0x81;
                if (r[1]!=0xA1 || (firmware ? r[4]<4 : r[4]!=length)) return null;
                return r;
            }
            return null;
        }

        string knownMouseFw;
        internal bool SupportsLayers() {
            if(knownMouseFw==null)knownMouseFw=Firmware(2);
            return knownMouseFw==LayerFirmware;
        }
        string Firmware(byte target)
        {
            var r=ReadTarget(target,0,0x81,16);
            return r==null ? null : String.Format(CultureInfo.InvariantCulture,
                "{0:D2}.{1:D2}.{2:D2}.{3:D2}",r[7],r[8],r[9],r[10]);
        }

        internal int[] DpiColors(byte p)
        {
            // Mirrors the OEM AddRGB/Color.FromArgb ordering, six RGB triples.
            byte[] r=ReadTarget(2,2,0x81,19,p);
            if (r==null) return null;
            int[] colors=new int[6];
            for(int i=0;i<6;i++) colors[i]=(r[8+3*i]<<16) | (r[9+3*i]<<8) | r[10+3*i];
            return colors;
        }

        bool? ReceiverLed(byte p)
        {
            if (link.Wired) return null;
            var r=ReadTarget(0,2,0x84,2,p);
            return r!=null && r[8]<=1 ? (bool?)(r[8]==1) : null;
        }

        void CheckTrackProfile(byte p, bool wired)
        {
            Check(link.Wired==wired,"Подключение R5 изменилось. Обновите показания.");
            var active=ReadTarget(2,0,0x85,1);
            Check(active!=null && active[7]==p,"Активный профиль не подтверждён. Обновите показания.");
        }

        bool ReadTrackFlag(byte p)
        {
            // R5 Ultra NewProtocol=1, for both cable and receiver. In the
            // Windows report byte 7 is the profile, byte 8 is strictly 0/1.
            var state=ReadTarget(2,1,0x93,2,p);
            Check(state!=null && state[8]<=1,"Мышь не подтвердила состояние режима «Охота на акул».");
            return state[8]==1;
        }

        internal bool TrackMode(byte p, bool wired, bool? previous, bool? enabled)
        {
            CheckTrackProfile(p,wired);
            Check(Firmware(2)==LayerFirmware,"Не подтверждена версия R5 Ultra "+LayerFirmware+".");
            // The OEM web driver keeps the model's default support for code
            // 0, disables it for 1, and enables the 0.7 mm sensor for 2.
            var sensor=ReadTarget(2,1,0x8f,1);
            Check(sensor!=null && (sensor[7]==0 || sensor[7]==2),
                  "Сенсор не подтвердил поддержку режима «Охота на акул».");
            bool current=ReadTrackFlag(p);
            CheckTrackProfile(p,wired);
            if (!enabled.HasValue) return current;
            Check(previous==current,"Состояние режима изменилось. Обновите показания перед записью.");
            if (current==enabled.Value) return current;

            Write(1,0x13,p,(byte)(enabled.Value ? 1 : 0));
            Thread.Sleep(200); // Same settling interval as the OEM TrackingMode switch.
            bool confirmed=ReadTrackFlag(p);
            CheckTrackProfile(p,wired);
            Check(confirmed==enabled.Value,"Новое состояние режима «Охота на акул» не подтверждено.");
            return confirmed;
        }

        internal int Profile()
        {
            byte[] r = Query(0,0x85,1);
            Check(r != null && r[7] >= 1 && r[7] <= 3,
                  "R5 Ultra не отвечает. Подвигайте мышью и закройте штатную программу.");
            return r[7];
        }

        static int Word(byte[] b, int pos) { return (b[pos] << 8) | b[pos+1]; }

        static int[] DecodeDpi(byte[] r, bool vertical=false)
        {
            if (r == null || r[8] < 1 || r[8] > 6) return null;
            var dpi = new int[r[8]];
            for (int i=0; i<dpi.Length; i++)
            {
                int x=Word(r,9+4*i),y=Word(r,11+4*i);
                if(x<50 || x>42000 || x%50!=0 || y<50 || y>42000 || y%50!=0)return null;
                dpi[i]=vertical?y:x;
            }
            return dpi;
        }

        internal string Binding(byte p, byte id, byte layer=0)
        {
            Check(p>=1 && p<=3 && ButtonIds.ContainsValue(id) && layer<=1, "Недопустимый адрес кнопки.");
            if(layer==1 && !SupportsLayers())return null;
            // DriverCore asks for up to 10 bytes of a function of unknown type (0xff).
            byte[] r = Query(3,0x80,15,p,id,layer,0xff,10);
            if (r == null || r[10] == 0xff || r[11]>10) return null;
            if (r[10]>=16 && r[10]<=18)
            {
                int mode=r[10]-15, slot=Word(r,12), repeat=mode==1 ? r[14] : 1;
                if (r[11]!=(mode==1 ? 3 : 2) || slot==0 || repeat==0) return null;
                return "macro:"+slot+":"+mode+":"+repeat;
            }
            foreach (var action in Actions)
            {
                var a=action.Value;
                if (r[10]==a[0] && r[11]==a.Length-1 && a.Skip(1).SequenceEqual(r.Skip(12).Take(a.Length-1)))
                    return action.Key;
            }
            return "custom";
        }

        internal void Assign(byte profile, string button, byte[] action, byte layer=0)
        {
            Check(profile>=1 && profile<=3 && layer<=1 && action!=null && action.Length>=1 && action.Length<=6,
                  "Неверный формат назначения.");
            bool special=action[0]==8 || action[0]==9 || action[0]==13;
            Check((layer==0 && !special) || SupportsLayers(),"Второй слой и переключатели доступны для R5 Ultra 00.00.12.00.");
            Check((layer==0||action[0]!=9) && (!button.StartsWith("wheel",StringComparison.Ordinal)||
                  !(special||action[0]>=16||action[0]==4)), "Эту функцию нельзя назначить выбранной кнопке.");
            Check(ButtonIds.ContainsKey(button) && button!="left" && button!="right", "Основные кнопки защищены.");
            byte[] payload=new byte[4+action.Length];
            payload[0]=profile; payload[1]=ButtonIds[button]; payload[2]=layer; payload[3]=action[0]; payload[4]=(byte)(action.Length-1);
            Buffer.BlockCopy(action,1,payload,5,action.Length-1);
            Write(3,0,payload);
        }

        internal Map Snapshot()
        {
            byte active=(byte)Profile();
            return SnapshotCore(active,active);
        }

        // Select the profile in the read requests themselves, without changing
        // the active profile. A concurrent profile switch invalidates the snapshot.
        internal Map Snapshot(byte profile)
        {
            Check(profile>=1 && profile<=3,"Выберите профиль от 1 до 3.");
            return SnapshotCore(profile,(byte)Profile());
        }

        Map SnapshotCore(byte p,byte activeProfile)
        {
            var state=new Map {{"ok",true},{"connected",true},{"wired",link.Wired},{"profile",(int)p},
                               {"activeProfile",(int)activeProfile},{"error",""}};
            var battery=Query(0,0x83,2);
            state["battery"] = battery!=null && battery[8]<=100 ? (int?)battery[8] : null;
            state["charging"] = battery!=null && battery[7]<=1 ? (bool?)(battery[7]==1) : null;
            state["mouseFw"]=knownMouseFw=Firmware(2);
            state["receiverLed"]=ReceiverLed(p);
            state["receiverFw"]=link.Wired ? null : Firmware(0);
            state["dpiColors"]=DpiColors(p);
            var rate=Query(1,0x80,2,p);
            int hz=rate==null ? 0 : Rates.FirstOrDefault(k => k.Value==(rate[8]==16 ? 1 : rate[8])).Key;
            state["hz"]=hz==0 ? (int?)null : hz;

            // Unlike the write, DriverCore uses length 10 with a six-stage request.
            var table=Query(1,0x81,10,p,6);
            int[] dpi=DecodeDpi(table);
            state["dpiY"]=DecodeDpi(table,true);
            var active=Query(1,0x82,2,p);
            state["dpi"]=dpi;
            state["stage"]=active!=null && dpi!=null && active[8]>=1 && active[8]<=dpi.Length ? (int?)active[8] : null;

            byte[] b=Query(0,0x88,2,p);
            state["debounce"]=b!=null && b[8]<=15 ? (int?)b[8] : null;
            b=Query(0,0x87,3,p);
            int sleep=b==null ? 0 : Word(b,8);
            state["sleep"]=sleep==65535 || (sleep>=15 && sleep<=1800) ? (int?)sleep : null;
            b=Query(1,0x8f,1);
            state["lod07"]=b!=null && b[7]==2;
            b=Query(1,0x88,2,p);
            state["lod"]=b==null ? (decimal?)null : b[8]==135 ? 0.7m :
                         b[8]==1 || b[8]==2 ? (decimal?)b[8] : null;
            state["sync"]=Flag(p,0x89);
            state["angle"]=Flag(p,0x84);
            state["ripple"]=Flag(p,0x8a);
            var buttons=new Map();
            foreach (var id in ButtonIds) buttons[id.Key]=Binding(p,id.Value);
            state["buttons"]=buttons;
            Map fn=null;
            if(knownMouseFw==LayerFirmware){
                fn=new Map();
                foreach(var id in ButtonIds)fn[id.Key]=Binding(p,id.Value,1);
                if(fn.Values.Any(value=>value==null))fn=null;
            }
            state["fnButtons"]=fn;
            Check(Profile()==activeProfile, "Профиль сменился во время чтения. Обновите показания.");
            return state;
        }

        bool? Flag(byte p, byte cmd)
        {
            var r=Query(1,cmd,2,p);
            return r!=null && r[8]<=1 ? (bool?)(r[8]==1) : null;
        }

        internal void Apply(Map patch, int original)
        {
            Check(!link.Wired || !patch.ContainsKey("receiverLed"),
                  "Для настройки индикатора приёмника подключите мышь через 2,4 ГГц.");
            if (link.Wired && patch.ContainsKey("hz"))
                Check((int)patch["hz"]<=1000, "По кабелю поддерживается до 1000 Гц.");
            byte p=(byte)(patch.ContainsKey("profile") ? (int)patch["profile"] : original);
            if (patch.ContainsKey("lod") && (decimal)patch["lod"]==0.7m)
            {
                var sensor=Query(1,0x8f,1);
                Check(sensor!=null && sensor[7]==2, "Сенсор не подтвердил высоту 0,7 мм.");
            }
            if (patch.ContainsKey("dpi") || patch.ContainsKey("stage"))
            {
                int[] dpi = patch.ContainsKey("dpi") ? (int[])patch["dpi"] : DecodeDpi(Query(1,0x81,10,p,6));
                byte[] active=patch.ContainsKey("stage") ? null : Query(1,0x82,2,p);
                int stage=patch.ContainsKey("stage") ? (int)patch["stage"] : active==null ? 0 : active[8];
                Check(dpi!=null && stage>=1 && stage<=dpi.Length, "Укажите активную ступень из нового списка DPI.");
            }
            if (p!=original)
            {
                Write(0,5,p);
                Check(Profile()==p, "Не удалось переключить профиль.");
            }
            if (patch.Count==1 && patch.ContainsKey("profile")) return;

            // Read first, skip identical values, refuse to overwrite unverifiable settings.
            Map before=Snapshot();
            Check((int)before["profile"]==p, "Профиль сменился. Запись остановлена.");
            foreach (var entry in patch)
                if (entry.Key!="previous" && entry.Key!="previousFn")
                    Check(before[entry.Key]!=null, "Не удалось прочитать «"+entry.Key+"». Запись остановлена.");
            if(patch.ContainsKey("dpi")&&!patch.ContainsKey("dpiY")){
                Check(Same(before,"dpiY",before["dpi"]), "Раздельные оси. Укажите обе таблицы DPI.");
                patch["dpiY"]=patch["dpi"];
            }
            // Simulate each bank before any writes. Confirm referenced slots
            // on the same connection. Never issue a macro storage command here.
            bool needsTwo=patch.ContainsKey("fnButtons");
            foreach(string k in new[]{"fnButtons","buttons"})
            {
                if(!patch.ContainsKey(k))continue;
                string prev=k=="buttons"?"previous":"previousFn";
                var simulated=new Map((Map)before[k]);
                if(patch.ContainsKey(prev))
                    foreach(var old in (Map)patch[prev])
                        Check(Same(simulated,old.Key,old.Value),"Назначение кнопки изменилось. Обновите показания.");
                foreach(var change in ((Map)patch[k]).OrderBy(i=>Equals(i.Value,"fn")?1:0))
                {
                    string old=simulated[change.Key] as string;
                    string value=(string)change.Value;
                    Check(old!=null,"Не удалось прочитать назначение кнопки.");
                    if(old==value)continue;
                    if(LayerAction(value) || LayerAction(old) || IsMacro(value))needsTwo=true;
                    simulated[change.Key]=value;
                    if(old=="left" || old=="right")
                        Check(simulated.ContainsValue(old),"Сначала назначьте основной щелчок на другую кнопку.");
                }
            }
            if(needsTwo)
            {
                Check(before["fnButtons"] is Map && SupportsLayers(),"Прочитайте оба слоя R5 Ultra 00.00.12.00 перед записью.");
                foreach(string k in new[]{"buttons","fnButtons"}) {
                    var all=(Map)before[k];
                    Check(all.Values.All(x=>x!=null && !Equals(x,"custom")) &&
                          Equals(all["left"],"left") && Equals(all["right"],"right"),
                          "Неизвестные назначения или изменённые ЛКМ и ПКМ. Проверьте оба слоя.");
                    if(!patch.ContainsKey(k))continue;
                    foreach(var change in (Map)patch[k]){
                        string v=(string)change.Value;
                        if(IsMacro(v) && !Same(all,change.Key,v))
                            MacroMemory.VerifyBinding(link,p,change.Key,ActionData(v)[2]);
                    }
                }
                Check(Profile()==p,"Профиль изменился до сохранения кнопок.");
            }

            // DPI table always precedes stage selection, independent of JSON property order.
            foreach (string key in new[]{"dpi","stage","dpiColors","receiverLed","hz","debounce","sleep","lod","sync","angle","ripple","fnButtons","buttons"})
            {
                object v;
                if (!patch.TryGetValue(key,out v)) continue;
                bool tableChanged=patch.ContainsKey("dpi")&&(!Same(before,"dpi",patch["dpi"])||!Same(before,"dpiY",patch["dpiY"]));
                if(Same(before,key,v)&&!((key=="stage"||key=="dpi")&&tableChanged))continue;
                switch (key)
                {
                    case "dpi":
                        int[] values=(int[])v,vertical=(int[])patch["dpiY"];
                        var data=new byte[2+4*values.Length];
                        data[0]=p; data[1]=(byte)values.Length;
                        for (int i=0;i<values.Length;i++)
                        {
                            data[2+i*4]=(byte)(values[i]>>8); data[4+i*4]=(byte)(vertical[i]>>8);
                            data[3+i*4]=(byte)(values[i]&255); data[5+i*4]=(byte)(vertical[i]&255);
                        }
                        Write(1,1,data);
                        break;
                    case "stage": Write(1,2,p,(byte)(int)v); break;
                    case "dpiColors":
                        int[] palette=(int[])v;
                        var rgb=new byte[19]; rgb[0]=p;
                        for(int i=0;i<6;i++)
                        {
                            rgb[1+3*i]=(byte)(palette[i]>>16);
                            rgb[2+3*i]=(byte)((palette[i]>>8)&255);
                            rgb[3+3*i]=(byte)(palette[i]&255);
                        }
                        Check(Profile()==p,"Профиль сменился. Запись цвета остановлена.");
                        Write(2,1,rgb);
                        break;
                    case "receiverLed":
                        Check(Profile()==p,"Профиль сменился. Запись индикатора остановлена.");
                        WriteTarget(0,2,4,p,(byte)((bool)v ? 1 : 0));
                        break;
                    case "hz": Write(1,0,p,Rates[(int)v]); break;
                    case "debounce": Write(0,8,p,(byte)(int)v); break;
                    case "sleep": Write(0,7,p,(byte)((int)v>>8),(byte)((int)v&255)); break;
                    case "lod": Write(1,8,p,(byte)((decimal)v==0.7m ? 135 : (int)(decimal)v)); break;
                    case "sync": Write(1,9,p,(byte)((bool)v ? 1 : 0)); break;
                    case "angle": Write(1,4,p,(byte)((bool)v ? 1 : 0)); break;
                    case "ripple": Write(1,10,p,(byte)((bool)v ? 1 : 0)); break;
                    case "fnButtons": case "buttons":
                        byte layer=(byte)(key=="buttons"?0:1);
                        // Verify destinations on Fn before replacing the primary bindings.
                        // Activate the modifier last.
                        foreach (var item in ((Map)v).OrderBy(i=>Equals(i.Value,"fn")?1:0))
                        {
                            if (Same((Map)before[key],item.Key,item.Value)) continue;
                            byte id=ButtonIds[item.Key];
                            Check(Binding(p,id,layer)==(string)((Map)before[key])[item.Key] &&
                                  Profile()==p,"Профиль или кнопка изменились. Обновите показания.");
                            Assign(p,item.Key,ActionData((string)item.Value),layer);
                            Check(Binding(p,id,layer)==(string)item.Value,
                                  "Мышь не подтвердила назначение. Дальнейшая запись остановлена.");
                            if(needsTwo){
                                string other=layer==1?"buttons":"fnButtons";
                                object mirror=((Map)before[other])[item.Key];
                                if(layer==0 && patch.ContainsKey(other) && ((Map)patch[other]).ContainsKey(item.Key))
                                    mirror=((Map)patch[other])[item.Key];
                                Check(Equals(Binding(p,id,(byte)(1-layer)),mirror),
                                      "Изменился другой слой. Проверьте назначения мыши.");
                            }
                        }
                        break;
                }
            }
        }
    }

    sealed class Native : ILink
    {
        readonly SafeFileHandle handle;
        public bool Wired {get; private set;}
        Native(SafeFileHandle h, bool wired) { handle=h; Wired=wired; }
        public void Dispose() { handle.Dispose(); }

        [StructLayout(LayoutKind.Sequential)]
        struct Attributes { public int Size; public ushort Vendor, Product, Version; }
        [StructLayout(LayoutKind.Explicit, Size=64)]
        struct Caps { [FieldOffset(8)] public ushort FeatureReportByteLength; }

        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        static extern uint CM_Get_Device_Interface_List_Size(out uint size, ref Guid cls, string instanceId, uint flags);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        static extern uint CM_Get_Device_Interface_List(ref Guid cls, string instanceId, [Out] char[] paths, uint size, uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint mode,uint attrs,IntPtr template);
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetAttributes(SafeFileHandle file,ref Attributes attr);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetPreparsedData(SafeFileHandle file,out IntPtr data);
        [DllImport("hid.dll")] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data,out Caps caps);
        [DllImport("hid.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_SetFeature(SafeFileHandle file,[In] byte[] bytes,int length);
        [DllImport("hid.dll",SetLastError=true)] [return:MarshalAs(UnmanagedType.U1)]
        static extern bool HidD_GetFeature(SafeFileHandle file,[In,Out] byte[] bytes,int length);

        static string[] Paths()
        {
            Guid hid;
            HidD_GetHidGuid(out hid);
            for (int attempt=0;attempt<3;attempt++)
            {
                uint size;
                if (CM_Get_Device_Interface_List_Size(out size,ref hid,null,0)!=0 || size==0 || size>1048576) break;
                char[] paths=new char[size];
                if (CM_Get_Device_Interface_List(ref hid,null,paths,size,0)==0)
                    return new string(paths).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
            }
            throw new IOException("Не удалось получить список подключённых HID-устройств.");
        }

        static bool Match(SafeFileHandle h, int pid)
        {
            var a=new Attributes {Size=Marshal.SizeOf(typeof(Attributes))};
            if (h.IsInvalid || !HidD_GetAttributes(h,ref a) || a.Vendor!=0x373E || a.Product!=pid) return false;
            IntPtr data;
            if (!HidD_GetPreparsedData(h,out data)) return false;
            try
            {
                Caps caps;
                return HidP_GetCaps(data,out caps)==0x00110000 && caps.FeatureReportByteLength==65;
            }
            finally { HidD_FreePreparsedData(data); }
        }

        internal static ILink Open()
        {
            string[] paths=Paths();
            // Wired takes precedence if the same mouse is on its cable with the receiver still attached.
            foreach (int pid in new[]{0x0046,0x0047})
            {
                string prefix=@"\\?\hid#vid_373e&pid_"+pid.ToString("x4")+"&mi_02";
                Native found=null;
                bool present=false;
                try
                {
                    foreach (string path in paths)
                    {
                        if (!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
                        present=true;
                        var h=CreateFile(path,0xC0000000,3,IntPtr.Zero,3,0,IntPtr.Zero);
                        try
                        {
                            if (!Match(h,pid)) continue;
                            Check(found==null,"Найдено несколько R5 Ultra. Подключите одно устройство.");
                            found=new Native(h,pid==0x0046);
                            h=null;
                        }
                        finally { if (h!=null) h.Dispose(); }
                    }
                    if (found!=null) return found;
                    if (present) throw new IOException("Интерфейс R5 Ultra недоступен. Закройте штатную программу и переподключите мышь.");
                }
                catch { if (found!=null) found.Dispose(); throw; }
            }
            throw new IOException("Подключите R5 Ultra по USB или через приёмник 2,4 ГГц.");
        }

        public byte[] Exchange(byte[] q)
        {
            if (!HidD_SetFeature(handle,q,q.Length))
                throw new IOException("Не удалось отправить запрос мыши (Windows "+Marshal.GetLastWin32Error()+").");
            // Only poll for the response, never retransmit a write.
            bool memoryWrite=q[5]==4 && q[6]<128;
            for (int retry=0;retry<(memoryWrite ? 11 : 3);retry++)
            {
                Thread.Sleep(memoryWrite && retry>0 ? 200 : 30);
                byte[] r=new byte[65]; r[3]=q[3];
                if (!HidD_GetFeature(handle,r,r.Length))
                    throw new IOException("Не удалось получить ответ мыши (Windows "+Marshal.GetLastWin32Error()+").");
                if (r[5]==q[5] && r[6]==q[6] && r[1]>=0xA1) return r;
            }
            return null;
        }
    }
}
