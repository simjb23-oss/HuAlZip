using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace GingerZip;

public record Entry(string Path, long Size, long Packed, DateTime? Modified, bool IsDir);

/// <summary>7-Zip 엔진(7z.exe) 래퍼. 형식 판별·목록·풀기·압축을 모두 여기서 한다.</summary>
public static class Engine
{
    public static readonly string[] Extensions =
    {
        ".zip", ".7z", ".rar", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".zst", ".lz", ".lzma",
        ".cab", ".iso", ".wim", ".arj", ".lzh", ".z", ".cpio", ".rpm", ".deb", ".dmg", ".vhd", ".vhdx", ".001", ".jar", ".apk", ".msi"
    };

    public static string Exe
    {
        get
        {
            var here = Path.Combine(AppContext.BaseDirectory, "engine", "7z.exe");
            if (File.Exists(here)) return here;
            var pf = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
            if (File.Exists(pf)) return pf;
            throw new FileNotFoundException("7-Zip 엔진(7z.exe)을 찾지 못했습니다.");
        }
    }

    static ProcessStartInfo Psi(IEnumerable<string> args)
    {
        var p = new ProcessStartInfo(Exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) p.ArgumentList.Add(a);
        return p;
    }

    public static async Task<List<Entry>> ListAsync(string archive, string? password, CancellationToken ct)
    {
        var args = new List<string> { "l", "-slt", "-sccUTF-8", "-p" + (password ?? ""), archive };
        using var p = Process.Start(Psi(args))!;
        var text = await p.StandardOutput.ReadToEndAsync(ct);
        var err = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidOperationException(Clean(err, text));
        var list = new List<Entry>();
        var body = text.Split("----------", 2);
        if (body.Length < 2) return list;
        foreach (var block in body[1].Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = block.Split('\n').Select(l => l.Split(" = ", 2)).Where(a => a.Length == 2)
                .ToDictionary(a => a[0].Trim(), a => a[1].Trim());
            if (!kv.TryGetValue("Path", out var path)) continue;
            long.TryParse(kv.GetValueOrDefault("Size"), out var size);
            long.TryParse(kv.GetValueOrDefault("Packed Size"), out var packed);
            DateTime? mod = DateTime.TryParse(kv.GetValueOrDefault("Modified"), out var m) ? m : null;
            list.Add(new Entry(path, size, packed, mod, kv.GetValueOrDefault("Folder") == "+"));
        }
        return list;
    }

    /// <summary>풀기. 진행률(0~100)을 보고한다. 7z 자체도 -mmt 로 여러 코어를 쓴다.</summary>
    public static Task ExtractAsync(string archive, string dest, string? password, IEnumerable<string>? only, bool overwrite, IProgress<int>? prog, CancellationToken ct)
    {
        var args = new List<string> { "x", archive, "-o" + dest, "-y", "-bsp1", "-bso0", "-sccUTF-8", "-mmt=on", "-p" + (password ?? ""), overwrite ? "-aoa" : "-aou" };
        if (only != null) args.AddRange(only);
        return RunAsync(args, prog, ct);
    }

    public static Task CompressAsync(string archive, IEnumerable<string> paths, string format, int level, string? password, bool encryptNames, int volumeMb, IProgress<int>? prog, CancellationToken ct)
    {
        var args = new List<string> { "a", "-t" + format, "-mx=" + level, "-mmt=on", "-bsp1", "-bso0", "-sccUTF-8", "-y", archive };
        if (!string.IsNullOrEmpty(password)) { args.Add("-p" + password); if (encryptNames && format == "7z") args.Add("-mhe=on"); if (format == "zip") args.Add("-mem=AES256"); }
        if (volumeMb > 0) args.Add($"-v{volumeMb}m");
        args.AddRange(paths);
        return RunAsync(args, prog, ct);
    }

    public static Task TestAsync(string archive, string? password, IProgress<int>? prog, CancellationToken ct)
        => RunAsync(new List<string> { "t", archive, "-bsp1", "-bso0", "-mmt=on", "-p" + (password ?? "") }, prog, ct);

