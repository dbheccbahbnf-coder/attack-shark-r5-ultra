// Compile with the synthetic SharedBankMock, MouseHardware,
// MacroMemory, MacroCodec and SideSpeed. No live transports or events.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal static class SharedSpeedTests
{
    static int checks;
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static void Check(bool ok,string why)
    {
        checks++;
        if(!ok)throw new Exception(why);
    }

    static SharedBankMock Shared(bool wired)
    {
        var m=new SharedBankMock{Wired=wired,Profile=3};
        m.FnButtons[3*256+5]=new byte[]{17,2,0,2};
        m.FnButtons[3*256+4]=new byte[]{17,2,0,3};
        // A completely full synthetic bank makes accidental allocation obvious.
        for(int i=4;i<=29;i++)m.Slots[i]=new byte[]{16,(byte)i};
        return m;
    }

    static Map[] Run(SharedBankMock m,bool ok=true,int writes=0,params Map[] changes)
    {
        int start=m.Frames.Count;
        var cmd=changes.Length==0?null:json.Serialize(new{guard=3,layer=1,changes});
        var info=(Map)json.DeserializeObject(MacroMemory.Speeds(cmd,()=>m,1));
        Check(m.Invalid==null,"invalid mock request "+m.Invalid);
        Check((bool)info["ok"]==ok,"unexpected response "+json.Serialize(info));
        var mutated=m.Frames.Skip(start).Where(f=>f[6]<128).ToArray();
        Check(mutated.Length==writes,"write count "+mutated.Length);
        Check(mutated.All(f=>f[5]==4 && f[6]==3 && f[13]==8 && f[8]>=2 && f[8]<=3 && f.Skip(9).Take(4).All(b=>b==0) ||
            f[5]==3 && f[6]==0 && f[7]==3 && f[9]==1 && (f[8]==4 || f[8]==5)),"unexpected assignment or allocation");
        Check(m.Slots.Count==29 && m.Profile==3,"slot count/profile");
        return ((object[])info["rows"]).Cast<Map>().ToArray();
    }
    static Map Edit(Map row,int period,int mode=2,int repeat=1)
    {
        return new Map{{"button",row["button"]},{"token",row["token"]},{"kind",row["kind"]},{"id",row["id"]},
            {"mode",mode},{"repeat",repeat},{"period",period},{"hold",period/2},{"turbo",period==0},
            {"sharedCount",row["sharedCount"]}};
    }
    static Map[] Links(Map row) { return ((object[])row["links"]).Cast<Map>().ToArray(); }
    static string Bindings(Dictionary<int,byte[]> keys)
    {
        return string.Join(";",keys.OrderBy(p=>p.Key).Select(p=>p.Key+"="+BitConverter.ToString(p.Value)));
    }
    static void Main()
    {
        foreach(bool wired in new[]{true,false})
        {
            var m=Shared(wired);
            var ordinary=Bindings(m.Buttons);
            var fn=Bindings(m.FnButtons);
            var start=Run(m);
            foreach(var r in start)
            {
                var refs=Links(r);
                Check((int)r["sharedCount"]==2 && refs.Length==2,"shared count");
                Check(refs.All(x=>x["button"].Equals(r["button"]) && (string)x["binding"]=="macro:"+r["id"]+":2:1"),
                    "link mode");
                Check(refs.Any(x=>(int)x["profile"]==1 && (int)x["layer"]==0) &&
                    refs.Any(x=>(int)x["profile"]==3 && (int)x["layer"]==1),"link profile/layer");
                var absent=Edit(r,60); absent.Remove("sharedCount");
                Run(m,false,0,absent);
                foreach(object count in new object[]{0,1,3,25,"2",true,null})
                    Run(m,false,0,new Map(Edit(r,60)){["sharedCount"]=count});
                Run(m,false,0,Edit(r,80,0));
            }
            Run(m,false,0,Edit(start[0],60),new Map(Edit(start[1],40)){["sharedCount"]=3});
            var sliders=Run(m,true,2,Edit(start[0],10),Edit(start[1],67));
            Check(Bindings(m.Buttons)==ordinary && Bindings(m.FnButtons)==fn,"speed changed bindings");
            Check(m.Slots[2][3]==5 && m.Slots[3][3]==33 && m.Slots[3][7]==34,"one edit for each shared number");
            var toggle=Run(m,true,1,Edit(sliders[0],10,3));
            Check(m.Writes.Count==3 && m.Frames.Last(x=>x[6]<128)[5]==3,"mode-only writes");
            Check((string)toggle[0]["binding"]=="macro:2:3:1" && Bindings(m.Buttons)==ordinary,"toggle scope");
            var again=Run(m);
            Check(again[0]["token"].Equals(toggle[0]["token"]) && !toggle[0]["token"].Equals(sliders[0]["token"]),"refresh");
            Run(m,false,0,Edit(sliders[0],60));
            Run(m,true,0,Edit(again[0],10,3));
            var burst=Run(m,true,2,Edit(again[0],0,1,7));
            Check((string)burst[0]["binding"]=="macro:2:1:7" && Bindings(m.Buttons)==ordinary,"burst scope");
            Run(m,true,1,Edit(burst[0],0));
            Check(Bindings(m.FnButtons)==fn && Bindings(m.Buttons)==ordinary,"mode restore");
        }
        foreach(var mutate in new Action<SharedBankMock>[]{
            m=>m.Buttons[261]=new byte[]{18,2,0,2},
            m=>{m.Buttons[261]=new byte[]{1,1,5};m.Buttons[515]=new byte[]{17,2,0,2};},
            m=>m.FnButtons[516]=new byte[]{17,2,0,2},
            m=>m.Slots[2][3]++,
            m=>m.Wired=true,
            m=>m.FnButtons.Remove(516)
        })
        {
            var m=Shared(false);
            var rows=Run(m);
            mutate(m);
            Run(m,false,0,Edit(rows[1],25),Edit(rows[0],15));
        }
        foreach(var mutate in new Action<SharedBankMock>[]{
            m=>m.Buttons[261]=new byte[]{18,2,0,2},
            m=>m.FnButtons[515]=new byte[]{1,1,4},
            m=>m.Slots[2][7]++
        })
        {
            var m=Shared(false);
            var rows=Run(m);
            m.BeforeExchange=(bank,frame)=>{if(bank.Writes.Count>0){bank.BeforeExchange=null;mutate(bank);}};
            Run(m,false,1,Edit(rows[0],65,3));
        }
        {
            var m=Shared(false);
            m.FnButtons[772]=new byte[]{17,2,0,2};
            var rows=Run(m);
            Check(rows.All(r=>(int)r["sharedCount"]==3),"same-layer count");
            Run(m,false,0,Edit(rows[0],30),Edit(rows[1],20));
            Run(m,false,0,Edit(rows[0],30),new Map(Edit(rows[1],30)){["hold"]=4});
            var updated=Run(m,true,3,Edit(rows[0],30,1,5),Edit(rows[1],30,3));
            Check(m.Frames.Count(f=>f[5]==4 && f[6]==3)==1,"one common slot");
            Check((int)updated[0]["repeat"]==5 && (int)updated[1]["mode"]==3,"two local modes");
            var one=Run(m,true,1,Edit(updated[0],30,2));
            Check(!updated[1]["token"].Equals(one[1]["token"]),"sibling revision invalidation");
            Run(m,false,0,Edit(updated[1],30,2));
            Run(m,true,1,Edit(one[1],80,3));
        }
        Console.WriteLine("PASS {0} checks. Shared side speed, mock only.",checks);
    }
}
