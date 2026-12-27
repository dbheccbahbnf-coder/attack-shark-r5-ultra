using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

public static class ProInstall
{
    const string Product = "R5 Ultra Pro 5.7.3";
    const string Shortcut = "R5 Ultra PRO 5.7.3.lnk";
    const string Exe = "R5 Ultra Pro.exe";
    const string Marker = ".r5-install.manifest";
    const string Header = "R5 Ultra PRO 5.7.3 / install 1";
    const string Start = "@start", Desktop = "@desktop";
    static readonly string[] Names = {
        Exe, "R5 Backup.exe", "R5 Meter.exe",
        "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll",
        "Licenses/LICENSE.txt", "Licenses/NOTICE.txt", "Licenses/OFL.txt",
        "docs/PRO.md", "demo/hs2.html", "docs/SETUP.md"
    };
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    static string Known(Environment.SpecialFolder which)
    {
        string value = Environment.GetFolderPath(which, Environment.SpecialFolderOption.DoNotVerify);
        if (String.IsNullOrWhiteSpace(value) || !Path.IsPathRooted(value))
            throw new IOException("Windows не сообщила путь к папке " + which + ".");
        return value;
    }

    public static readonly string Folder = Path.Combine(Known(Environment.SpecialFolder.LocalApplicationData), "Programs", Product);
    public static string LastNotice { get; private set; }

