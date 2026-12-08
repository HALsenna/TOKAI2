using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace Daidatsugoku
{
    public sealed partial class GameHud
    {
        private static readonly Color TurnOrange = new(1f, .57f, .18f);
        private static readonly Color TargetMint = new(.51f, 1f, .76f, .9f);
        private Text rosterTitle, rosterHint, abilityHint;
        private GameObject rosterPanel, handGate, abilityActions;
        private Button selectReserve, startAbility, confirmAbility, cancelAbility;
        private Text gateTitle;
        private Prisoner[] reservedChoices = new Prisoner[6];
        private readonly Button[] rosterButtons = new Button[6];
        private readonly List<Text> boardMarkers = new();
        private readonly List<Vector2Int> markedCells = new();
        private RectTransform rootCanvas, markerRoot;
        private bool rosterOpen, forcedHandAcknowledged;
        private bool resultCaptionAvailable;
        private float resultCaptionUntil;
        private PatrolCard lastPublishedGuard;
        private const float RevealCaptionSeconds = 2.1f;

        private void BuildMilestoneSidebar(RectTransform sidebar, RectTransform canvas)
        {
            rootCanvas = canvas;
            markerRoot = new GameObject("DecorativeTargetMarkers", typeof(RectTransform)).GetComponent<RectTransform>();
            markerRoot.SetParent(canvas, false);
            Stretch(markerRoot);
            selectReserve = Button("配置する囚人を選ぶ", sidebar, 20, 298, 320, OpenRoster, 42);
            selectReserve.gameObject.name = "SelectReservePrisoner";
            startAbility = Button("囚人の固有能力", sidebar, 20, 393, 320, StartAbility, 42);
            startAbility.gameObject.name = "StartPrisonerAbility";

            abilityActions = new GameObject("PrisonerAbilityActions", typeof(RectTransform));
            abilityActions.transform.SetParent(sidebar, false);
            Stretch((RectTransform)abilityActions.transform);
            abilityHint = Label("", abilityActions.transform, 20, 305, 320, 155, 20);
            confirmAbility = Button("能力を実行", abilityActions.transform, 20, 495, 320, game.ConfirmPrisonerAbility, 42);
            cancelAbility = Button("能力選択を取消", abilityActions.transform, 20, 544, 320, game.CancelPrisonerAbility, 42);
        }

        private void BuildMilestoneModals(Transform canvas)
        {
            rosterPanel = Panel("ReservePrisonerPanel", canvas, new Color(.03f, .05f, .09f, .96f)).gameObject;
            var rosterCard = CenterCard(rosterPanel.transform, 770, 624);
            rosterTitle = Label("", rosterCard, 25, 18, 580, 42, 28);
            Button("閉じる", rosterCard, 600, 18, 140, CloseRoster, 42);
            rosterHint = Label("配置したい囚人を選び、そのあと盤面の緑のSTARTマスを押します。", rosterCard, 25, 68, 710, 52, 18);
            for (int i = 0; i < rosterButtons.Length; i++)
            {
                int slot = i;
                rosterButtons[i] = Button("囚人候補", rosterCard, 25, 128 + i * 76, 720, () => PickReserve(slot), 66);
                rosterButtons[i].gameObject.name = $"ReservePrisonerChoice-{i}";
                var label = rosterButtons[i].GetComponentInChildren<Text>();
                label.fontSize = 19;
            }
            rosterPanel.SetActive(false);

            // The next responder's cards remain hidden until that player takes the controls.
            handGate = Panel("PrivateHandGate", canvas, new Color(.03f, .05f, .09f, 1f)).gameObject;
            var gateCard = CenterCard(handGate.transform, 640, 285);
            gateTitle = Label("", gateCard, 30, 36, 580, 130, 25);
            Button reveal = Button("準備できた：手札を表示", gateCard, 120, 193, 400, RevealForcedHand, 55);
            reveal.gameObject.name = "PrivateHandReveal";
            handGate.SetActive(false);
        }

        private void OpenRoster()
        {
            if (!game.UsesTypedPrisoners || IsHistoryOpen || !game.CanPerform(PlayerAction.PlacePrisoner)) return;
            game.SelectPlacePrisoner();
            rosterOpen = true;
            handVisible = false;
            Refresh();
        }

        private void CloseRoster()
        {
            rosterOpen = false;
            Refresh();
        }

        private void PickReserve(int slot)
        {
            if (!rosterOpen || slot < 0 || slot >= reservedChoices.Length || reservedChoices[slot] == null) return;
            game.SelectReservePrisoner(reservedChoices[slot]);
            CloseRoster();
        }

        private void StartAbility()
        {
            var subject = AbilitySubject();
            if (subject != null && !IsHistoryOpen) game.BeginPrisonerAbility(subject);
        }

        private Prisoner AbilitySubject()
        {
            var selected = game.SelectedPrisoner;
            if (selected != null && game.CanUsePrisonerAbility(selected)) return selected;
            foreach (var piece in game.Prisoners)
                if (game.CanUsePrisonerAbility(piece)) return piece;
            return null;
        }

        private void RefreshMilestoneSidebar()
        {
            bool isTyped = game.UsesTypedPrisoners;
            bool choosingAbility = isTyped && game.IsSelectingPrisonerAbility;
            selectReserve.gameObject.SetActive(isTyped && game.IsPlayerTurn && !choosingAbility && !game.IsSelectingSkillTarget);
            selectReserve.interactable = isTyped && game.CanPerform(PlayerAction.PlacePrisoner);
            SetButtonText(selectReserve, game.SelectedReservePrisoner == null
                ? "配置する囚人を選ぶ" : "配置：" + game.SelectedReservePrisoner.DisplayName);
            startAbility.gameObject.SetActive(isTyped && game.IsPlayerTurn && !choosingAbility && !game.IsSelectingSkillTarget);
            var ability = isTyped && game.IsPlayerTurn && !choosingAbility && !game.IsSelectingSkillTarget ? AbilitySubject() : null;
            startAbility.interactable = ability != null;
            SetButtonText(startAbility, ability == null ? "固有能力（使用不可）" : ability.DisplayName + "の能力");

            abilityActions.SetActive(choosingAbility);
            if (choosingAbility)
            {
                int remaining = game.PendingAbilityTargets.Count;
                abilityHint.text = game.CanConfirmPrisonerAbility
                    ? "「能力を実行」で確定します。対象がいない場合も、実行すると1回分を使います。"
                    : $"対象の囚人を、処理したい順に盤面で選んでください。残り {remaining} 人。";
                confirmAbility.interactable = game.CanConfirmPrisonerAbility;
            }

            if (!isTyped || !game.CanOperate || game.Action != PlayerAction.PlacePrisoner || ForcedHand) rosterOpen = false;
            rosterPanel.SetActive(rosterOpen);
            if (rosterOpen)
            {
                rosterTitle.text = $"P{game.CurrentPlayer + 1}　配置する囚人";
                int count = 0;
                foreach (var piece in game.Prisoners)
                {
                    if (piece.Owner != game.CurrentPlayer || !piece.IsInReserve || count >= rosterButtons.Length) continue;
                    reservedChoices[count++] = piece;
                }
                for (int i = 0; i < rosterButtons.Length; i++)
                {
                    bool occupied = i < count;
                    rosterButtons[i].gameObject.SetActive(occupied);
                    if (!occupied) { reservedChoices[i] = null; continue; }
                    var piece = reservedChoices[i];
                    SetButtonText(rosterButtons[i], piece.DisplayName + "\n" + PrisonerDescription(piece.Kind));
                    Highlight(rosterButtons[i], piece == game.SelectedReservePrisoner);
                }
                rosterHint.text = count > 0 ? "囚人を選んだあと、空いている緑のSTARTマスを押します。" : "配置できる囚人は残っていません。";
            }
            RefreshBoardMarkers();
        }

        private static string PrisonerDescription(PrisonerKind kind) => kind switch
        {
            PrisonerKind.Great => "脱獄すると2ポイント。",
            PrisonerKind.Fast => "通常移動は右へ2マス。",
            PrisonerKind.Eccentric => "移動は右上または右下へ1マス。",
            PrisonerKind.Talented => "盤上にいると、手番の始めに2枚引く。",
            PrisonerKind.Perfect => "脱獄失敗を1試合に1回だけ防ぐ。",
            PrisonerKind.Brutal => "自分の手番で、周囲の囚人に作用する能力を使える。",
            _ => "右へ1マス。脱獄すると1ポイント。"
        };

        private void RevealForcedHand()
        {
            if (!ForcedHand || IsHistoryOpen) return;
            forcedHandAcknowledged = true;
            RefreshHand();
        }

        private void OnGuardCardRevealed(PatrolCard card)
        {
            lastPublishedGuard = card;
            resultCaptionAvailable = true;
            resultCaptionUntil = Time.unscaledTime + RevealCaptionSeconds;
            RefreshCaption();
        }

        private void RefreshCaption()
        {
            if (game.State is GameState.Setup or GameState.Result) resultCaptionAvailable = false;
            bool showGuardResult = resultCaptionAvailable && game.State == GameState.GuardTurn && Time.unscaledTime < resultCaptionUntil;
            bool player = game.IsPlayerTurn;
            turn.text = showGuardResult ? (lastPublishedGuard == PatrolCard.NotWatching ? "見とらん！" : "見とる！") : player
                ? $"プレイヤー{game.CurrentPlayer + 1}ターン"
                : game.State switch { GameState.GuardTurn => "看守ターン", GameState.Handoff => "交代待ち", GameState.Result => "対局終了", _ => "対局準備" };
            turn.color = showGuardResult
                ? lastPublishedGuard == PatrolCard.NotWatching ? new Color(.23f, .67f, .40f) : new Color(.90f, .30f, .22f)
                : player ? TurnOrange : TextColor;
            turn.GetComponent<Outline>().enabled = showGuardResult || player;
        }

        private void RefreshBoardMarkers()
        {
            if (markerRoot == null) return;
            markedCells.Clear();
            if (game.UsesTypedPrisoners && game.Grid.Field != null && !IsHistoryOpen && !rosterOpen &&
                (game.IsPlayerTurn || game.IsGuardResponse))
            {
                foreach (var cell in game.Grid.Field.Cells)
                {
                    var coordinate = new Vector2Int(cell.X, cell.Y);
                    if (game.CanTargetCell(coordinate)) markedCells.Add(coordinate);
                }
            }
            for (int i = boardMarkers.Count; i < markedCells.Count; i++)
            {
                var label = Label("●", markerRoot, 0, 0, 32, 28, 17);
                var rect = label.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                label.alignment = TextAnchor.MiddleCenter;
                label.color = TargetMint;
                label.gameObject.name = "TargetMarker";
                boardMarkers.Add(label);
            }
            for (int i = markedCells.Count; i < boardMarkers.Count; i++) boardMarkers[i].gameObject.SetActive(false);
            UpdateMarkerPositions();
        }

        private void UpdateMarkerPositions()
        {
            if (markerRoot == null || markedCells.Count == 0) return;
            var boardCamera = Camera.main;
            if (boardCamera == null) return;
            var canvas = rootCanvas.GetComponent<Canvas>();
            Camera uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            for (int i = 0; i < markedCells.Count; i++)
            {
                Vector3 point = boardCamera.WorldToScreenPoint(game.Grid.WorldPosition(markedCells[i]) + new Vector3(.41f, .09f, -.32f));
                bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(markerRoot, point, uiCamera, out var local);
                bool visible = point.z > 0f && !IsHistoryOpen && inside;
                boardMarkers[i].gameObject.SetActive(visible);
                if (visible) boardMarkers[i].rectTransform.anchoredPosition = local;
            }
        }

        private void LateUpdate()
        {
            if (turn == null) return;
            if (resultCaptionAvailable && Time.unscaledTime >= resultCaptionUntil)
            {
                resultCaptionAvailable = false;
                RefreshCaption();
            }
            UpdateMarkerPositions();
        }
    }
}
