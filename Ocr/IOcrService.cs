using System.Drawing;

namespace Ocr;

/// <summary>
/// 共通の OCR サービスインターフェース
/// </summary>
public interface IOcrService : IDisposable {
  /// <summary>
  /// サービス名
  /// </summary>
  string ServiceName { get; }

  /// <summary>
  /// System.Drawing.Bitmap を受け取り、OCR結果を返す
  /// </summary>
  Task<OcrServiceResult> RecognizeAsync(Bitmap bitmap);
}
