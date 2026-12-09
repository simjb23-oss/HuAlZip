using System.IO;
using System.Windows;

namespace GingerZip;

public partial class App : Application
{
    static void Snapshot(Window w, string path)
    {
        var el = (System.Windows.FrameworkElement)w.Content; var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(w);
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(el.ActualWidth * dpi.DpiScaleX), (int)(el.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        bmp.Render(el); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        using var f = File.Create(path); enc.Save(f);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var a = e.Args;
        // 탐색기 오른쪽 클릭 메뉴에서 온 명령: 창 없이 작은 진행 창만 띄워 처리
        if (a.Length >= 2 && a[0] is "--extract-here" or "--extract-folder")
        {
            var files = a.Skip(1).ToList();
            var w = new ProgressWindow(); MainWindow = w; w.Show();
            await w.ExtractAsync(files, f => a[0] == "--extract-here" ? Path.GetDirectoryName(f)! : Engine.DefaultDest(f));
            return;
        }
        if (a.Length >= 1 && a[0] == "--register") { Shell.Register(); Shutdown(); return; }
        if (a.Length >= 1 && a[0] == "--unregister") { Shell.Unregister(); Shutdown(); return; }
        var main = new MainWindow(); MainWindow = main; main.Show();
        // 개발용: GINGERZIP_SNAPSHOT=파일.png;초 → 그 시간 뒤 창을 그림으로 저장하고 끝낸다(화면 캡처 없이 창만)
        if (Environment.GetEnvironmentVariable("GINGERZIP_SNAPSHOT") is { } snap)
        {
            var parts = snap.Split(';'); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(parts.Length > 1 ? double.Parse(parts[1]) : 3) };
            t.Tick += (_, _) => { t.Stop(); Snapshot(main, parts[0]); Shutdown(); }; t.Start();
        }
        if (a.Length >= 2 && a[0] == "--compress") main.StartCompress(a.Skip(1).ToArray());
        else if (a.Length > 1 && a.All(File.Exists)) await main.ExtractManyAsync(a.ToList()); // 압축 파일 여러 개 → 병렬로 풀기
        else if (a.Length == 1 && File.Exists(a[0])) await main.OpenAsync(a[0]);
    }
}
