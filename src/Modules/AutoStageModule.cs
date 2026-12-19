using System;
using System.Collections.Generic;
using FAPI_QoLMod.Core;
using UnityEngine;

namespace FAPI_QoLMod.Modules
{
    public enum AutoStagePhase
    {
        Idle,
        Explore,
        Farm
    }

    public readonly struct StageKey : IEquatable<StageKey>
    {
        public readonly int Area;       // 1..81
        public readonly int Difficulty; // 1=Easy, 2=Medium, 3=Hard, 4=Eternal

        public StageKey(int area, int difficulty)
        {
            Area = area;
            Difficulty = difficulty;
        }

        public bool Equals(StageKey other) => Area == other.Area && Difficulty == other.Difficulty;
        public override bool Equals(object obj) => obj is StageKey other && Equals(other);
        public override int GetHashCode() => (Area * 397) ^ Difficulty;

        public string ToDisplayString()
        {
            int world = (Area - 1) / 9 + 1;
            int sub = (Area - 1) % 9 + 1;
            string diffName = Difficulty switch
            {
                1 => Loc.T("初級", "Easy"),
                2 => Loc.T("中級", "Medium"),
                3 => Loc.T("上級", "Hard"),
                4 => "Eternal",
                _ => $"D{Difficulty}"
            };
            return $"{world}-{sub} {diffName}";
        }
    }

    /// <summary>
    /// 2フェーズ自動ステージ攻略モジュール
    /// Phase 1 (Explore): 未MAXのエリアを初級→中級→上級×若い順で開拓し、ウェーブクリア合計数を稼ぐ
    /// Phase 2 (Farm): 全未MAXが壁に当たったら、20W以上進める中で ItemRating 最強のステージに留まって装備を掘る
    /// </summary>
    public class AutoStageModule
    {
        private class StagePenalty
        {
            public float WallCooldownUntil;       // 壁(ベスト更新0)の解除時刻 (unscaledTime)
            public float ShortDeathCooldownUntil; // 20W未満死亡の解除時刻 (unscaledTime)
        }

        // BattleMap.RefreshAreaDesc() から抽出した全81エリアの (IRating, Bonusesv)
        private static readonly (double Rating, int Bonuses)[] AreaItemTable = new (double, int)[82]
        {
            (0, 0), // dummy [0]
            // World 1 (1..9)
            (25.0, 1), (50.0, 1), (75.0, 1), (100.0, 2), (125.0, 2), (150.0, 2), (175.0, 3), (200.0, 3), (250.0, 4),
            // World 2 (10..18)
            (250.0, 4), (300.0, 4), (400.0, 4), (500.0, 5), (600.0, 5), (800.0, 5), (1000.0, 6), (1250.0, 6), (1500.0, 7),
            // World 3 (19..27)
            (1500.0, 7), (1750.0, 7), (2000.0, 7), (2250.0, 8), (2500.0, 8), (3000.0, 8), (3500.0, 9), (4000.0, 9), (5000.0, 10),
            // World 4 (28..36)
            (5000.0, 10), (6000.0, 10), (7000.0, 10), (8000.0, 11), (9000.0, 11), (10000.0, 11), (12500.0, 12), (15000.0, 12), (20000.0, 13),
            // World 5 (37..45)
            (20000.0, 13), (22500.0, 13), (25000.0, 13), (27500.0, 14), (30000.0, 14), (32500.0, 14), (35000.0, 15), (40000.0, 15), (45000.0, 16),
            // World 6 (46..54)
            (50000.0, 16), (60000.0, 16), (70000.0, 16), (80000.0, 17), (90000.0, 17), (100000.0, 17), (110000.0, 18), (120000.0, 18), (130000.0, 19),
            // World 7 (55..63)
            (500000.0, 19), (750000.0, 19), (1100000.0, 19), (1600000.0, 20), (2300000.0, 20), (3400000.0, 20), (5000000.0, 21), (7500000.0, 21), (10000000.0, 22),
            // World 8 (64..72)
            (50000000.0, 22), (75000000.0, 22), (110000000.0, 23), (160000000.0, 23), (240000000.0, 23), (360000000.0, 24), (540000000.0, 24), (810000000.0, 24), (1200000000.0, 25),
            // World 9 (73..81)
            (2000000000.0, 25), (3000000000.0, 25), (4000000000.0, 26), (5000000000.0, 26), (6000000000.0, 26), (7000000000.0, 27), (8000000000.0, 27), (9000000000.0, 27), (10000000000.0, 28)
        };

