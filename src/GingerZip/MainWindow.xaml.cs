using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace GingerZip;

public class Row
{
    public required Entry E { get; init; }
    public string Path => E.Path;
    public string SizeText => E.IsDir ? "폴더" : Fmt.Size(E.Size);
    public string PackedText => E.IsDir ? "" : Fmt.Size(E.Packed);
    public string ModText => E.Modified?.ToString("yyyy-MM-dd HH:mm") ?? "";
}

public class Job : INotifyPropertyChanged
{
    public required string File { get; init; }
    public string Name => System.IO.Path.GetFileName(File);
    int _pct; string _state = "기다리는 중";
    public int Pct { get => _pct; set { _pct = value; On(nameof(Pct)); } }
    public string State { get => _state; set { _state = value; On(nameof(State)); } }
    public event PropertyChangedEventHandler? PropertyChanged;
    void On(string n) => PropertyChanged?.Invoke(this, new(n));
}

public static class Fmt
{
    public static string Size(long b) => b < 1024 ? $"{b} B" : b < 1 << 20 ? $"{b / 1024.0:0.#} KB" : b < 1L << 30 ? $"{b / 1048576.0:0.#} MB" : $"{b / 1073741824.0:0.##} GB";
}

public partial class MainWindow : Window
{
    string? _archive, _password;
    List<Row> _rows = new();
    CancellationTokenSource? _cts;

    public MainWindow()
    {
        InitializeComponent();
        Drop += async (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            var archives = files.Where(IsArchive).ToList();
            if (archives.Count == files.Length && archives.Count == 1) await OpenAsync(archives[0]);
            else if (archives.Count == files.Length) await ExtractManyAsync(archives);
            else StartCompress(files);
        };
    }

    static bool IsArchive(string f) => File.Exists(f) && Engine.Extensions.Any(x => f.EndsWith(x, StringComparison.OrdinalIgnoreCase) || System.Text.RegularExpressions.Regex.IsMatch(f, @"\.\d{3}$"));

    void Show(Border b) { foreach (var x in new[] { Empty, ListBox, BatchBox }) x.Visibility = x == b ? Visibility.Visible : Visibility.Collapsed; }

