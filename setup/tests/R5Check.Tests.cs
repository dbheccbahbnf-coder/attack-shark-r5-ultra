using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

// Only fake paths and BankMock. A real device must never be enumerated or opened here.
static class R5CheckTests
{
    static int checks;
    static void Check(bool state, string why)
    {
        checks++;
        if (!state) throw new Exception(why);
    }

    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidOperationException || ex is InvalidDataException)
        {
            Check(ex.Message.Contains(message), "Unexpected failure: " + ex.Message);
            return;
        }
        throw new Exception("Expected rejection: " + message);
    }
    static R5Check.Caps Cap(ushort page, ushort usage, ushort length = 65) =>
        new R5Check.Caps { Page = page, Usage = usage, FeatureBytes = length };
    static void DeviceChecks()
    {
        const string prefix = @"\\?\hid#vid_373e&pid_";
        const string info = prefix + "0046&mi_02#cfg";
        const string app = prefix + "0046&mi_04#app";
        const string loader = prefix + "B046#boot";
        const string radio = prefix + "0047&mi_02#radio";
        const string radioBoot = prefix + "b047#radio";
        var caps = new Dictionary<string, R5Check.Caps>
        {
            { info, Cap(0xffa0,1) }, { app, Cap(0xffff,0) }, { loader, Cap(0xffff,0) },
            { info+"2", Cap(0xffa0,1) }, { app+"2", Cap(0xffff,0) },
            { loader+"2", Cap(0xffa1,2) }, { loader+"3", Cap(0xffa2,0) }, { loader+"4", Cap(0xffff,0) }
        };
        string Select(int pid, params string[] paths) => R5Check.SelectPath(pid, paths, k=>caps[k]);
        Check(Select(0x46,app,info,info.ToUpperInvariant())==app, "FFFF transport independent of MI_02");
        Reject(()=>Select(0x47,radio),"PID");
        Reject(()=>Select(0x46,info,app,radioBoot),"приёмник");
        Reject(()=>Select(0x46,radio,info,app),"приёмник");
        Reject(()=>Select(0x46,loader,info,app),"загрузчик");
        Reject(()=>Select(0x46),"не найдена");
        Reject(()=>Select(0x46,info),"FFFF");
        Reject(()=>Select(0x46,app),"FFA0");
        Reject(()=>Select(0x46,info,app,app+"2"),"FFFF");
        Reject(()=>Select(0x46,info,app,info+"2"),"FFA0");
        Reject(()=>Select(0xB046,loader,info),"ещё подключён");
        Check(Select(0xB046,loader,loader+"2")==loader,"boot exact");
        Check(Select(0xB046,loader+"2")==loader+"2","single vendor");
        Reject(()=>Select(0xB046,loader+"2",loader+"3"),"однозначно");
        Reject(()=>Select(0xB046,loader,loader+"4"),"однозначно");
        caps[app]=Cap(0xffff,0,64);
        Reject(()=>Select(0x46,info,app),"65 байт");
        caps[loader]=Cap(1,2);
        Reject(()=>Select(0xB046,loader),"однозначно");
    }

    static void Main()
    {
        DeviceChecks();
        var bank = new BankMock { Wired=true };
        var path = "fake";
        var other = new BankMock { Wired=true, Profile=3 };
        var radio = new BankMock();
        var usb = new R5Check.Connection(()=>path,()=>bank,()=>{});
        var testDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(testDir);
        string file = Path.Combine(testDir,"fake.r5backup"), notSaved=Path.Combine(testDir,"other.r5backup");
        string radioFile = Path.Combine(testDir,"radio.r5backup");
        try
        {
            Check(usb.Inspect().Contains("00.00.12.00"),"identification");
            Check(usb.CheckReady()==1,"active profile");
            var blocked = new R5Check.Connection(()=>path,()=>bank,()=>{throw new InvalidOperationException("DriverCore");});
            Check(blocked.Inspect().Contains("DriverCore"), "reason");
            Reject(()=>blocked.CheckReady(),"DriverCore");
            Reject(()=>blocked.Backup(file),"DriverCore");
            var wrong = new R5Check.Connection(()=>path,()=>radio,()=>{});
            Reject(()=>wrong.Backup(file),"приёмник");
            Check(radio.ReadCount==0,"no probe on radio");
            bank.MouseVersion[2]=11;
            Check(usb.Inspect().Contains("00.00.11.00"),"wrong firmware");
            Reject(()=>usb.CheckReady(),"00.00.11.00");
            Reject(()=>usb.Backup(file),"00.00.11.00");
            bank.MouseVersion[2]=12;
            Reject(()=>usb.Backup("test.txt"),".r5backup");
            var ro = new R5Check.ReadOnly(bank);
            Reject(()=>ro.Exchange(MouseHardware.Frame(0,0x05,1,1)),"чтения");
            Reject(()=>ro.Exchange(MouseHardware.Frame(0xB0,0x80,1)),"чтения");
            var q = MouseHardware.Frame(0,0x81,16);
            q[3]=0;
            Reject(()=>ro.Exchange(q),"чтение");
            Check(!File.Exists(file),"no unwanted backup");
            bank.UnknownSlot=6;
            Reject(()=>usb.Backup(file),"Не все номера");
            bank.UnknownSlot=-1;
            int calls=0;
            var changed = new R5Check.Connection(()=>path,()=>++calls==1?bank:other,()=>{});
            Reject(()=>changed.Backup(file),"Два чтения");
            Check(!File.Exists(file),"no inconsistent backup");
            int pathCount=0;
            var hotplug=new R5Check.Connection(()=> (++pathCount).ToString(),()=>bank,()=>{});
            Reject(()=>hotplug.Backup(file),"изменилось");
            int before=bank.LinkReads;
            Check(usb.Backup(file).Contains("макросов 3"),"backup");
            Check(bank.LinkReads-before==96, "two full maps");
            Check(FullArchive.Load(file).wired,"wired only archive");
            var readback=File.ReadAllBytes(file);
            Reject(()=>usb.Backup(file),"уже существует");
            Check(readback.SequenceEqual(File.ReadAllBytes(file)), "no replacement");
            Check(usb.Compare(file).Contains("совпали"),"match");
            FullArchive.Save(radioFile,FullArchive.Capture(()=>radio));
            Reject(()=>usb.Compare(radioFile),"USB");
            bank.Profile=3;
            Reject(()=>usb.Compare(file),"активный профиль");
            bank.Profile=1;
            bank.FnButtons[512+3]=new byte[]{0,0};
            Reject(()=>usb.Compare(file),"профиля 2");
            bank.FnButtons[512+3]=new byte[]{1,1,3};
            bank.Slots[3][3]++;
            Reject(()=>usb.Compare(file),"макросов 3");
            bank.Slots[3][3]--;
            Check(usb.Compare(file).Contains("совпали"),"match again");
            bank.MouseVersion[2]=11;
            Reject(()=>usb.Compare(file),"00.00.11.00");
            bank.MouseVersion[2]=12;
            File.WriteAllBytes(notSaved,new byte[]{1,2,3});
            Reject(()=>usb.Compare(notSaved),"r5backup");
            Check(Directory.GetFiles(testDir).Length==3,"no staging files");
            foreach(var m in new[]{bank,radio,other})
                Check(m.ReadCount > 0,"all synthetic devices exercised");
            Console.WriteLine("PASS {0} checks, {1} simulated USB reads, 0 writes, synthetic data only.",checks,bank.ReadCount);
        }
        finally
        {
            foreach(var name in new[]{file,radioFile,notSaved}) if(File.Exists(name)) File.Delete(name);
            Directory.Delete(testDir);
        }
    }
}