        private const int HistoryCapacity = 5;
        private readonly LinkedList<StageKey> _recentHistory = new LinkedList<StageKey>();
        private readonly Dictionary<StageKey, StagePenalty> _penalties = new Dictionary<StageKey, StagePenalty>();

        public AutoStagePhase Phase { get; private set; } = AutoStagePhase.Idle;
        public string StatusLine { get; private set; } = "停止中";
        public string DetailLine { get; private set; } = "";

        private bool _wasEnabled;
        private int _lastGameOver;
        private StageKey _trackedStage;
        private bool _hasTrackedStage;
        private int _runStartBestProgress;
        private int _runMaxStage;
        private float _switchBlockUntil;
        private float _farmRecheckAt;
        private double _lastReincLevel = -1;
        private int _lastAscensionCount = -1;

        public void ResetState(string reason = "リセット完了")
        {
            _recentHistory.Clear();
            _penalties.Clear();
            _hasTrackedStage = false;
            _runMaxStage = 0;
            _farmRecheckAt = 0f;
            Phase = AutoStagePhase.Explore;
            StatusLine = reason;
            DetailLine = "";
        }

        public void Tick(GameManager gm, bool enabled, bool includeEternal, int minClearWave, float recheckMinutes)
        {
            if (gm == null || gm.PD == null || gm.BTM == null || gm.BGO == null)
            {
                return;
            }

            if (!enabled)
            {
                if (_wasEnabled)
                {
                    _wasEnabled = false;
                    Phase = AutoStagePhase.Idle;
                    StatusLine = "停止中";
                    DetailLine = "";
                }
                return;
            }

            var pd = gm.PD;

            // ポータル・チャレンジ・チュートリアル中は安全のため一時停止
            if (pd.portalActive)
            {
                StatusLine = "一時停止 (ポータル実行中)";
                return;
            }
            if (pd.CurrentChallenge != 0)
            {
                StatusLine = $"一時停止 (チャレンジ #{pd.CurrentChallenge})";
                return;
            }
            if (pd.TutorialOn != 0)
            {
                StatusLine = "一時停止 (チュートリアル中)";
                return;
            }

            // 転生またはアセンション検知でクールダウン＆履歴を自動リセット
            if (_lastReincLevel >= 0 && (pd.ReincarnationLevel != _lastReincLevel || pd.AscensionCount != _lastAscensionCount))
            {
                ResetState("転生/アセンション検知 → 開拓再開");
            }
            _lastReincLevel = pd.ReincarnationLevel;
            _lastAscensionCount = pd.AscensionCount;

            // ゲーム標準のオートエリアがONなら競合回避のためOFFにする
            if (pd.AreaAuto > 0)
            {
                pd.AreaAuto = 0;
                if (gm.BFUI != null && gm.BFUI.AutoAreaWheel != null)
                {
                    gm.BFUI.AutoAreaWheel.SetActive(false);
                }
            }

            float now = Time.unscaledTime;

            // ONにした直後の初期化
            if (!_wasEnabled)
            {
                _wasEnabled = true;
                _lastGameOver = pd.GameOver;
                if (Phase == AutoStagePhase.Idle)
                {
                    Phase = AutoStagePhase.Explore;
                }
                StartTrackingCurrentStage(pd);

                // 今いる場所が開拓モードで既にMAX済みならすぐ次へ移動
                if (pd.GameOver == 0 && Phase == AutoStagePhase.Explore)
                {
                    int maxW = GetMaxWave(_trackedStage.Difficulty);
                    if (GetProgress(pd, _trackedStage) >= maxW)
                    {
                        DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: false, reason: "現在エリアMAX済");
                        return;
                    }
                }
            }

            // マップ切替演出中の待機
            if (now < _switchBlockUntil)
            {
                _lastGameOver = pd.GameOver;
                return;
            }

