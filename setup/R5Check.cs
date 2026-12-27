using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using Microsoft.Win32.SafeHandles;

// Compile in the same assembly as the PRO 5.7.3 backup library.
// The only settings transport used here is the read-only adapter below.
public static class R5Check
{
    const int Mouse = 0x0046, Boot = 0xB046;
    const string Supported = "00.00.12.00";
    const string Name = "ATTACK SHARK R5 Ultra · USB 373E:0046";
    static readonly Connection Usb = new Connection(() => TransportPath(Mouse), MouseHardware.Open, CheckPrograms);

    // Display text only. Never use a substring of this report to authorize an update.
    public static string Inspect() => Usb.Inspect();
    public static void CheckReady() => Usb.CheckReady();
    public static string Backup(string path) => Usb.Backup(path);
    public static string Compare(string path) => Usb.Compare(path);

    // The setup wizard must use one continuous session, not a series of
    // independent calls to the public inspection/backup API.
    internal static string OpenSession() => Usb.OpenSession();
    internal static void CloseSession() => Usb.CloseSession();
    internal static string Backup(string path, string endpoint) => Usb.Backup(path, endpoint);
    internal static void EnterBoot(string path, string endpoint, Action enter) => Usb.EnterBoot(path, endpoint, enter);

    static void Check(bool ok, string error)
    {
        if (!ok) throw new InvalidOperationException(error);
    }

    static void CheckPrograms()
    {
        foreach (string name in new[] { "DriverCore", "Dorsal", "R5 Ultra Pro", "R5 Backup" })
        {
            var matches = Process.GetProcessesByName(name);
            foreach (var task in matches) task.Dispose();
            Check(matches.Length == 0, "Закройте " + name + ", в том числе в трее, и повторите проверку.");
        }
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Check(!File.Exists(Path.Combine(folder, "R5UltraPro", "DpiLight-original.json")),
            "В PRO осталась временная палитра. Верните исходные цвета DPI в разделе «Аккумулятор» и выйдите из PRO.");
    }

    // The configuration interface used by PRO and the application transport used
    // by the updater are selected independently. Never fall back to radio.
    internal sealed class ReadOnly : MouseHardware.ILink
    {
        readonly MouseHardware.ILink link;
        internal ReadOnly(MouseHardware.ILink raw)
        {
            link = raw;
            if (!raw.Wired)
            {
                raw.Dispose();
                throw new InvalidOperationException("Вместо проводной мыши найден приёмник. Подключите кабель прямо к R5.");
            }
        }
        public bool Wired => link.Wired;
        public void Dispose() => link.Dispose();
        public byte[] Exchange(byte[] q)
        {
            Check(Wired && q != null && q.Length == 65 && q[0] == 0 && q[1] == 0 && q[2] == 0 &&
                  q[3] == 2 && q[4] <= 58, "Разрешено только чтение настроек проводной мыши.");
            switch ((q[5] << 8) | q[6])
            {
                case 0x081: case 0x083: case 0x085: case 0x087: case 0x088:
                case 0x180: case 0x181: case 0x182: case 0x184: case 0x188:
                case 0x189: case 0x18A: case 0x18F: case 0x281: case 0x380:
                case 0x481: case 0x483:
                    return link.Exchange(q);
                default: throw new InvalidOperationException("Запрос отсутствует в списке команд чтения R5.");
            }
        }
    }

    internal sealed class Connection
    {
        readonly Func<string> endpoint;
        readonly Func<MouseHardware.ILink> open;
        readonly Action checkPrograms;
        ReadOnly anchor;
        string checkedPath;
        FileStream archive;
        int backedUpSlot;

        // Test code injects an in-memory bank. The public API always uses Usb.
        internal Connection(Func<string> endpoint, Func<MouseHardware.ILink> open, Action checkPrograms)
        {
            this.endpoint = endpoint;
            this.open = open;
            this.checkPrograms = checkPrograms;
        }

        static string ReadVersion(MouseHardware.ILink device)
        {
            var r = device.Exchange(MouseHardware.Frame(0, 0x81, 16));
            Check(r != null && r.Length == 65 && r[0] == 0 && r[1] == 0xA1 && r[3] == 2 &&
                  r[4] >= 4 && r[4] <= 58 && r[5] == 0 && r[6] == 0x81,
                  Name + ". Мышь не подтвердила версию прошивки.");
            return string.Format(CultureInfo.InvariantCulture, "{0:D2}.{1:D2}.{2:D2}.{3:D2}",
                r[7], r[8], r[9], r[10]);
        }

