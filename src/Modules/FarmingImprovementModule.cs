using System;
using BreakInfinity;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// 農業「常設改良コーナー」(植物の効率 P1〜P9) の一括レベルアップ機能
    /// </summary>
    public static class FarmingImprovementModule
    {
        public const int MaxLevel = 250;

        public static int UpgradeAllImprovements(GameManager gm, out int totalLevelsGained)
        {
            totalLevelsGained = 0;
            if (gm == null || gm.PD == null || gm.PD.FarmingShopPlantImprovement == null || gm.PD.PlantCollection == null)
            {
                return 0;
            }

            int count = Math.Min(gm.PD.FarmingShopPlantImprovement.Count, gm.PD.PlantCollection.Count);
            int plantsUpgraded = 0;

            for (int i = 0; i < count; i++)
            {
                var plant = gm.PD.PlantCollection[i];
                if (plant == null) continue;

                int gainedForThisPlant = 0;
                while (gm.PD.FarmingShopPlantImprovement[i] < MaxLevel)
                {
                    int currentLv = gm.PD.FarmingShopPlantImprovement[i];
                    BigDouble cost = 10 * BigDouble.Pow(2, currentLv);
                    if (plant.ManuallyCreated < cost)
                    {
                        break;
                    }

                    plant.ManuallyCreated -= cost;
                    gm.PD.FarmingShopPlantImprovement[i]++;
                    gainedForThisPlant++;
                }

                if (gainedForThisPlant > 0)
                {
                    plantsUpgraded++;
                    totalLevelsGained += gainedForThisPlant;
                }
            }

            if (totalLevelsGained > 0)
            {
                RefreshAfterUpgrade(gm);
            }

            return plantsUpgraded;
        }

        private static void RefreshAfterUpgrade(GameManager gm)
        {
            if (gm.BOF != null)
            {
                gm.BOF.PlantRankExpCalc();
                gm.BOF.PlantTotalProductionCalc();
                gm.BOF.PlantGrowingSpeedCalc();
            }

            if (gm.PD.PlotSetup != null)
            {
                for (int j = 0; j < gm.PD.PlotSetup.Count; j++)
                {
                    var plot = gm.PD.PlotSetup[j];
                    if (plot != null && plot.ID != 0 && plot.ID - 1 < gm.PD.PlantCollection.Count)
                    {
                        plot.TimeNeeded = BigDouble.Max(10, BigDouble.Floor(gm.PD.PlantCollection[plot.ID - 1].TimeNeededCalc()));
                    }
                }
            }

            if (gm.FAMA != null)
            {
                gm.FAMA.RefreshPlantStates();
                gm.FAMA.RefreshPlantList();
                gm.FAMA.RefreshPlantProductionList();
                gm.FAMA.RefreshResourceAndPrestige();
            }

            if (gm.FAMS != null)
            {
                gm.FAMS.RefreshAfterPurchaseNoLimit();
                // 現在常設改良の植物を選択中の場合、詳細表示も最新化
                int curId = gm.FAMS.CurrentID;
                if (gm.FAMS.UniqueOrNot == 0)
                {
                    if (curId >= 4 && curId <= 11)
                    {
                        gm.FAMS.ClickImprovementHP(curId - 4, curId);
                    }
                    else if (curId == 23)
                    {
                        gm.FAMS.ClickImprovementHP(8, curId);
                    }
                }
            }
        }
    }
}
