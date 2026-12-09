using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace HuAlZip;

/// <summary>기본 프로그램 등록 · 탐색기 오른쪽 클릭 메뉴. 관리자 권한 없이 현재 사용자(HKCU)에만 쓴다.</summary>
public static class Shell
{
    const string ProgId = "HuAlZip.Archive";
    static string ExePath => Environment.ProcessPath!;

    public static void Register()
    {
        using var cls = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        using (var p = cls.CreateSubKey(ProgId))
        {
            p.SetValue("", "휴알집 압축 파일");
            p.CreateSubKey("DefaultIcon").SetValue("", $"\"{ExePath}\",0");
            p.CreateSubKey(@"shell\open\command").SetValue("", $"\"{ExePath}\" \"%1\"");
        }
        using var cap = Registry.CurrentUser.CreateSubKey(@"Software\HuAlZip\Capabilities");
        cap.SetValue("ApplicationName", "휴알집 HuAlZip");
        cap.SetValue("ApplicationDescription", "빠른 병렬 압축 · 해제 프로그램");
        using var assoc = cap.CreateSubKey("FileAssociations");
        foreach (var ext in Engine.Extensions)
        {
            using var e = cls.CreateSubKey(ext);
            using var owp = e.CreateSubKey("OpenWithProgids");
            owp.SetValue(ProgId, Array.Empty<byte>(), RegistryValueKind.None);
            assoc.SetValue(ext, ProgId);
        }
        using (var ra = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
            ra.SetValue("HuAlZip", @"Software\HuAlZip\Capabilities");

        // 오른쪽 클릭 메뉴: 압축 파일 → 여기에 풀기 / 폴더로 풀기,  모든 파일·폴더 → 휴알집으로 압축
        foreach (var ext in Engine.Extensions)
        {
            Verb(cls, $@"SystemFileAssociations\{ext}\shell\HuAlZip.Here", "휴알집: 여기에 풀기", "--extract-here");
            Verb(cls, $@"SystemFileAssociations\{ext}\shell\HuAlZip.Folder", "휴알집: 폴더로 풀기", "--extract-folder");
        }
        Verb(cls, @"*\shell\HuAlZip.Add", "휴알집으로 압축", "--compress");
        Verb(cls, @"Directory\shell\HuAlZip.Add", "휴알집으로 압축", "--compress");
        Notify();
    }

    static void Verb(RegistryKey cls, string path, string label, string flag)
    {
        using var k = cls.CreateSubKey(path);
        k.SetValue("", label);
        k.SetValue("Icon", $"\"{ExePath}\",0");
        k.CreateSubKey("command").SetValue("", $"\"{ExePath}\" {flag} \"%1\"");
    }

    public static void Unregister()
    {
        using var cls = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true)!;
        cls.DeleteSubKeyTree(ProgId, false);
        foreach (var ext in Engine.Extensions)
        {
            using (var owp = cls.OpenSubKey($@"{ext}\OpenWithProgids", true)) owp?.DeleteValue(ProgId, false);
            cls.DeleteSubKeyTree($@"SystemFileAssociations\{ext}\shell\HuAlZip.Here", false);
            cls.DeleteSubKeyTree($@"SystemFileAssociations\{ext}\shell\HuAlZip.Folder", false);
        }
        cls.DeleteSubKeyTree(@"*\shell\HuAlZip.Add", false);
        cls.DeleteSubKeyTree(@"Directory\shell\HuAlZip.Add", false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\HuAlZip", false);
        using (var ra = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) ra?.DeleteValue("HuAlZip", false);
        Notify();
    }

    /// <summary>Windows 10/11 은 기본 앱을 프로그램이 직접 바꿀 수 없다 — 설정 화면을 휴알집 항목으로 연다.</summary>
    public static void OpenDefaultAppsSettings()
        => Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=HuAlZip") { UseShellExecute = true });

    [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, uint f, IntPtr a, IntPtr b);
    static void Notify() => SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
}
