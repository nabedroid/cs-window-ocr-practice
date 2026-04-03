using System.Runtime.InteropServices;
using System.Text;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;

namespace WindowCapture;

/// <summary>
/// Windowをキャプチャするクラス
/// </summary>
public class WindowCaptureService : IDisposable {
  // --- P/Invoke Definitions ---
  [DllImport("d3d11.dll", EntryPoint = "D3D11CreateDevice", PreserveSig = true)]
  private static extern int D3D11CreateDevice(IntPtr pAdapter, int driverType, IntPtr software, uint flags, IntPtr pFeatureLevels, uint featureLevels, uint sdkVersion, out IntPtr ppDevice, out int pFeatureLevel, out IntPtr ppImmediateContext);

  [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice", PreserveSig = true)]
  private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

  [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
  private static extern IntPtr FindWindow(string? lpClassName, string lpWindowName);

  [DllImport("user32.dll")]
  private static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);
  private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

  [DllImport("user32.dll", CharSet = CharSet.Unicode)]
  private static extern int GetWindowText(IntPtr hWnd, StringBuilder strText, int maxCount);

  [DllImport("user32.dll")]
  private static extern bool IsWindowVisible(IntPtr hWnd);

  [DllImport("user32.dll")]
  private static extern bool IsIconic(IntPtr hWnd);

  [DllImport("user32.dll")]
  private static extern bool IsWindow(IntPtr hWnd);

  // --- Target Information & WGC State & D3D Device ---
  private IDirect3DDevice _device;
  private IntPtr _targetHwnd = IntPtr.Zero;
  private GraphicsCaptureItem? _captureItem;
  private Direct3D11CaptureFramePool? _framePool;
  private GraphicsCaptureSession? _session;
  private Windows.Graphics.SizeInt32 _currentSize;

  // on-demand にフレームを出力するための待機・キャッシュ管理
  private TaskCompletionSource<SoftwareBitmap>? _tcs;
  private Direct3D11CaptureFrame? _cachedFrame;
  private SoftwareBitmap? _lastBitmap;

  private readonly object _lockObj = new object();
  private bool _isDisposed = false;

  public WindowCaptureService() {
    _device = CreateD3DDevice();
  }

  private static IDirect3DDevice CreateD3DDevice() {
    int hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out IntPtr d3dDevice, out _, out IntPtr context);
    if (hr < 0) throw new Exception($"D3D11CreateDevice failed (hr: {hr})");

    hr = CreateDirect3D11DeviceFromDXGIDevice(d3dDevice, out IntPtr winrtDevicePtr);
    if (hr < 0) throw new Exception($"CreateDirect3D11DeviceFromDXGIDevice failed (hr: {hr})");

    // .NET 8 (CsWinRT) 環境においては MarshalInterface を使用
    var device = WinRT.MarshalInterface<IDirect3DDevice>.FromAbi(winrtDevicePtr);

    Marshal.Release(winrtDevicePtr);
    Marshal.Release(d3dDevice);
    if (context != IntPtr.Zero) Marshal.Release(context);

    return device;
  }

  /// <summary>
  /// 現在表示されている有効なウィンドウのタイトル一覧を取得します。
  /// </summary>
  public static IEnumerable<string> GetAvailableWindows() {
    var windows = new List<string>();
    EnumWindows((hWnd, lParam) =>
    {
      if (IsWindowVisible(hWnd)) {
        var sb = new StringBuilder(256);
        GetWindowText(hWnd, sb, 256);
        var title = sb.ToString();

        if (!string.IsNullOrWhiteSpace(title)) {
          windows.Add(title);
        }
      }
      return true;
    }, IntPtr.Zero);

    return windows;
  }

  /// <summary>
  /// キャプチャ対象となるウィンドウのタイトルを設定します。
  /// デバイス初期化の必要なく対象を切り替えられます。
  /// </summary>
  public void SetTargetWindow(string windowTitle) {
    CheckDisposed();

    StopCapture(); // 前のセッションが動いている場合は止める

    IntPtr hWnd = FindWindow(null, windowTitle);
    if (hWnd == IntPtr.Zero)
      throw new Exception($"対象のウィンドウ '{windowTitle}' が見つかりませんでした。");

    _targetHwnd = hWnd;
  }

  /// <summary>
  /// 対象ウィンドウのキャプチャセッションを開始します。
  /// FrameArrived イベントがバックグラウンドで開始されます。
  /// </summary>
  public void StartCapture() {
    CheckDisposed();

    if (_targetHwnd == IntPtr.Zero)
      throw new Exception("対象のウィンドウが設定されていません。先に SetTargetWindow を呼び出してください。");

    if (!IsWindow(_targetHwnd))
      throw new Exception("設定された対象のウィンドウは既に存在しません。");

    StopCapture();

    // Windows 11 API にて HWND から GraphicsCaptureItem を生成
    Windows.UI.WindowId windowId = new Windows.UI.WindowId { Value = (ulong)(_targetHwnd.ToInt64()) };
    _captureItem = GraphicsCaptureItem.TryCreateFromWindowId(windowId);

    if (_captureItem == null)
      throw new Exception("GraphicsCaptureItem の生成に失敗しました。対象ウィンドウが存在しないかキャプチャ不可です。");

    _captureItem.Closed += (s, e) => StopCapture();

    _currentSize = _captureItem.Size;

    _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
        _device,
        DirectXPixelFormat.B8G8R8A8UIntNormalized,
        2,
        _currentSize);

    _framePool.FrameArrived += OnFrameArrived;