        static void Compatible(string version)
        {
            Check(version == Supported && MouseHardware.LayerFirmware == Supported,
                Name + ". Обнаружена версия " + version + ". Поддерживается только " + Supported + ".");
        }

        void Recheck(string first)
        {
            Check(string.Equals(first, endpoint(), StringComparison.OrdinalIgnoreCase),
                "Подключение R5 изменилось во время чтения. Повторите проверку.");
            checkPrograms();
        }

        internal int CheckReady()
        {
            lock (MouseHardware.Gate)
            {
                string first = endpoint();
                checkPrograms();
                int slot;
                using (var device = new ReadOnly(open()))
                {
                    Compatible(ReadVersion(device));
                    slot = new MouseHardware.Session(device).Profile();
                }
                Recheck(first);
                return slot;
            }
        }

        internal string Inspect()
        {
            try
            {
                int slot = CheckReady();
                return Name + " · версия " + Supported + " · профиль " + slot +
                    Environment.NewLine + "Подключение подходит для резервного копирования. " +
                    "По этому номеру версии нельзя отличить штатную прошивку от HS1, HS2 или HS2 Fade.";
            }
            catch (Exception ex) { return "Обновление недоступно. " + ex.Message; }
        }

        ReadOnly OpenVerified()
        {
            var device = new ReadOnly(open());
            try { Compatible(ReadVersion(device)); return device; }
            catch { device.Dispose(); throw; }
        }

        // Windows can reuse the same HID path after unplugging a device.
        // Keep the original read-only configuration link alive across all
        // three steps. It must still answer after the final double read.
        // Both native links and the updater channel share read/write access.
        internal string OpenSession()
        {
            lock (MouseHardware.Gate)
            {
                CloseSession();
                try
                {
                    checkedPath = endpoint();
                    checkPrograms();
                    anchor = OpenVerified();
                    new MouseHardware.Session(anchor).Profile();
                    Recheck(checkedPath);
                    return checkedPath;
                }
                catch { CloseSession(); throw; }
            }
        }

        internal void CloseSession()
        {
            lock (MouseHardware.Gate)
            {
                var previous = anchor;
                var file = archive;
                anchor = null;
                archive = null;
                checkedPath = null;
                backedUpSlot = 0;
                try { file?.Dispose(); }
                finally { previous?.Dispose(); }
            }
        }

        void CheckSession(string expected)
        {
            Check(anchor != null && !string.IsNullOrWhiteSpace(expected) &&
                string.Equals(checkedPath, expected, StringComparison.OrdinalIgnoreCase),
                "Нужна новая проверка USB и копия настроек.");
            Recheck(expected);
            int slot;
            try
            {
                Compatible(ReadVersion(anchor));
                slot = new MouseHardware.Session(anchor).Profile();
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException)
            {
                throw new InvalidOperationException("Исходное USB-подключение R5 не подтверждено. Повторите проверку USB. " +
                    ex.Message, ex);
            }
            Check(backedUpSlot == 0 || slot == backedUpSlot, "После копирования изменился активный профиль.");
            Recheck(expected);
        }

        FullArchive.Document ReadTwice()
        {
            string first = endpoint();
            checkPrograms();
            var a = FullArchive.Capture(OpenVerified);
            Recheck(first);
            var b = FullArchive.Capture(OpenVerified);
            Recheck(first);
            Check(FullArchive.Same(a, b), "Два чтения настроек различаются. Не нажимайте кнопки и повторите проверку.");
            return a;
        }

        static string ArchivePath(string path)
        {
            Check(!string.IsNullOrWhiteSpace(path) &&
                string.Equals(Path.GetExtension(path), ".r5backup", StringComparison.OrdinalIgnoreCase),
                "Укажите имя файла с расширением .r5backup.");
            return Path.GetFullPath(path);
        }

        static string Count(FullArchive.Document data) =>
            "3 профиля · 2 слоя · 48 назначений · макросов " + data.macros.Length;

