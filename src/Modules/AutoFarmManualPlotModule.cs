using System;
using BreakInfinity;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// 農園の非スプリンクラー（手動）区画で、
    /// 収穫可能なものを自動収穫し、今植えられる最も上位の植物を自動で植え直す機能。
    /// </summary>
    public static class AutoFarmManualPlotModule
    {
        public static bool ProcessManualPlots(GameManager gm, out int harvestedCount, out int plantedCount, out int highestPlantId)
        {
            harvestedCount = 0;
            plantedCount = 0;
            highestPlantId = 0;

            if (gm == null || gm.PD == null || gm.FAMA == null)
            {
                return false;
            }

            var pd = gm.PD;
            var fama = gm.FAMA;
            if (fama.transcendenceRunning || pd.PlotSetup == null || pd.PlantCollection == null || pd.PlantCollection.Count == 0)
            {
                return false;
            }

            // 今植えられる最もレベル（ティア＝ID）の高い植物を取得
            PlantData highestPlant = null;
            for (int p = pd.PlantCollection.Count - 1; p >= 0; p--)
            {
                var plant = pd.PlantCollection[p];
                if (plant != null && plant.Locked > 0)
                {
                    highestPlant = plant;
                    highestPlantId = plant.ID;
                    break;
                }
            }

            if (highestPlant == null)
            {
                return false;
            }

            for (int i = 0; i < pd.PlotSetup.Count; i++)
            {
                var plot = pd.PlotSetup[i];
                if (plot == null || plot.Locked <= 0)
                {
                    continue; // 未解放区画はスキップ
                }

                // スプリンクラー（オート区画）が付いている場所は対象外
                if (pd.FarmingShopFriesAutoPlot != null && i < pd.FarmingShopFriesAutoPlot.Count && pd.FarmingShopFriesAutoPlot[i] > 0)
                {
                    continue;
                }

                // 1. 収穫可能なら自動収穫
                if (plot.ID > 0 && plot.HarvestReady())
                {
                    int plantIndex = plot.ID - 1;
                    if (plantIndex >= 0 && plantIndex < pd.PlantCollection.Count && pd.PlantCollection[plantIndex] != null)
                    {
                        pd.PlantCollection[plantIndex].HarvestPlant(gm, 1);
                    }
                    fama.ResetPlot(i);
                    harvestedCount++;
                }

                // 2. 空いている非スプリンクラー区画に最上位の植物を自動で植える
                if (plot.ID == 0)
                {
                    plot.ID = highestPlant.ID;
                    plot.CurrentTime = BigDouble.Zero;
                    plot.TimeNeeded = BigDouble.Max(10, BigDouble.Floor(highestPlant.TimeNeededCalc()));
                    plantedCount++;
                }
            }

            if (harvestedCount > 0 || plantedCount > 0)
            {
                fama.RefreshPlantStates();
                fama.RefreshPlantList();
                fama.RefreshPlantProductionList();
                return true;
            }

            return false;
        }
    }
}
