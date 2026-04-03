# 概要
画像をOCRし、OCR結果を画像として出力するプログラム。
コンソール上に処理時間も出力する。

# 使い方

## ライブラリの準備

### oneocr
SnippingTool フォルダにある oneocr.dll、oneocr.onemodel、onnxruntime.dll を res/SnippingTool フォルダに配置する。
SnippingTool の場所は PowerShell で `Get-AppxPackage Microsoft.ScreenSketch` を実行し、InstallLocation を確認する。
なお、WindowsApps は通常のファイルアクセスではアクセスできないため、Microsoft.ScreenSketch_xxx フォルダに直接移動する。

### Tesseract
jpn.traineddata を res/tessdata に配置する。
traineddata は https://github.com/tesseract-ocr の tessdata_best、tessdata_fast などからダウンロード可能する。

## 実行
ビルドした後、コマンドプロンプトで以下のように実行する。
各 OCR ライブラリでOCRを実行した結果が出力される。

```
Ocr > bin\Debug\net10.0-windows10.0.22621.0\Ocr.exe <画像ファイルパス>
```