            // 1. 戦闘中 (GameOver == 0)
            if (pd.GameOver == 0)
            {
                var currentKey = new StageKey(pd.CurrentArea, pd.CurrentDifficulty);
                if (!_hasTrackedStage || !_trackedStage.Equals(currentKey) || _lastGameOver != 0)
                {
                    StartTrackingCurrentStage(pd);
                }

                if (pd.CurrentStage > _runMaxStage)
                {
                    _runMaxStage = pd.CurrentStage;
                }

                int curBest = GetProgress(pd, _trackedStage);
                int maxWave = GetMaxWave(_trackedStage.Difficulty);

                if (Phase == AutoStagePhase.Explore)
                {
                    DetailLine = $"[開拓] {_trackedStage.ToDisplayString()} ({curBest}/{maxWave}) 今回:{_runMaxStage}W";

                    // MAXウェーブ達成 → 死ぬのを待たずに即座に次の開拓先へ
                    if (curBest >= maxWave || pd.CurrentStage > maxWave)
                    {
                        RecordHistory(_trackedStage);
                        DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: false, reason: $"{_trackedStage.ToDisplayString()} MAX達成!");
                    }
                }
                else if (Phase == AutoStagePhase.Farm)
                {
                    float remainSec = Mathf.Max(0f, _farmRecheckAt - now);
                    int min = Mathf.FloorToInt(remainSec / 60f);
                    int sec = Mathf.FloorToInt(remainSec % 60f);
                    DetailLine = $"[装備ファーム] {_trackedStage.ToDisplayString()} 今回:{_runMaxStage}W (再開拓まで {min}:{sec:00})";

                    // ファームタイマー経過＆最低20W到達済みなら、開拓モードへ復帰チェック
                    if (now >= _farmRecheckAt && _runMaxStage >= minClearWave)
                    {
                        if (HasAnyExploreCandidate(pd, includeEternal, now))
                        {
                            Phase = AutoStagePhase.Explore;
                            DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: false, reason: "ファーム完了 → 開拓再開");
                        }
                        else
                        {
                            // まだ開拓候補がないならタイマーを延長
                            _farmRecheckAt = now + recheckMinutes * 60f;
                        }
                    }
                }
            }
            // 2. 死亡検知 (GameOver: 0 -> 1)
            else if (pd.GameOver != 0 && _lastGameOver == 0)
            {
                OnRunDeath(gm, includeEternal, minClearWave, recheckMinutes, now);
            }

            _lastGameOver = pd.GameOver;
        }

        private void OnRunDeath(GameManager gm, bool includeEternal, int minClearWave, float recheckMinutes, float now)
        {
            var pd = gm.PD;
            if (!_hasTrackedStage)
            {
                StartTrackingCurrentStage(pd);
            }

            var stage = _trackedStage;
            int reached = _runMaxStage;
            int currentBest = GetProgress(pd, stage);
            int gained = currentBest - _runStartBestProgress;
            float cooldownSec = Math.Max(60f, recheckMinutes * 60f);

            RecordHistory(stage);

            if (Phase == AutoStagePhase.Explore)
            {
                if (reached < minClearWave)
                {
                    // 20W未満死亡: 開拓・ファーム両方に長めクールダウン
                    var p = GetOrCreatePenalty(stage);
                    p.ShortDeathCooldownUntil = now + cooldownSec;
                    p.WallCooldownUntil = now + cooldownSec;
                    DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: true,
                        reason: $"{stage.ToDisplayString()} {reached}W死亡(戦力不足)");
                }
                else if (gained <= 0)
                {
                    // ベスト更新なし: 壁判定 → クールダウン
                    var p = GetOrCreatePenalty(stage);
                    p.WallCooldownUntil = now + cooldownSec;
                    DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: true,
                        reason: $"{stage.ToDisplayString()} 壁(更新0 / {reached}W)");
                }
                else
                {
                    // ベスト更新あり: まだ伸びるのでペナルティなし、次優先度へ
                    DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: true,
                        reason: $"{stage.ToDisplayString()} +{gained}W更新!");
                }
            }
            else if (Phase == AutoStagePhase.Farm)
            {
                if (reached < minClearWave)
                {
                    // ファーム先なのに20W未満で死んだ → 1段階下の ItemRating へ降下
                    var p = GetOrCreatePenalty(stage);
                    p.ShortDeathCooldownUntil = now + cooldownSec;
                    DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: true,
                        reason: $"ファーム先 {stage.ToDisplayString()} {reached}W死亡 → 1段降下");
                }
                else if (now >= _farmRecheckAt)
                {
                    // ファーム時間経過 → 開拓モードへ復帰
                    Phase = AutoStagePhase.Explore;
                    DecideAndSwitch(gm, includeEternal, minClearWave, recheckMinutes, now, skipSkull: true,
                        reason: "ファーム時間満了 → 開拓再開");
                }
                else
                {
                    // 20W以上進めてファーム成功 → 同じ場所に留まって継続（ゲームの自動リスタートに任せる）
                    StatusLine = $"ファーム継続 ({stage.ToDisplayString()} / {reached}W到達)";
                }
            }
        }

        private void DecideAndSwitch(GameManager gm, bool includeEternal, int minClearWave, float recheckMinutes, float now, bool skipSkull, string reason)
        {
            var pd = gm.PD;

            // まず開拓モードの候補を探す
            if (Phase == AutoStagePhase.Explore)
            {
                if (TryPickBestExploreStage(pd, includeEternal, now, out StageKey nextExplore))
                {
                    StatusLine = $"{reason} → {nextExplore.ToDisplayString()}";
                    SwitchToStage(gm, nextExplore, skipSkull, now);
                    return;
                }

                // 開拓できる未MAXが尽きた → 装備ファームモードへ移行！
                Phase = AutoStagePhase.Farm;
                _farmRecheckAt = now + recheckMinutes * 60f;
                reason = $"{reason} → 全候補壁のため装備ファームへ";
            }

            // 装備ファームモード: 20W以上進める中で ItemRating 最強を選ぶ
            StageKey farmTarget = PickBestFarmStage(pd, includeEternal, now);
            StatusLine = $"{reason} ({farmTarget.ToDisplayString()})";
            SwitchToStage(gm, farmTarget, skipSkull, now);
        }

        private bool HasAnyExploreCandidate(PlayerData pd, bool includeEternal, float now)
        {
            return TryPickBestExploreStage(pd, includeEternal, now, out _);
        }

        private bool TryPickBestExploreStage(PlayerData pd, bool includeEternal, float now, out StageKey bestKey)
        {
            bestKey = default;
            bool found = false;
            double bestScore = double.NegativeInfinity;

            int maxDiff = GetMaxUnlockedDifficulty(pd, includeEternal);
            int maxArea = GetMaxUnlockedArea(pd);

            for (int diff = 1; diff <= maxDiff; diff++)
            {
                if (!IsDifficultyUnlocked(pd, diff, includeEternal)) continue;
                int maxWave = GetMaxWave(diff);

                for (int area = 1; area <= maxArea; area++)
                {
                    int prog = GetProgress(pd, area, diff);
                    if (prog >= maxWave) continue; // MAX済みは除外

                    var key = new StageKey(area, diff);
                    if (_penalties.TryGetValue(key, out var p))
                    {
                        if (now < p.WallCooldownUntil || now < p.ShortDeathCooldownUntil)
                        {
                            continue; // 壁 or 20W未満死亡クールダウン中
                        }
                    }

                    // 基本スコア: 初級→中級→上級×若いエリア優先
                    double score = 100000.0 - (diff * 10000.0) - (area * 10.0);

                    // 直近5件履歴による減点（同一エリアへのスタック防止）
                    score -= GetHistoryPenalty(key);

                    if (!found || score > bestScore)
                    {
                        found = true;
                        bestScore = score;
                        bestKey = key;
                    }
                }
            }

            return found;
        }

        private StageKey PickBestFarmStage(PlayerData pd, bool includeEternal, float now)
        {
            int maxDiff = GetMaxUnlockedDifficulty(pd, includeEternal);
            int maxArea = GetMaxUnlockedArea(pd);

            bool found = false;
            StageKey bestKey = new StageKey(1, 1);
            double bestRating = -1.0;

            for (int diff = 1; diff <= maxDiff; diff++)
            {
                if (!IsDifficultyUnlocked(pd, diff, includeEternal)) continue;

                for (int area = 1; area <= maxArea; area++)
                {
                    var key = new StageKey(area, diff);

                    // 直近で20W未満死亡したステージは敵を倒せないため除外
                    if (_penalties.TryGetValue(key, out var p) && now < p.ShortDeathCooldownUntil)
                    {
                        continue;
                    }

                    double rating = GetEffectiveItemRating(area, diff, pd.AscensionCount);
                    if (!found || rating > bestRating)
                    {
                        found = true;
                        bestRating = rating;
                        bestKey = key;
                    }
                }
            }

            return bestKey;
        }

        private void SwitchToStage(GameManager gm, StageKey target, bool skipSkull, float now)
        {
            var pd = gm.PD;

            pd.AreaPreSelected = target.Area;
            pd.WorldPreSelected = (target.Area - 1) / 9 + 1;
            pd.DifficultyPreSelected = target.Difficulty;

            pd.AreaSelected = target.Area;
            pd.WorldSelected = pd.WorldPreSelected;
            pd.DifficultySelected = target.Difficulty;

            if (gm.GAT != null)
            {
                gm.GAT.blockTime = 7.5f;
                gm.GAT.switchMapBlock = true;
            }
            pd.portalActive = false;
            if (gm.ACM != null) gm.ACM.CanPlayAnim = 0;
            if (gm.BPT != null) gm.BPT.TryToAutoLabor();

            gm.BGO.LastDif = pd.CurrentDifficulty;
            // 死亡時(skipSkull=true)はスカル二重獲得を防止、戦闘中切替(skipSkull=false)は正規獲得
            gm.BGO.ChangingMap(skipSkull);

            if (gm.OMS != null) gm.OMS.PerkModifier();

            // 切替演出(約2秒)の間は監視を待機し、切替先をトラッキング開始
            _switchBlockUntil = now + 3.0f;
            _trackedStage = target;
            _hasTrackedStage = true;
            _runStartBestProgress = GetProgress(pd, target);
            _runMaxStage = pd.StageSelected;
        }

        private void StartTrackingCurrentStage(PlayerData pd)
        {
            _trackedStage = new StageKey(pd.CurrentArea, pd.CurrentDifficulty);
            _hasTrackedStage = true;
            _runStartBestProgress = GetProgress(pd, _trackedStage);
            _runMaxStage = pd.CurrentStage;
        }

        private void RecordHistory(StageKey key)
        {
            _recentHistory.AddFirst(key);
            while (_recentHistory.Count > HistoryCapacity)
            {
                _recentHistory.RemoveLast();
            }
        }

        private double GetHistoryPenalty(StageKey key)
        {
            double penalty = 0.0;
            int idx = 0;
            foreach (var h in _recentHistory)
            {
                if (h.Equals(key))
                {
                    // 直近ほど強く減点してスタック防止
                    penalty += idx switch
                    {
                        0 => 1500.0,
                        1 => 900.0,
                        2 => 500.0,
                        3 => 250.0,
                        _ => 100.0
                    };
                }
                idx++;
            }
            return penalty;
        }

        private StagePenalty GetOrCreatePenalty(StageKey key)
        {
            if (!_penalties.TryGetValue(key, out var p))
            {
                p = new StagePenalty();
                _penalties[key] = p;
            }
            return p;
        }

        public static double GetEffectiveItemRating(int area, int difficulty, int ascensionCount)
        {
            if (area < 1 || area >= AreaItemTable.Length) return 0.0;
            var (baseRating, bonuses) = AreaItemTable[area];
            int reduction = (ascensionCount >= 30 ? 1 : 0) + (ascensionCount >= 40 ? 1 : 0);
            double diffMulti = difficulty switch
            {
                1 => 1.0,
                2 => 2.0,
                3 => 4.0,
                4 => 8.0,
                _ => 1.0
            };
            return baseRating * diffMulti * Math.Max(1, bonuses - reduction + 1);
        }

        public static int GetMaxWave(int difficulty)
        {
            return difficulty switch
            {
                1 => 100,
                2 => 200,
                3 => 300,
                4 => 400,
                _ => 100
            };
        }

        private static int GetMaxUnlockedArea(PlayerData pd)
        {
            int maxUnlocked = 1;
            for (int i = 1; i <= 81; i++)
            {
                maxUnlocked = i;
                bool cleared50 =
                    (pd.AreaEasyProgress != null && i < pd.AreaEasyProgress.Length && pd.AreaEasyProgress[i] >= 50) ||
                    (pd.AreaMediumProgress != null && i < pd.AreaMediumProgress.Length && pd.AreaMediumProgress[i] >= 50) ||
                    (pd.AreaHardProgress != null && i < pd.AreaHardProgress.Length && pd.AreaHardProgress[i] >= 50) ||
                    (pd.AreaEndlessProgress != null && i < pd.AreaEndlessProgress.Length && pd.AreaEndlessProgress[i] >= 50);

                if (!cleared50)
                {
                    break;
                }
            }
            return Math.Min(81, maxUnlocked);
        }

        private static int GetMaxUnlockedDifficulty(PlayerData pd, bool includeEternal)
        {
            if (includeEternal && pd.EternalUnlocked > 0) return 4;
            if (pd.HardUnlocked > 0) return 3;
            if (pd.MediumUnlocked > 0) return 2;
            return 1;
        }

        private static bool IsDifficultyUnlocked(PlayerData pd, int difficulty, bool includeEternal)
        {
            return difficulty switch
            {
                1 => true,
                2 => pd.MediumUnlocked > 0,
                3 => pd.HardUnlocked > 0,
                4 => includeEternal && pd.EternalUnlocked > 0,
                _ => false
            };
        }

        private static int GetProgress(PlayerData pd, StageKey key) => GetProgress(pd, key.Area, key.Difficulty);

        private static int GetProgress(PlayerData pd, int area, int difficulty)
        {
            int[] arr = difficulty switch
            {
                1 => pd.AreaEasyProgress,
                2 => pd.AreaMediumProgress,
                3 => pd.AreaHardProgress,
                4 => pd.AreaEndlessProgress,
                _ => null
            };
            if (arr == null || area < 0 || area >= arr.Length) return 0;
            return arr[area];
        }
    }
}
