using System;
using System.Collections.Generic;
using BreakInfinity;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// ミミズ(幼虫)とミルクの自動等分割振り分け機能
    /// </summary>
    public static class WormMilkDistributionModule
    {
        private delegate void AddAmountAction(BigDouble amount);

        /// <summary>
        /// 未配分のミミズの幼虫を、解放済みの全コンフェクションに等分割で振り分ける。
        /// </summary>
        public static bool DistributeWormLarva(GameManager gm, out int targetCount, out BigDouble perSlotAmount)
        {
            targetCount = 0;
            perSlotAmount = BigDouble.Zero;

            if (gm == null || gm.PD == null || gm.WBM == null)
            {
                return false;
            }

            var pd = gm.PD;

            // 全適用アセンション特典解放済み、またはチャレンジ7中、または未解放時は不要
            if (pd.ASCLarvaActiveInAll > 0 || pd.CurrentChallenge == 7)
            {
                return false;
            }
            if (pd.AreaEasyProgress == null || pd.AreaEasyProgress.Length < 38)
            {
                return false;
            }
            if (pd.AreaEasyProgress[4] < 50 && pd.CurrentWormBD <= 0)
            {
                return false;
            }

            BigDouble available = BigDouble.Floor(pd.CurrentWormLarvaBD);
            if (available < 1)
            {
                return false;
            }

            var targets = new List<AddAmountAction>(16)
            {
                amt => pd.WormAttackCurrentLarvaBD += amt,
                amt => pd.WormHPRegenCurrentLarvaBD += amt
            };

            if (pd.AreaEasyProgress[7] >= 50)
            {
                targets.Add(amt => pd.WormCritChanceCurrentLarvaBD += amt);
                targets.Add(amt => pd.WormEvadeChanceCurrentLarvaBD += amt);
            }
            if (pd.AreaEasyProgress[8] >= 50)
            {
                targets.Add(amt => pd.WormPotatoesBonusCurrentLarvaBD += amt);
                if (pd.AreaEasyProgress[10] >= 50)
                {
                    targets.Add(amt => pd.WormExpBonusCurrentLarvaBD += amt);
                }
                if (pd.AreaEasyProgress[12] >= 50)
                {
                    targets.Add(amt => pd.WormDeathPerkBonusCurrentLarvaBD += amt);
                }
            }
            if (pd.AreaEasyProgress[11] >= 50)
            {
                targets.Add(amt => pd.WormDropChanceCurrentLarvaBD += amt);
            }
            if (pd.AreaEasyProgress[13] >= 50)
            {
                targets.Add(amt => pd.WormReincarnationBonusCurrentLarvaBD += amt);
                if (pd.AreaEasyProgress[16] >= 50)
                {
                    targets.Add(amt => pd.WormItemRatingBonusCurrentLarvaBD += amt);
                }
                if (pd.AreaEasyProgress[20] >= 50)
                {
                    targets.Add(amt => pd.WormMilkBonusCurrentLarvaBD += amt);
                }
                if (pd.AreaEasyProgress[24] >= 50)
                {
                    targets.Add(amt => pd.WormBrewExpCurrentLarvaBD += amt);
                }
            }
            if (pd.AreaEasyProgress[27] >= 50)
            {
                targets.Add(amt => pd.WormCalciumCurrentLarvaBD += amt);
                if (pd.AreaEasyProgress[30] >= 50 && pd.AscensionCount >= 3)
                {
                    targets.Add(amt => pd.WormWhackScoreCurrentLarvaBD += amt);
                }
                if (pd.AreaEasyProgress[34] >= 50 && pd.AscensionCount >= 6)
                {
                    targets.Add(amt => pd.WormFermentingExpCurrentLarvaBD += amt);
                }
                if (pd.AreaEasyProgress[37] >= 50 && pd.AscensionCount >= 9)
                {
                    targets.Add(amt => pd.WormResidueBonusCurrentLarvaBD += amt);
                }
            }

            targetCount = targets.Count;
            if (targetCount == 0)
            {
                return false;
            }

            BigDouble share = BigDouble.Floor(available / targetCount);
            if (share < 1)
            {
                return false;
            }

            BigDouble totalSpent = share * targetCount;
            if (totalSpent > pd.CurrentWormLarvaBD)
            {
                totalSpent = pd.CurrentWormLarvaBD;
            }

            foreach (var add in targets)
            {
                add(share);
            }

            pd.CurrentWormLarvaBD -= totalSpent;
            if (pd.CurrentWormLarvaBD < 0)
            {
                pd.CurrentWormLarvaBD = BigDouble.Zero;
            }

            perSlotAmount = share;
            gm.WBM.CheckLarvaAvailable();
            gm.WBM.RefreshDisplay(50);
            return true;
        }

        /// <summary>
        /// ミルクを解放済みの全ブーストに等分割で振り分ける。
        /// reclaimFirst = true の場合、一度すべて回収してから綺麗に再等分割する。
        /// </summary>
        public static bool DistributeMilk(GameManager gm, bool reclaimFirst, out int targetCount, out BigDouble perSlotAmount)
        {
            targetCount = 0;
            perSlotAmount = BigDouble.Zero;

            if (gm == null || gm.PD == null || gm.COFM == null)
            {
                return false;
            }

            var pd = gm.PD;

            // 全適用アセンション特典解放済み、またはミルク未解放時は不要
            if (pd.ASCMilkActiveInAll > 0 || pd.TotalMilkBD <= 0)
            {
                return false;
            }

            if (reclaimFirst)
            {
                gm.COFM.ReclaimAllMilk();
            }

            BigDouble available = BigDouble.Floor(pd.CurrentMilkBD);
            if (available < 1)
            {
                return false;
            }

            var targets = new List<AddAmountAction>(14)
            {
                amt => pd.BoostAtkMilkBD += amt,
                amt => pd.BoostHPMilkBD += amt
            };

            if (pd.AscensionBestArea >= 21)
            {
                targets.Add(amt => pd.BoostPotatoMilkBD += amt);
                targets.Add(amt => pd.BoostClassExpMilkBD += amt);
            }
            if (pd.AscensionBestArea >= 26)
            {
                targets.Add(amt => pd.BoostPerkMilkBD += amt);
                targets.Add(amt => pd.BoostConfectionMilkBD += amt);
            }
            if (pd.AscensionBestArea >= 29 && pd.AscensionCount >= 2)
            {
                targets.Add(amt => pd.BoostWhackMilkBD += amt);
                targets.Add(amt => pd.BoostPoopMilkBD += amt);
            }
            if (pd.AscensionBestArea >= 33 && pd.AscensionCount >= 5)
            {
                targets.Add(amt => pd.BoostWormsQtyMilkBD += amt);
                targets.Add(amt => pd.BoostLarvaQtyMilkBD += amt);
            }
            if (pd.AscensionBestArea >= 47 && pd.AscensionCount >= 10)
            {
                targets.Add(amt => pd.BoostHealthyPotatoMilkBD += amt);
                targets.Add(amt => pd.BoostPetRankExpMilkBD += amt);
            }
            if (pd.AscensionBestArea >= 55 && pd.AscensionCount >= 15)
            {
                targets.Add(amt => pd.BoostGrasshopperDmgMilkBD += amt);
                targets.Add(amt => pd.BoostPetDmgMilkBD += amt);
            }

            targetCount = targets.Count;
            if (targetCount == 0)
            {
                return false;
            }

            BigDouble share = BigDouble.Floor(available / targetCount);
            if (share < 1)
            {
                return false;
            }

            BigDouble totalSpent = share * targetCount;
            if (totalSpent > pd.CurrentMilkBD)
            {
                totalSpent = pd.CurrentMilkBD;
            }

            foreach (var add in targets)
            {
                add(share);
            }

            pd.CurrentMilkBD -= totalSpent;
            if (pd.CurrentMilkBD < 0)
            {
                pd.CurrentMilkBD = BigDouble.Zero;
            }

            perSlotAmount = share;
            gm.UpdateEveryStatsBonuses();
            return true;
        }
    }
}
