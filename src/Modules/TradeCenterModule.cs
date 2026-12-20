using System;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// 交易所 (Trading Post) の自動一括交換＆自動リロード機能
    /// </summary>
    public static class TradeCenterModule
    {
        public const int SoulResourceId = 4;

        /// <summary>
        /// リソースIDから鉱石グレード(1〜5)を返す。鉱石以外は 0 を返す。
        /// TownMain.CanDoDeal / GetDealResource より:
        /// 0=鉱石I, 1=鉱石II, 3=鉱石III, 5=鉱石IV, 7=鉱石V
        /// 2=プロテイン, 4=ソウル(課金コイン), 6=強化素材, 8=転生P, 9=遠征トークン
        /// </summary>
        public static int GetOreTier(int resourceId)
        {
            return resourceId switch
            {
                0 => 1,
                1 => 2,
                3 => 3,
                5 => 4,
                7 => 5,
                _ => 0
            };
        }

        /// <summary>
        /// ユーザー指定ルールに従って取引を実行すべきか判定する。
        /// ・よりよい鉱石になるものだけを交換 (fromOre > 0 && toOre > fromOre)
        /// ・非鉱石から鉱石になるものは交換 (fromOre == 0 && toOre > 0)
        /// ・鉱石から非鉱石になるものはNG (toOre == 0)
        /// ・鉱石からグレードダウン(または同格)の鉱石になるものはNG (toOre <= fromOre)
        /// ・オプション: Soul(ID=4)をコストにする取引を安全のため除外可能
        /// </summary>
        public static bool ShouldExecuteDeal(TradeData deal, bool excludeSoulCost)
        {
            if (deal == null || deal.Locked == 0 || deal.Sealed != 0)
            {
                return false;
            }

            int fromOre = GetOreTier(deal.CostResourceID);
            int toOre = GetOreTier(deal.BoughtResourceID);

            // 獲得先が鉱石でないなら常にNG (鉱石→非鉱石、非鉱石→非鉱石)
            if (toOre == 0)
            {
                return false;
            }

            // コストが非鉱石の場合
            if (fromOre == 0)
            {
                if (excludeSoulCost && deal.CostResourceID == SoulResourceId)
                {
                    return false;
                }
                return true;
            }

            // コストも鉱石の場合:
            // ・上位グレードの鉱石になるもの (toOre > fromOre)
            // ・同じグレードの鉱石で、獲得数がコストより増えるもの (toOre == fromOre && BoughtValue > CostValue)
            if (toOre > fromOre)
            {
                return true;
            }
            if (toOre == fromOre && deal.BoughtValue > deal.CostValue)
            {
                return true;
            }
            return false;
        }

        /// <summary>
        /// 条件に合う取引をすべて実行し、リロード回数(無料チャージ)が残っていれば自動リロードして繰り返す。
        /// 課金コインでのチャージ購入(TradeCenterID == 2)は絶対に行わない。
        /// </summary>
        public static bool RunBatchTradeAndReload(GameManager gm, bool excludeSoulCost, out int tradesExecuted, out int reloadsExecuted)
        {
            tradesExecuted = 0;
            reloadsExecuted = 0;

            if (gm == null || gm.PD == null || gm.TOMA == null)
            {
                return false;
            }

            var pd = gm.PD;
            if (pd.TownCollection == null || pd.TownCollection.Count <= 9 || pd.TownCollection[9] == null || pd.TownCollection[9].Level <= 0)
            {
                return false;
            }
            if (pd.Deal == null || pd.Deal.Length == 0)
            {
                return false;
            }

            var toma = gm.TOMA;
            bool wasPopupOpen = toma.TradeCenterBoxGO != null && toma.TradeCenterBoxGO.activeSelf;

            // 無限ループ防止のための安全上限
            int safetyLimit = Math.Max(20, pd.TradeCenterMaxCharge + 5);

            for (int round = 0; round < safetyLimit; round++)
            {
                // 1. 現在の取引をすべてチェックして条件一致分を交換
                for (int i = 0; i < pd.Deal.Length; i++)
                {
                    var deal = pd.Deal[i];
                    if (!ShouldExecuteDeal(deal, excludeSoulCost))
                    {
                        continue;
                    }

                    int prevSealed = deal.Sealed;
                    toma.ClickTradeDeal(i);
                    if (deal.Sealed == 1 && prevSealed == 0)
                    {
                        tradesExecuted++;
                    }
                }

                // 2. リロード回数(無料チャージ)が残っていれば自動リロード（課金チャージ購入は絶対にしない）
                if (pd.TradeCenterCurrentCharge <= 0)
                {
                    break;
                }

                int unlockedDeals = 0;
                for (int i = 0; i < pd.Deal.Length && pd.Deal[i].Locked != 0; i++)
                {
                    unlockedDeals++;
                }

                if (unlockedDeals == 0)
                {
                    break;
                }

                // DealQueue が足りない場合はその場で補充して例外を防ぐ
                while (pd.DealQueue.Count < unlockedDeals)
                {
                    toma.GetTradeCenterDeal(pd.TownCollection[9].Level);
                }

                for (int i = 0; i < pd.Deal.Length && pd.Deal[i].Locked != 0; i++)
                {
                    var next = pd.DealQueue[0];
                    pd.Deal[i].CostResourceIDSub = next.CostResourceIDSub;
                    pd.Deal[i].BoughtResourceIDSub = next.BoughtResourceIDSub;
                    pd.Deal[i].CostResourceID = next.CostResourceID;
                    pd.Deal[i].BoughtResourceID = next.BoughtResourceID;
                    pd.Deal[i].CostValue = next.CostValue;
                    pd.Deal[i].BoughtValue = next.BoughtValue;
                    pd.Deal[i].RenownGained = next.RenownGained;
                    pd.Deal[i].Sealed = 0;
                    pd.DealQueue.RemoveAt(0);
                }

                pd.TradeCenterCurrentCharge--;
                reloadsExecuted++;
                toma.FillDealQueue();
            }

            if (tradesExecuted > 0 || reloadsExecuted > 0)
            {
                toma.RefreshMineral();
                toma.RefreshRenown();
                if (wasPopupOpen)
                {
                    toma.ClickTradeCenter();
                }
                else if (toma.TradeCenterBoxGO != null && toma.TradeCenterBoxGO.activeSelf)
                {
                    // ClickTradeDeal 内で開かれた交易所ウィンドウを元の状態に戻す
                    toma.CloseTradeCenter();
                }
                return true;
            }

            return false;
        }
    }
}
