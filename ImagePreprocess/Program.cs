using System.CommandLine;
using System.Drawing;
using OpenCvSharp;

namespace ImagePreprocess;

// コマンドライン引数を格納するクラス
// 指定されていないオプションは null
class PreprocessArgs {
  public required FileInfo Input { get; init; }
  public Rectangle? Crop { get; init; }
  public bool Gray { get; init; }
  public double? Bin { get; init; }
  public double? Scale { get; init; }
}

class Program {
  static async Task<int> Main(string[] args) {
    var pArgs = ParseArgs(args);
    if (pArgs == null) return 1;

    if (!pArgs.Input.Exists) {
      Console.WriteLine($"入力ファイルが見つかりません: {pArgs.Input.FullName}");
      return 1;
    }

    Mat src = Cv2.ImRead(pArgs.Input.FullName, ImreadModes.Unchanged);
    if (src.Empty()) {
      Console.WriteLine("画像の読み込みに失敗しました");
      return 1;
    }

    var suffixList = new List<string>();

    try {
      if (pArgs.Crop.HasValue) {
        var next = ImagePreprocessor.Crop(src, pArgs.Crop.Value);
        src.Dispose();
        src = next;
        suffixList.Add("crop");
      }

      if (pArgs.Gray) {
        var next = ImagePreprocessor.Grayscale(src);
        src.Dispose();
        src = next;
        suffixList.Add("gray");
      }

      if (pArgs.Bin.HasValue) {
        var next = ImagePreprocessor.Binarize(src, pArgs.Bin.Value);
        src.Dispose();
        src = next;
        suffixList.Add("bin");
      }

      if (pArgs.Scale.HasValue) {
        var next = ImagePreprocessor.Scale(src, pArgs.Scale.Value);
        src.Dispose();
        src = next;
        suffixList.Add("scale");
      }

      // 出力ファイル名の生成と保存
      var baseName = Path.GetFileNameWithoutExtension(pArgs.Input.Name);
      var suffix = suffixList.Count > 0 ? "_" + string.Join("_", suffixList) : "_out";
      var outPath = Path.Combine(Environment.CurrentDirectory, baseName + suffix + ".png");

      Cv2.ImWrite(outPath, src);
      Console.WriteLine($"変換後のファイルを保存しました: {outPath}");
    } finally {
      src?.Dispose();
    }

    return 0;
  }

  // コマンドライン引数を解析して PreprocessArgs を返す
  // 解析に失敗した場合は null を返す
  static PreprocessArgs? ParseArgs(string[] args) {
    var inputOption = new Option<FileInfo>("--input", "入力画像ファイルパス") { IsRequired = true };
    var cropOption = new Option<string?>("--crop", "切り出し (x,y,width,height)");
    var grayOption = new Option<bool>("--gray", "グレースケール化");
    var binOption = new Option<double?>("--bin", "二値化の閾値 (例: 128)");
    var scaleOption = new Option<double?>("--scale", "拡大縮小の倍率 (例: 1.5)");

    var rootCommand = new RootCommand("画像前処理ツール");
    rootCommand.AddOption(inputOption);
    rootCommand.AddOption(cropOption);
    rootCommand.AddOption(grayOption);
    rootCommand.AddOption(binOption);
    rootCommand.AddOption(scaleOption);

    var parseResult = rootCommand.Parse(args);

    if (parseResult.Errors.Count > 0 || args.Contains("--help") || args.Contains("-h")) {
      rootCommand.InvokeAsync(args).Wait();
      return null;
    }

    // crop 文字列を Rectangle にパース
    Rectangle? cropRect = null;
    var cropStr = parseResult.GetValueForOption(cropOption);
    if (!string.IsNullOrEmpty(cropStr)) {
      var parts = cropStr.Split(',');
      if (parts.Length == 4 &&
          int.TryParse(parts[0], out int cx) &&
          int.TryParse(parts[1], out int cy) &&
          int.TryParse(parts[2], out int cw) &&
          int.TryParse(parts[3], out int ch)) {
        cropRect = new Rectangle(cx, cy, cw, ch);
      } else {
        Console.WriteLine("crop引数は x,y,width,height で指定します");
        return null;
      }
    }

    return new PreprocessArgs {
      Input = parseResult.GetValueForOption(inputOption)!,
      Crop = cropRect,
      Gray = parseResult.GetValueForOption(grayOption),
      Bin = parseResult.GetValueForOption(binOption),
      Scale = parseResult.GetValueForOption(scaleOption),
    };
  }
}
