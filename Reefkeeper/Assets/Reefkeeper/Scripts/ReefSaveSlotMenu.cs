using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Reefkeeper.Hands;

namespace Reefkeeper
{
    // Temporary opening-only selector. Selection reloads the scene before any gameplay begins,
    // so all existing save consumers initialize together against the selected slot.
    public sealed class ReefSaveSlotMenu : MonoBehaviour
    {
        public static ReefSaveSlotMenu Instance { get; private set; }
        public static bool BlocksInput => Instance && !ReefSaveSlots.Selected;
        readonly RectTransform[] cells = new RectTransform[6];
        readonly Image[] backgrounds = new Image[6];
        readonly Text[] labels = new Text[6];
        Text hint;
        Camera panelView;
        int previousHover = -1;
        string notice;
        float noticeUntil;
        Canvas canvas;
        Material overlay;
        OpeningDiveSequence opening;
        int confirmSlot = -1;
        float confirmUntil, readyAt;
        bool released;
        InputAction trigger;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var ea=FindFirstObjectByType<OpeningDiveSequence>();
            if(ea && ea.earlyAccessOpening){ReefSaveSlots.Choose(1);return;}
            if(ReefSaveSlots.Selected || Instance || !FindFirstObjectByType<OpeningDiveSequence>()) return;
            new GameObject("Save slot prototype").AddComponent<ReefSaveSlotMenu>();
        }
        void Awake()
        {
            Instance = this; opening = FindFirstObjectByType<OpeningDiveSequence>();
            trigger = new InputAction("Save slot selection", InputActionType.Button, "<XRController>/triggerPressed"); trigger.Enable();
        }
        void Create()
        {
            var root = new GameObject("Slot panel", typeof(RectTransform), typeof(Canvas)); root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
            canvas.overrideSorting = true; canvas.sortingOrder = 800;
            var shader = Resources.Load<Shader>("DiveCards/JournalOverlay");
            if (shader) overlay = new Material(shader) { name = "Save slots journal overlay" };
            var rect = (RectTransform)root.transform; rect.sizeDelta = new Vector2(680, 330); rect.localScale = Vector3.one * .001f;
            var hud = FindFirstObjectByType<ReefCleaningHUD>();
            var font = hud && hud.boldFont ? hud.boldFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            for(int i=0;i<6;i++)
            {
                var cell = new GameObject("Slot cell " + i, typeof(RectTransform), typeof(Image)); cell.transform.SetParent(root.transform, false);
                cells[i] = cell.GetComponent<RectTransform>(); backgrounds[i] = cell.GetComponent<Image>();
                if (overlay) backgrounds[i].material = overlay;
                cells[i].sizeDelta = new Vector2(i%2==0 ? 460 : 120, 90);
                cells[i].anchoredPosition = new Vector2(i%2==0 ? -70 : 240, 110 - i/2*110);
                var label = new GameObject("Label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(cell.transform, false);
                var text = label.GetComponent<Text>(); text.font = font; text.fontSize = i%2==0 ? 28 : 21;
                labels[i] = text;
                if (overlay) text.material = overlay;
                text.alignment = TextAnchor.MiddleCenter; text.color = Color.white; text.raycastTarget = false;
                text.text = i%2==0 ? "Save " + (i/2+1) : "Delete";
                var tr = (RectTransform)label.transform; tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.offsetMin=tr.offsetMax=Vector2.zero;
            }
            var help = new GameObject("Selection instructions", typeof(RectTransform), typeof(Text));
            help.transform.SetParent(rect, false);
            hint = help.GetComponent<Text>();
            if (overlay) hint.material = overlay;
            hint.font = font;
            hint.fontSize = 23;
            hint.alignment = TextAnchor.MiddleCenter;
            hint.color = Color.white;
            hint.raycastTarget = false;
            hint.rectTransform.sizeDelta = new Vector2(760, 68);
            hint.rectTransform.anchoredPosition = new Vector2(0, -197);
            readyAt = Time.unscaledTime + .3f;
            RefreshCells(-1);
        }
        void Update()
        {
            if(!opening || ReefSaveSlots.Selected) return;
            if(opening.State != OpeningDiveSequence.Phase.Seated || !opening.ActiveView) return;
            if(!canvas) Create();
            var view = opening.ActiveView;
            if (panelView != view)
            {
                panelView = view;
                canvas.worldCamera = view;
                canvas.transform.SetPositionAndRotation(view.transform.position + view.transform.forward * 1.1f, view.transform.rotation);
            }

            if (Time.unscaledTime > confirmUntil) confirmSlot = -1;
            int hover = -1;
            bool held, pressed;
            string instructions;
            if (opening.IsXR)
            {
                var left = ReefHands.Get(0);
                var right = ReefHands.Get(1);
                held = trigger.IsPressed() || left.Pinch || right.Pinch;
                pressed = trigger.WasPressedThisFrame() || left.PinchDown || right.PinchDown;
                if (ReefEyeGaze.TryGetRay(ReefInput.HandTrackingSpace, out var gaze))
                    hover = Hit(gaze);
                if (hover >= 0)
                    instructions = "Eye gaze";
                else
                {
                    bool pointerPressed = false;
                    for (int h = 0; h < 2; h++)
                    {
                        var pointer = ReefInput.PointerRay(h);
                        if (!pointer) continue;
                        int hit = Hit(new Ray(pointer.position, pointer.forward));
                        bool clicked = ReefInput.UseDown(h);
                        if (hit >= 0 && (hover < 0 || clicked))
                        {
                            hover = hit;
                            if (clicked) { pointerPressed = true; break; }
                        }
                    }
                    if (hover >= 0)
                    {
                        instructions = "Hand / controller pointer";
                        pressed = pointerPressed;
                    }
                    else
                    {
                        hover = Hit(new Ray(view.transform.position, view.transform.forward));
                        instructions = "Head aim";
                    }
                }
            }
            else
            {
                var mouse = Mouse.current;
                held = mouse != null && mouse.leftButton.isPressed;
                pressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
                if (mouse != null) hover = Hit(view.ScreenPointToRay(mouse.position.ReadValue()));
                instructions = "Mouse";
            }
            if (!held && Time.unscaledTime >= readyAt) released = true;
            if (pressed)
            {
                // In XR confirm only a target the user has already seen highlighted.
                if (released && hover >= 0 && (!opening.IsXR || hover == previousHover)) Activate(hover);
                released = false;
            }
            previousHover = hover;
            RefreshCells(hover);
            string action = opening.IsXR ? "Pinch or pull trigger to select" : "Click to select";
            string message = confirmSlot >= 0 ? confirmPrompts[confirmSlot - 1]
                : Time.unscaledTime < noticeUntil ? notice : null;
            if (instructions != lastSource || action != lastAction || message != lastMessage)
            {
                hint.text = (message == null ? "" : message + "\n") + instructions + "   /   " + action;
                lastSource = instructions; lastAction = action; lastMessage = message;
            }
        }
        void RefreshCells(int hover)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                bool confirming = i % 2 == 1 && confirmSlot == i / 2 + 1;
                if (i % 2 == 1) labels[i].text = confirming ? "Confirm" : "Delete";
                backgrounds[i].color = i == hover
                    ? (confirming ? new Color(1f,.72f,.44f) : new Color(.55f,.96f,.9f))
                    : (confirming ? new Color(.62f,.26f,.14f) : new Color(.1f,.25f,.29f,.96f));
                labels[i].color = i == hover ? new Color(.04f,.13f,.16f) : Color.white;
            }
        }
        static readonly string[] confirmPrompts =
        {
            "Delete Save 1? Select Confirm again.", "Delete Save 2? Select Confirm again.",
            "Delete Save 3? Select Confirm again."
        };
        string lastSource, lastAction, lastMessage;
        int Hit(Ray ray)
        {
            var plane=new Plane(canvas.transform.forward,canvas.transform.position);
            if(!plane.Raycast(ray,out float distance)||distance<0)return -1;
            Vector3 world=ray.GetPoint(distance);
            for(int i=0;i<6;i++)if(cells[i].rect.Contains(cells[i].InverseTransformPoint(world)))return i;
            return -1;
        }
        public void Activate(int cell)
        {
            if(cell<0||cell>=6||ReefSaveSlots.Selected)return;
            int slot=cell/2+1;
            if(cell%2==1)
            {
                if(confirmSlot!=slot||Time.unscaledTime>confirmUntil){confirmSlot=slot;confirmUntil=Time.unscaledTime+4;return;}
                try
                {
                    ReefSaveSlots.Clear(slot);
                    confirmSlot = -1;
                    notice = "Save " + slot + " cleared.";
                    noticeUntil = Time.unscaledTime + 2f;
                }
                catch (System.Exception e)
                {
                    confirmSlot = -1;
                    notice = "Could not clear Save " + slot + ".";
                    noticeUntil = Time.unscaledTime + 4f;
                    Debug.LogError("[SaveSlots] Clear failed: " + e.Message);
                }
                return;
            }
            ReefSaveSlots.Choose(slot);
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
        void OnDestroy(){trigger?.Dispose();if(overlay)Destroy(overlay);if(Instance==this)Instance=null;}
    }
}