    static readonly Regex Pct = new(@"(\d{1,3})%", RegexOptions.Compiled);

    static async Task RunAsync(List<string> args, IProgress<int>? prog, CancellationToken ct)
    {
        using var p = Process.Start(Psi(args))!;
        using var reg = ct.Register(() => { try { p.Kill(true); } catch { } });
        var errTask = p.StandardError.ReadToEndAsync();
        var buf = new char[256];
        int n;
        while ((n = await p.StandardOutput.ReadAsync(buf, ct)) > 0)
        {
            var m = Pct.Matches(new string(buf, 0, n));
            if (m.Count > 0 && int.TryParse(m[^1].Groups[1].Value, out var v)) prog?.Report(v);
        }
        await p.WaitForExitAsync(ct);
        var err = await errTask;
        ct.ThrowIfCancellationRequested();
        if (p.ExitCode > 1) throw new InvalidOperationException(Clean(err, ""));
        prog?.Report(100);
    }

    static string Clean(string err, string outp)
    {
        var s = (err + "\n" + outp).Trim();
        if (s.Contains("Wrong password", StringComparison.OrdinalIgnoreCase)) return "비밀번호가 틀렸습니다.";
        if (s.Contains("Can not open the file as archive", StringComparison.OrdinalIgnoreCase)) return "압축 파일로 열 수 없습니다(지원하지 않거나 손상된 파일).";
        if (s.Contains("Data Error", StringComparison.OrdinalIgnoreCase) || s.Contains("CRC Failed", StringComparison.OrdinalIgnoreCase)) return "파일이 손상되었습니다(CRC 오류).";
        var lines = s.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("ERROR") || l.Contains("Error")).ToList();
        return lines.Count > 0 ? string.Join("\n", lines.Take(3)) : (s.Length > 300 ? s[..300] : s);
    }

    public static string NeedsPasswordHint(string msg) => msg;

    /// <summary>여러 압축 파일을 동시에 푼다(병렬 압축 해제). 동시 개수는 코어 수에 맞춘다.</summary>
    public static async Task ExtractManyAsync(IReadOnlyList<string> archives, Func<string, string> destOf, string? password, int parallel,
        Action<string, int> onProgress, Action<string, Exception?> onDone, CancellationToken ct)
    {
        using var gate = new SemaphoreSlim(Math.Max(1, parallel));
        var tasks = archives.Select(async a =>
        {
            await gate.WaitAsync(ct);
            try
            {
                await ExtractAsync(a, destOf(a), password, null, false, new Progress<int>(v => onProgress(a, v)), ct);
                onDone(a, null);
            }
            catch (Exception e) { onDone(a, e); }
            finally { gate.Release(); }
        });
        await Task.WhenAll(tasks);
    }

    /// <summary>분할 압축(.7z.001, .part1.rar)은 첫 조각만 남긴다.</summary>
    public static List<string> FirstVolumes(IEnumerable<string> files) => files.Where(f =>
    {
        var n = Path.GetFileName(f).ToLowerInvariant();
        var part = Regex.Match(n, @"\.part(\d+)\.rar$");
        if (part.Success) return int.Parse(part.Groups[1].Value) == 1;
        var num = Regex.Match(n, @"\.(\d{3})$");
        if (num.Success) return num.Groups[1].Value == "001";
        return true;
    }).ToList();

    public static string DefaultDest(string archive)
    {
        var dir = Path.GetDirectoryName(archive)!;
        var name = Path.GetFileName(archive);
        foreach (var x in new[] { ".tar.gz", ".tar.bz2", ".tar.xz", ".tar.zst", ".7z.001", ".zip.001" })
            if (name.EndsWith(x, StringComparison.OrdinalIgnoreCase)) return Path.Combine(dir, name[..^x.Length]);
        name = Regex.Replace(name, @"\.part\d+\.rar$", "", RegexOptions.IgnoreCase);
        return Path.Combine(dir, Path.GetFileNameWithoutExtension(name));
    }
}
