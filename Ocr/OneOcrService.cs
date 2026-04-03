using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Ocr;

/// <summary>
/// SnippingTool で使用されている oneocr を C# から呼び出して OCR を実行するサービスクラス
/// </summary>
/// <remarks>
/// SnippingTool フォルダにある oneocr.dll、oneocr.onemodel、onnxruntime.dll を res/SnippingTool フォルダに配置する必要がある
/// SnippingTool の場所は PowerShell で Get-AppxPackage Microsoft.ScreenSketch を実行し、InstallLocation を確認することでわかる
/// また、WindowsApps は通常のファイルアクセスではアクセスできないため、Microsoft.ScreenSketch_xxx フォルダに直接移動する必要がある
/// SnippingTool のアップデートで API が変更された場合、動作しなくなる可能性がある
/// </remarks>
public class OneOcrService : IOcrService {

  public string ServiceName => "OneOcr";

  private long _context;
  private long _pipeline;
  private bool _isInitialized = false;

  // P/Invoke structs and methods
  [StructLayout(LayoutKind.Sequential)]
  private struct Img {
    public int t;
    public int col;
    public int row;
    public int _unk;
    public long step;
    public IntPtr data_ptr;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct BoundingBox {
    public float x1; public float y1;
    public float x2; public float y2;
    public float x3; public float y3;
    public float x4; public float y4;
  }

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long CreateOcrInitOptions(out long ctx);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long OcrInitOptionsSetUseModelDelayLoad(long ctx, byte flag);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long CreateOcrPipeline(string modelPath, string key, long ctx, out long pipeline);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long CreateOcrProcessOptions(out long opt);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long OcrProcessOptionsSetMaxRecognitionLineCount(long opt, long count);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long RunOcrPipeline(long pipeline, ref Img img, long opt, out long instance);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrLineCount(long instance, out long count);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrLine(long instance, long index, out long line);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrLineContent(long line, out IntPtr content);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrLineBoundingBox(long line, out IntPtr boundingBoxPtr);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrLineWordCount(long instance, out long count);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrWord(long instance, long index, out long word);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrWordContent(long word, out IntPtr content);

  [DllImport("oneocr.dll", CallingConvention = CallingConvention.Cdecl)]
  private static extern long GetOcrWordBoundingBox(long word, out IntPtr boundingBoxPtr);

  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool SetDllDirectory(string lpPathName);

  public OneOcrService(string dataPath = "./res/SnippingTool") {
    string fullPath = Path.GetFullPath(dataPath);
    if (Directory.Exists(fullPath)) {
      SetDllDirectory(fullPath);
    }

    try {
      long res = CreateOcrInitOptions(out _context);
      if (res != 0) throw new Exception("Failed to create OCR init options.");

      res = OcrInitOptionsSetUseModelDelayLoad(_context, 0);
      if (res != 0) throw new Exception("Failed to set model delay load.");

      // Snipping tool's fixed magic key for onnx model
      string key = "kj)TGtrK>f]b[Piow.gU+nC@s\"\"\"\"\"\"4";

      // Allow loading the model from the specified DLL directory
      string modelPath = Path.Combine(fullPath, "oneocr.onemodel");

      res = CreateOcrPipeline(modelPath, key, _context, out _pipeline);
      if (res != 0) throw new Exception($"Failed to create OCR pipeline. Ensure oneocr.onemodel exists. code={res}");

      _isInitialized = true;
    } catch (DllNotFoundException) {
      throw new Exception("oneocr.dll or onnxruntime.dll not found. Please ensure they are placed in the SnippingTool folder.");
    }
  }

