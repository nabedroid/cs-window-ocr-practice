using System.Drawing;
using Tesseract;

namespace Ocr;

/// <summary>
/// Tesseract を利用して OCR を実行するサービスクラス
/// </summary>
/// <remarks>
/// jpn.traineddata を res/tessdata に配置する必要がある
/// traineddata は https://github.com/tesseract-ocr の tessdata_best、tessdata_fast などからダウンロード可能
/// </remarks>
public class TesseractOcrService : IOcrService {

  private readonly TesseractEngine _engine;

  public string ServiceName => "Tesseract";

  /// <summary>
  /// 指定されたパスの tessdata を用いて Tesseract を初期化します。
  /// デフォルトは "./tessdata", 言語は "jpn" です。
  /// オプションで EngineMode を Default にしています (LSTM等の新旧混成)
  /// </summary>
  public TesseractOcrService(string dataPath = "./res/tessdata", string language = "jpn") {
    _engine = new TesseractEngine(dataPath, language, EngineMode.Default);
  }

  /// <summary>
  /// System.Drawing.Bitmap を受け取って Tesseract で OCR を実行し、共通の OcrServiceResult を返します。
  /// </summary>
  public Task<OcrServiceResult> RecognizeAsync(Bitmap bitmap) {
    try {
      // Tesseract は Leptonica の Pix 形式の画像を入力にとるため変換する
      using (var pix = PixConverter.ToPix(bitmap))
      using (var page = _engine.Process(pix)) {
        var result = new OcrServiceResult {
          Text = page.GetText()
        };

        // 行と文字(単語)の座標取得
        using (var iter = page.GetIterator()) {
          iter.Begin();
          do {
            string lineText = iter.GetText(PageIteratorLevel.TextLine);
            if (!string.IsNullOrWhiteSpace(lineText)) {
              var lineObj = new Line {
                Text = lineText.TrimEnd('\r', '\n')
              };

              if (iter.TryGetBoundingBox(PageIteratorLevel.TextLine, out Rect lineRect)) {
                lineObj.Bounds = new Rectangle(lineRect.X1, lineRect.Y1, lineRect.Width, lineRect.Height);
              }

              result.Lines.Add(lineObj);
            }
          } while (iter.Next(PageIteratorLevel.TextLine));
        }

        return Task.FromResult(result);
      }
    } catch (Exception ex) {
      throw new Exception("Tesseract recognition failed", ex);
    }
  }

  public void Dispose() {
    _engine?.Dispose();
  }
}
