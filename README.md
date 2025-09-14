# NakiNavi
東京AI祭2025ハッカソンに応募したプロダクトです。  
ローカルで動く泣き声検知ツール（WPF）。  
Azure Custom Visionでの判定を想定していますが、鍵（Azure Custom Vision）が無くても、検知→WAV/スペクトログラム保存まで動きます。

## 挙動（かんたん説明）
- アプリを起動すると、見守りが始まります。
- 泣き声を検知すると、1回の泣き区間ごとに
  - `Data/audio/` に WAV を保存
  - `Data/spec/` に スペクトログラム画像（PNG）を保存
- Azure Custom Vision の環境変数（`CV_PRED_*` など）が設定されていれば、
  - 画像をクラウドで推論し、ラベルとスコアを表示・保存
- 環境変数が未設定でも、検知→保存は動作します（推論だけスキップ）。
- `Data/` 以下は個人データなので、リポには含めません（`.gitignore` 済み）。

## 動かし方（最短）
1. Windows 10/11、.NET 7+ を用意
2. 本リポジトリをクローン
3. `dotnet build` → `dotnet run`（またはVisual Studio で `.sln` を開いて実行）

## 追加設定（任意：Custom Vision を使う場合）
1. AzureでCustom Visionのリソース作成
2. 下記情報を取得
環境変数名：
`CV_PRED_KEY, CV_PRED_ENDPOINT, CV_PROJECT_ID, CV_PUBLISHED_NAME, CV_TRAIN_KEY, CV_TRAIN_ENDPOINT, CV_PRED_RESOURCE_ID`

## 注意
- `Data/audio`, `Data/spec` は個人データのため公開しません（.gitignore 済み）
- API キー等は `.env` ではなく **OS の環境変数**で設定してください（`.env.sample` は見本）