  public Task<OcrServiceResult> RecognizeAsync(Bitmap bitmap) {
    if (!_isInitialized)
      throw new InvalidOperationException("Service not initialized.");

    // Convert the input bitmap to Format32bppArgb (Bgra8)
    using Bitmap formatBmp = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
    using (Graphics g = Graphics.FromImage(formatBmp)) {
      g.DrawImageUnscaled(bitmap, 0, 0);
    }

    BitmapData bmpData = formatBmp.LockBits(
        new Rectangle(0, 0, formatBmp.Width, formatBmp.Height),
        ImageLockMode.ReadOnly,
        PixelFormat.Format32bppArgb);

    try {
      int step = Image.GetPixelFormatSize(formatBmp.PixelFormat) / 8 * formatBmp.Width;
      Img img = new Img {
        t = 3, // Type representing BGRA or similar 4-channel layout
        col = formatBmp.Width,
        row = formatBmp.Height,
        _unk = 0,
        step = step,
        data_ptr = bmpData.Scan0
      };

      long res = CreateOcrProcessOptions(out long opt);
      if (res != 0) throw new Exception("Failed to create process options.");

      res = OcrProcessOptionsSetMaxRecognitionLineCount(opt, 1000);
      if (res != 0) throw new Exception("Failed to set max lines.");

      res = RunOcrPipeline(_pipeline, ref img, opt, out long instance);
      if (res != 0) throw new Exception($"Failed to run pipeline. code={res}");

      var result = ParseOcrInstance(instance);
      return Task.FromResult(result);
    } finally {
      formatBmp.UnlockBits(bmpData);
    }
  }

  private OcrServiceResult ParseOcrInstance(long instance) {
    var result = new OcrServiceResult();
    StringBuilder fullText = new StringBuilder();

    long res = GetOcrLineCount(instance, out long lineCount);
    if (res != 0) return result;

    for (long i = 0; i < lineCount; i++) {
      res = GetOcrLine(instance, i, out long line);
      if (res != 0 || line == 0) continue;

      res = GetOcrLineContent(line, out IntPtr lineContentPtr);
      if (res != 0) continue;

      string lineText = PtrToStringUTF8(lineContentPtr) ?? string.Empty;
      fullText.AppendLine(lineText);

      var lineObj = new Line { Text = lineText };

      res = GetOcrLineBoundingBox(line, out IntPtr boundPtr);
      if (res == 0 && boundPtr != IntPtr.Zero) {
        var box = Marshal.PtrToStructure<BoundingBox>(boundPtr);
        lineObj.Bounds = new Rectangle(
            (int)box.x1, (int)box.y1,
            (int)Math.Max(0, box.x2 - box.x1),
            (int)Math.Max(0, box.y3 - box.y1)
        );
      }

      res = GetOcrLineWordCount(line, out long wordCount);
      if (res == 0) {
        for (long j = 0; j < wordCount; j++) {
          res = GetOcrWord(line, j, out long word);
          if (res != 0 || word == 0) continue;

          res = GetOcrWordContent(word, out IntPtr wordContentPtr);
          if (res != 0) continue;

          string wordText = PtrToStringUTF8(wordContentPtr) ?? string.Empty;
          var wordObj = new Word { Text = wordText };

          res = GetOcrWordBoundingBox(word, out IntPtr wordBoundPtr);
          if (res == 0 && wordBoundPtr != IntPtr.Zero) {
            var wBox = Marshal.PtrToStructure<BoundingBox>(wordBoundPtr);
            wordObj.Bounds = new Rectangle(
                (int)wBox.x1, (int)wBox.y1,
                (int)Math.Max(0, wBox.x2 - wBox.x1),
                (int)Math.Max(0, wBox.y3 - wBox.y1)
            );
          }
          lineObj.Words.Add(wordObj);
        }
      }

      result.Lines.Add(lineObj);
    }

    result.Text = fullText.ToString().TrimEnd();
    return result;
  }

  private static string? PtrToStringUTF8(IntPtr ptr) {
    if (ptr == IntPtr.Zero) return null;

    int length = 0;
    while (Marshal.ReadByte(ptr, length) != 0) {
      length++;
    }

    byte[] buffer = new byte[length];
    Marshal.Copy(ptr, buffer, 0, length);
    return Encoding.UTF8.GetString(buffer);
  }

  public void Dispose() {
    _isInitialized = false;
  }
}
