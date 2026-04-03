using System.Drawing;

namespace Ocr;

/// <summary>
/// OCR サービスの共通の結果クラス
/// テキスト全体と、行ごとのテキストと座標を保持する
/// </summary>
public class OcrServiceResult {
  public string Text { get; set; } = string.Empty;
  public List<Line> Lines { get; set; } = new();
}

/// <summary>
/// 行ごとのテキストと座標、さらに行内の単語ごとのテキストと座標を保持するクラス
/// </summary>
public class Line {
  public string Text { get; set; } = string.Empty;
  public Rectangle Bounds { get; set; }
  public List<Word> Words { get; set; } = new();
}

/// <summary>
///  単一の単語と座標を保持するクラス
/// </summary>
public class Word {
  public string Text { get; set; } = string.Empty;
  public Rectangle Bounds { get; set; }
}
