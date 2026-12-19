# Mod_FarmerAgainstPotatoesIdle
Farmer Against Potatoes Idle（FAPI）のMod群です。  
神ゲーなのでみんな布教用に100本くらい買ってください。（基本無料だけど）  

ゲームリンク  
https://store.steampowered.com/app/1535560  

# 公開中のMod
## FAPI_QoLMod
農業のポチポチとかミミズ・ミルクの振り分けとか交易所とか装備分解とかカード確認とかステージ周回とか、とにかくダルい作業が多すぎたので全部まとめて自動化するModを作ってみました。  
詳細は[こちら](./src/README.md)に書いてます。  

# 導入方法
まずは[BepInEx 5 (x64)](https://github.com/BepInEx/BepInEx/releases) をダウンロードしてきてください。  
バージョンは大きく変わらなければ他のものでも多分大丈夫です。（保証はしない）  
そうしたらダウンロードしたBepInExをゲームのインストールフォルダ直下に展開してください。  
展開すると `Farmer Against Potatoes Idle.exe` があるフォルダにBepInExフォルダやwinhttp.dllなどが置かれるはずです。  
（winhttp.dllはたまにウイルスチェッカーに引っかかるっぽいので何かあったら気にせず除外設定してください）  

その後、BepInEx/plugins フォルダ以下に[releases](https://github.com/yu-ituki/Mod_FarmerAgainstPotatoesIdle/releases)に上がっているzipを展開してください。  
基本的にはそれだけで動作します。  

# 各Modのビルド手順
## 開発環境
* Windows 10/11
* Visual Studio 2022
* .NET Framework 4.7.2

## ビルド手順
※事前に前述の導入方法に記載されているBepInExを入れておいてください。  

1. config.bat を編集し、自身のゲームインストールフォルダのパスを記載してください。  
2. config.bat を叩いてください。  
3. VisualStudio2022等でslnを開いてビルドしてください。  

ビルド後に生成される `FAPI_QoLMod.dll` を `BepInEx/plugins/FAPI_QoLMod` フォルダにコピーすれば動きます。  

# その他
`src/Core` にUIホストとか解像度スケーリングウィンドウとか言語切替あたりの汎用処理を分けてあるので、他ゲームのModを作るときにもそのまま使い回せます。  
その他不明点があれば[こちら](https://x.com/ituki_yu)に質問してきてください。  
あと良さげなModが出来たら自分も使いたいのでください。  

# ライセンスと免責
MITライセンスです。  
あと何も責任は取りません。  
