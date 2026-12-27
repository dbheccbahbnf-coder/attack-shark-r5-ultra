using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

// No HID or UI actions. Simulated replies, staging folder and placeholder shortcuts only.
internal static class SetupTests {
    static int checks;
    static FirmwareSource source;
    static void Check(bool state, string msg) {
        if(!state)throw new Exception(msg);
        checks++;
    }
    sealed class Fake : MouseUpdate.IChannel {
        public int Writes, Checks, Erases, Restarts, Busy, Sent;
        public bool Wrong, Fault, Stale;
        byte[] last;
        public void Send(byte[] packet){
            last=packet;Sent++;
            if(packet[6]==1)Erases++;
            if(packet[6]==2)Writes++;
            if(packet[6]==0x83)Checks++;
            if(packet[6]==4)Restarts++;
        }
        public byte[] Read(){
            if(last[6]==0x80) return new byte[]{0,0xa1,0,2,6,0xb0,0x80,0x37,(byte)(Wrong?0x47:0x46),0xb0,0,2,0,0};
            byte[] r=(byte[])last.Clone();
            r[1]=0xa1;
            if(last[6]==2){
                if(Fault)r[1]=0xb0;
                if(Stale)r[6]=0x80;
                if(Busy>0){Busy--;r[1]=0;}
            }
            if(last[6]==0x83)r[1]=0x02;
            return r;
        }
        public void Dispose(){}
    }
    static void Reject(Action action) {
        try{action();}catch(Exception ex) when(ex is IOException || ex is InvalidDataException || ex is InvalidOperationException){checks++;return;}
        throw new Exception("Expected refusal");
    }
    static void TestTransport(bool stock){
        var plan=new MouseUpdate.Plan(stock,source);
        Action<Fake> run=f=>MouseUpdate.ProgramBoot(f,plan,x=>{},(p,s)=>{},()=>{});
        var good=new Fake{Busy=3};
        run(good);
        Check(good.Erases==1 && good.Writes==4377 && good.Checks==8754 && good.Restarts==1 && good.Sent==13134,"unexpected protocol order/count");
        Check(plan.Write.Last().Skip(40).Take(4).All(b=>b==0xaa),"last packet padding");
        var bad=new Fake{Wrong=true};
        Reject(()=>run(bad));Check(bad.Erases==0,"wrong target erased");
        var changed=new Fake();
        Reject(()=>MouseUpdate.ProgramBoot(changed,plan,x=>{},(p,s)=>{},()=>{throw new InvalidOperationException();}));
        Check(changed.Erases==0,"endpoint changed");
        foreach(var failed in new[]{new Fake{Fault=true},new Fake{Stale=true}}){
            Reject(()=>run(failed));Check(failed.Restarts==0 && failed.Checks==0,"bad ack accepted");
        }
        var original=plan.Write[1];
        plan.Write[1]=plan.Write[0];
        var duplicate=new Fake();
        Reject(()=>run(duplicate));Check(duplicate.Erases==0,"duplicate packet");
        plan.Write[1]=original;
        plan.Write[0][12]^=1;
        var corrupt=new Fake();
        Reject(()=>run(corrupt));Check(corrupt.Erases==0,"corrupt plan");
    }
    static void CheckHex(string path,string temp,byte[] expected){
        byte[] raw=File.ReadAllBytes(path);
        int fetches=0;
        Func<Task<byte[]>> download=()=>{fetches++;return Task.FromResult(raw);};
        Func<FirmwareSource> prepare=()=>FirmwareSource.Prepare(temp,download).GetAwaiter().GetResult();
        Check(prepare().Fade.SequenceEqual(expected) && fetches==1,"downloaded HEX");
        var local=Path.Combine(temp,FirmwareSource.LocalName);
        File.WriteAllBytes(local,raw);
        Check(prepare().Fade.SequenceEqual(expected) && fetches==1,"offline HEX");
        raw[300]^=1;
        File.WriteAllBytes(local,raw);
        Reject(()=>prepare());
        File.WriteAllBytes(local,new byte[0]);
        Reject(()=>prepare());
        Check(fetches==1,"invalid local HEX fell back to internet");
        File.Delete(local);
        Reject(()=>prepare());
        Check(fetches==2,"corrupted download");
    }
    [STAThread] static void Main(string[] args){
        try{
            ProInstall.Verify();
            var stock=File.ReadAllBytes(args[0]);
            var expected=File.ReadAllBytes(args[1]);
            var delta=FirmwareSource.Changes();
            source=FirmwareSource.Apply(stock,delta);
            Check(source.Fade.SequenceEqual(expected),"changed bytes");
            Check(!Assembly.GetExecutingAssembly().GetManifestResourceNames().Any(n=>n.EndsWith(".bin")||n.EndsWith(".hex")),"unexpected full firmware");
            Reject(()=>FirmwareSource.Apply(stock,null));
            Reject(()=>FirmwareSource.Apply(stock,delta.Skip(1).ToArray()));
            var bad=(byte[])delta.Clone();
            Array.Copy(delta,0,bad,5,4);
            Reject(()=>FirmwareSource.Apply(stock,bad));
            bad=(byte[])delta.Clone();bad[4]^=1;
            Reject(()=>FirmwareSource.Apply(stock,bad));
            var other=(byte[])stock.Clone();other[200]^=1;
            Reject(()=>FirmwareSource.Apply(other,delta));
            Reject(()=>MouseUpdate.Verify(expected,expected));
            TestTransport(true);TestTransport(false);
            var temp=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Sandbox-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            if(args.Length>2 && !string.IsNullOrWhiteSpace(args[2]))CheckHex(args[2],temp,expected);
            var t=new ProInstall.Target(Path.Combine(temp,"APP"),Path.Combine(temp,"start.lnk"),Path.Combine(temp,"desktop.lnk"),
                (file,exe)=>File.WriteAllText(file,exe));
            ProInstall.InstallTo(t,true);
            Check(File.Exists(t.StartFile) && File.Exists(t.DesktopFile),"shortcuts");
            Check(File.Exists(t.At("docs/SETUP.md")) && File.Exists(t.At("demo/hs2.html")),"missing docs");
            ProInstall.InstallTo(t,true);
            string demo=t.At("demo/hs2.html");
            File.AppendAllText(demo,"custom");
            Reject(()=>ProInstall.InstallTo(t,false));
            ProInstall.RemoveFrom(t);
            Check(!File.Exists(t.StartFile) && File.Exists(demo),"preserve local edits");
            File.Delete(demo);
            Directory.Delete(Path.GetDirectoryName(demo));Directory.Delete(t.Root);Directory.Delete(temp);
            Console.WriteLine("PASS {0} checks including both packet streams, stale responses, guard, backup-safe installation. No hardware.",checks);
        } catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=1;}
    }
}
