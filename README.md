# Olmost

`Olmost` 是一個 Windows 桌面工具，會把資料夾中的語音檔批次轉成逐字稿，再對逐字稿做模糊搜尋並輸出 HTML 報表。

## 目前功能

- 批次處理語音檔：`wav`、`mp3`、`m4a`、`aac`、`flac`、`wma`
- 逐字稿輸出含時間區間
- 支援 `||` 多關鍵字
- 支援 `*` 萬用字元模糊搜尋
- 支援 `synonyms.json` 同義詞展開
- 可直接重複搜尋既有逐字稿 `.txt`
- HTML 報表會列出命中關鍵字、時間區間、前後 20 字

## 使用方式

畫面上有 3 個欄位：

- `關鍵字`
  - 可留白
  - 支援 `||` 與 `*`
  - 若留白，會自動使用 `synonyms.json` 中所有 `enabled = true` 的詞
- `來源資料夾`
  - 完整處理模式：放音檔
  - 只搜尋既有逐字稿模式：放 `.txt`
- `synonyms.json`

按鈕有兩種模式：

- `開始完整處理`
  - 音檔 -> 逐字稿 -> 搜尋 -> HTML 報表
- `只搜尋既有逐字稿`
  - 直接對 `.txt` 逐字稿重新搜尋

## 輸出規則

輸出會直接寫回來源檔案所在資料夾。

如果來源音檔是 `for_whisper.wav`，會產生：

- `for_whisper_ggml-medium.bin_逐字檔.txt`
- `for_whisper_ggml-medium.bin_逐字檔_Report_yyyyMMddHHmmss.html`

如果來源是既有逐字稿 `for_whisper_ggml-medium.bin_逐字檔.txt`，重跑搜尋後會產生新的：

- `for_whisper_ggml-medium.bin_逐字檔_Report_yyyyMMddHHmmss.html`

逐字稿格式範例：

```text
[00:00:00 -> 00:00:09]: (電話聲)
[00:00:09 -> 00:00:12]: 欸 你好 是林慈玉林小姐嗎
[00:00:12 -> 00:00:12]: 對 對
```

## 搜尋規則

- 一般關鍵字可跨行命中
- `*` 萬用字元代表 `0` 到 `10` 個字元，且也可跨行命中
- 若輸入的 wildcard 關鍵字去掉 `*` 後命中某個啟用中的同義詞群，會把整組詞轉成對應 wildcard 形式再搜尋
  - 例如 `理*專` 命中群組 `["理專", "理財專員", "理財人員"]`
  - 實際展開為 `理*專`、`理*員`
- 搜尋時會忽略逐字稿中的時間標籤，不會被 `[00:00:00 -> 00:00:09]:` 影響
- 如果命中跨越多個時間段，報表會列出合併後的時間區間

## 模型檔

Whisper 模型請放在以下任一位置：

- `models\ggml-medium.bin`
- `models\ggml-small.bin`
- `models\ggml-base.bin`
- 或使用環境變數 `OLMOST_MODEL_PATH`

程式會依序優先找：

1. `ggml-medium.bin`
2. `ggml-small.bin`
3. `ggml-base.bin`

## 專案結構

```text
Olmost/
  models/
  src/
    Olmost.App/
    Olmost.Core/
  tests/
    Olmost.Tests/
  synonyms.json
  build.ps1
  run-tests.ps1
```

## 建置

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

執行檔位置：

```text
src\Olmost.App\bin\Debug\net9.0-windows\Olmost.App.exe
```

## 測試

```powershell
powershell -ExecutionPolicy Bypass -File .\run-tests.ps1
```

## 備註

- `synonyms.json` 放在專案根目錄時，程式會自動帶入
- `models/` 內的模型檔體積很大，`.gitignore` 已預設忽略

