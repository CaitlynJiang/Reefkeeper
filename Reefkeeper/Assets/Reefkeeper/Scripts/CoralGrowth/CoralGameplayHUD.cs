using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// Temporary coral HUD, built from the Figma "V2 · Coral gameplay HUD" page:
    /// a Coral Status card beside the aim dot for the planted coral being looked at (name, stage
    /// pips, stage progress, and Growing / Moss / Fertilize / Fully grown), and Lucky Cat's speech
    /// bubble above the cat. Prompts and objectives go through the existing ReefCleaningHUD.
    /// </summary>
    [DefaultExecutionOrder(210)]
    public sealed class CoralGameplayHUD : MonoBehaviour
    {
        public CoralPlanting planting;
        public CoralShop shop;
        public Font font, boldFont;
        public Sprite panel, dot, leaf, moss, check, fertilize, mouseLeft, bubbleTail;

        [Header("VR dialogue")]
        [Min(.75f)] public float dialogueDistance = 1.25f;
        [Tooltip("Height relative to eye level (m). Negative is below the eyes.")]
        public float dialogueHeight = -.22f;
        [Range(.0005f, .003f)] public float dialogueMetresPerUnit = .0012f;
        [Range(400, 800)] public float dialogueWidth = 620;
        [Range(20, 36)] public int dialogueFontSize = 26;
        [Min(1)] public float dialogueFollow = 6f;
#if UNITY_EDITOR
        [Tooltip("Preview headset dialogue placement in the editor without a headset.")]
        public bool previewVRDialogue;
#endif

        // Figma "Reefkeeper HUD" colour variables.
        static readonly Color Navy = new Color(0.15f, 0.22f, 0.28f, 0.94f);
        static readonly Color Cream = new Color(0.97f, 0.93f, 0.81f);
        static readonly Color Green = new Color(0.68f, 0.79f, 0.36f);
        static readonly Color Amber = new Color(0.93f, 0.72f, 0.36f);
        static readonly Color Ink = new Color(0.12f, 0.18f, 0.22f);
        const float CardWidth = 272, TrackWidth = 176;

        RectTransform canvasRect, card, fill, status, button, bubble;
        CanvasGroup cardGroup, bubbleGroup;
        Text title, stageLabel, percent, statusLabel, bubbleLine;
        Image statusIcon, fillImage;
        readonly Image[] pipRings = new Image[3], pips = new Image[3];
        CoralNurture shown;
        XRWorldHud worldHud;
        Canvas dialogueCanvas;
        RectTransform dialogueRoot;
        Text bubbleSpeaker;
        GameObject tailObject;
        Material dialogueOverlay;
        bool spatialBubble, positionedBubble;
        string shownLine = "";
        float swapGapLeft = -1;

        // Two answers shown in a row right above Lucky's bubble (the Reef Rush flyer's Sure / Nah).
        static string choiceLeft = "", choiceRight = "";
        static bool choiceHands;
        /// <summary>
        /// Shows two answers above the bubble; each is a key hint and the answer, e.g. ("Left pinch", "Sure!").
        /// With <paramref name="hands"/>, each pill also loops a little open-hand / pinch icon (left one mirrored).
        /// </summary>
        public static void SetChoice(string leftHint, string leftAnswer, string rightHint, string rightAnswer, bool hands = false)
        {
            choiceLeft = $"<color=#ADC95C>{leftHint}</color>   {leftAnswer}";
            choiceRight = $"<color=#EDB85C>{rightHint}</color>   {rightAnswer}";
            choiceHands = hands;
        }
        public static void ClearChoice() { choiceLeft = choiceRight = ""; choiceHands = false; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetChoice() => ClearChoice();
        RectTransform choiceRow;
        Text choiceLeftLabel, choiceRightLabel;
        RawImage choiceLeftIcon, choiceRightIcon;
        Texture2D handOpen, handPinch;   // XR Interaction Toolkit sample icons (Hand_Open / Hand_Pinch)
        static readonly Color HintGreen = new Color(.68f, .79f, .36f), HintAmber = new Color(.93f, .72f, .36f);

        void Awake()
        {
            var go = new GameObject("Coral HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.layer = 5;
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 81;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 1;
            canvasRect = (RectTransform)go.transform;
            worldHud = go.AddComponent<XRWorldHud>();   // floats in front of the player in a headset
            BuildCard();
            BuildBubble();
        }

        // ---------------------------------------------------------------- Coral Status card

        void BuildCard()
        {
            // Left edge 44 px right of the aim dot, centred on it.
            card = Rect("Coral Status", canvasRect, new Vector2(0.5f, 0.5f), new Vector2(0, 0.5f), new Vector2(44, 0), new Vector2(CardWidth, 132));
            cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.alpha = 0; cardGroup.interactable = false; cardGroup.blocksRaycasts = false;
            Panel(card, Navy, 2);

            title = Label(card, "Coral name", TopLeft(20, 16, 232, 24), 18, true, Cream);
            stageLabel = Label(card, "Stage label", TopLeft(20, 48, 140, 20), 14, false, Cream);
            stageLabel.color = new Color(Cream.r, Cream.g, Cream.b, 0.75f);
            for (int i = 0; i < 3; i++)
            {
                // Right-aligned pips; the current stage gets a cream ring.
                float x = CardWidth - 20 - 6 - (2 - i) * 18;
                pipRings[i] = Icon(card, "Pip ring " + i, dot, new Vector2(x, -58), 14, Cream);
                pips[i] = Icon(card, "Pip " + i, dot, new Vector2(x, -58), 10, Green);
            }

            var track = Rect("Progress track", card, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(20, -86), new Vector2(TrackWidth, 8));
            Panel(track, new Color(Cream.r, Cream.g, Cream.b, 0.18f), 13);
            fill = Rect("Progress fill", track, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(TrackWidth, 8));
            fillImage = Panel(fill, Green, 13);
            percent = Label(card, "Progress label", TopLeft(204, 77, 48, 18), 14, true, Cream);
            percent.alignment = TextAnchor.MiddleRight;

            status = Rect("Status row", card, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -104), new Vector2(232, 20));
            statusIcon = Icon(status, "Status icon", leaf, new Vector2(9, -10), 18, Cream);
            statusLabel = Label(status, "Status text", TopLeft(26, 0, 206, 20), 14, false, Cream);

            button = Rect("Fertilize button", card, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -100), new Vector2(232, 36));
            Panel(button, Green, 3);
            Icon(button, "Mouse", mouseLeft, new Vector2(74, -18), 20, Ink);
            Icon(button, "Fertilize icon", fertilize, new Vector2(98, -18), 20, Ink);
            var label = Label(button, "Fertilize", TopLeft(112, 0, 100, 36), 15, true, Ink);
            label.text = "Fertilize";
            label.alignment = TextAnchor.MiddleLeft;
            label.GetComponent<Shadow>().enabled = false;
        }

        void UpdateCard()
        {
            var hovered = planting ? planting.Hovered : null;
            // While scrubbing, the existing arc shows the cleaning progress in the same spot.
            if (planting && planting.brushes && planting.brushes.ToolHeld && planting.brushes.SpotInReach) hovered = null;
            if (hovered) shown = hovered;
            cardGroup.alpha = Mathf.MoveTowards(cardGroup.alpha, hovered ? 1 : 0, Time.unscaledDeltaTime * 8);
            if (!shown || cardGroup.alpha <= 0) return;

            int stage = shown.Stage;
            title.text = shown.DisplayName;
            stageLabel.text = $"Stage {stage + 1} of {CoralRules.StageCount}";
            for (int i = 0; i < 3; i++)
            {
                pips[i].color = i <= stage ? Green : new Color(Cream.r, Cream.g, Cream.b, 0.22f);
                pipRings[i].enabled = i == stage;
            }

            float p = shown.Progress;
            fill.gameObject.SetActive(p > 0.01f);
            fill.sizeDelta = new Vector2(Mathf.Max(12, TrackWidth * p), 8);
            fillImage.color = shown.GrowthPaused ? Amber : Green;
            percent.text = Mathf.FloorToInt(p * 100) + "%";

            bool ready = shown.Ready && !shown.Paused && !planting.requireFertilizerTool;
            button.gameObject.SetActive(ready);
            status.gameObject.SetActive(!ready && !shown.TouchPaused);
            card.sizeDelta = new Vector2(CardWidth, ready ? 150 : 132);
            if (ready) return;
            if (shown.Paused) SetStatus(moss, shown.socket.moss.SurfaceName + " is blocking growth", Amber, 1);
            else if (shown.FullyGrown) SetStatus(check, "Fully grown", Green, 1);
            else if (shown.Ready) SetStatus(fertilize, "Ready to fertilize", Green, 1);
            else SetStatus(leaf, "Growing", Cream, 0.75f);
        }

        void SetStatus(Sprite icon, string text, Color color, float alpha)
        {
            statusIcon.sprite = icon; statusIcon.color = color;
            statusLabel.text = text; statusLabel.color = new Color(color.r, color.g, color.b, alpha);
        }

        // ---------------------------------------------------------------- Lucky Cat bubble

        void BuildBubble()
        {
            // Pivot at the tail tip so the bubble can be placed straight over the cat's head.
            bubble = Rect("Cat Bubble", canvasRect, Vector2.zero, new Vector2(0.14f, 0), Vector2.zero, new Vector2(320, 80));
            bubbleGroup = bubble.gameObject.AddComponent<CanvasGroup>();
            bubbleGroup.alpha = 0; bubbleGroup.interactable = false; bubbleGroup.blocksRaycasts = false;
            var body = Rect("Body", bubble, new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 17), new Vector2(320, 80));
            body.anchorMax = new Vector2(1, 1);
            body.offsetMin = new Vector2(0, 17); body.offsetMax = Vector2.zero;
            Panel(body, Navy, 2.4f);
            var tail = Rect("Tail", bubble, Vector2.zero, Vector2.zero, new Vector2(30, 0), new Vector2(28, 18));
            var tailImage = tail.gameObject.AddComponent<Image>();
            tailObject = tail.gameObject;
            tailImage.sprite = bubbleTail; tailImage.color = Navy; tailImage.raycastTarget = false;
            var speaker = Label(body, "Speaker", TopLeft(18, 12, 284, 18), 13, true, Green);
            speaker.text = "Lucky Cat";
            bubbleSpeaker = speaker;
            bubbleLine = Label(body, "Line", TopLeft(18, 32, 284, 40), 16, false, Cream);
            bubbleLine.alignment = TextAnchor.UpperLeft;
            bubbleLine.horizontalOverflow = HorizontalWrapMode.Wrap;
            bubbleLine.verticalOverflow = VerticalWrapMode.Overflow;

            // Answer pills sit just above the bubble, in the same navy panel and fonts.
            choiceRow = Rect("Choices", bubble, new Vector2(0, 1), new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(0, 44));
            choiceRow.anchorMax = new Vector2(1, 1);
            choiceRow.sizeDelta = new Vector2(0, 44);
            choiceLeftLabel = Pill(choiceRow, "Left answer", 0f, .5f, HintGreen, false, out choiceLeftIcon);
            choiceRightLabel = Pill(choiceRow, "Right answer", .5f, 1f, HintAmber, true, out choiceRightIcon);
            handOpen = Resources.Load<Texture2D>("PinchHint/HandOpen");
            handPinch = Resources.Load<Texture2D>("PinchHint/HandPinch");
            choiceRow.gameObject.SetActive(false);
        }

        Text Pill(RectTransform row, string name, float from, float to, Color iconColor, bool mirror, out RawImage icon)
        {
            var pill = Rect(name, row, Vector2.zero, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero);
            pill.anchorMin = new Vector2(from, 0); pill.anchorMax = new Vector2(to, 1);
            pill.offsetMin = new Vector2(from > 0 ? 5 : 0, 0); pill.offsetMax = new Vector2(to < 1 ? -5 : 0, 0);
            Panel(pill, Navy, 2.4f);
            var label = Label(pill, "Text", TopLeft(0, 0, 0, 0), 16, true, Cream);
            var r = label.rectTransform;
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = new Vector2(10, 0); r.offsetMax = new Vector2(-10, 0);
            label.alignment = TextAnchor.MiddleCenter;
            label.supportRichText = true;
            var iconRect = Rect("Hand", pill, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(10, 0), new Vector2(30, 36));
            icon = iconRect.gameObject.AddComponent<RawImage>();
            icon.color = iconColor; icon.raycastTarget = false;
            // The sample silhouette is a left hand (checked in the headset): mirror it for the right answer.
            icon.uvRect = mirror ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1);
            icon.gameObject.SetActive(false);
            return label;
        }

        void UpdateChoice(bool spatial)
        {
            bool show = choiceLeft.Length > 0;
            if (choiceRow.gameObject.activeSelf != show) choiceRow.gameObject.SetActive(show);
            if (!show) return;
            int size = spatial ? dialogueFontSize - 2 : 16;
            float height = spatial ? 64 : 40;
            choiceRow.sizeDelta = new Vector2(0, height);
            choiceRow.anchoredPosition = new Vector2(0, spatial ? 14 : 8);
            choiceLeftLabel.fontSize = choiceRightLabel.fontSize = size;
            choiceLeftLabel.text = choiceLeft; choiceRightLabel.text = choiceRight;

            bool hands = choiceHands && handOpen && handPinch;
            // Open for a moment, then a quick pinch: about once a second.
            bool closed = Mathf.Repeat(Time.unscaledTime, 1.1f) > .65f;
            float iconHeight = height - 12, iconWidth = iconHeight * 512f / 619f;
            foreach (var (icon, label) in new[] { (choiceLeftIcon, choiceLeftLabel), (choiceRightIcon, choiceRightLabel) })
            {
                if (icon.gameObject.activeSelf != hands) icon.gameObject.SetActive(hands);
                label.rectTransform.offsetMin = new Vector2(hands ? iconWidth + 16 : 10, 0);
                if (!hands) continue;
                icon.texture = closed ? handPinch : handOpen;
                icon.rectTransform.sizeDelta = new Vector2(iconWidth, iconHeight);
                icon.rectTransform.anchoredPosition = new Vector2(10, 0);
            }
        }

        void UpdateBubble()
        {
            string line = BubbleLine(shop ? shop.Line : "");
            var view = planting && planting.corals ? planting.corals.View : null;
            bool spatial = UnityEngine.XR.XRSettings.isDeviceActive;
#if UNITY_EDITOR
            spatial |= previewVRDialogue;
#endif
            SetSpatialBubble(spatial);
            UpdateChoice(spatial);
            if (spatial)
            {
                bool show = line.Length > 0 && view;
                bubbleGroup.alpha = ReefUITiming.Get.Fade(bubbleGroup.alpha, show, Time.unscaledDeltaTime);
                if (!view) return;
                if (show)
                {
                    bubbleLine.text = line;
                    LayoutSpatialBubble();
                }
                var head = view.transform;
                var euler = head.eulerAngles;
                var rotation = Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, euler.x), -25, 30), euler.y, 0);
                var position = head.position + rotation * new Vector3(0, dialogueHeight, dialogueDistance);
                float t = positionedBubble ? 1 - Mathf.Exp(-dialogueFollow * Time.unscaledDeltaTime) : 1;
                dialogueRoot.SetPositionAndRotation(Vector3.Lerp(dialogueRoot.position, position, t), Quaternion.Slerp(dialogueRoot.rotation, rotation, t));
                dialogueRoot.localScale = Vector3.one * dialogueMetresPerUnit;
                positionedBubble = show || bubbleGroup.alpha > 0;
                return;
            }
            bool visible = line.Length > 0 && view && shop.catCollider;
            Vector2 local = Vector2.zero;
            if (visible)
            {
                var top = shop.catCollider.bounds.center + Vector3.up * (shop.catCollider.bounds.extents.y + 0.25f);
                var screen = view.WorldToScreenPoint(top);
                var uiCamera = worldHud && worldHud.InWorld ? view : null;
                visible = screen.z > 0 && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, uiCamera, out local);
            }
            bubbleGroup.alpha = ReefUITiming.Get.Fade(bubbleGroup.alpha, visible, Time.unscaledDeltaTime);
            if (!visible) return;
            bubbleLine.text = line;
            float height = Mathf.Ceil(bubbleLine.preferredHeight);
            bubbleLine.rectTransform.sizeDelta = new Vector2(284, height);
            bubble.sizeDelta = new Vector2(320, 17 + 32 + height + 16);
            // Keep it on screen.
            var half = canvasRect.rect.size * 0.5f;
            local.x = Mathf.Clamp(local.x, -half.x + 50, half.x - 290);
            local.y = Mathf.Clamp(local.y, -half.y + 10, half.y - bubble.sizeDelta.y - 10);
            bubble.anchoredPosition = local + half;
        }

        /// <summary>
        /// The line the bubble should show now. A new line never replaces the old one in place:
        /// the old text fades out, the bubble stays empty for a moment, then the new line fades in.
        /// Returns "" while the bubble should be fading out (it keeps the old text until then).
        /// </summary>
        string BubbleLine(string line)
        {
            if (line == shownLine) { swapGapLeft = -1; return line; }
            if (line.Length == 0)
            {
                if (bubbleGroup.alpha <= 0) shownLine = "";
                return "";
            }
            if (shownLine.Length > 0 && bubbleGroup.alpha > 0) return "";
            if (shownLine.Length > 0)
            {
                if (swapGapLeft < 0) swapGapLeft = ReefUITiming.Get.gapSeconds;
                swapGapLeft -= Time.unscaledDeltaTime;
                if (swapGapLeft > 0) return "";
            }
            swapGapLeft = -1;
            shownLine = line;
            return line;
        }

        void SetSpatialBubble(bool spatial)
        {
            if (spatialBubble == spatial) return;
            spatialBubble = spatial; positionedBubble = false;
            if (spatial && !dialogueCanvas)
            {
                var go = new GameObject("Lucky Cat dialogue", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                go.layer = 5;
                dialogueRoot = (RectTransform)go.transform;
                dialogueCanvas = go.GetComponent<Canvas>();
                dialogueCanvas.renderMode = RenderMode.WorldSpace;
                go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 3;
                dialogueCanvas.sortingOrder = 96;
                dialogueRoot.sizeDelta = new Vector2(1280, 720);
                dialogueOverlay = new Material(Resources.Load<Shader>("DiveCards/JournalOverlay"));
            }
            bubble.SetParent(spatial ? dialogueRoot : canvasRect, false);
            bubble.anchorMin = bubble.anchorMax = spatial ? Vector2.one * .5f : Vector2.zero;
            bubble.pivot = spatial ? Vector2.one * .5f : new Vector2(.14f, 0);
            bubble.anchoredPosition = Vector2.zero;
            bubble.localScale = Vector3.one;
            tailObject.SetActive(!spatial);
            foreach (var graphic in bubble.GetComponentsInChildren<Graphic>(true)) graphic.material = spatial ? dialogueOverlay : null;
            if (dialogueCanvas) dialogueCanvas.enabled = spatial;
            if (!spatial)
            {
                bubbleSpeaker.fontSize = 13;
                bubbleSpeaker.rectTransform.anchoredPosition = new Vector2(18, -12);
                bubbleSpeaker.rectTransform.sizeDelta = new Vector2(284, 18);
                bubbleLine.fontSize = 16;
                bubbleLine.rectTransform.anchoredPosition = new Vector2(18, -32);
                bubbleLine.rectTransform.sizeDelta = new Vector2(284, 40);
            }
        }

        void LayoutSpatialBubble()
        {
            bubbleSpeaker.fontSize = 20;
            bubbleSpeaker.rectTransform.anchoredPosition = new Vector2(24, -16);
            bubbleSpeaker.rectTransform.sizeDelta = new Vector2(dialogueWidth - 48, 28);
            bubbleLine.fontSize = dialogueFontSize;
            bubbleLine.rectTransform.anchoredPosition = new Vector2(24, -48);
            bubbleLine.rectTransform.sizeDelta = new Vector2(dialogueWidth - 48, 100);
            float height = Mathf.Ceil(bubbleLine.preferredHeight);
            bubbleLine.rectTransform.sizeDelta = new Vector2(dialogueWidth - 48, height);
            bubble.sizeDelta = new Vector2(dialogueWidth, 17 + 48 + height + 20);
        }

        void OnDisable()
        {
            if (dialogueCanvas) dialogueCanvas.enabled = false;
        }

        void OnEnable()
        {
            if (dialogueCanvas) dialogueCanvas.enabled = spatialBubble;
        }

        void OnDestroy()
        {
            if (dialogueCanvas) Destroy(dialogueCanvas.gameObject);
            if (dialogueOverlay) Destroy(dialogueOverlay);
        }

        void LateUpdate()
        {
            UpdateCard();
            UpdateBubble();
        }

        // ---------------------------------------------------------------- helpers

        static (Vector2 pos, Vector2 size) TopLeft(float x, float y, float w, float h) => (new Vector2(x, -y), new Vector2(w, h));

        static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.gameObject.layer = 5;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        Image Panel(RectTransform rect, Color color, float pixelsPerUnitMultiplier)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = panel; image.type = Image.Type.Sliced; image.color = color;
            image.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier; image.raycastTarget = false;
            return image;
        }

        static Image Icon(RectTransform parent, string name, Sprite sprite, Vector2 center, float size, Color color)
        {
            var rect = Rect(name, parent, new Vector2(0, 1), new Vector2(0.5f, 0.5f), center, new Vector2(size, size));
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite; image.color = color; image.preserveAspect = true; image.raycastTarget = false;
            return image;
        }

        Text Label(RectTransform parent, string name, (Vector2 pos, Vector2 size) r, int size, bool bold, Color color)
        {
            var rect = Rect(name, parent, new Vector2(0, 1), new Vector2(0, 1), r.pos, r.size);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = bold ? boldFont : font; text.fontSize = size; text.color = color;
            text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;   // Nunito line height exceeds the font size
            var shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0.04f, 0.05f, 0.35f); shadow.effectDistance = new Vector2(0, -1);
            return text;
        }
    }
}
