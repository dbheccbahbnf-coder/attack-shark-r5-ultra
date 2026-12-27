using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Collections.Generic;
[assembly:AssemblyTitle("R5 Ultra PRO · Резервная копия")]
[assembly:AssemblyVersion("5.7.3.0")]
[assembly:AssemblyFileVersion("5.7.3.0")]
// Independent reader. Never activates the PRO configuration window, preferences, rules or tray.
internal sealed class QuickBackup:Form
{
    readonly Label state=new Label(), detail=new Label();
    readonly Button cancel=new Button();
    bool stopping;
    sealed class ReadOnly:MouseHardware.ILink
    {
        readonly MouseHardware.ILink raw=MouseHardware.Open();
        public bool Wired=>raw.Wired;
        public void Dispose()=>raw.Dispose();
        public byte[] Exchange(byte[] q){
            if(q.Length!=65||q[6]<128)throw new InvalidOperationException("Доступно только чтение.");
            return raw.Exchange(q);
        }
    }
    static string CaptureFile(string dest,Action<string> progress,Func<bool> cancelRequested)
    {
        Func<MouseHardware.ILink> open=()=>new ReadOnly();
        if(cancelRequested())throw new OperationCanceledException();
        var doc=FullArchive.Capture(open,progress);
        if(cancelRequested())throw new OperationCanceledException();
        progress("Повторная сверка данных");
        var again=FullArchive.Capture(open);
        if(!FullArchive.Same(doc,again))throw new IOException("Настройки изменились во время чтения.");
        if(cancelRequested())throw new OperationCanceledException();
        if(File.Exists(dest))throw new IOException("Файл с этим именем уже существует.");
        FullArchive.Save(dest,doc);
        return "3 профиля · 2 слоя · 48 назначений · макросов "+doc.macros.Length;
    }
    static string DefaultFile()=>Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"R5-Ultra-5.7.3-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".r5backup");
    [STAThread] static int Main(string[] args)
    {
        using(var mutex=new Mutex(true,"Local\\R5UltraPro.QuickBackup.2",out bool first)){
            if(!first)return 2;
            if(args.Length==1&&args[0]=="--wait"){
                // Single bounded local read request. No scheduled tasks, service or startup registration.
                DateTime until=DateTime.UtcNow.AddMinutes(30);
                while(DateTime.UtcNow<until){
                    try{
                        string file=DefaultFile();
                        CaptureFile(file,s=>{},()=>false);
                        return 0;
                    }catch{Thread.Sleep(12000);}
                }
                return 1;
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var win=new QuickBackup())Application.Run(win);
            return 0;
        }
    }
    QuickBackup(){
        Text="R5 ULTRA PRO 5.7.3   /   Резервная копия";
        BackColor=Color.FromArgb(20,23,26);ForeColor=Color.White;
        Font=new Font("Segoe UI",10f);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleDimensions=new SizeF(96,96);AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(570,268);
        var heading=new Label{Text="ATTACK SHARK    /    R5 ULTRA PRO",Font=new Font("Segoe UI",10,FontStyle.Bold),ForeColor=Color.FromArgb(192,250,72)};
        heading.SetBounds(25,21,525,24);
        state.Text="Ожидание мыши";state.Font=new Font("Segoe UI",16,FontStyle.Bold);
        state.SetBounds(25,55,525,37);detail.SetBounds(27,103,515,100);
        detail.ForeColor=Color.FromArgb(198,207,218);
        detail.Text="Подвигайте мышью. В защищённый файл рядом с программой попадут оба слоя всех трёх профилей и макросы. Настройки устройства не изменятся.";
        cancel.Text="Отмена";cancel.SetBounds(411,207,130,38);
        cancel.BackColor=Color.FromArgb(192,250,72);cancel.ForeColor=Color.Black;
        cancel.FlatStyle=FlatStyle.Flat;cancel.FlatAppearance.BorderSize=0;cancel.Click+=(s,e)=>Close();
        FormClosing+=(s,e)=>stopping=true;
        Controls.AddRange(new Control[]{heading,state,detail,cancel});
        Shown+=async (s,e)=>await CopyNow();
    }
    void ShowPhase(string phase){
        if(stopping||IsDisposed)return;
        try{BeginInvoke(new Action(()=>{if(!stopping)state.Text=phase;}));}catch(InvalidOperationException){}
    }
    async Task CopyNow(){
        string path=DefaultFile();
        for(int i=0;i<120&&!stopping;i++){
            try{
                var result=await Task.Run(()=>CaptureFile(path,ShowPhase,()=>stopping));
                if(stopping)return;
                state.Text="Копия сохранена и проверена";detail.Text=result+Environment.NewLine+path;
                cancel.Text="Готово";return;
            }catch(Exception e){
                if(stopping)return;
                state.Text="Ожидание мыши";
                detail.Text=e.Message+" Повтор через 5 секунд. Если мышь спит, подвигайте её. Настройки не изменятся.";
                if(e is UnauthorizedAccessException || e is System.Security.Cryptography.CryptographicException || File.Exists(path)){
                    state.Text="Копия не создана";detail.Text=e.Message+" Выберите другую папку в разделе «Память» основной программы.";cancel.Text="Закрыть";return;
                }
                await Task.Delay(5000);
            }
        }
        if(!stopping){state.Text="Копия не создана";detail.Text="Не удалось полностью считать память. Проверьте подключение и повторите попытку.";cancel.Text="Закрыть";}
    }
}
