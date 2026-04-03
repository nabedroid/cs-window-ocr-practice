using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;

namespace Ocr;

class Program {
  static async Task Main(string[] args) {
    if (args.Length == 0 || args[0] == "--help" || args[0] == "-h") {
      Console.WriteLine("Usage: OcrDemo.exe <image_path> [--scale <float>] [--threshold <0-255>] [--resize-w <int>] [--resize-h <int>]");
      return;
    }

    string imagePath = args[0];

    if (File.Exists(imagePath) == false) {
      Console.WriteLine($"Error: File not found '{imagePath}'");
      return;
    }

    try {
      Console.WriteLine($"\nLoading image: {imagePath}");

      // 共通の Bitmap フォーマットとして一度だけ読み込み、前処理を適用する
      using var bitmap = (Bitmap)Image.FromFile(imagePath);

      // 各サービスのファクトリを作成
      var serviceFactories = new List<Func<IOcrService>> {
          () => new WindowsMediaOcrService(),
          () => new TesseractOcrService(),
          () => new OneOcrService(),
          () => new PaddleOcrService()
      };

      // 出力名用のプレフィックス作成
      string baseName = Path.GetFileNameWithoutExtension(imagePath);

      // サービスを順次実行
      foreach (var factory in serviceFactories) {
        IOcrService? service = null;
        // サービスの初期化に失敗した場合はスキップして次へ
        try {
          service = factory();
        } catch (Exception ex) {
          Console.WriteLine($"\n[Skip] Service initialization failed: {ex.Message}");
          continue;
        }

        using (service) {
          Console.WriteLine($"\n=== {service.ServiceName} ===");
          // OCR処理の実行と時間計測
          var sw = Stopwatch.StartNew();

          OcrServiceResult result;
          try {
            result = await service.RecognizeAsync(bitmap);
          } catch (Exception ex) {
            Console.WriteLine($"Error during recognition: {ex.Message}");
            continue;
          }

          sw.Stop();
          Console.WriteLine($"Total Execution Time: {sw.ElapsedMilliseconds} ms");

          // 画像の描画と出力
          string outFilename = $"{baseName}_{service.ServiceName}.png";
          string outPath = Path.Combine(Environment.CurrentDirectory, outFilename);
          DrawAndSaveResult(bitmap, result, outPath);
          Console.WriteLine($"Saved visual result to: {outFilename}");
        }
      }

    } catch (Exception ex) {
      Console.WriteLine($"An error occurred: {ex.Message}");
    }
  }

  // 抽出結果を画像に描画して保存するメソッド
  static void DrawAndSaveResult(Bitmap source, OcrServiceResult result, string outputPath) {
    using var outputBitmap = new Bitmap(source);
    using var g = Graphics.FromImage(outputBitmap);

    // アンチエイリアスなど描画品質設定
    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

    // 透過性を持たせた色を設定
    using var linePen = new Pen(Color.FromArgb(160, 255, 0, 0), 2);
    using var font = new Font(FontFamily.GenericSansSerif, 9, FontStyle.Bold);
    using var textBrush = new SolidBrush(Color.FromArgb(200, 0, 0, 255));
    using var bgBrush = new SolidBrush(Color.FromArgb(140, 255, 255, 255)); // 半透明白背景用

    foreach (var line in result.Lines) {
      // Lineのバウンディングボックス
      g.DrawRectangle(linePen, line.Bounds);

      // テキストの描画とその背景
      var textSize = g.MeasureString(line.Text, font);
      var textRect = new Rectangle(line.Bounds.X, line.Bounds.Y - (int)textSize.Height, (int)textSize.Width, (int)textSize.Height);
      // 枠外にはみ出ないように簡易調整
      if (textRect.Y < 0) {
        textRect.Y = line.Bounds.Y + line.Bounds.Height;
      }
      g.FillRectangle(bgBrush, textRect);
      g.DrawString(line.Text, font, textBrush, textRect.X, textRect.Y);
    }

    outputBitmap.Save(outputPath, ImageFormat.Png);
  }
}
