using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GingerZip;

/// <summary>설정: %AppData%\GingerZip\settings.json</summary>
public static class Settings
{
    record Data(int Parallel, bool Overwrite, bool OpenAfter, bool AskDest, string Format, int Level);
    static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GingerZip", "settings.json");
    static Data D = Load();
    static Data Load() { try { return JsonSerializer.Deserialize<Data>(File.ReadAllText(FilePath))!; } catch { return new(Math.Clamp(Environment.ProcessorCount / 2, 2, 8), false, true, false, "zip", 5); } }
    static void Save() { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, JsonSerializer.Serialize(D)); }
    public static int Parallel { get => D.Parallel; set { D = D with { Parallel = value }; Save(); } }
    public static bool Overwrite { get => D.Overwrite; set { D = D with { Overwrite = value }; Save(); } }
    public static bool OpenAfter { get => D.OpenAfter; set { D = D with { OpenAfter = value }; Save(); } }
    public static bool AskDest { get => D.AskDest; set { D = D with { AskDest = value }; Save(); } }
    public static string Format { get => D.Format; set { D = D with { Format = value }; Save(); } }
    public static int Level { get => D.Level; set { D = D with { Level = value }; Save(); } }
}

static class UI
{
    public static Window Dialog(Window? owner, string title, double w)
    {
        var win = new Window { Title = title, Width = w, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen, Background = Brushes.White, FontFamily = new FontFamily("Pretendard, Malgun Gothic, Segoe UI") };
        if (owner != null && owner.IsLoaded) win.Owner = owner;
        return win;
    }
    public static TextBlock Label(string t, bool bold = false) => new() { Text = t, Margin = new Thickness(0, 10, 0, 4), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
    public static Button Btn(string t, bool pri = false) => new() { Content = t, Style = (Style)Application.Current.Resources[pri ? "Pri" : "Btn"], Margin = new Thickness(6, 0, 0, 0), MinWidth = 80 };
    public static StackPanel Buttons(params Button[] b) { var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) }; foreach (var x in b) p.Children.Add(x); return p; }
}

public static class Ask
{
    public static string? Password(Window? owner, string name)
    {
        var w = UI.Dialog(owner, "비밀번호", 380); var box = new PasswordBox { Padding = new Thickness(8, 6, 8, 6) };
        string? result = null; var ok = UI.Btn("확인", true); var no = UI.Btn("취소");
        ok.IsDefault = true; ok.Click += (_, _) => { result = box.Password; w.Close(); }; no.Click += (_, _) => w.Close();
        w.Content = new StackPanel { Margin = new Thickness(20), Children = { UI.Label($"「{name}」은 비밀번호로 잠겨 있습니다.", true), box, UI.Buttons(no, ok) } };
        w.Loaded += (_, _) => box.Focus(); w.ShowDialog(); return result;
    }
}

public record CompressOptions(string Output, string Format, int Level, string? Password, bool EncryptNames, int VolumeMb);

public static class CompressWindow
{
    static readonly (string key, string label, string ext)[] Formats = { ("zip", "ZIP — 어디서나 열림", ".zip"), ("7z", "7Z — 가장 작게", ".7z"), ("tar", "TAR", ".tar"), ("gzip", "GZ (파일 하나)", ".gz"), ("xz", "XZ (파일 하나)", ".xz"), ("zstd", "ZST (파일 하나, 빠름)", ".zst") };
    static readonly (int v, string l)[] Levels = { (0, "저장만(가장 빠름)"), (1, "빠르게"), (5, "보통"), (7, "작게"), (9, "가장 작게(느림)") };

    public static CompressOptions? Ask(Window? owner, string[] paths)
    {
        var w = UI.Dialog(owner, "압축하기", 460);
        var first = paths[0].TrimEnd('\\');
        var baseName = paths.Length == 1 ? Path.GetFileNameWithoutExtension(first) : Path.GetFileName(Path.GetDirectoryName(first)) ?? "압축";
        var dir = Path.GetDirectoryName(first)!;
        var name = new TextBox { Text = baseName, Padding = new Thickness(8, 6, 8, 6) };
        var fmt = new ComboBox { ItemsSource = Formats.Select(f => f.label).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(Formats, f => f.key == Settings.Format)) };
        var lvl = new ComboBox { ItemsSource = Levels.Select(l => l.l).ToList(), SelectedIndex = Math.Max(0, Array.FindIndex(Levels, l => l.v == Settings.Level)) };
        var pw = new PasswordBox { Padding = new Thickness(8, 6, 8, 6) };
        var hide = new CheckBox { Content = "파일 이름도 숨기기 (7Z만)", Margin = new Thickness(0, 6, 0, 0) };
        var vol = new ComboBox { ItemsSource = new[] { "나누지 않음", "100 MB", "700 MB (CD)", "4092 MB (FAT32)" }, SelectedIndex = 0 };
        CompressOptions? res = null; var ok = UI.Btn("압축", true); var no = UI.Btn("취소");
        ok.IsDefault = true; no.Click += (_, _) => w.Close();
        ok.Click += (_, _) =>
        {
            var f = Formats[fmt.SelectedIndex]; var l = Levels[lvl.SelectedIndex];
            Settings.Format = f.key; Settings.Level = l.v;
            var vm = new[] { 0, 100, 700, 4092 }[vol.SelectedIndex];
            var outp = Path.Combine(dir, name.Text.Trim() + (f.key is "gzip" or "xz" or "zstd" && paths.Length > 1 ? ".tar" : "") + f.ext);
            res = new CompressOptions(outp, f.key, l.v, string.IsNullOrEmpty(pw.Password) ? null : pw.Password, hide.IsChecked == true, vm);
            w.Close();
        };
        w.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children = { UI.Label($"{paths.Length}개 항목 → {dir}", true), UI.Label("이름"), name, UI.Label("형식"), fmt, UI.Label("압축 정도"), lvl, UI.Label("비밀번호 (선택, AES-256)"), pw, hide, UI.Label("나누어 압축"), vol, UI.Buttons(no, ok) }
        };
        w.ShowDialog(); return res;
    }
}

