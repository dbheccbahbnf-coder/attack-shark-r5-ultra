using System;
using System.Collections.Generic;
using System.Linq;

// In-memory R5 transport shared by the profile, button and global macro tests.
// Inject () => bank. No file handles, HID access, input synthesis or real delays.
internal sealed class SharedBankMock : MouseHardware.ILink
{
    public bool Wired { get; set; }
    public byte Profile = 1;
    public byte[] MouseVersion = { 0, 0, 12, 0 }, ReceiverVersion = { 0, 0, 12, 0 };
    public byte[] Battery = { 0, 53 };
    public byte Sensor = 2;

    // State[profile][group << 8 | query] is the raw payload starting with the profile ID.
    // Example: State[2][0x180][1] = 2 sets the second bank's rate to 500 Hz.
    public readonly Dictionary<int, byte[]>[] State = new Dictionary<int, byte[]>[4];
    // Buttons[profile * 256 + physical ID] = { function, length, ...parameters }.
    public readonly Dictionary<int, byte[]> Buttons = new Dictionary<int, byte[]>();
    public readonly Dictionary<int, byte[]> FnButtons = new Dictionary<int, byte[]>();
    public readonly Dictionary<int, byte[]> Slots = new Dictionary<int, byte[]>();
    public readonly List<string> Writes = new List<string>();
    public readonly List<byte[]> Frames = new List<byte[]>();
    public readonly int[] Queries = new int[30];
    readonly int[] offsets = new int[30];
    public string Invalid { get; private set; }
    public int LinkReads { get; private set; }
    public int DataReads { get; private set; }

    // Write indices are 1-based. FailOn drops the request, IgnoreOn falsely acknowledges
    // it and BadAckOn applies it but returns an error. Read failures persist until cleared.
    public int FailOn = -1, IgnoreOn = -1, BadAckOn = -1, UnknownSlot = -1;
    public int FailReadOp = -1, FailReadProfile = 0;
    public bool AllowInactiveWrites = false;
    public Action<SharedBankMock,byte[]> BeforeExchange = null;

    public SharedBankMock()
    {
        // Data crosses a 51-byte chunk boundary in slot 1. Slots 2 and 3 use the
        // same wire representation as the R5-Click and R5-Space test fixtures.
        Slots[1] = Enumerable.Repeat(new byte[]{2,4,32,20,3,4,32,20},7).SelectMany(x=>x).ToArray();
        Slots[2] = new byte[]{1,1,32,40,1,0,32,40};
        Slots[3] = new byte[]{2,44,32,40,3,44,32,40};
        Seed(1,128,3,0,360,2,1,1,1, new[]{800,2400,3200,5600,8000,42000});
        Seed(2,1,2,4,900,135,0,1,0, new[]{400,800,1600,3200});
        Seed(3,2,1,8,180,1,0,0,1, new[]{600,1200,2400});
        Buttons[1*256+5] = new byte[]{17,2,0,2};
        Buttons[1*256+4] = new byte[]{17,2,0,3};
        Buttons[2*256+4] = new byte[]{4,2,1,6};
        Buttons[2*256+20] = new byte[]{7,1,7};
        Buttons[3*256+16] = new byte[]{5,2,0,233};
        Buttons[3*256+17] = new byte[]{5,2,0,234};
    }

