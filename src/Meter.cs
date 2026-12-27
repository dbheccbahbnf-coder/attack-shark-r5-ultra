using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Reflection;
using System.Text;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly:AssemblyTitle("R5 Meter · Тест повторов")]
[assembly:AssemblyVersion("5.7.3.0")]
[assembly:AssemblyFileVersion("5.7.3.0")]
// Standalone reader. This target links neither MouseHardware nor MacroMemory.
internal sealed class MeterWindow:Form {
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    readonly PulseInput meter=new PulseInput();
    readonly Timer sample=new Timer{Interval=120};
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly WebView2 web=new WebView2();
    [STAThread] static void Main(){
        try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MeterWindow());
    }
    void Publish(){
        var status=meter.Snapshot();
        if(!meter.Active)sample.Stop();
        web.CoreWebView2.PostWebMessageAsJson(json.Serialize(status));
    }
    MeterWindow(){
        Text="R5 ULTRA  /  Тест повторов  5.7.3";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(1040,700);MinimumSize=new Size(710,480);
        BackColor=Color.FromArgb(13,16,21);web.DefaultBackgroundColor=BackColor;
        web.Dock=DockStyle.Fill;Controls.Add(web);
        sample.Tick+=(s,e)=>Publish();
        FormClosed+=(s,e)=>{sample.Stop();meter.Dispose();sample.Dispose();};
        Shown+=async (s,e)=>{
          try{
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"R5UltraPro","MeterWeb");
            var env=await CoreWebView2Environment.CreateAsync(null,dir);
            if(IsDisposed)return;
            await web.EnsureCoreWebView2Async(env);
            if(IsDisposed)return;
            var core=web.CoreWebView2;
            core.Settings.AreDevToolsEnabled=false;
            core.Settings.AreBrowserAcceleratorKeysEnabled=false;
            core.Settings.IsStatusBarEnabled=false;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.AreDefaultContextMenusEnabled=false;
            core.Settings.IsZoomControlEnabled=false;
            core.NewWindowRequested+=(a,b)=>b.Handled=true;
            core.PermissionRequested+=(a,b)=>b.State=CoreWebView2PermissionState.Deny;
            bool loaded=false;
            core.NavigationStarting+=(a,b)=>{if(loaded || !(b.Uri=="about:blank"||b.Uri.StartsWith("data:text/html",StringComparison.OrdinalIgnoreCase)))b.Cancel=true;};
            core.NavigationCompleted+=(a,b)=>loaded=true;
            core.WebMessageReceived+=(a,b)=>{
                if(IsDisposed)return;
                string op=b.TryGetWebMessageAsString();
                if(op=="pulseStart"&&!meter.Active){meter.Start(Handle);sample.Start();}
                else if(op=="pulseStop")meter.Stop();
                else return;
                Publish();
            };
            using(var r=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("meter.html"),Encoding.UTF8))
                web.NavigateToString(r.ReadToEnd());
          }catch(Exception ex){
            if(!IsDisposed){MessageBox.Show("Не удалось открыть тест. "+ex.Message,Text);Close();}
          }
        };
    }
}