    void Busy(bool on, string text)
    {
        Status.Text = text; Bar.Visibility = CancelBtn.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) Bar.Value = 0;
        ExtractBtn.IsEnabled = ExtractSelBtn.IsEnabled = TestBtn.IsEnabled = !on && _archive != null;
    }

    public async Task OpenAsync(string file)
    {
        _archive = file; _password = null;
        Title = $"{System.IO.Path.GetFileName(file)} — 생강집"; Sub.Text = file;
        Busy(true, "목록을 읽는 중…");
        while (true)
        {
            try
            {
                var list = await Engine.ListAsync(file, _password, CancellationToken.None);
                _rows = list.OrderBy(e => !e.IsDir).ThenBy(e => e.Path, NaturalComparer.Instance).Select(e => new Row { E = e }).ToList();
                Items.ItemsSource = _rows; Filter.Text = ""; Show(ListBox);
                var total = list.Where(e => !e.IsDir).Sum(e => e.Size);
                Busy(false, $"파일 {list.Count(e => !e.IsDir):N0}개 · 풀면 {Fmt.Size(total)}");
                return;
            }
            catch (Exception ex) when (ex.Message.Contains("비밀번호") || ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("encrypted", StringComparison.OrdinalIgnoreCase))
            {
                _password = Ask.Password(this, System.IO.Path.GetFileName(file));
                if (_password == null) { Busy(false, "비밀번호를 넣지 않아 열지 않았습니다"); return; }
            }
            catch (Exception ex) { _archive = null; Busy(false, ex.Message); MessageBox.Show(this, ex.Message, "생강집"); return; }
        }
    }

    async Task RunAsync(string label, Func<IProgress<int>, CancellationToken, Task> work)
    {
        _cts = new CancellationTokenSource(); Busy(true, label);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try { await work(new Progress<int>(v => Bar.Value = v), _cts.Token); Busy(false, $"끝났습니다 · {sw.Elapsed.TotalSeconds:0.0}초"); }
        catch (OperationCanceledException) { Busy(false, "멈췄습니다"); }
        catch (Exception ex) { Busy(false, ex.Message); MessageBox.Show(this, ex.Message, "생강집"); }
    }

    async void Extract_Click(object s, RoutedEventArgs e) => await ExtractTo(null);
    async void ExtractSel_Click(object s, RoutedEventArgs e) => await ExtractTo(Items.SelectedItems.Cast<Row>().Select(r => r.Path).ToList());

    async Task ExtractTo(List<string>? only)
    {
        if (_archive == null) return;
        var dlg = new OpenFolderDialog { Title = "풀 곳 고르기", InitialDirectory = System.IO.Path.GetDirectoryName(_archive) };
        var dest = Engine.DefaultDest(_archive);
        if (Keyboard_Shift()) { if (dlg.ShowDialog(this) != true) return; dest = dlg.FolderName; }
        await RunAsync($"푸는 중 → {dest}", (p, ct) => Engine.ExtractAsync(_archive, dest, _password, only?.Count > 0 ? only : null, Settings.Overwrite, p, ct));
        if (Settings.OpenAfter && Directory.Exists(dest)) System.Diagnostics.Process.Start("explorer.exe", dest);
    }

    static bool Keyboard_Shift() => System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Shift) || Settings.AskDest;

    async void Test_Click(object s, RoutedEventArgs e) { if (_archive != null) await RunAsync("검사하는 중…", (p, ct) => Engine.TestAsync(_archive, _password, p, ct)); }

    async void Open_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Multiselect = true, Filter = "압축 파일|" + string.Join(";", Engine.Extensions.Select(x => "*" + x)) + ";*.0*|모든 파일|*.*" };
        if (d.ShowDialog(this) != true) return;
        if (d.FileNames.Length == 1) await OpenAsync(d.FileName); else await ExtractManyAsync(d.FileNames.ToList());
    }

    void Compress_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Multiselect = true, Title = "압축할 파일 고르기" };
        if (d.ShowDialog(this) == true) StartCompress(d.FileNames);
    }

    public async void StartCompress(string[] paths)
    {
        var opt = CompressWindow.Ask(this, paths);
        if (opt == null) return;
        await RunAsync($"압축하는 중 → {System.IO.Path.GetFileName(opt.Output)}", (p, ct) => Engine.CompressAsync(opt.Output, paths, opt.Format, opt.Level, opt.Password, opt.EncryptNames, opt.VolumeMb, p, ct));
        if (File.Exists(opt.Output) || File.Exists(opt.Output + ".001")) Status.Text += $" · {Fmt.Size(new FileInfo(File.Exists(opt.Output) ? opt.Output : opt.Output + ".001").Length)}";
    }

    /// <summary>병렬 압축 해제: 여러 압축 파일을 동시에 푼다.</summary>
    public async Task ExtractManyAsync(List<string> files)
    {
        files = Engine.FirstVolumes(files);
        var jobs = new ObservableCollection<Job>(files.Select(f => new Job { File = f }));
        Batch.ItemsSource = jobs; Show(BatchBox);
        var par = Settings.Parallel;
        BatchTitle.Text = $"압축 파일 {files.Count}개를 동시에 {Math.Min(par, files.Count)}개씩 푸는 중";
        _cts = new CancellationTokenSource(); Busy(true, "병렬로 푸는 중…");
        var sw = System.Diagnostics.Stopwatch.StartNew(); int ok = 0, bad = 0;
        var map = jobs.ToDictionary(j => j.File);
        await Engine.ExtractManyAsync(files, Engine.DefaultDest, null, par,
            (f, v) => Dispatcher.Invoke(() => { map[f].Pct = v; map[f].State = $"{v}%"; Bar.Value = jobs.Average(j => j.Pct); }),
            (f, ex) => Dispatcher.Invoke(() => { if (ex == null) { ok++; map[f].Pct = 100; map[f].State = "✓ 끝"; } else { bad++; map[f].State = "✕ " + ex.Message; } }),
            _cts.Token);
        Busy(false, $"{ok}개 풀림{(bad > 0 ? $" · {bad}개 실패" : "")} · {sw.Elapsed.TotalSeconds:0.0}초");
        BatchTitle.Text = $"압축 파일 {files.Count}개 — 끝났습니다";
    }

    void Cancel_Click(object s, RoutedEventArgs e) => _cts?.Cancel();
    void Settings_Click(object s, RoutedEventArgs e) => new SettingsWindow { Owner = this }.ShowDialog();

    void Filter_Changed(object s, TextChangedEventArgs e)
        => Items.ItemsSource = string.IsNullOrWhiteSpace(Filter.Text) ? _rows : _rows.Where(r => r.Path.Contains(Filter.Text, StringComparison.OrdinalIgnoreCase)).ToList();

    async void Items_DoubleClick(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_archive == null || Items.SelectedItem is not Row r || r.E.IsDir) return;
        var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "GingerZip", Guid.NewGuid().ToString("N")[..8]);
        await RunAsync("미리 여는 중…", (p, ct) => Engine.ExtractAsync(_archive, tmp, _password, new[] { r.Path }, true, p, ct));
        var f = System.IO.Path.Combine(tmp, r.Path);
        if (File.Exists(f)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true });
    }
}

/// <summary>탐색기처럼 숫자를 숫자로 정렬(f2 가 f10 앞에).</summary>
public sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();
    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int StrCmpLogicalW(string a, string b);
    public int Compare(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? "");
}
