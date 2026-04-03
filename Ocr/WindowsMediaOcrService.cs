using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;
using Windows.Storage.Streams;

namespace Ocr;

/// <summary>
/// Window.Media.OCR を使用して OCR を実行するサービスクラス
/// </summary>
public class WindowsMediaOcrService : IOcrService {

  private readonly OcrEngine _ocrEngine;
  public string ServiceName => "WindowsMediaOcr";

  public WindowsMediaOcrService() {
    // 日本語、またはシステムのデフォルト言語を試行
    var language = new Language("ja");
    if (OcrEngine.IsLanguageSupported(language)) {
      _ocrEngine = OcrEngine.TryCreateFromLanguage(language);
    } else {
      _ocrEngine = OcrEngine.TryCreateFromUserProfileLanguages();
    }

    if (_ocrEngine == null) {
      throw new NotSupportedException("システムでOCRがサポートされていないか、言語パッケージがインストールされていません。");
    }
  }

  /// <summary>
  /// System.Drawing.Bitmap を受け取って OCR を実行します
  /// </summary>
  public async Task<OcrServiceResult> RecognizeAsync(Bitmap bitmap) {
    SoftwareBitmap? softwareBitmap = null;

    try {
      softwareBitmap = ToSoftwareBitmap(bitmap);
      var winRtResult = await _ocrEngine.RecognizeAsync(softwareBitmap);
      
      // 共通の OcrServiceResult にマッピング
      var result = new OcrServiceResult {
        Text = winRtResult.Text
      };

      foreach (var line in winRtResult.Lines) {
        var lineObj = new Line {
          Text = line.Text
        };
        
        int minX = int.MaxValue;
        int minY = int.MaxValue;
        int maxX = int.MinValue;
        int maxY = int.MinValue;

        foreach (var word in line.Words) {
          var rect = word.BoundingRect;
          var wBounds = new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height);
          lineObj.Words.Add(new Word {
            Text = word.Text,
            Bounds = wBounds
          });

          if (wBounds.Left < minX) minX = wBounds.Left;
          if (wBounds.Top < minY) minY = wBounds.Top;
          if (wBounds.Right > maxX) maxX = wBounds.Right;
          if (wBounds.Bottom > maxY) maxY = wBounds.Bottom;
        }

        if (minX != int.MaxValue) { // 単語が存在した場合
            lineObj.Bounds = new Rectangle(minX, minY, maxX - minX, maxY - minY);
        }

        result.Lines.Add(lineObj);
      }
      return result;
    } finally {
      softwareBitmap?.Dispose();
    }
  }

  /// <summary>
  /// System.Drawing.Bitmap を Windows.Graphics.Imaging.SoftwareBitmap に変換する
  /// </summary>
  private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap) {
    var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
    var bmpData = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);

    int bytesCount = Math.Abs(bmpData.Stride) * bitmap.Height;
    byte[] rgbValues = new byte[bytesCount];

    Marshal.Copy(bmpData.Scan0, rgbValues, 0, bytesCount);
    bitmap.UnlockBits(bmpData);

    IBuffer buffer = CryptographicBuffer.CreateFromByteArray(rgbValues);

    var softwareBitmap = SoftwareBitmap.CreateCopyFromBuffer(buffer, BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Premultiplied);

    return softwareBitmap;
  }

  public void Dispose() {}
}
