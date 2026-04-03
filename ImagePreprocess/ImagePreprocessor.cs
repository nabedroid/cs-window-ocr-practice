using System.Drawing;
using OpenCvSharp;

namespace ImagePreprocess;

/// <summary>
/// 画像の前処理を行うクラス
/// </summary>
public static class ImagePreprocessor {

  // 画像を指定した矩形で切り出す
  public static Mat Crop(Mat src, Rectangle region) {
    var rect = new Rect(region.X, region.Y, region.Width, region.Height);
    // はみ出しを防止
    rect = rect.Intersect(new Rect(0, 0, src.Width, src.Height));
    return src.Clone(rect);
  }
    
    // 画像を二値化する
    // グレースケール画像でない場合はあらかじめグレースケールに変換される
    public static Mat Binarize(Mat src, double threshold = 127) {
        var dest = new Mat();
        Mat gray = src.Channels() == 1 ? src : Grayscale(src);
        Cv2.Threshold(gray, dest, threshold, 255, ThresholdTypes.Binary);
        return dest;
    }
    
    // 画像をグレースケールに変換する
    public static Mat Grayscale(Mat src) {
        var dest = new Mat();
        if (src.Channels() == 3) {
            Cv2.CvtColor(src, dest, ColorConversionCodes.BGR2GRAY);
        } else if (src.Channels() == 4) {
            Cv2.CvtColor(src, dest, ColorConversionCodes.BGRA2GRAY);
        } else {
            src.CopyTo(dest);
        }
        return dest;
    }
    
    // 画像を指定倍率で拡大縮小する
    public static Mat Scale(Mat src, double scaleFactor) {
        var dest = new Mat();
        Cv2.Resize(src, dest, new OpenCvSharp.Size(), scaleFactor, scaleFactor, InterpolationFlags.Linear);
        return dest;
    }
}