        internal string Backup(string path)
        {
            lock (MouseHardware.Gate)
            {
                return SaveBackup(ArchivePath(path), false);
            }
        }

        internal string Backup(string path, string expected)
        {
            lock (MouseHardware.Gate)
            {
                try
                {
                    CheckSession(expected);
                    Check(archive == null, "Копия уже создана. Для новой копии повторите проверку USB.");
                    string result = SaveBackup(ArchivePath(path), true);
                    CheckSession(expected);
                    return result;
                }
                catch { CloseSession(); throw; }
            }
        }

        string SaveBackup(string path, bool keepOpen)
        {
            Check(!File.Exists(path) && !Directory.Exists(path), "Копия с этим именем уже существует. Выберите другое имя.");
            var data = ReadTwice();
            // FullArchive.Save can replace a destination. Only let it touch a
            // fresh staging name. File.Move fails if the final name is taken.
            string temp = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                FullArchive.Save(temp, data);
                Check(FullArchive.Same(data, FullArchive.Load(temp)), "Проверка записанной копии не пройдена.");
                File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            if (keepOpen)
            {
                // The wizard owns this exact file from the final validation
                // until boot entry. Other readers are allowed, writers and
                // replacement by renaming/deleting are not.
                archive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                Check(FullArchive.Same(data, FullArchive.Load(path)), "Копия изменилась после сохранения.");
                backedUpSlot = data.active;
            }
            return "Копия USB сохранена и проверена. " + Count(data) +
                ". Для открытия нужна эта учётная запись Windows на этом ПК.";
        }

        // Called with the application channel already open. Never reopen the
        // endpoint between the final check and the single Enter command.
        internal void EnterBoot(string path, string expected, Action enter)
        {
            lock (MouseHardware.Gate)
            {
                try
                {
                    Check(enter != null && archive != null && backedUpSlot != 0 &&
                        string.Equals(archive.Name, ArchivePath(path), StringComparison.OrdinalIgnoreCase),
                        "Запись требует подтверждённой копии текущего подключения.");
                    CheckSession(expected);
                    Compare(path);
                    CheckSession(expected);
                    enter();
                }
                finally { CloseSession(); }
            }
        }

        // Report only the affected profiles and slots. No macro contents go to the UI.
        sealed class Differences
        {
            public string[][] differences { get; set; }
            public int[] ids { get; set; }
        }

        static string Changes(FullArchive.Document before, FullArchive.Document after)
        {
            var json = new JavaScriptSerializer();
            var diff = json.Deserialize<Differences>(json.Serialize(FullArchive.CompareHardware(before, after)));
            var parts = new List<string>();
            if (before.active != after.active) parts.Add("активный профиль " + before.active + " → " + after.active);
            for (int i = 0; i < diff.differences.Length; ++i)
                if (diff.differences[i].Length != 0) parts.Add("настройки профиля " + (i + 1));
            if (diff.ids.Length != 0) parts.Add("номера макросов " + string.Join(", ", diff.ids));
            return parts.Count == 0 ? "содержимое архива" : string.Join(", ", parts);
        }

        internal string Compare(string path)
        {
            lock (MouseHardware.Gate)
            {
                var before = FullArchive.Load(ArchivePath(path));
                Check(before.wired && before.receiverFw == null && before.format == FullArchive.Schema,
                    "Для сравнения нужна полная копия обоих слоёв, созданная по USB.");
                Compatible(before.mouseFw);
                var after = ReadTwice();
                if (!FullArchive.Same(before, after))
                    throw new InvalidOperationException("От копии отличаются " + Changes(before, after) +
                        ". Автоматическое восстановление не выполнялось.");
                return "Настройки совпали с копией USB. " + Count(after) + ".";
            }
        }
    }

    // TransportPath is only a descriptor lookup. No feature report is sent here.
    public static string TransportPath(int pid)
    {
        Check(pid == Mouse || pid == Boot, "Разрешены только PID 0046 и B046 проводной R5.");
        try { return SelectPath(pid, Paths(), path => Describe(path, pid)); }
        catch (InvalidOperationException) { throw; }
        catch (Exception ex) { throw new InvalidOperationException("Не удалось проверить HID-интерфейсы R5.", ex); }
    }

