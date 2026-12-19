using System;
using System.Collections.Generic;
using BreakInfinity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FAPI_QoLMod.Modules
{
    /// <summary>
    /// カード画面で、チャージすると最終ボーナスが上がるカードだけをハイライトし、
    /// 上昇率バッジ（▲ +XX.X% / ▲ x2.3 など）をカード上に直接表示する機能。
    /// </summary>
    public static class CardChargeHighlightModule
    {
        private class BadgeRefs
        {
            public GameObject Root;
            public TextMeshProUGUI Label;
        }

        private static readonly Dictionary<int, BadgeRefs> Badges = new Dictionary<int, BadgeRefs>();
        private static readonly Color DimmedCardColor = new Color(0.55f, 0.55f, 0.55f, 1f);
        private static readonly Color BadgeBgColor = new Color(0.05f, 0.42f, 0.14f, 0.94f);
        private static readonly Color BadgeTextColor = new Color(0.78f, 1f, 0.72f, 1f);

        public static void UpdateCardHighlights(GameManager gm, bool enabled, out int improvableCount)
        {
            improvableCount = 0;

            if (gm == null || gm.PD == null || gm.CAMA == null || gm.OCF == null || gm.OCF.Card == null)
            {
                return;
            }

            // カード画面が閉じている間は何もしない
            if (!gm.OCF.Card.activeSelf)
            {
                return;
            }

            var cama = gm.CAMA;
            var pd = gm.PD;
            if (cama.CardList == null || pd.CardsCollection == null)
            {
                return;
            }

            if (gm.BOF != null)
            {
                gm.BOF.ChargeTransfertPowerCalc();
            }

            int count = Math.Min(cama.CardList.Length, pd.CardsCollection.Count);
            for (int i = 0; i < count; i++)
            {
                GameObject cardGo = cama.CardList[i];
                CardData card = pd.CardsCollection[i];
                if (cardGo == null || card == null)
                {
                    continue;
                }

                CardView view = cardGo.GetComponent<CardView>();
                if (view == null)
                {
                    continue;
                }

                if (!enabled)
                {
                    if (view.background != null)
                    {
                        view.background.color = Color.white;
                    }
                    if (Badges.TryGetValue(i, out var existing) && existing.Root != null)
                    {
                        existing.Root.SetActive(false);
                    }
                    continue;
                }

                if (card.Found <= 0)
                {
                    continue;
                }

                bool canImprove = EvaluateCardCharge(i, card, pd, out string gainText);
                if (canImprove)
                {
                    improvableCount++;
                    if (view.background != null)
                    {
                        view.background.color = Color.white;
                    }

                    var badge = GetOrCreateBadge(i, cardGo, view);
                    if (badge != null && badge.Root != null)
                    {
                        badge.Root.SetActive(true);
                        badge.Label.text = gainText;
                    }
                }
                else
                {
                    if (view.background != null)
                    {
                        view.background.color = DimmedCardColor;
                    }
                    if (Badges.TryGetValue(i, out var existing) && existing.Root != null)
                    {
                        existing.Root.SetActive(false);
                    }
                }
            }
        }

        private static bool EvaluateCardCharge(int index, CardData card, PlayerData pd, out string gainText)
        {
            gainText = string.Empty;
            if (card.PowerTempBD <= 0)
            {
                return false;
            }

            double levelFactor = 0.02;
            if (index == 26 || index == 27) levelFactor = 0.0025;
            else if (index == 28 || index == 29) levelFactor = 0.001;

            double levelMult = 1.0 + (double)card.Level * levelFactor;

            BigDouble before = (card.TempBonus(card.ID, card.PowerTempBD)
                              * card.PermaBonus(card.ID, card.PowerPermaBD) - 1) * levelMult * 100;

            BigDouble afterTemp = card.PowerTempBD * (1.0 - pd.ChargeTransfertPowerTemp);
            BigDouble afterPerma = card.PowerPermaBD + card.PowerTempBD * pd.ChargeTransfertPowerPerma;

            BigDouble after = (card.TempBonus(card.ID, afterTemp)
                             * card.PermaBonus(card.ID, afterPerma) - 1) * levelMult * 100;

            if (after <= before)
            {
                return false;
            }

            if (before > 0)
            {
                BigDouble ratio = after / before;
                if (ratio >= 2.0)
                {
                    gainText = $"▲ x{Form.Numb(ratio, 4, 2, 2)}";
                }
                else
                {
                    BigDouble pctGain = (ratio - 1) * 100;
                    gainText = $"▲ +{Form.Numb(pctGain, 4, 1, 2)}%";
                }
            }
            else
            {
                gainText = $"▲ +{Form.Numb(after, 4, 1, 2)}%";
            }

            return true;
        }

        private static BadgeRefs GetOrCreateBadge(int index, GameObject cardGo, CardView view)
        {
            if (Badges.TryGetValue(index, out var cached) && cached.Root != null)
            {
                return cached;
            }

            var badgeGo = new GameObject("QoL_ChargeBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            badgeGo.transform.SetParent(cardGo.transform, false);

            var rect = badgeGo.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.06f, 0.36f);
            rect.anchorMax = new Vector2(0.94f, 0.56f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var bg = badgeGo.GetComponent<Image>();
            bg.color = BadgeBgColor;
            bg.raycastTarget = false;

            var outline = badgeGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.35f, 1f, 0.45f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            textGo.transform.SetParent(badgeGo.transform, false);

            var textRect = textGo.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(4f, 2f);
            textRect.offsetMax = new Vector2(-4f, -2f);

            var tmp = textGo.GetComponent<TextMeshProUGUI>();
            if (view.bonusText != null && view.bonusText.font != null)
            {
                tmp.font = view.bonusText.font;
                tmp.fontSharedMaterial = view.bonusText.fontSharedMaterial;
            }
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 12f;
            tmp.fontSizeMax = 30f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = BadgeTextColor;
            tmp.raycastTarget = false;

            var refs = new BadgeRefs { Root = badgeGo, Label = tmp };
            Badges[index] = refs;
            return refs;
        }
    }
}