    void Seed(byte p, byte hz, byte stage, byte debounce, int sleep, byte lod,
              byte angle, byte sync, byte ripple, int[] dpi)
    {
        var table = new byte[2+4*dpi.Length];
        table[0]=p; table[1]=(byte)dpi.Length;
        for(int i=0;i<dpi.Length;i++)
        {
            table[2+4*i] = table[4+4*i] = (byte)(dpi[i]>>8);
            table[3+4*i] = table[5+4*i] = (byte)(dpi[i]&255);
        }
        var colors = new byte[19]; colors[0] = p;
        for(int i=1;i<19;i++) colors[i] = (byte)((i*13+p*19)&255);
        State[p] = new Dictionary<int, byte[]> {
            {0x87,new byte[]{p,(byte)(sleep>>8),(byte)(sleep&255)}},
            {0x88,new byte[]{p,debounce}}, {0x180,new byte[]{p,hz}},
            {0x181,table}, {0x182,new byte[]{p,stage}},
            {0x184,new byte[]{p,angle}}, {0x188,new byte[]{p,lod}},
            {0x189,new byte[]{p,sync}}, {0x18A,new byte[]{p,ripple}},
            {0x281,colors}, {0x284,new byte[]{p,(byte)(p&1)}}
        };
        foreach(byte id in new byte[]{1,2,3,4,5,16,17,20})
        {
            Buttons[p*256+id] = id==20 ? new byte[]{7,1,6} : new byte[]{1,1,id};
            FnButtons[p*256+id] = (byte[])Buttons[p*256+id].Clone();
        }
    }

    static void Check(bool ok, string why)
    {
        if(!ok) throw new InvalidOperationException("SharedBankMock: "+why);
    }
    static int Number(byte[] q) { return q[9]<<24 | q[10]<<16 | q[11]<<8 | q[12]; }
    static void Number(byte[] r, int n)
    {
        for(int i=0;i<4;i++)r[9+i]=(byte)((n>>(24-i*8))&255);
    }
    static void Copy(byte[] into, int start, byte[] payload)
    {
        Buffer.BlockCopy(payload,0,into,start,payload.Length);
    }

    public byte[] Exchange(byte[] q)
    {
        try { return Packet(q); }
        catch(Exception ex) { Invalid=ex.Message; throw; }
    }
    byte[] Packet(byte[] q)
    {
        Check(q!=null && q.Length==65 && q[0]==0 && q[1]==0 && q[2]==0 && q[4]<=58,"header");
        Frames.Add((byte[])q.Clone());
        if(BeforeExchange!=null)BeforeExchange(this,q);
        int op=q[5]*256+q[6], id=q[7]*256+q[8], p=q[7], length=q[4];
        bool write=q[6]<128;
        Check(q[3]==2 || (q[3]==0 && !Wired && (op==0x81 || op==0x284 || op==0x204)) || (q[3]==1 && !Wired && op==0x81),"target");
        Check((op!=0x284 && op!=0x204) || q[3]==0,"receiver LED destination");
        var r=(byte[])q.Clone();
        r[1]=0xA1;
        if(write)
        {
            Writes.Add(BitConverter.ToString(q,4,length+3));
            if(Writes.Count==FailOn)return null;
            if(Writes.Count==IgnoreOn)return r;
            if(Writes.Count==BadAckOn)r[1]=0xA3;
        }
        else if(op==FailReadOp && (FailReadProfile==0 || p==FailReadProfile))return null;

        if(q[5]==4)
        {
            Memory(q,r,op,id);
            return r;
        }
        switch(op)
        {
            case 0x81:
                Check(length==16,"version length");
                Copy(r,7,q[3]==2 ? MouseVersion : ReceiverVersion);
                return r;
            case 0x83:
                Check(length==2,"battery length");
                Copy(r,7,Battery);
                return r;
            case 0x85:
                Check(length==1,"profile query");
                r[7]=Profile;
                return r;
            case 0x18F:
                Check(length==1,"sensor query");
                r[7]=Sensor;
                return r;
            case 0x05:
                Check(length==1 && p>=1 && p<=3,"profile switch");
                Profile=(byte)p;
                return r;
        }
        Check(p>=1 && p<=3 && (!write || p==Profile || AllowInactiveWrites),"wrong profile");
        if(op==0x380 || op==0x300)
        {
            Check(q[9]<=1 && new byte[]{1,2,3,4,5,16,17,20}.Contains(q[8]),"button ID or layer");
            var keys=q[9]==0?Buttons:FnButtons;
            if(!write)
            {
                Check(length==15 && q[10]==255 && q[11]==10,"button query");
                LinkReads++;
                byte[] action;
                if(keys.TryGetValue(id,out action))Copy(r,10,action);
                else r[1]=0xA3;
            }
            else
            {
                Check(q[8]>2 && q[11]<=5 && length==5+q[11],"button write");
                if(q[10]==9) Check(q[9]==0 && q[8]!=16 && q[8]!=17,"invalid Fn key");
                if(q[10]>=16 && q[10]<=18)
                {
                    Check(q[11]==(q[10]==16?3:2) && (q[10]!=16 || q[14]>0),"macro mode");
                    Check(q[12]==0 && Slots.ContainsKey(q[13]),"link to missing macro");
                }
                keys[id]=q.Skip(10).Take(2+q[11]).ToArray();
            }
            return r;
        }

        int key=op|0x80;
        int expected;
        switch(key)
        {
            case 0x87: expected=3; break;
            case 0x88: case 0x180: case 0x182: case 0x184: case 0x188:
            case 0x189: case 0x18A: case 0x284: expected=2; break;
            case 0x181:
                Check(write ? q[8]>=1 && q[8]<=6 : q[8]==6,"DPI count");
                expected=write ? 2+q[8]*4 : 10;
                break;
            case 0x281: expected=19; break;
            default: throw new InvalidOperationException("SharedBankMock: unknown op 0x"+op.ToString("X"));
        }
        Check(length==expected,"length 0x"+op.ToString("X"));
        if(write)State[p][key]=q.Skip(7).Take(length).ToArray();
        else
        {
            byte[] payload;
            if(State[p].TryGetValue(key,out payload))Copy(r,7,payload);
            else r[1]=0xA3;
        }
        return r;
    }

