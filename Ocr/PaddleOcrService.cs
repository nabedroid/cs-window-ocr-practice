using OpenCvSharp;
using OpenCvSharp.Extensions;
using Sdcb.PaddleInference;
using Sdcb.PaddleOCR;
using Sdcb.PaddleOCR.Models;
using Sdcb.PaddleOCR.Models.Local;
using System.Drawing;

namespace Ocr;

/// <summary>
/// PaddleOCR を利用して OCR を実行するためのサービスクラス
/// </summary>
public class PaddleOcrService : IOcrService {
  public string ServiceName => "PaddleOCR";

  private PaddleOcrAll _engine;

  public PaddleOcrService() {
    FullOcrModel model = LocalFullModels.JapanV4;

    _engine = new PaddleOcrAll(model, PaddleDevice.Mkldnn()) {
      AllowRotateDetection = true,
      Enable180Classification = true
    };
  }

  public async Task<OcrServiceResult> RecognizeAsync(Bitmap bitmap) {

    // 画像のフォーマット変換 (System.Drawing.Bitmap -> OpenCvSharp.Mat)
    using Mat src = BitmapConverter.ToMat(bitmap);
    if (src.Channels() == 4) {
      Cv2.CvtColor(src, src, ColorConversionCodes.BGRA2BGR);
    }

    // OCRの実行
    PaddleOcrResult paddleResult = _engine.Run(src);

    // 結果を共通インターフェース向けに変換
    var serviceResult = new OcrServiceResult {
      Text = paddleResult.Text ?? string.Empty
    };

    foreach (var region in paddleResult.Regions) {
      var lineObj = new Line {
        Text = region.Text ?? string.Empty
      };

      var rect = region.Rect.BoundingRect();
      lineObj.Bounds = new Rectangle(rect.X, rect.Y, rect.Width, rect.Height);

      serviceResult.Lines.Add(lineObj);
    }

    return serviceResult;
  }

  public void Dispose() {
    _engine.Dispose();
  }
}