    _session = _framePool.CreateCaptureSession(_captureItem);
    _session.IsCursorCaptureEnabled = false; // カーソルは不要なためキャプチャしない
    _session.IsBorderRequired = false;
    _session.StartCapture();
  }

  /// <summary>
  /// キャプチャセッションを停止します。
  /// </summary>
  public void StopCapture() {
    lock (_lockObj) {
      _session?.Dispose();
      _session = null;

      _framePool?.Dispose();
      _framePool = null;

      _tcs?.TrySetCanceled();
      _tcs = null;

      _cachedFrame?.Dispose();
      _cachedFrame = null;
      _lastBitmap = null;

      _captureItem = null;
    }
  }

  /// <summary>
  /// セッションに流れてきている直近1フレームを取り出します。（非同期）
  /// このメソッドを定期的に呼び出すことで、毎回セッションを初期化するコストを抑えられます。
  /// </summary>
  public async Task<SoftwareBitmap> CaptureAsync() {
    CheckDisposed();

    if (_session == null || _framePool == null)
      throw new Exception("キャプチャが開始されていません。先に StartCapture() を呼び出してください。");

    // ターゲットウィンドウが消滅しているか確認
    if (!IsWindow(_targetHwnd)) {
      StopCapture();
      Dispose();
      throw new Exception("対象のウィンドウが存在しません。キャプチャを停止し、リソースを破棄しました。");
    }

    // ターゲットウィンドウが最小化されているか確認
    // 最小化中 FrameArrived は止まりますが、元のサイズに戻れば再開するためここでエラーとだけして落としません。
    if (IsIconic(_targetHwnd)) {
      throw new Exception("ターゲットウィンドウが最小化されています。フレームを取得できません。");
    }

    SoftwareBitmap? bitmapToEncode = null;
    Direct3D11CaptureFrame? frameToConvert = null;
    Task<SoftwareBitmap>? bitmapTask = null;

    lock (_lockObj) {
      if (_tcs != null && !_tcs.Task.IsCompleted) {
        throw new Exception("すでにキャプチャ要求が進行中です。");
      }

      if (_cachedFrame != null) {
        // 新しい未処理のフレームがキャッシュされていればそれを使う
        frameToConvert = _cachedFrame;
        _cachedFrame = null;
      } else if (_lastBitmap != null) {
        // ウィンドウの更新がなく FrameArrived が来ていない場合、手元の最新画像を再利用する
        bitmapToEncode = _lastBitmap;
      } else {
        // 全くフレームがない（StartCapture直後など）場合は到着を待つ
        _tcs = new TaskCompletionSource<SoftwareBitmap>();
        bitmapTask = _tcs.Task;
      }
    }

    if (frameToConvert != null) {
      try {
        bitmapToEncode = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frameToConvert.Surface);
        lock (_lockObj) {
          _lastBitmap = bitmapToEncode;
        }
      } finally {
        frameToConvert.Dispose();
      }
    } else if (bitmapTask != null) {
      // フレーム取得までのタイムアウト（静止時は _lastBitmap が処理されるため、ここに来るのは初期化待ちのみ）
      var timeoutTask = Task.Delay(3000);
      var completedTask = await Task.WhenAny(bitmapTask, timeoutTask);

      if (completedTask == timeoutTask) {
        lock (_lockObj) {
          _tcs?.TrySetCanceled();
          _tcs = null;
        }
        throw new Exception("フレームの取得がタイムアウトしました。ウィンドウが描画を行っていない可能性があります。");
      }

      bitmapToEncode = await bitmapTask;
    }

    if (bitmapToEncode == null)
      throw new Exception("画像データを取得できませんでした。");

    return bitmapToEncode;
  }

  /// <summary>
  /// 同期的にフレームを取得します。
  /// </summary>
  public SoftwareBitmap Capture() {
    return CaptureAsync().GetAwaiter().GetResult();
  }

  private async void OnFrameArrived(Direct3D11CaptureFramePool sender, object args) {
    Direct3D11CaptureFrame? frame = null;
    try {
      frame = sender.TryGetNextFrame();
      if (frame == null) return;

      // ウィンドウサイズが変更された場合、フレームプールの再構築 (Recreate) を行う
      if (frame.ContentSize.Width != _currentSize.Width ||
          frame.ContentSize.Height != _currentSize.Height) {
        _currentSize = frame.ContentSize;
        sender.Recreate(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _currentSize);
      }

      TaskCompletionSource<SoftwareBitmap>? tcsToComplete = null;

      lock (_lockObj) {
        // Capture が要求待ちであれば TCS を処理対象として取得
        if (_tcs != null && !_tcs.Task.IsCompleted) {
          tcsToComplete = _tcs;
          _tcs = null;
        } else {
          // 要求がなければフレームをキャッシュする（古いものは破棄）
          _cachedFrame?.Dispose();
          _cachedFrame = frame;
          _lastBitmap = null; // 更新が入ったので画像キャッシュをリセット

          frame = null; // finallyでDisposeさせないようにする
        }
      }

      if (tcsToComplete != null) {
        var bitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame!.Surface);
        lock (_lockObj) {
          _lastBitmap = bitmap;
        }
        tcsToComplete.TrySetResult(bitmap);
      }
    } catch (Exception ex) {
      lock (_lockObj) {
        _tcs?.TrySetException(ex);
        _tcs = null;
      }
    } finally {
      frame?.Dispose();
    }
  }

  private void CheckDisposed() {
    if (_isDisposed)
      throw new ObjectDisposedException(nameof(WindowCaptureService));
  }

  public void Dispose() {
    if (_isDisposed) return;
    _isDisposed = true;

    StopCapture();

    // WinRT オブジェクト（CsWinRT）が IClosable(IDisposable) を実装している場合は Dispose
    (_device as IDisposable)?.Dispose();
    _device = null!;
  }
}
