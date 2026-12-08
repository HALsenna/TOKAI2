using UnityEngine;
using UnityEngine.UI;

namespace Daidatsugoku
{
    public sealed partial class GameHud
    {
        private RectTransform editorialDock, featuredCard;
        private Text featuredTitle, featuredCopy, featuredState;
        private TelopCardSketch featuredSketch;
        private SkillCardDefinition lastDisplayedCard;
        private float lastCardUntil, captionEntered, cardEntered;
        private string lastCaptionText;
        private bool showingFeature;

        private static readonly Color Ink = new(.16f, .12f, .14f);
        private static readonly Color Paper = new(1f, .973f, .923f);
        private static readonly Color Pink = new(.95f, .23f, .63f);
        private static readonly Color ButtonCoffee = new(.16f, .13f, .105f, .92f);

        private void BuildEditorialLayout(RectTransform sidebar, RectTransform canvas)
        {
            // The legacy sidebar object remains only as a hierarchy node.
            sidebar.GetComponent<Image>().enabled = false;
            var title = sidebar.Find("Text")?.gameObject;
            if (title != null) title.SetActive(false);

            turn.rectTransform.SetParent(canvas, false);
            Pin(turn.rectTransform, new Vector2(0, 1), new Vector2(30, -12), new Vector2(650, 77));
            turn.fontSize = 52;
            turn.color = new Color(1f, .49f, .11f);
            turn.horizontalOverflow = HorizontalWrapMode.Overflow;
            turn.verticalOverflow = VerticalWrapMode.Truncate;
            turn.rectTransform.localRotation = Quaternion.Euler(0, 0, 2f);
            turn.GetComponent<Outline>().effectDistance = new Vector2(4, -4);
            var captionShadow = turn.gameObject.AddComponent<Shadow>();
            captionShadow.effectColor = new Color(.13f, .08f, .045f, .85f);
            captionShadow.effectDistance = new Vector2(1, -4);

            score.rectTransform.SetParent(canvas, false);
            Pin(score.rectTransform, Vector2.one, new Vector2(-24, -21), new Vector2(360, 75));
            score.alignment = TextAnchor.UpperRight;
            score.fontSize = 18; score.fontStyle = FontStyle.Bold; score.color = Paper;
            score.supportRichText = true;
            var scoreShadow = score.gameObject.AddComponent<Shadow>();
            scoreShadow.effectColor = new Color(.15f, .09f, .055f, .95f);
            scoreShadow.effectDistance = new Vector2(1, -2);

            mode.rectTransform.SetParent(canvas, false);
            Pin(mode.rectTransform, new Vector2(0, 1), new Vector2(28, -101), new Vector2(300, 52));
            mode.fontSize = 16; mode.color = Paper;
            message.rectTransform.SetParent(canvas, false);
            Pin(message.rectTransform, Vector2.zero, new Vector2(26, 18), new Vector2(285, 81));
            message.alignment = TextAnchor.LowerLeft; message.color = Paper; message.fontSize = 17;
            message.verticalOverflow = VerticalWrapMode.Truncate;
            var messageShadow = message.gameObject.AddComponent<Shadow>();
            messageShadow.effectColor = new Color(.12f, .08f, .045f, .95f);
            messageShadow.effectDistance = new Vector2(1, -2);

            editorialDock = new GameObject("EditorialDock", typeof(RectTransform)).GetComponent<RectTransform>();
            editorialDock.SetParent(canvas, false);
            Pin(editorialDock, new Vector2(1, 0), new Vector2(-18, 15), new Vector2(390, 92));
            actions.transform.SetParent(editorialDock, false);
            Stretch((RectTransform)actions.transform);
            selectReserve.transform.SetParent(actions.transform, false);
            startAbility.transform.SetParent(actions.transform, false);
            DockButton(selectReserve, 0, 0, "配置");
            DockButton(deploy, 0, 0, "配置");
            DockButton(move, 1, 0, "移動");
            DockButton(startAbility, 2, 0, "能力");
            DockButton(place, 0, 1, "柵を置く");
            DockButton(remove, 1, 1, "柵を壊す");
            DockButton(forward, 2, 1, "脱獄");
            foreach (var button in new[] { endTurn, showHand, cancelSkill, skillEscape })
                button.transform.SetParent(editorialDock, false);
            DockButton(showHand, 1, 2, "手札");
            DockButton(endTurn, 2, 2, "手番終了");
            DockButton(cancelSkill, 2, 2, "選択を取消");
            DockButton(skillEscape, 2, 1, "カードで脱獄");
            abilityActions.transform.SetParent(editorialDock, false);
            Stretch((RectTransform)abilityActions.transform);
            DockButton(confirmAbility, 2, 1, "能力を実行");
            DockButton(cancelAbility, 2, 2, "選択を取消");
            SetRect(abilityHint.rectTransform, 0, -83, 385, 76);
            abilityHint.fontSize = 17; abilityHint.color = Paper;

            featuredCard = Panel("FeaturedSkillCard", canvas, Pink);
            Pin(featuredCard, Vector2.zero, new Vector2(29, 44), new Vector2(196, 296));
            featuredCard.localRotation = Quaternion.Euler(0, 0, 2.1f);
            var backing = featuredCard.GetComponent<Image>(); backing.raycastTarget = false;
            var cardShadow = featuredCard.gameObject.AddComponent<Shadow>();
            cardShadow.effectColor = new Color(.105f, .072f, .06f, .74f);
            cardShadow.effectDistance = new Vector2(3, -5);
            var paper = Panel("Paper", featuredCard, Paper);
            SetRect(paper, 11, 11, 174, 274);
            paper.GetComponent<Image>().raycastTarget = false;
            featuredTitle = Label("", paper, 12, 9, 150, 45, 27);
            featuredTitle.fontStyle = FontStyle.Bold; featuredTitle.color = Ink;
            Rule(paper, 12, 57, 149, -1.2f);
            var icon = new GameObject("InkSketch", typeof(RectTransform), typeof(CanvasRenderer), typeof(TelopCardSketch));
            icon.transform.SetParent(paper, false);
            SetRect((RectTransform)icon.transform, 13, 64, 148, 113);
            featuredSketch = icon.GetComponent<TelopCardSketch>();
            featuredSketch.raycastTarget = false; featuredSketch.color = Ink;
            Rule(paper, 12, 182, 149, 1.15f);
            featuredCopy = Label("", paper, 13, 191, 146, 61, 17);
            featuredCopy.color = Ink; featuredCopy.fontStyle = FontStyle.Bold;
            featuredState = Label("", paper, 13, 243, 147, 24, 13);
            featuredState.color = new Color(.49f, .17f, .33f); featuredState.fontStyle = FontStyle.Bold;
            featuredCard.gameObject.SetActive(false);
        }