    void Memory(byte[] q, byte[] r, int op, int id)
    {
        Check(id>=1 && id<=29,"macro ID");
        int n=Number(q), size=q[13];
        switch(op)
        {
            case 0x481:
                Check(q[4]==6 && n==0,"slot query");
                Queries[id]++;
                if(id==UnknownSlot)r[1]=0xA3;
                else if(!Slots.ContainsKey(id))r[1]=0xA2;
                else Number(r,Slots[id].Length);
                break;
            case 0x483: case 0x403:
                Check(size>0 && size<=51 && q[4]==7+size && Slots.ContainsKey(id) &&
                      n>=0 && n<=Slots[id].Length-size,"chunk bounds");
                if(op==0x483)
                {
                    Buffer.BlockCopy(Slots[id],n,r,14,size);
                    DataReads++;
                }
                else
                {
                    // Only a completed, eight-byte slot accepts another entire cycle.
                    // Other sizes and partial chunks must still advance sequentially.
                    bool replace=n==0 && size==8 && Slots[id].Length==8 && offsets[id]==8;
                    Check(replace || n==offsets[id],"unexpected chunk offset");
                    Buffer.BlockCopy(q,14,Slots[id],n,size);
                    offsets[id]=n+size;
                }
                break;
            case 0x401:
                Check(q[4]==6 && n>0 && n<=65536 && !Slots.ContainsKey(id),"invalid allocation");
                Slots.Add(id,new byte[n]);
                offsets[id]=0;
                break;
            case 0x402:
                Check(q[4]==2 && Slots.ContainsKey(id),"delete missing slot");
                Check(!Buttons.Values.Concat(FnButtons.Values).Any(a=>a.Length>=4 && a[0]>=16 && a[0]<=18 &&
                      a[2]==0 && a[3]==id),"deleting linked slot");
                Slots.Remove(id);
                offsets[id]=0;
                break;
            default: throw new InvalidOperationException("SharedBankMock: unknown memory command");
        }
    }
    public void Dispose() { } // Opening a new test session must not erase the bank.
}
