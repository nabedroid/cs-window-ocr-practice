using Windows.Graphics.Imaging;
using Windows.Storage;

namespace WindowCapture;

class Program {
  static async Task Main(string[] args) {
    if (args.Length == 0) {
      // 引数がない場合は、使用法と現在の有効なウィンドウ一覧を表示して終了
      Console.WriteLine("使用法: WindowCaptureDemo.exe <ウィンドウタイトル>");
      Console.WriteLine("\n--- 現在表示されている有効なウィンドウ一覧 ---");

      var windows = WindowCaptureService.GetAvailableWindows()
                                        .Distinct()
                                        .OrderBy(x => x)
                                        .ToList();
      foreach (var w in windows) {
        Console.WriteLine($" - {w}");
      }
      return;
    }

    // 引数からウィンドウタイトルを取得
    string windowTitle = args[0];
    Console.WriteLine($"キャプチャ対象: {windowTitle}");

    // インスタンス化して、使い回しできるようにする
    using var service = new WindowCaptureService();

    try {
      // デバイス等は使いまわしたまま、ターゲットをセットしてセッションを開始
      service.SetTargetWindow(windowTitle);
      service.StartCapture();
      Console.WriteLine("[Service] キャプチャセッションを開始しました。");

      // 定期的なキャプチャをシミュレーション（2秒おきに3回）
      for (int i = 1; i <= 3; i++) {
        string currentTime = DateTime.Now.ToString("yyyyMMddHHmmss");
        string outputFile = $"{windowTitle}_{currentTime}.png";

        Console.WriteLine($"\n[{i}/3] キャプチャ取得中... 出力先: {outputFile}");

        try {
          // FrameArrived イベントからの非同期フレーム確保
          var softwareBitmap = await service.CaptureAsync();

          await SaveBitmap(softwareBitmap, outputFile);

          Console.WriteLine($"[{i}/3] キャプチャ完了");
        } catch (Exception captureEx) {
          Console.WriteLine($"[{i}/3] キャプチャ失敗: {captureEx.Message}");

          // ウィンドウが消滅している場合は、既に Dispose となっているためループを抜ける
          if (captureEx.Message.Contains("対象のウィンドウが存在しません")) {
            Console.WriteLine("ウィンドウがないため処理を中断します。");
            break;
          }
          // 最小化のエラーなどは次回のループで復帰する可能性があるため継続する
        }

        if (i < 3) {
          Console.WriteLine("次のキャプチャまで2秒待機します...");
          await Task.Delay(2000);
        }
      }

      Console.WriteLine("\n[Service] 全てのスケジュールされたキャプチャ処理が完了しました。");
    } catch (Exception ex) {
      Console.WriteLine($"[エラー/例外]: {ex.Message}");
      Console.WriteLine(ex.StackTrace);
    } finally {
      // Finally で明示的にストップさせることも可能（DisposeでもStopCaptureは呼ばれます）
      service.StopCapture();
    }
  }

  private static async Task SaveBitmap(SoftwareBitmap softwareBitmap, string outputPath) {
    StorageFolder currentFolder = await StorageFolder.GetFolderFromPathAsync(Environment.CurrentDirectory);
    StorageFile file = await currentFolder.CreateFileAsync(outputPath, CreationCollisionOption.ReplaceExisting);

    using (var stream = await file.OpenAsync(FileAccessMode.ReadWrite)) {
      var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
      encoder.SetSoftwareBitmap(softwareBitmap);
      await encoder.FlushAsync();
    }
  }
}