        private void Rule(RectTransform p, float x, float y, float w, float angle)
        {
            var rect = Panel("InkRule", p, Ink);
            SetRect(rect, x, y, w, 2);
            rect.localRotation = Quaternion.Euler(0, 0, angle);
            rect.GetComponent<Image>().raycastTarget = false;
        }

        private static void Pin(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }

        private static void DockButton(Button button, int col, int row, string label)
        {
            SetRect((RectTransform)button.transform, col*131, row*31, 126, 28);
            var text = button.GetComponentInChildren<Text>();
            SetRect(text.rectTransform, 2, 0, 122, 28);
            text.text = label; text.fontSize = 16; text.fontStyle = FontStyle.Bold; text.color = Paper;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            button.GetComponent<Image>().color = ButtonCoffee;
            var colors = button.colors;
            colors.highlightedColor = new Color(1f, .82f, .65f);
            colors.pressedColor = new Color(1f, .67f, .41f);
            colors.disabledColor = new Color(.60f, .58f, .55f, .45f);
            button.colors = colors;
        }

        private void MoveEditorialHistoryButton()
        {
            var button = historyOverlay.LauncherButton;
            DockButton(button, 0, 0, "監視履歴");
            Pin((RectTransform)button.transform, new Vector2(1, 0), new Vector2(-282, 15), new Vector2(126, 28));
        }

        private void OnEditorialCardResolved(SkillCardDefinition card)
        {
            lastDisplayedCard=card;
            lastCardUntil=Time.unscaledTime + 1.25f;
            RefreshEditorialCard();
        }

        private void RefreshEditorialCard()
        {
            if (featuredCard == null) return;
            bool publicFrame = game.State != GameState.Setup && game.State != GameState.Handoff && game.State != GameState.Result
                && game.Phase != TurnPhase.WaitingForSpecification && !IsHistoryOpen && !rosterOpen
                && !handPanel.activeSelf && !handGate.activeSelf;
            if (!publicFrame && (game.State is GameState.Handoff or GameState.Setup or GameState.Result))
                lastDisplayedCard = null;
            var pending = game.PendingSkillCard;
            var card = pending ?? (Time.unscaledTime < lastCardUntil ? lastDisplayedCard : null);
            bool rescue = card is SkillGuardRescueCard;
            bool visible = publicFrame && (rescue || card is SkillMoveOneCard);
            if (visible && !showingFeature) cardEntered = Time.unscaledTime;
            showingFeature = visible;
            featuredCard.gameObject.SetActive(visible);
            message.gameObject.SetActive(!visible);
            if (!visible) return;
            featuredTitle.text = card.DisplayName;
            featuredSketch.SetRescue(rescue);
            featuredCopy.text = rescue ? "監視対象の自分の\n囚人を1人救う" : "自分の囚人を\n1マス移動する";
            featuredState.text = pending != null ? "対象を選択中" : "カード使用";
        }

        private void AnimateEditorialUi()
        {
            if (turn == null || featuredCard == null) return;
            if (lastCaptionText != turn.text) { lastCaptionText = turn.text; captionEntered = Time.unscaledTime; }
            float t = Mathf.Clamp01((Time.unscaledTime - captionEntered) / .18f);
            turn.rectTransform.localScale = Vector3.one * (1f + .085f * Mathf.Sin(t * Mathf.PI));
            if (showingFeature)
            {
                float p = Mathf.Clamp01((Time.unscaledTime - cardEntered) / .17f);
                featuredCard.localScale = Vector3.one * Mathf.Lerp(.94f, 1f, p);
            }
            if (showingFeature || game.IsSelectingSkillTarget) RefreshEditorialCard();
        }
    }
}