public class SettingsWindow : Window
{
    public SettingsWindow()
    {
        var d = UI.Dialog(null, "", 0); Title = "생강집 설정"; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brushes.White; FontFamily = d.FontFamily;
        var par = new Slider { Minimum = 1, Maximum = Math.Max(2, Environment.ProcessorCount), Value = Settings.Parallel, IsSnapToTickEnabled = true, TickFrequency = 1 };
        var parL = UI.Label(""); void upd() => parL.Text = $"동시에 풀 압축 파일 수: {(int)par.Value}개 (이 PC 코어 {Environment.ProcessorCount}개)"; upd();
        par.ValueChanged += (_, _) => { Settings.Parallel = (int)par.Value; upd(); };
        CheckBox chk(string t, bool v, Action<bool> set) { var c = new CheckBox { Content = t, IsChecked = v, Margin = new Thickness(0, 8, 0, 0) }; c.Click += (_, _) => set(c.IsChecked == true); return c; }
        var reg = UI.Btn("기본 프로그램으로 등록", true); reg.Margin = new Thickness(0);
        var def = UI.Btn("Windows 기본 앱 설정 열기"); var unreg = UI.Btn("등록 해제");
        var regState = UI.Label("");
        reg.Click += (_, _) => { Shell.Register(); regState.Text = "✓ 등록했습니다. 압축 파일 오른쪽 클릭 메뉴에 「생강집」이 생깁니다. Windows 는 기본 앱을 프로그램이 직접 바꾸지 못하게 막으니, 열리는 설정 화면에서 「생강집」을 골라 주세요."; Shell.OpenDefaultAppsSettings(); };
        def.Click += (_, _) => Shell.OpenDefaultAppsSettings();
        unreg.Click += (_, _) => { Shell.Unregister(); regState.Text = "등록을 해제했습니다."; };
        Content = new StackPanel
        {
            Margin = new Thickness(22),
            Children =
            {
                UI.Label("성능", true), parL, par,
                UI.Label("풀기", true),
                chk("같은 이름이 있으면 덮어쓰기 (끄면 이름을 바꿔 저장)", Settings.Overwrite, v => Settings.Overwrite = v),
                chk("다 풀면 폴더 열기", Settings.OpenAfter, v => Settings.OpenAfter = v),
                chk("풀 때마다 위치 묻기 (Shift 를 누르고 풀어도 물음)", Settings.AskDest, v => Settings.AskDest = v),
                UI.Label("기본 프로그램", true),
                new StackPanel { Orientation = Orientation.Horizontal, Children = { reg, def, unreg } }, regState,
                UI.Label($"엔진: 7-Zip ({Engine.Exe})", false),
            }
        };
    }
}

/// <summary>탐색기 오른쪽 클릭 「여기에 풀기」 때 뜨는 작은 진행 창.</summary>
public class ProgressWindow : Window
{
    readonly ProgressBar _bar = new() { Height = 8, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0x50, 0x1B)), Background = new SolidColorBrush(Color.FromRgb(0xF1, 0xF1, 0xF3)), BorderThickness = new Thickness(0) };
    readonly TextBlock _t = new() { Margin = new Thickness(0, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };
    public ProgressWindow()
    {
        Title = "생강집"; Width = 420; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Brushes.White; Topmost = true;
        FontFamily = new FontFamily("Pretendard, Malgun Gothic, Segoe UI");
        Content = new StackPanel { Margin = new Thickness(20), Children = { _t, _bar } };
    }
    public async Task ExtractAsync(List<string> files, Func<string, string> destOf)
    {
        foreach (var f in Engine.FirstVolumes(files))
        {
            _t.Text = "푸는 중 · " + Path.GetFileName(f);
            string? pw = null;
            while (true)
            {
                try { await Engine.ExtractAsync(f, destOf(f), pw, null, Settings.Overwrite, new Progress<int>(v => _bar.Value = v), CancellationToken.None); break; }
                catch (Exception ex) when (ex.Message.Contains("비밀번호") && (pw = Ask.Password(this, Path.GetFileName(f))) != null) { }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "생강집"); break; }
            }
        }
        Close();
    }
}
