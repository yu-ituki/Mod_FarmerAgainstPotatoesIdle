using System;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// 装備品の自動リサイクル機能
    /// 今装備している同部位アイテムより強力（同じ以上のレアリティ ＆ Rating が高い）なものだけを残し、
    /// それ以外の未ロック装備を自動的にリサイクルする。
    /// </summary>
    public static class AutoRecycleEquipmentModule
    {
        public static int RecycleWeakerEquipment(GameManager gm, out int keptStrongerCount)
        {
            keptStrongerCount = 0;

            if (gm == null || gm.PD == null || gm.E2M == null)
            {
                return 0;
            }

            var pd = gm.PD;
            if (pd.InventoryItems == null || pd.EquippedItems == null)
            {
                return 0;
            }

            var e2m = gm.E2M;
            ItemData enhancingData = e2m.EnhancingItem != null ? e2m.EnhancingItem.ItemData : null;
            ItemData selectedData = e2m.SelectedItem != null ? e2m.SelectedItem.ItemData : null;
            bool selectedWasRecycled = false;
            int recycledCount = 0;

            int startSlot = Math.Max(0, pd.ItemFilterSlotCount);
            for (int i = startSlot; i < pd.InventoryItems.Count; i++)
            {
                ItemData item = pd.InventoryItems[i];
                if (item == null || item.BonusList == null || item.BonusList.Count == 0)
                {
                    continue;
                }

                // ロック済み・スクラップ不可・強化スロット配置中は保護
                if (item.Locked != 0 || !item.CanScrap)
                {
                    continue;
                }
                if (enhancingData != null && ReferenceEquals(item, enhancingData))
                {
                    continue;
                }

                // 装備中の同部位アイテムと比較
                if (ShouldKeepItem(item, pd.EquippedItems))
                {
                    keptStrongerCount++;
                    continue;
                }

                if (selectedData != null && ReferenceEquals(item, selectedData))
                {
                    selectedWasRecycled = true;
                }

                e2m.AddRefineMaterial(item.ItemRarity, pd.EnhancingMaterialQtyD);
                if (gm.ACM != null)
                {
                    gm.ACM.TotalEnhancingMaterial(pd.EnhancingMaterialQtyD);
                }
                pd.InventoryItems[i] = null;
                recycledCount++;
            }

            if (recycledCount > 0)
            {
                if (selectedWasRecycled)
                {
                    e2m.UnselectItem();
                }
                SyncInventorySlotViews(e2m, pd);
                e2m.CurrentInvSlotUsed();
            }

            return recycledCount;
        }

        private static void SyncInventorySlotViews(Inventory2Main e2m, PlayerData pd)
        {
            if (e2m.InventoryHolderGO == null) return;

            for (int page = 0; page < e2m.InventoryHolderGO.Length; page++)
            {
                var holder = e2m.InventoryHolderGO[page];
                if (holder == null) continue;

                var tr = holder.transform;
                for (int c = 0; c < tr.childCount; c++)
                {
                    var ctrl = tr.GetChild(c).GetComponent<InventoryItemController>();
                    if (ctrl == null) continue;

                    int pos = ctrl.SlotPosition;
                    if (pos >= 0 && pos < pd.InventoryItems.Count)
                    {
                        ctrl.ItemData = pd.InventoryItems[pos];
                    }
                    ctrl.SetupDisplay();
                }
            }
        }

        private static bool ShouldKeepItem(ItemData candidate, ItemData[] equippedItems)
        {
            int slot = candidate.ItemType;
            if (slot < 0 || slot >= equippedItems.Length)
            {
                return true; // 不明部位は安全のため残す
            }

            ItemData equipped = equippedItems[slot];
            if (equipped == null || equipped.BonusList == null || equipped.BonusList.Count == 0)
            {
                return true; // その部位が未装備なら残す
            }

            // 同じかそれ以上のレアリティ かつ 素のRatingまたは総合Ratingが高いものだけ残す
            bool rarityOk = candidate.ItemRarity >= equipped.ItemRarity;
            bool ratingHigher = candidate.BaseItemRating > equipped.BaseItemRating
                             || candidate.TotalItemRating > equipped.TotalItemRating;

            return rarityOk && ratingHigher;
        }
    }
}