    // Проверяем регистрацию Evergreen без запуска браузера или загрузки внешних DLL.
    public static string WebViewStatus()
    {
        const string key = @"SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            try
            {
                using (var root = RegistryKey.OpenBaseKey(hive, view))
                using (var client = root.OpenSubKey(key, false))
                {
                    Version v;
                    if (client != null && Version.TryParse(client.GetValue("pv") as string, out v) && v.Major > 0)
                        return "WebView2 Runtime установлен · " + v;
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (IOException) { }
        }
        return "WebView2 Runtime не обнаружен в реестре. Для запуска PRO потребуется эта среда.";
    }

    static string Digest(Stream input)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }
    static string Digest(byte[] data)
    {
        using (var input = new MemoryStream(data, false)) return Digest(input);
    }
    static Dictionary<string, byte[]> ReadPackage()
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("pro.zip"))
        {
            if (input == null || !input.CanSeek || input.Length <= 0 || input.Length > 64L * 1024 * 1024 ||
                !String.Equals(Digest(input), Payload.ZipHash, StringComparison.Ordinal))
                throw new InvalidDataException("Проверка SHA-256 встроенного архива PRO не пройдена.");
            input.Position = 0;
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                if (zip.Entries.Count != Names.Length) throw new InvalidDataException("Неверное число файлов PRO.");
                long remaining = 64L * 1024 * 1024;
                foreach (var e in zip.Entries)
                {
                    string name = e.FullName.Replace('\\', '/');
                    // При записи используются только пути из Names. Имена из ZIP не выходят в файловую систему.
                    if (Array.IndexOf(Names, name) < 0 || files.ContainsKey(name) || e.Length < 1 ||
                        e.Length > remaining || (e.ExternalAttributes & 0x400) != 0 ||
                        ((e.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                        throw new InvalidDataException("Неожиданный файл, повтор или недопустимый размер файла в архиве PRO.");
                    remaining -= e.Length;
                    byte[] data = new byte[(int)e.Length];
                    using (var stream = e.Open())
                    {
                        int offset = 0;
                        while (offset < data.Length)
                        {
                            int n = stream.Read(data, offset, data.Length - offset);
                            if (n <= 0) throw new InvalidDataException("Обрыв файла " + name + ".");
                            offset += n;
                        }
                        if (stream.ReadByte() != -1) throw new InvalidDataException("Размер файла не совпал с описанием.");
                    }
                    files.Add(name, data);
                }
            }
        }
        foreach (string name in Names)
            if (!files.ContainsKey(name)) throw new InvalidDataException("Нет файла " + name + ".");
        return files;
    }
    public static void Verify() { ReadPackage(); }

    // Для автономной проверки можно подставить изолированные пути и запись тестовой метки.
    internal sealed class Target
    {
        internal readonly string Root, StartFile, DesktopFile;
        internal readonly Action<string, string> WriteLink;
        internal Target(string root, string start, string desktop, Action<string, string> writeLink)
        {
            Root = Path.GetFullPath(root);
            StartFile = Path.GetFullPath(start);
            DesktopFile = Path.GetFullPath(desktop);
            WriteLink = writeLink;
        }
        internal string At(string key)
        {
            if (key == Start) return StartFile;
            if (key == Desktop) return DesktopFile;
            if (key != Marker && Array.IndexOf(Names, key) < 0) throw new InvalidDataException("Неизвестный путь установки.");
            return Path.Combine(Root, key.Replace('/', '\\'));
        }
    }
    static Target Current()
    {
        return new Target(Folder,
            Path.Combine(Known(Environment.SpecialFolder.Programs), Shortcut),
            Path.Combine(Known(Environment.SpecialFolder.DesktopDirectory), Shortcut), CreateShortcut);
    }

    static bool CheckPath(string path, bool directory)
    {
        string parent = Path.GetDirectoryName(path);
        if (!String.IsNullOrEmpty(parent) && !CheckPath(parent, true)) return false;
        FileAttributes attr;
        try { attr = File.GetAttributes(path); }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        if ((attr & FileAttributes.ReparsePoint) != 0 || ((attr & FileAttributes.Directory) != 0) != directory)
            throw new IOException("Обнаружена ссылка или объект неподходящего типа. Проверьте путь " + path);
        return true;
    }
    static string FileDigest(string path)
    {
        if (!CheckPath(path, false)) return null;
        using (var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) return Digest(input);
    }
    static Dictionary<string,string> ReadManifest(Target t, out string markerHash)
    {
        var old = new Dictionary<string,string>(StringComparer.Ordinal);
        string path = t.At(Marker);
        markerHash = null;
        if (!CheckPath(path, false)) return old;
        if (new FileInfo(path).Length > 8192) throw new InvalidDataException("Слишком большой журнал установки PRO.");
        byte[] raw = File.ReadAllBytes(path);
        markerHash = Digest(raw);
        using (var reader = new StringReader(Utf8.GetString(raw)))
        {
            if (reader.ReadLine() != Header) throw new InvalidDataException("Неизвестный журнал установки PRO.");
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] part = line.Split('\t');
                if (part.Length != 2 || old.ContainsKey(part[0]) ||
                    (Array.IndexOf(Names,part[0]) < 0 && part[0] != Start && part[0] != Desktop) ||
                    part[1].Length != 64 || !Array.TrueForAll(part[1].ToCharArray(), c => "0123456789abcdef".IndexOf(c) >= 0))
                    throw new InvalidDataException("Повреждён журнал установки PRO.");
                old.Add(part[0], part[1]);
            }
        }
        foreach (string key in Names)
            if (!old.ContainsKey(key)) throw new InvalidDataException("Журнал установки PRO неполон.");
        if (!old.ContainsKey(Start)) throw new InvalidDataException("Нет записи о ярлыке в меню «Пуск».");
        return old;
    }

    // Обновление и удаление перемещают прежние файлы в том же каталоге.
    // До фиксации журнала возможен откат без перезаписи чужих файлов.
    sealed class Operation
    {
        sealed class Change
        {
            internal string Path, Saved, After;
        }
        readonly List<Change> changes = new List<Change>();
        static string Temp(string parent, string suffix)
        {
            return Path.Combine(parent, ".r5-" + Guid.NewGuid().ToString("N") + suffix);
        }
        internal string Put(string path, string before, byte[] data, Action<string> writeLink = null)
        {
            bool remove = data == null && writeLink == null;
            string after = data == null ? null : Digest(data);
            if (FileDigest(path) != before) throw new IOException("Во время установки изменён файл " + path);
            if (before == after && writeLink == null) return after;
            string dir = Path.GetDirectoryName(path);
            if (!CheckPath(dir, true)) Directory.CreateDirectory(dir);
            CheckPath(dir, true);
            string temp = null;
            try
            {
                if (!remove)
                {
                    temp = Temp(dir, writeLink == null ? ".tmp" : ".lnk");
                    if (writeLink == null)
                    {
                        using (var writer = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            writer.Write(data, 0, data.Length);
                    }
                    else
                    {
                        writeLink(temp);
                        after = FileDigest(temp);
                    }
                    if (after == null || after != FileDigest(temp)) throw new IOException("Ошибка проверки файла " + path);
                }
                var change = new Change { Path = path };
                changes.Add(change);
                if (before != null)
                {
                    string backup = Temp(dir, ".bak");
                    File.Move(path, backup);
                    change.Saved = backup;
                    if (before != FileDigest(backup)) throw new IOException("Файл изменился во время операции " + path);
                }
                if (!remove)
                {
                    File.Move(temp, path);
                    temp = null;
                    change.After = after;
                }
                return after;
            }
            finally { if (temp != null && CheckPath(temp, false)) File.Delete(temp); }
        }
        internal void Rollback()
        {
            var problems = new List<string>();
            for (int i = changes.Count - 1; i >= 0; i--)
            {
                Change c = changes[i];
                try
                {
                    if (c.After != null && c.After == FileDigest(c.Path)) File.Delete(c.Path);
                    if (c.Saved != null) File.Move(c.Saved, c.Path);
                }
                catch (Exception ex) { problems.Add(ex.Message + " " + c.Saved); }
            }
            if (problems.Count != 0) throw new IOException("Не удалось полностью отменить операцию.\n" + String.Join("\n", problems));
        }
        internal void Finish()
        {
            foreach (var c in changes)
            {
                if (c.Saved == null) continue;
                try { if (CheckPath(c.Saved, false)) File.Delete(c.Saved); }
                catch (Exception) { LastNotice += "Осталась временная копия " + c.Saved + "\n"; }
            }
        }
    }

    public static void Install(bool desktop) { InstallTo(Current(), desktop); }
    internal static void InstallTo(Target t, bool desktop)
    {
        LastNotice = "";
        var files = ReadPackage();
        string markerHash;
        var old = ReadManifest(t, out markerHash);
        var keys = new List<string>(Names) { Start };
        if (desktop) keys.Add(Desktop);
        var before = new Dictionary<string,string>();
        foreach (var key in keys)
        {
            string path = t.At(key);
            string hash = FileDigest(path);
            if (hash != null && (!old.ContainsKey(key) || hash != old[key]))
                throw new IOException("Файл уже существует или изменён. Сохраните его отдельно перед установкой.\n" + path);
            before.Add(key, hash);
        }
        var op = new Operation();
        try
        {
            var marker = new StringBuilder(Header).Append('\n');
            foreach (string key in keys)
            {
                string hash;
                if (key == Start || key == Desktop)
                    hash = before[key] ?? op.Put(t.At(key), null, null, temp => t.WriteLink(temp, t.At(Exe)));
                else hash = op.Put(t.At(key), before[key], files[key]);
                marker.Append(key).Append('\t').Append(hash).Append('\n');
            }
            // Снятый при повторной установке флажок не удаляет ранее созданный ярлык.
            if (!desktop && old.ContainsKey(Desktop)) marker.Append(Desktop).Append('\t').Append(old[Desktop]).Append('\n');
            op.Put(t.At(Marker), markerHash, Utf8.GetBytes(marker.ToString()));
        }
        catch { op.Rollback(); throw; }
        op.Finish();
    }

    public static void Uninstall() { RemoveFrom(Current()); }
    internal static void RemoveFrom(Target t)
    {
        LastNotice = "";
        string markerHash;
        var old = ReadManifest(t, out markerHash);
        if (markerHash == null)
        {
            LastNotice = "Журнал установки PRO 5.7.3 отсутствует. Файлы оставлены на месте.";
            return;
        }
        var op = new Operation();
        try
        {
            foreach (var entry in old)
            {
                string path = t.At(entry.Key);
                string hash = FileDigest(path);
                if (hash == null) continue;
                if (hash != entry.Value)
                {
                    LastNotice += "Сохранён изменённый файл " + path + "\n";
                    continue;
                }
                op.Put(path, hash, null);
            }
            op.Put(t.At(Marker), markerHash, null);
        }
        catch { op.Rollback(); throw; }
        op.Finish();
        foreach (string rel in new[] { "Licenses", "docs", "demo", "" })
        {
            string dir = Path.Combine(t.Root, rel);
            try { if (CheckPath(dir, true)) Directory.Delete(dir, false); }
            catch (IOException) { } // Сторонние и изменённые файлы оставляем в их папках.
            catch (UnauthorizedAccessException) { }
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath(IntPtr buffer, int count, IntPtr findData, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr buffer, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string value);
        void GetWorkingDirectory(IntPtr buffer, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetArguments(IntPtr buffer, int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string value);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation(IntPtr buffer, int count, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
    static void CreateShortcut(string output, string exe)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe));
            link.SetDescription("ATTACK SHARK R5 Ultra PRO 5.7.3");
            link.SetIconLocation(exe, 0);
            ((IPersistFile)link).Save(output, true);
        }
        finally { Marshal.FinalReleaseComObject(link); }
    }
}
