using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BreakInfinity;
using FAPI_QoLMod.Core;
using FAPI_QoLMod.Modules;
using UnityEngine;

namespace FAPI_QoLMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.yu-ituki.fapi.qolmod";
        public const string PluginName = "FAPI QoL Mod";
        public const string PluginVersion = "1.3.0";

        private static readonly FieldInfo GameManagerInstanceField =
            typeof(GameManager).GetField("_i", BindingFlags.Static | BindingFlags.NonPublic);

        // 設定項目
        private ConfigEntry<KeyCode> _toggleMenuKey;
        private ConfigEntry<float> _uiScaleMultiplier;
        private ConfigEntry<UiLanguageMode> _uiLanguage;
        private ConfigEntry<float> _autoTickInterval;

        private ConfigEntry<bool> _autoFarmImprove;
        private ConfigEntry<bool> _autoManualPlot;
        private ConfigEntry<bool> _autoWormLarva;
        private ConfigEntry<bool> _autoMilkDistribute;
        private ConfigEntry<bool> _autoTradeCenter;
        private ConfigEntry<bool> _tradeExcludeSoulCost;
        private ConfigEntry<bool> _autoRecycleEquip;
        private ConfigEntry<bool> _cardChargeHighlight;

        private ConfigEntry<bool> _autoStageEnabled;
        private ConfigEntry<bool> _autoStageIncludeEternal;
        private ConfigEntry<int> _autoStageMinClearWave;
        private ConfigEntry<float> _autoStageRecheckMinutes;

        // 汎用基盤＆モジュール
        private PersistentUiHost _uiHost;
        private ScaledGuiWindow _window;
        private readonly AutoStageModule _autoStage = new AutoStageModule();

        // ランタイム状態
        private bool _showWindow = true;
        private float _tickTimer;
        private float _cardUiTimer;
        private int _improvableCardCount;
        private int _totalRecycledSession;

        private string _farmStatus = "-";
        private string _manualPlotStatus = "-";
        private string _wormStatus = "-";
        private string _milkStatus = "-";
        private string _tradeStatus = "-";
        private string _recycleStatus = "-";

        private void Awake()
        {
            _toggleMenuKey = Config.Bind("General", "ToggleMenuKey", KeyCode.F8, "Key to toggle the QoL panel");
            _uiScaleMultiplier = Config.Bind("General", "UIScaleMultiplier", 1.1f, "UI scale multiplier (0.7 - 2.0)");
            _uiLanguage = Config.Bind("General", "Language", UiLanguageMode.Auto, "UI language (Auto / Japanese / English)");
            _autoTickInterval = Config.Bind("General", "AutoTickIntervalSeconds", 2.0f, "Interval for periodic auto tasks (seconds)");

            _autoFarmImprove = Config.Bind("Farming", "AutoUpgradeImprovements", false, "Auto-upgrade Permanent Improvements (P1-P9)");
            _autoManualPlot = Config.Bind("Farming", "AutoHarvestAndReplantManualPlots", false, "Auto-harvest and replant highest plant on non-sprinkler plots");
            _autoWormLarva = Config.Bind("WormMilk", "AutoDistributeWormLarva", true, "Auto-distribute Worm Larva evenly across unlocked confections");
            _autoMilkDistribute = Config.Bind("WormMilk", "AutoDistributeMilk", true, "Auto-distribute Milk evenly across unlocked boosts");

            _autoTradeCenter = Config.Bind("TradeCenter", "AutoTradeAndReload", false, "Auto-trade upgrades & reload using free charges");
            _tradeExcludeSoulCost = Config.Bind("TradeCenter", "ExcludeSoulCostTrades", true, "Exclude trades that cost Soul (premium currency)");

            _autoRecycleEquip = Config.Bind("Equipment", "AutoRecycleWeakerEquipment", false, "Auto-recycle equipment weaker than currently equipped");
            _cardChargeHighlight = Config.Bind("Card", "HighlightImprovableCards", true, "Highlight cards that gain bonus when charged");

            _autoStageEnabled = Config.Bind("AutoStage", "Enabled", false, "Enable 2-phase Auto Stage Progression (Explore <-> Item Farm)");
            _autoStageIncludeEternal = Config.Bind("AutoStage", "IncludeEternal", false, "Include Eternal (Difficulty 4) in Auto Stage");
            _autoStageMinClearWave = Config.Bind("AutoStage", "MinClearWave", 20, "Minimum wave threshold to avoid low-wave death zones");
            _autoStageRecheckMinutes = Config.Bind("AutoStage", "RecheckMinutes", 10f, "Minutes to farm before re-checking Explore targets");

            Loc.Mode = _uiLanguage.Value;

            // BepInEx.cfg の HideManagerGameObject 設定に依存せず永続動作する専用ホストを生成
            _window = new ScaledGuiWindow(9481204, 20f, 60f, 450f, 780f);
            _uiHost = PersistentUiHost.Create("FAPI_QoLMod_Host");
            _uiHost.OnTick += OnHostTick;
            _uiHost.OnDrawGui += OnHostDrawGui;

            Logger.LogInfo($"{PluginName} v{PluginVersion} loaded! Press {_toggleMenuKey.Value} to toggle menu.");
        }

        private void OnDestroy()
        {
            if (_uiHost != null)
            {
                _uiHost.OnTick -= OnHostTick;
                _uiHost.OnDrawGui -= OnHostDrawGui;
                Destroy(_uiHost.gameObject);
            }
        }

        /// <summary>
        /// GameManager.i の getter を呼ばず（タイトル画面で空の GameManager が自動生成されるのを防止）、
        /// 本編シーンとセーブデータが読み込み済みのときのみ GameManager を返す。
        /// </summary>
        private static GameManager GetLoadedGameManager()
        {
            var gm = GameManagerInstanceField?.GetValue(null) as GameManager;
            if (gm == null || gm.PD == null || gm.FAMA == null || gm.WBM == null || gm.COFM == null || gm.TOMA == null)
            {
                return null;
            }
            if (gm.PD.PlantCollection == null || gm.PD.PlantCollection.Count == 0)
            {
                return null;
            }
            return gm;
        }

        private void OnHostTick()
        {
            if (Input.GetKeyDown(_toggleMenuKey.Value))
            {
                _showWindow = !_showWindow;
            }

            var gm = GetLoadedGameManager();
            if (gm == null)
            {
                return;
            }

            // 自動ステージ攻略は死亡・MAX到達を正確に捉えるため毎フレーム監視
            try
            {
                _autoStage.Tick(
                    gm,
                    _autoStageEnabled.Value,
                    _autoStageIncludeEternal.Value,
                    _autoStageMinClearWave.Value,
                    _autoStageRecheckMinutes.Value);
            }
            catch (Exception ex)
            {
                Logger.LogError($"AutoStage error: {ex}");
            }

            // カード画面が開いている間は0.3秒ごとにハイライトを更新
            _cardUiTimer += Time.unscaledDeltaTime;
            if (_cardUiTimer >= 0.3f)
            {
                _cardUiTimer = 0f;
                try
                {
                    CardChargeHighlightModule.UpdateCardHighlights(gm, _cardChargeHighlight.Value, out _improvableCardCount);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"CardHighlight error: {ex}");
                }
            }

            _tickTimer += Time.unscaledDeltaTime;
            float interval = Mathf.Max(0.5f, _autoTickInterval.Value);
            if (_tickTimer < interval)
            {
                return;
            }
            _tickTimer = 0f;

            RunAutoTasks(gm);
        }

        private void RunAutoTasks(GameManager gm)
        {
            try
            {
                if (_autoFarmImprove.Value)
                {
                    int plants = FarmingImprovementModule.UpgradeAllImprovements(gm, out int levels);
                    if (levels > 0)
                    {
                        _farmStatus = Loc.T($"自動強化: {plants}種 / +{levels} Lv", $"Auto: {plants} plants / +{levels} Lv");
                    }
                }

                if (_autoManualPlot.Value)
                {
                    if (AutoFarmManualPlotModule.ProcessManualPlots(gm, out int harvested, out int planted, out int plantId))
                    {
                        _manualPlotStatus = Loc.T($"自動収穫:{harvested} / 植付:{planted} (P{plantId})", $"Harvest:{harvested} / Plant:{planted} (P{plantId})");
                    }
                }

                if (_autoRecycleEquip.Value)
                {
                    int recycled = AutoRecycleEquipmentModule.RecycleWeakerEquipment(gm, out int kept);
                    if (recycled > 0)
                    {
                        _totalRecycledSession += recycled;
                        _recycleStatus = Loc.T($"累計:{_totalRecycledSession}個分解 (強装備保持:{kept})", $"Total:{_totalRecycledSession} recycled (Kept:{kept})");
                    }
                }

                if (_autoWormLarva.Value)
                {
                    if (WormMilkDistributionModule.DistributeWormLarva(gm, out int slots, out BigDouble share))
                    {
                        _wormStatus = Loc.T($"自動配分: {slots}箇所へ各 {Form.Numb(share, 5, 2)}", $"Split: {slots} slots (+{Form.Numb(share, 5, 2)} ea)");
                    }
                }

                if (_autoMilkDistribute.Value)
                {
                    if (WormMilkDistributionModule.DistributeMilk(gm, false, out int slots, out BigDouble share))
                    {
                        _milkStatus = Loc.T($"自動配分: {slots}箇所へ各 {Form.Numb(share, 5, 2)}", $"Split: {slots} slots (+{Form.Numb(share, 5, 2)} ea)");
                    }
                }

                if (_autoTradeCenter.Value)
                {
                    if (TradeCenterModule.RunBatchTradeAndReload(gm, _tradeExcludeSoulCost.Value, out int trades, out int reloads))
                    {
                        _tradeStatus = Loc.T($"自動交換: {trades}件 / リロード: {reloads}回", $"Trades: {trades} / Reloads: {reloads}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"Auto task error: {ex}");
            }
        }

        private void OnHostDrawGui()
        {
            if (!_showWindow || _window == null) return;

            string title = Loc.T(
                $"FAPI QoL Mod v{PluginVersion} [{_toggleMenuKey.Value}で開閉]",
                $"FAPI QoL Mod v{PluginVersion} [{_toggleMenuKey.Value} Toggle]");

            string footer = Loc.T(
                "※タイトルバーをドラッグで移動 / 課金リロード購入はしません",
                "* Drag title bar to move / Never buys paid trade charges");

            _window.Draw(title, _uiScaleMultiplier.Value, DrawTopBar, DrawBody, footer);
        }

        private void DrawTopBar(ScaledGuiWindow ui)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T($"倍率:{_uiScaleMultiplier.Value:0.0}x", $"Scale:{_uiScaleMultiplier.Value:0.0}x"), ui.LabelStyle, GUILayout.Width(86f));
            if (GUILayout.Button("-", ui.ButtonStyle, GUILayout.Width(36f), GUILayout.Height(26f)))
            {
                _uiScaleMultiplier.Value = Mathf.Max(0.7f, Mathf.Round((_uiScaleMultiplier.Value - 0.1f) * 10f) / 10f);
            }
            if (GUILayout.Button("+", ui.ButtonStyle, GUILayout.Width(36f), GUILayout.Height(26f)))
            {
                _uiScaleMultiplier.Value = Mathf.Min(2.0f, Mathf.Round((_uiScaleMultiplier.Value + 0.1f) * 10f) / 10f);
            }
            if (GUILayout.Button(Loc.T("標準", "1.1x"), ui.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _uiScaleMultiplier.Value = 1.1f;
            }
            GUILayout.FlexibleSpace();
            string langBtn = Loc.IsJapanese ? "ENへ切替" : "日本語";
            if (GUILayout.Button(langBtn, ui.ButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
            {
                _uiLanguage.Value = Loc.IsJapanese ? UiLanguageMode.English : UiLanguageMode.Japanese;
                Loc.Mode = _uiLanguage.Value;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawBody(ScaledGuiWindow ui)
        {
            // 1. 農業：常設改良コーナー & 非スプリンクラー区画
            ui.BeginSection(Loc.T("■ 農業：常設改良 & 手動区画オート", "■ Farming: Improvements & Manual Plots"));
            if (GUILayout.Button(Loc.T("常設改良(P1〜P9)を今すぐ一括レベルアップ", "Upgrade All Improvements (P1-P9) Now"), ui.ButtonStyle, GUILayout.Height(30f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _farmStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else
                    {
                        int plants = FarmingImprovementModule.UpgradeAllImprovements(gm, out int levels);
                        _farmStatus = levels > 0
                            ? Loc.T($"完了: {plants}種 / +{levels} Lv", $"Done: {plants} plants / +{levels} Lv")
                            : Loc.T("強化可能な植物はありません", "No upgrades available");
                    }
                }
                catch (Exception ex)
                {
                    _farmStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }

            bool newAutoFarm = GUILayout.Toggle(_autoFarmImprove.Value, Loc.T(" 常設改良を自動で一括レベルアップする", " Auto-upgrade Permanent Improvements"), ui.ToggleStyle);
            if (newAutoFarm != _autoFarmImprove.Value) _autoFarmImprove.Value = newAutoFarm;
            GUILayout.Label(Loc.T($"状態: {_farmStatus}", $"Status: {_farmStatus}"), ui.StatusStyle);

            GUILayout.Space(4f);
            bool newAutoManualPlot = GUILayout.Toggle(_autoManualPlot.Value, Loc.T(" 非スプリンクラー区画を自動収穫＆最上位植直し", " Auto-harvest & replant highest on manual plots"), ui.ToggleStyle);
            if (newAutoManualPlot != _autoManualPlot.Value) _autoManualPlot.Value = newAutoManualPlot;

            if (GUILayout.Button(Loc.T("今すぐ非スプリンクラー区画を収穫＆植直し", "Harvest & Replant Manual Plots Now"), ui.ButtonStyle, GUILayout.Height(28f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _manualPlotStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else if (AutoFarmManualPlotModule.ProcessManualPlots(gm, out int harvested, out int planted, out int plantId))
                    {
                        _manualPlotStatus = Loc.T($"完了: 収穫{harvested} / 植付{planted} (P{plantId})", $"Done: Harvest {harvested} / Plant {planted} (P{plantId})");
                    }
                    else
                    {
                        _manualPlotStatus = Loc.T("収穫・植付できる手動区画なし", "No manual plots ready");
                    }
                }
                catch (Exception ex)
                {
                    _manualPlotStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }
            GUILayout.Label(Loc.T($"手動区画: {_manualPlotStatus}", $"Manual Plots: {_manualPlotStatus}"), ui.StatusStyle);
            ui.EndSection();

            // 2. ミミズ & ミルク 自動等分割
            ui.BeginSection(Loc.T("■ ミミズ(幼虫) ＆ ミルク 自動等分割", "■ Worm Larva & Milk Even Split"));
            bool newAutoWorm = GUILayout.Toggle(_autoWormLarva.Value, Loc.T(" ミミズ幼虫を自動で等分割振り分け", " Auto-split Worm Larva evenly"), ui.ToggleStyle);
            if (newAutoWorm != _autoWormLarva.Value) _autoWormLarva.Value = newAutoWorm;

            if (GUILayout.Button(Loc.T("今すぐ幼虫を等分割振り分け", "Split Worm Larva Now"), ui.ButtonStyle, GUILayout.Height(28f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _wormStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else if (WormMilkDistributionModule.DistributeWormLarva(gm, out int slots, out BigDouble share))
                    {
                        _wormStatus = Loc.T($"完了: {slots}箇所へ各 {Form.Numb(share, 5, 2)}", $"Done: {slots} slots (+{Form.Numb(share, 5, 2)} ea)");
                    }
                    else
                    {
                        _wormStatus = Loc.T("配分対象なし (残数不足 or 全適用済)", "Nothing to split");
                    }
                }
                catch (Exception ex)
                {
                    _wormStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }
            GUILayout.Label(Loc.T($"幼虫: {_wormStatus}", $"Larva: {_wormStatus}"), ui.StatusStyle);

            GUILayout.Space(4f);
            bool newAutoMilk = GUILayout.Toggle(_autoMilkDistribute.Value, Loc.T(" ミルクを自動で等分割振り分け", " Auto-split Milk evenly"), ui.ToggleStyle);
            if (newAutoMilk != _autoMilkDistribute.Value) _autoMilkDistribute.Value = newAutoMilk;

            if (GUILayout.Button(Loc.T("ミルクを全回収して綺麗に再等分割", "Reclaim & Rebalance All Milk"), ui.ButtonStyle, GUILayout.Height(28f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _milkStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else if (WormMilkDistributionModule.DistributeMilk(gm, true, out int slots, out BigDouble share))
                    {
                        _milkStatus = Loc.T($"再配分完了: {slots}箇所へ各 {Form.Numb(share, 5, 2)}", $"Rebalanced: {slots} slots ({Form.Numb(share, 5, 2)} ea)");
                    }
                    else
                    {
                        _milkStatus = Loc.T("配分対象なし (残数不足 or 全適用済)", "Nothing to split");
                    }
                }
                catch (Exception ex)
                {
                    _milkStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }
            GUILayout.Label(Loc.T($"ミルク: {_milkStatus}", $"Milk: {_milkStatus}"), ui.StatusStyle);
            ui.EndSection();

            // 3. 交易所 自動一括交換
            ui.BeginSection(Loc.T("■ 交易所：自動一括交換＆リロード", "■ Trading Post: Auto Trade & Reload"));
            if (GUILayout.Button(Loc.T("今すぐ一括交換＆自動リロード実行", "Run Batch Trade & Reload Now"), ui.ButtonStyle, GUILayout.Height(30f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _tradeStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else if (TradeCenterModule.RunBatchTradeAndReload(gm, _tradeExcludeSoulCost.Value, out int trades, out int reloads))
                    {
                        _tradeStatus = Loc.T($"完了: 交換 {trades}件 / リロード {reloads}回", $"Done: {trades} trades / {reloads} reloads");
                    }
                    else
                    {
                        _tradeStatus = Loc.T("実行できる取引・リロードなし", "No eligible trades or charges");
                    }
                }
                catch (Exception ex)
                {
                    _tradeStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }

            bool newAutoTrade = GUILayout.Toggle(_autoTradeCenter.Value, Loc.T(" チャージがあれば自動で交換＆リロード", " Auto-trade & reload when charges ready"), ui.ToggleStyle);
            if (newAutoTrade != _autoTradeCenter.Value) _autoTradeCenter.Value = newAutoTrade;

            bool newExcludeSoul = GUILayout.Toggle(_tradeExcludeSoulCost.Value, Loc.T(" ソウル(課金コイン)消費取引を除外", " Exclude trades costing Soul"), ui.ToggleStyle);
            if (newExcludeSoul != _tradeExcludeSoulCost.Value) _tradeExcludeSoulCost.Value = newExcludeSoul;

            GUILayout.Label(Loc.T($"交易所: {_tradeStatus}", $"Trade: {_tradeStatus}"), ui.StatusStyle);
            ui.EndSection();

            // 4. 装備品：自動リサイクル
            ui.BeginSection(Loc.T("■ 装備品：自動リサイクル (上位互換のみ保持)", "■ Equipment: Auto Recycle Weaker Items"));
            bool newAutoRecycle = GUILayout.Toggle(_autoRecycleEquip.Value, Loc.T(" 装備中より強い装備以外を自動リサイクル", " Auto-recycle weaker items (keep upgrades)"), ui.ToggleStyle);
            if (newAutoRecycle != _autoRecycleEquip.Value) _autoRecycleEquip.Value = newAutoRecycle;

            if (GUILayout.Button(Loc.T("今すぐリサイクル実行", "Recycle Weaker Items Now"), ui.ButtonStyle, GUILayout.Height(28f)))
            {
                try
                {
                    var gm = GetLoadedGameManager();
                    if (gm == null)
                    {
                        _recycleStatus = Loc.T("ゲーム読み込み待機中...", "Waiting for game load...");
                    }
                    else
                    {
                        int recycled = AutoRecycleEquipmentModule.RecycleWeakerEquipment(gm, out int kept);
                        _totalRecycledSession += recycled;
                        _recycleStatus = recycled > 0
                            ? Loc.T($"完了: {recycled}個分解 / 累計:{_totalRecycledSession} (強装備保持:{kept})", $"Done: {recycled} recycled / Total:{_totalRecycledSession} (Kept:{kept})")
                            : Loc.T($"対象なし (強装備保持:{kept})", $"None to recycle (Kept:{kept})");
                    }
                }
                catch (Exception ex)
                {
                    _recycleStatus = $"Error: {ex.Message}";
                    Logger.LogError(ex);
                }
            }
            GUILayout.Label(Loc.T($"装備: {_recycleStatus}", $"Equip: {_recycleStatus}"), ui.StatusStyle);
            ui.EndSection();

            // 5. カード：チャージ上昇ハイライト
            ui.BeginSection(Loc.T("■ カード：チャージ上昇ハイライト", "■ Cards: Charge Upgrade Highlight"));
            bool newCardHighlight = GUILayout.Toggle(_cardChargeHighlight.Value, Loc.T(" 上がるカードに緑バッジ(▲上昇率)を表示", " Show green ▲ gain badge on upgradable cards"), ui.ToggleStyle);
            if (newCardHighlight != _cardChargeHighlight.Value) _cardChargeHighlight.Value = newCardHighlight;
            GUILayout.Label(Loc.T($"カード画面表示中の上昇対象: {_improvableCardCount}枚", $"Upgradable cards on screen: {_improvableCardCount}"), ui.StatusStyle);
            ui.EndSection();

            // 6. ステージ自動攻略 (開拓 ↔ 装備ファーム)
            ui.BeginSection(Loc.T("■ ステージ自動攻略 (開拓 ↔ 装備ファーム)", "■ Auto Stage (Explore <-> Item Farm)"));
            bool newAutoStage = GUILayout.Toggle(_autoStageEnabled.Value, Loc.T(" 自動ステージ攻略を有効にする", " Enable Auto Stage Progression"), ui.ToggleStyle);
            if (newAutoStage != _autoStageEnabled.Value) _autoStageEnabled.Value = newAutoStage;

            bool newIncludeEternal = GUILayout.Toggle(_autoStageIncludeEternal.Value, Loc.T(" Eternal(難易度4)も対象に含める", " Include Eternal (Difficulty 4)"), ui.ToggleStyle);
            if (newIncludeEternal != _autoStageIncludeEternal.Value) _autoStageIncludeEternal.Value = newIncludeEternal;

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T($"再開拓間隔: {_autoStageRecheckMinutes.Value:0}分", $"Re-check: {_autoStageRecheckMinutes.Value:0}m"), ui.LabelStyle, GUILayout.Width(155f));
            if (GUILayout.Button("-5", ui.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _autoStageRecheckMinutes.Value = Mathf.Max(1f, _autoStageRecheckMinutes.Value - 5f);
            }
            if (GUILayout.Button("+5", ui.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _autoStageRecheckMinutes.Value = Mathf.Min(60f, _autoStageRecheckMinutes.Value + 5f);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.T($"最低生存W: {_autoStageMinClearWave.Value}W", $"Min Wave: {_autoStageMinClearWave.Value}W"), ui.LabelStyle, GUILayout.Width(155f));
            if (GUILayout.Button("-5", ui.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _autoStageMinClearWave.Value = Mathf.Max(5, _autoStageMinClearWave.Value - 5);
            }
            if (GUILayout.Button("+5", ui.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _autoStageMinClearWave.Value = Mathf.Min(100, _autoStageMinClearWave.Value + 5);
            }
            GUILayout.EndHorizontal();

            if (GUILayout.Button(Loc.T("履歴・クールダウンをリセットして再開拓", "Reset History & Re-Explore Now"), ui.ButtonStyle, GUILayout.Height(28f)))
            {
                _autoStage.ResetState(Loc.T("手動リセット → 開拓再開", "Manual reset -> Exploring"));
            }

            if (!string.IsNullOrEmpty(_autoStage.DetailLine))
            {
                GUILayout.Label(_autoStage.DetailLine, ui.StatusStyle);
            }
            GUILayout.Label(Loc.T($"状態: {_autoStage.StatusLine}", $"Status: {_autoStage.StatusLine}"), ui.StatusStyle);
            ui.EndSection();
        }
    }
}
