using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows.Forms;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("R5 Ultra PRO · Установка и прошивка")]
[assembly: AssemblyProduct("R5 Ultra PRO · Независимый проект")]
[assembly: AssemblyVersion("1.14.0.0")]
[assembly: AssemblyFileVersion("1.14.0.0")]
internal sealed class Wizard : Form
{
    static readonly Color Ink=Color.FromArgb(15,18,24), Card=Color.FromArgb(26,31,40),
        Lime=Color.FromArgb(192,250,77), Cyan=Color.FromArgb(105,220,255), Soft=Color.FromArgb(190,201,216),
        Edge=Color.FromArgb(47,56,70), Amber=Color.FromArgb(255,199,112);
    readonly Panel app=new Panel(), device=new Panel();
    readonly Button apps, usb, begin, copy, check, browse, remove;
    readonly CheckBox desktop, risk;
    readonly RadioButton hs, oem;
    readonly ProgressBar bar;
    readonly TextBox details;
    readonly Label state;
    bool busy, attempted;
    string backup, endpoint;
    FirmwareSource images;
    string BackupDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"R5UltraPro","USB-Backups");
    bool Installed => File.Exists(Path.Combine(ProInstall.Folder,".r5-install.manifest"));

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(){
        try{
            SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            // Keep the 1.13 mutex so two generations cannot flash concurrently.
            using(var guard=new Mutex(false,@"Local\R5UltraPro.Setup.113",out bool first)){
                if(!first){ MessageBox.Show("Мастер уже открыт."); return; }
                ProInstall.Verify();
                FirmwareSource.Changes();
                using(var window=new Wizard()) Application.Run(window);
            }
        } catch(Exception e){ MessageBox.Show(e.Message,"R5 Ultra · запуск остановлен",MessageBoxButtons.OK,MessageBoxIcon.Error); }
    }

    static Font Face(float px,bool bold=false) => new Font("Segoe UI",px,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
    static T Add<T>(Control parent,T c,int x,int y,int w,int h) where T:Control {
        c.SetBounds(x,y,w,h);parent.Controls.Add(c);return c;
    }
    static Label Txt(Control p,string s,int x,int y,int w,int h,float sz,Color c,bool bold=false) =>
        Add(p,new Label{Text=s,AutoSize=false,Font=Face(sz,bold),ForeColor=c,TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false},x,y,w,h);
    sealed class WizardButton:Button {
        protected override void OnPaint(PaintEventArgs e){
            if(Enabled){base.OnPaint(e);return;}
            e.Graphics.Clear(Color.FromArgb(36,43,54));
            TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Color.FromArgb(154,165,184),
                TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
        }
    }
    static Button Btn(Control p,string s,int x,int y,int w,int h,bool primary=false) {
        var b=Add(p,new WizardButton{Text=s,FlatStyle=FlatStyle.Flat,BackColor=primary?Lime:Edge,ForeColor=primary?Ink:Color.White,
            UseVisualStyleBackColor=false,Cursor=Cursors.Hand,Font=Face(15,true)},x,y,w,h);
        b.FlatAppearance.BorderSize=0;return b;
    }
    static void Theme(Button b,bool active) {
        b.BackColor=active?Lime:Edge;b.ForeColor=active?Ink:Color.White;
    }
    static Panel Box(Control p,int x,int y,int w,int h)=>Add(p,new Panel{BackColor=Card},x,y,w,h);

    internal Wizard() {
        Text="R5 Ultra    /    Мастер установки 1.14";
        StartPosition=FormStartPosition.CenterScreen;
        AutoScaleMode=AutoScaleMode.None; BackColor=Ink; ForeColor=Color.White;Font=Face(15);
        MaximizeBox=false; FormBorderStyle=FormBorderStyle.FixedSingle;AutoScroll=true;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        ClientSize=new Size(810,626);
        var root=Add(this,new Panel{BackColor=Ink},0,0,810,626);
        Txt(root,"ATTACK SHARK    /    R5 ULTRA",26,11,460,30,17,Soft,true);
        Txt(root,"УСТАНОВЩИК    1.14",614,12,178,28,14,Cyan,true);
        apps=Btn(root,"Программа  ·  PRO 5.7.3",28,52,365,45,true);
        usb=Btn(root,"Прошивка  ·  R5 Ultra 840",403,52,377,45);
        foreach(var p in new[]{app,device}){p.BackColor=Card;Add(root,p,28,109,752,334);}
        Txt(app,"Установить PRO для Windows",21,13,710,43,26,Color.White,true);
        Txt(app,"Настройка мыши и приёмника, счётчик нажатий и резервное копирование.\r\nМожно установить без мыши. Прошивка и назначения кнопок сохранятся.",22,60,705,53,16,Soft);
        Txt(app,"КАТАЛОГ ТЕКУЩЕГО ПОЛЬЗОВАТЕЛЯ",23,124,692,22,12,Cyan,true);
        var folder=Txt(app,ProInstall.Folder,22,145,700,34,15,Color.White);folder.AutoEllipsis=true;
        desktop=Add(app,new CheckBox{Text="Добавить ярлык на рабочий стол",ForeColor=Color.White,Checked=true,Font=Face(15)},25,185,420,32);
        var install=Btn(app,"Установить PRO",24,230,221,47,true);
        browse=Btn(app,"Открыть папку",256,230,192,47);
        remove=Btn(app,"Удалить PRO",551,230,173,47);
        Txt(app,"В меню «Пуск» появится ярлык R5 Ultra PRO 5.7.3. Автозапуск не меняется.",22,288,710,31,14,Soft);

        Txt(device,"Прошивка по USB",21,10,480,38,25,Color.White,true);
        Txt(device,"ТОЛЬКО  840    /    00.00.12.00",492,15,250,30,14,Cyan,true);
        Txt(device,"Отключите приёмник. Подключите R5 кабелем прямо к ПК. Закройте PRO,\r\nDriverCore и вкладки веб-драйвера. Не меняйте подключение до завершения.",22,51,718,51,16,Soft);
        hs=Add(device,new RadioButton{Text="HS2 Fade   ·   заряд и Fn",ForeColor=Color.White,Font=Face(16,true),Checked=true},25,111,290,31);
        oem=Add(device,new RadioButton{Text="Вернуть заводскую 12.00",ForeColor=Color.White,Font=Face(16,true)},345,111,375,31);
        Txt(device,"У обоих образов один номер. Установка прошивки не настраивает кнопки.",22,146,713,29,14,Soft);
        const string warning="Понимаю риск потери мыши при сбое. Подтверждаю ревизию 840.";
        risk=Add(device,new CheckBox{AccessibleName=warning},25,181,20,33);
        var riskText=Txt(device,warning,45,181,682,33,15,Amber,true);
        riskText.Click+=(s,e)=>{if(risk.Enabled)risk.Checked=!risk.Checked;};
        check=Btn(device,"1    Проверить USB",24,228,213,47);
        copy=Btn(device,"2    Создать копию",247,228,222,47);
        begin=Btn(device,"3    Записать Fade",479,228,249,47,true);
        var backups=Btn(device,"Копии USB",593,286,135,34);
        Txt(device,"Архив содержит настройки и макросы. Загрузчик в него не входит.",21,285,565,34,14,Soft);
        var footer=Box(root,28,455,752,150);
        state=Txt(footer,"",17,6,717,30,16,Cyan,true);
        details=Add(footer,new TextBox{ReadOnly=true,Multiline=true,Font=Face(15),BorderStyle=BorderStyle.None,ForeColor=Soft,
            BackColor=Card,ScrollBars=ScrollBars.Vertical,TabStop=false},20,43,714,83);
        bar=Add(footer,new ProgressBar{Maximum=100,Style=ProgressBarStyle.Continuous},0,143,752,7);
        apps.Click+=(s,e)=>Page(false);usb.Click+=(s,e)=>Page(true);
        risk.CheckedChanged+=(s,e)=>RefreshControls();
        hs.CheckedChanged+=(s,e)=>{risk.Checked=false;RefreshControls();};
        install.Click+=(s,e)=>InstallFiles(false);
        remove.Click+=(s,e)=>InstallFiles(true);
        browse.Click+=(s,e)=>OpenDir(ProInstall.Folder);
        backups.Click+=(s,e)=>OpenDir(BackupDir);
        check.Click+=async(s,e)=>await CheckUsb();
        copy.Click+=async(s,e)=>await Backup();
        begin.Click+=async(s,e)=>await Flash();
        FormClosing+=(s,e)=>{if(busy)e.Cancel=true;};
        FormClosed+=(s,e)=>R5Check.CloseSession();
        Page(false);
        using(var g=CreateGraphics()) {
            float scale=Math.Max(1f,g.DpiX/96f);
            if(scale>1.01f) {
                root.Scale(new SizeF(scale,scale));
                ScaleFonts(root,scale);
                var bounds=Screen.FromControl(this).WorkingArea;
                ClientSize=new Size(Math.Min(bounds.Width-30,root.Width+20),Math.Min(bounds.Height-65,root.Height+5));
            }
        }
    }
    static void ScaleFonts(Control c,float scale) {
        foreach(Control item in c.Controls) {
            if(item.Font.Unit==GraphicsUnit.Pixel)item.Font=Face(item.Font.Size*scale,item.Font.Bold);
            ScaleFonts(item,scale);
        }
    }
    void OpenDir(string path){
        try{
            if(!Directory.Exists(path)){Report("Папка пока не создана","Путь "+path);return;}
            Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
        }catch(Exception e){Report("Не удалось открыть папку",e.Message,true);}
    }
    void Page(bool firmware) {
        app.Visible=!firmware;device.Visible=firmware;
        Theme(usb,firmware);Theme(apps,!firmware);
        ResetCheck();
        if(firmware)Report("Подготовка USB","На шаге 2 после создания копии мастер прочитает original-mouse.hex рядом с EXE\r\nили скачает оригинал из каталога веб-драйвера. Проверит файл и оба образа.\r\nЗапись начнётся только после отдельного подтверждения на шаге 3.");
        else Report("Комплект проверен   ·   Windows x64",ProInstall.WebViewStatus()+"\r\nПосле прошивки выберите «Аккумулятор» → «HS2 Fade». Управление с ПК отключите.\r\nЧтобы настроить Fn, откройте «Кнопки» → «Hypershift одним нажатием».");
    }
    void Report(string title,string text,bool warning=false,int progress=0) {
        state.Text=title;state.ForeColor=warning?Amber:Cyan;
        details.Text=text;details.SelectionStart=0;bar.Value=progress;
    }
    void ResetCheck(){R5Check.CloseSession();images=null;endpoint=null;backup=null;risk.Checked=false;RefreshControls();}
    void RefreshControls(){
        apps.Enabled=usb.Enabled=app.Enabled=device.Enabled=!busy;
        check.Enabled=!attempted;
        copy.Enabled=!attempted && endpoint!=null && backup==null;
        begin.Text=hs.Checked?"3    Записать Fade":"3    Вернуть 12.00";
        risk.Enabled=!attempted && backup!=null && images!=null;
        begin.Enabled=risk.Enabled && risk.Checked && endpoint!=null;
        Theme(begin,begin.Enabled);
        browse.Enabled=remove.Enabled=Installed;
    }
    void Block(bool on){busy=on;RefreshControls();}
    void InstallFiles(bool uninstall) {
        if(uninstall && MessageBox.Show(this,"Удалить неизменённые файлы этой установки и её ярлыки? Настройки и USB-копии останутся.","Удаление PRO",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        try{
            Block(true);
            using(var m=new Mutex(false,@"Local\R5UltraPro.Instance.V1",out bool first)){
                if(!first)throw new IOException("Сначала выйдите из PRO через трей.");
                if(uninstall) ProInstall.Uninstall(); else ProInstall.Install(desktop.Checked);
            }
            Report(uninstall?"Удаление завершено":"PRO установлена", (uninstall?"Личные копии и настройки сохранены.":"Откройте R5 Ultra PRO 5.7.3 из меню «Пуск».\r\n"+ProInstall.WebViewStatus())+
                "\r\n"+ProInstall.LastNotice,false,100);
        }catch(Exception ex){Report("Операция остановлена",ex.Message,true);}
        finally{Block(false);}
    }
    async Task CheckUsb(){
        ResetCheck();Block(true);Report("Проверяю проводное подключение…","Параметры мыши не меняются.");
        try{
            endpoint=await Task.Run(()=>R5Check.OpenSession());
            Report("USB проверен   ·   373E:0046   /   00.00.12.00","Создайте копию настроек. Сохранятся три профиля, обе карты кнопок и макросы. Приёмник не участвует в записи.",false,15);
        }catch(Exception ex){ResetCheck();Report("Проверка USB не пройдена",ex.Message,true);}
        finally{Block(false);}
    }
    async Task Backup() {
        Block(true);Report("Сравниваю два чтения памяти…","Оставьте мышь подключённой. Не нажимайте кнопки.");
        try{
            Directory.CreateDirectory(BackupDir);
            string file=Path.Combine(BackupDir,"R5-840-USB-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".r5backup");
            string msg=await Task.Run(()=>{
                if(endpoint!=R5Check.TransportPath(0x46))throw new IOException("Подключение изменилось.");
                string result=R5Check.Backup(file,endpoint);
                if(endpoint!=R5Check.TransportPath(0x46))throw new IOException("Подключение изменилось.");
                return result;});
            backup=file;
            Report("Копия сохранена   ·   Подготовка образов",file+"\r\nПроверяю оригинал 840 и HS2 Fade. Не отключайте кабель.",false,25);
            images=await Task.Run(async()=>{
                var fw=await FirmwareSource.Prepare(AppDomain.CurrentDomain.BaseDirectory,FirmwareSource.Download).ConfigureAwait(false);
                new MouseUpdate.Plan(false,fw);new MouseUpdate.Plan(true,fw);
                if(endpoint!=R5Check.TransportPath(0x46))throw new IOException("Подключение изменилось.");
                return fw;
            });
            Report("Копия и образы проверены   ·   "+Path.GetFileName(backup),msg+"\r\nВыберите образ и подтвердите ревизию и риск.",false,30);
        }catch(Exception ex){
            bool saved=backup!=null;
            ResetCheck();
            Report(saved?"Копия сохранена   ·   Запись заблокирована":"Копия не подтверждена",ex.Message,true);
        }
        finally{Block(false);}
    }
    async Task Flash() {
        if(!begin.Enabled || attempted || busy || !risk.Checked || backup==null || images==null || endpoint==null)return;
        bool stock=oem.Checked;
        string target=stock?"исходную 00.00.12.00 без HS2":"HS2 Fade с индикацией и переключением Fn";
        if(MessageBox.Show(this,"Записать "+target+" в R5 Ultra 840?\r\n\r\nДля обоих образов версия 00.00.12.00. Это независимый экспериментальный мастер. Восстановление после потери загрузчика не гарантировано.\r\n\r\nКопия настроек: "+backup+"\r\n\r\nНе отключайте кабель и питание компьютера.","Последняя проверка",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        Block(true);attempted=true;
        Report("Повторная проверка","Не отключайте кабель. Дождитесь сообщения о результате.",false,1);
        try{
            var prog=new Progress<Tuple<int,string>>(v=>{if(busy && !IsDisposed){bar.Value=v.Item1;state.Text=v.Item2;}});
            string result=await Task.Run(()=>MouseUpdate.Run(new MouseUpdate.Plan(stock,images),backup,endpoint,
                (i,s)=>((IProgress<Tuple<int,string>>)prog).Report(Tuple.Create(i,s))));
            Report(stock?"Возврат 12.00   ·   мышь на связи":"Установка HS2 Fade   ·   мышь на связи",result+
                "\r\nПолучены подтверждения загрузчика без полного чтения кода. Теперь можно отсоединить кабель и проверить работу на 2,4 ГГц.",false,100);
        }catch(Exception ex){
            Report("Результат не подтверждён",ex.Message+"\r\nСохраните питание, не повторяйте запись автоматически. Архив доступен по кнопке «Копии USB». См. раздел «Если запись прервалась» инструкции.",true);
        }finally{R5Check.CloseSession();images=null;Block(false);}
    }
}