    static bool Matches(string path, int pid)
    {
        string prefix = @"\\?\hid#vid_373e&pid_" + pid.ToString("x4", CultureInfo.InvariantCulture);
        return path.Length > prefix.Length && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            (path[prefix.Length] == '&' || path[prefix.Length] == '#');
    }

    internal static string SelectPath(int pid, IEnumerable<string> paths, Func<string, Caps> describe)
    {
        Check(pid == Mouse || pid == Boot, "Неподдерживаемый PID.");
        var all = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Check(!all.Any(p => Matches(p, 0x0047) || Matches(p, 0xB047)),
            "Подключён приёмник R5. Отсоедините его и подключите кабель прямо к мыши.");
        if (pid == Mouse)
            Check(!all.Any(p => Matches(p, Boot)),
                "Обнаружен загрузчик R5 (373E:B046). Чтение настроек и запуск нового обновления заблокированы.");
        else
            Check(!all.Any(p => Matches(p, Mouse)), "Обычный интерфейс R5 ещё подключён. Интерфейс загрузчика не выбран.");
        var found = all.Where(p => Matches(p, pid)).Select(p => new { Path = p, Info = describe(p) }).ToArray();
        Check(found.Length > 0, pid == Mouse ? "Проводная R5 Ultra (373E:0046) не найдена. Проверьте USB-кабель с передачей данных." :
              "Загрузчик R5 (373E:B046) не обнаружен.");
        // The FFA0 collection is an independent presence check, never the transport.
        if (pid == Mouse)
            Check(found.Count(f => f.Info.Page == 0xFFA0 && f.Info.Usage == 1) == 1,
                "Нужна ровно одна проводная R5 Ultra с интерфейсом FFA0:0001.");
        var selected = found.Where(f => f.Info.Page == 0xFFFF && f.Info.Usage == 0).ToArray();
        if (pid == Boot && selected.Length == 0)
            selected = found.Where(f => f.Info.Page >= 0xFF00).ToArray();
        Check(selected.Length == 1, pid == Mouse ?
              "Не найден единственный интерфейс R5 Ultra FFFF:0000." :
              "Не удалось однозначно определить интерфейс загрузчика R5.");
        Check(selected[0].Info.FeatureBytes == 65, "Длина HID-отчёта R5 отличается от 65 байт.");
        return selected[0].Path;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Attributes { public int Size; public ushort Vendor, Product, Version; }

    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct Caps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort Page;
        [FieldOffset(8)] public ushort FeatureBytes;
    }

    static Caps Describe(string path, int pid)
    {
        // Zero access suffices for attributes and capabilities, including system
        // mouse/keyboard collections which may refuse GENERIC_READ.
        using (var handle = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            var attr = new Attributes { Size = Marshal.SizeOf(typeof(Attributes)) };
            Check(!handle.IsInvalid && HidD_GetAttributes(handle, ref attr) &&
                  attr.Vendor == 0x373E && attr.Product == pid, "Не удалось подтвердить USB-идентификатор R5.");
            IntPtr data;
            Check(HidD_GetPreparsedData(handle, out data), "Не удалось получить описание HID R5.");
            try
            {
                Caps caps;
                Check(HidP_GetCaps(data, out caps) == 0x00110000, "Не удалось получить параметры HID R5.");
                return caps;
            }
            finally { HidD_FreePreparsedData(data); }
        }
    }

    static string[] Paths()
    {
        Guid hid;
        HidD_GetHidGuid(out hid);
        for (int i = 0; i < 3; i++)
        {
            uint size;
            if (CM_Get_Device_Interface_List_Size(out size, ref hid, null, 0) != 0 || size == 0 || size > 1048576) break;
            var paths = new char[size];
            if (CM_Get_Device_Interface_List(ref hid, null, paths, size, 0) == 0)
                return new string(paths).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }
        throw new InvalidOperationException("Windows не вернула список подключённых HID-устройств.");
    }

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List_Size(out uint size, ref Guid cls, string instanceId, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    static extern uint CM_Get_Device_Interface_List(ref Guid cls, string instanceId, [Out] char[] paths, uint size, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint attrs, IntPtr template);
    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetAttributes(SafeFileHandle file, ref Attributes attr);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_GetPreparsedData(SafeFileHandle file, out IntPtr data);
    [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)]
    static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps caps);
}
