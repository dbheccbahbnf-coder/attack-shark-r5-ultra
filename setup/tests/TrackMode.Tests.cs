using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Map = System.Collections.Generic.Dictionary<string, object>;

// Offline fixture with independent, literal Windows Feature report bytes.
internal static class TrackModeTests
{
    static int checks;
    static void Expect(bool value, string condition)
    {
        checks++;
        if (!value) throw new Exception("Test failed: "+condition);
    }

    sealed class Link : MouseHardware.ILink
    {
        public bool Wired { get; set; }
        internal byte Active=1, Sensor=2, Version=12;
        internal byte[] Values={0,0,1,0};
        internal readonly List<byte[]> Requests=new List<byte[]>();
        internal Func<byte[],byte[]> Reply=x=>x;
        internal bool Disposed, Suppress;
        internal int Writes, Reads, ProfileReads;

        public byte[] Exchange(byte[] q)
        {
            if (Disposed || q.Length!=65 || q[0]!=0 || q[1]!=0 || q[2]!=0 || q[3]!=2 ||
                q.Skip(9).Any(b=>b!=0))
                throw new IOException("Unexpected report format");
            Requests.Add((byte[])q.Clone());
            byte[] r=(byte[])q.Clone();
            r[1]=0xa1;
            switch ((q[5]<<8)|q[6])
            {
                case 0x85:
                    if(q[4]!=1||q[7]!=0||q[8]!=0)throw new IOException("Profile");
                    ProfileReads++;
                    r[7]=Active;
                    break;
                case 0x81:
                    if(q[4]!=16||q[7]!=0||q[8]!=0)throw new IOException("FW");
                    r[9]=Version;
                    break;
                case 0x18f:
                    if(q[4]!=1||q[7]!=0||q[8]!=0)throw new IOException("Sensor");
                    r[7]=Sensor;
                    break;
                case 0x193:
                    if(q[4]!=2||q[7]<1||q[7]>3||q[8]!=0)throw new IOException("Read");
                    Reads++;
                    r[8]=Values[q[7]];
                    break;
                case 0x113:
                    Writes++;
                    if(q[4]!=2||q[7]<1||q[7]>3||q[8]>1)throw new IOException("Write");
                    if(!Suppress)Values[q[7]]=q[8];
                    break;
                default: throw new IOException("Unrelated command");
            }
            return Reply(r);
        }

        public void Dispose() { Disposed=true; }
    }

    static Map Run(Link l, bool? from=null, bool? to=null, int profile=1, bool? wired=null)
    {
        var m=MouseHardware.RunTrackMode(profile,wired??l.Wired,from,to,()=>l);
        Expect(l.Disposed,"closed handle");
        Expect((int)m["profile"]==profile && (bool)m["wired"]==(wired??l.Wired),"result context");
        Expect(l.Requests.All(x=>x[6]>=128 || (x[5]==1 && x[6]==0x13 && x[7]==profile)),"only target command");
        return m;
    }

    static void Rejected(Link l,int writes=0, bool? wired=null)
    {
        var m=Run(l,false,true,1,wired);
        Expect(!(bool)m["ok"] && !(bool)m["changed"] && m["trackMode"]==null &&
            !string.IsNullOrEmpty((string)m["error"]),"unknown cannot appear disabled");
        Expect(l.Writes==writes,"expected write count");
        if(writes>0)Expect(((string)m["error"]).Contains("неизвестен"),"warn on uncertain write");
    }

