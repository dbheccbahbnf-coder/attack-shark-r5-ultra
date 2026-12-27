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

    // Each open gets an independent lifetime, even if Windows reuses the
    // same interface path and both simulated devices have identical settings.
    sealed class Attachment : MouseHardware.ILink
    {
        readonly BankMock bank;
        public bool Disconnected, Closed;
        public Attachment(BankMock bank) { this.bank = bank; }
        public bool Wired => bank.Wired;
        public byte[] Exchange(byte[] q)
        {
            if (Closed) throw new Exception("Read after disposal.");
            if (Disconnected) throw new IOException("USB disconnected");
            return bank.Exchange(q);
        }
        public void Dispose() => Closed = true;
    }

    static void SessionChecks(string folder)
    {
        var bank = new BankMock { Wired = true };
        var opened = new List<Attachment>();
        string path = "usbA";
        bool conflict = false;
        int entered = 0;
        Attachment anchor = null;
        Action afterOpen = null;
        Func<MouseHardware.ILink> open = () => {
            var link = new Attachment(bank);
            opened.Add(link);
            afterOpen?.Invoke();
            return link;
        };
        var device = new R5Check.Connection(() => path, open, () => {
            if (conflict) throw new InvalidOperationException("DriverCore");
        });
        var file = Path.Combine(folder, "session.r5backup");
        var other = Path.Combine(folder, "duplicate.r5backup");
        string expected = null;
        Action enter = () => entered++;
        Action start = () => {
            Check(opened.All(h => h.Closed), "prior session released");
            expected = device.OpenSession();
            anchor = opened.Last();
            Check(!anchor.Closed && expected == path, "open session anchor");
        };
        Action prepare = () => {
            start();
            device.Backup(file, expected);
            Check(!anchor.Closed && opened.Count(h => !h.Closed) == 1, "only anchor stays open");
        };
        Action blocked = () => {
            Check(entered == 0 && opened.All(h => h.Closed), "refusal must release links and skip boot entry");
            if (File.Exists(file)) File.Delete(file);
        };
        Action run = () => device.EnterBoot(file, expected, enter);
        try
        {
            Reject(() => device.Backup(file, path), "проверка USB");
            Reject(run, "копии");
            start();
            Reject(run, "копии");
            blocked();
            start();
            anchor.Disconnected = true;
            Reject(() => device.Backup(file, expected), "Исходное USB");
            Check(!File.Exists(file), "no backup of swapped device");
            blocked();
            prepare();
            path = "usbB";
            Reject(run, "изменилось");
            blocked();
            prepare();
            anchor.Disconnected = true;
            Reject(run, "Исходное USB");
            blocked();
            prepare();
            // Unplug during the final double read. New links still reply.
            afterOpen = () => anchor.Disconnected = true;
            Reject(run, "Исходное USB");
            afterOpen = null;
            blocked();
            prepare();
            conflict = true;
            Reject(run, "DriverCore");
            conflict = false;
            blocked();
            prepare();
            File.Copy(file, other);
            Reject(() => device.EnterBoot(other, expected, enter), "копии");
            File.Delete(other);
            blocked();
            prepare();
            bank.Profile = 2;
            Reject(run, "активный профиль");
            bank.Profile = 1;
            blocked();
            prepare();
            bank.Slots[3][3]++;
            Reject(run, "макросов 3");
            bank.Slots[3][3]--;
            blocked();
            prepare();
            bank.MouseVersion[2] = 11;
            Reject(run, "00.00.11.00");
            bank.MouseVersion[2] = 12;
            blocked();
            prepare();
            device.CloseSession();
            Reject(run, "копии");
            blocked();
            prepare();
            Reject(() => device.EnterBoot(file, expected, () => { throw new InvalidOperationException("entry failure"); }), "entry failure");
            Reject(run, "копии");
            blocked();
            prepare();
            bool writeBlocked = false;
            try { using (File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite)) { } }
            catch (IOException) { writeBlocked = true; }
            Check(writeBlocked, "backup locked against replacement");
            int before = bank.LinkReads;
            device.EnterBoot(file, expected.ToUpperInvariant(), () => {
                Check(!anchor.Closed && bank.LinkReads - before == 96, "double read on final check");
                enter();
            });
            Check(entered == 1 && opened.All(h => h.Closed), "one entry, all links released");
            Reject(run, "копии");
            Check(entered == 1, "no reuse of the completed session");
            using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            Check(device.Compare(file).Contains("совпали"), "independent post-reboot comparison");
        }
        finally
        {
            device.CloseSession();
            if (File.Exists(file)) File.Delete(file);
            if (File.Exists(other)) File.Delete(other);
        }
    }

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
            SessionChecks(testDir);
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