    static void Main()
    {
        foreach(bool wired in new[]{true,false})
        foreach(byte p in new byte[]{1,2,3})
        {
            var l=new Link{Wired=wired, Active=p};
            bool old=l.Values[p]!=0;
            var m=Run(l,null,null,p);
            Expect((bool)m["ok"] && (bool)m["trackMode"]==old && !(bool)m["changed"] &&
                l.Reads==1 && l.Writes==0 && l.ProfileReads==2,"read each profile");
            l=new Link{Wired=wired, Active=p};
            byte[] expected=(byte[])l.Values.Clone();
            expected[p]^=1;
            m=Run(l,old,!old,p);
            Expect((bool)m["ok"] && (bool)m["trackMode"]==!old && (bool)m["changed"] &&
                l.Reads==2 && l.Writes==1 && l.ProfileReads==3 && expected.SequenceEqual(l.Values),
                "read, guarded write, read back");
            Expect(l.Requests.Select(x=>x[6]).SequenceEqual(new byte[]{0x85,0x81,0x8f,0x93,0x85,0x13,0x93,0x85}),
                "no unrelated commands");
            l=new Link{Wired=wired, Active=p};
            m=Run(l,old,old,p);
            Expect((bool)m["ok"] && !(bool)m["changed"] && l.Writes==0,"identical value");
        }
        foreach (int p in new[]{0,4,257})
        {
            int opened=0;
            var m=MouseHardware.RunTrackMode(p,true,false,true,()=>{opened++;return new Link();});
            Expect(!(bool)m["ok"] && opened==0,"invalid profile rejected before open");
        }
        foreach (bool? b in new bool?[]{true,false})
        {
            int opened=0;
            var m=MouseHardware.RunTrackMode(1,true,null,b,()=>{opened++;return new Link();});
            Expect(!(bool)m["ok"] && opened==0,"missing prior value");
        }
        var off=MouseHardware.RunTrackMode(1,false,null,null,()=>{throw new IOException("unplugged");});
        Expect(!(bool)off["ok"] && off["trackMode"]==null,"disconnect");
        Expect((bool)Run(new Link{Sensor=0})["ok"],"OEM model default");
        Rejected(new Link{Sensor=1});
        Rejected(new Link{Sensor=255});
        Rejected(new Link{Version=11});
        Rejected(new Link{Active=2});
        Rejected(new Link{Wired=true},0,false);
        var stale=new Link();
        stale.Values[1]=1;
        Rejected(stale);
        foreach (int index in new[]{0,1,3,4,5,6,7,8})
        {
            var l=new Link();
            l.Reply=r=>{if(r[6]==0x93)r[index]=0xfe;return r;};
            Rejected(l);
        }
        foreach (int index in new[]{0,1,3,5,6})
        {
            var l=new Link();
            l.Reply=r=>{if(r[6]==0x13)r[index]=0xfe;return r;};
            Rejected(l,1);
        }
        var nullRead=new Link();
        nullRead.Reply=r=>r[6]==0x93?null:r;
        Rejected(nullRead);
        var badLength=new Link();
        badLength.Reply=r=>r[6]==0x93?r.Take(8).ToArray():r;
        Rejected(badLength);
        var preChange=new Link();
        preChange.Reply=r=>{if(r[6]==0x93)preChange.Active=2;return r;};
        Rejected(preChange);
        var postChange=new Link();
        postChange.Reply=r=>{if(r[6]==0x13)postChange.Active=3;return r;};
        Rejected(postChange,1);
        var preCable=new Link();
        preCable.Reply=r=>{if(r[6]==0x93)preCable.Wired=true;return r;};
        Rejected(preCable,0,false);
        var postCable=new Link();
        postCable.Reply=r=>{if(r[6]==0x13)postCable.Wired=true;return r;};
        Rejected(postCable,1,false);
        var noAck=new Link();
        noAck.Reply=r=>r[6]==0x13?null:r;
        Rejected(noAck,1);
        var noVerify=new Link();
        noVerify.Reply=r=>r[6]==0x93 && noVerify.Writes>0?null:r;
        Rejected(noVerify,1);
        Rejected(new Link{Suppress=true},1);
        var staleRead=new Link();
        staleRead.Reply=r=>{if(r[6]==0x93 && staleRead.Reads==1)r[7]=2;return r;};
        Expect((bool)Run(staleRead)["ok"] && staleRead.Reads==2,"safe read retry");
        try { MouseHardware.Parse("{\"guard\":1,\"trackMode\":true}");throw new Exception("Apply accepted flag"); }
        catch (InvalidOperationException) { checks++; }
        Console.WriteLine("PASS {0} checks. Mock TrackMode only, no HID.",checks);
    }
}
