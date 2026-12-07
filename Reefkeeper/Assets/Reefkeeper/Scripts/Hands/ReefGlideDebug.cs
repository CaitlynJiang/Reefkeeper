using UnityEngine;
using UnityEngine.UI;

namespace Reefkeeper.Hands
{
    /// <summary>
    /// Debug A/B for hand gliding, toggled by the dive card's "Glide: OLD/NEW" button.
    /// ON: <see cref="ReefXRSwim"/> uses the angle + open-hand test and this panel shows both hands'
    /// numbers beside the higher hand. OFF: the original 0.4 m drop test and no panel.
    /// </summary>
    public sealed class ReefGlideDebug : MonoBehaviour
    {
        static ReefGlideDebug instance;

        public static void Toggle() => SetEnabled(!ReefXRSwim.AngleGlide);

        public static void SetEnabled(bool on)
        {
            ReefXRSwim.AngleGlide = on;
            if (on && !instance) instance = new GameObject("Glide debug readout").AddComponent<ReefGlideDebug>();
            else if (!on && instance) Destroy(instance.gameObject);
        }

        // Domain reload can be off in the editor: never start a Play session in the debug mode.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { ReefXRSwim.AngleGlide = false; instance = null; }

        ReefXRSwim swim;
        RectTransform panel;
        Text text;
        Material overlay;
        readonly System.Text.StringBuilder sb = new System.Text.StringBuilder(512);

        void Awake()
        {
            DontDestroyOnLoad(gameObject);   // survives "Reset save" scene reloads
            var shader = Resources.Load<Shader>("DiveCards/JournalOverlay");
            if (shader) overlay = new Material(shader) { name = "Glide debug overlay", renderQueue = 4100 };

            var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 1100;
            panel = (RectTransform)go.transform;
            panel.sizeDelta = new Vector2(460, 290);
            panel.localScale = Vector3.one * .0006f;   // about 25 x 15 cm

            var bg = new GameObject("Background", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            bg.transform.SetParent(panel, false);
            Stretch(bg.rectTransform, 0);
            bg.color = new Color(.04f, .11f, .15f, .85f);
            bg.material = overlay;
            bg.raycastTarget = false;

            text = new GameObject("Values", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(panel, false);
            Stretch(text.rectTransform, 12);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 21;
            text.lineSpacing = 1.05f;
            text.alignment = TextAnchor.UpperLeft;
            text.color = new Color(1f, .96f, .79f);
            text.supportRichText = true;
            text.material = overlay;
            text.raycastTarget = false;
        }

        static void Stretch(RectTransform r, float inset)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(inset, inset); r.offsetMax = new Vector2(-inset, -inset);
        }

        void OnDestroy()
        {
            if (overlay) Destroy(overlay);
            if (instance == this) instance = null;
        }

        void LateUpdate()
        {
            if (!swim) swim = FindFirstObjectByType<ReefXRSwim>();
            var cam = Camera.main;
            if (!cam) return;
            Place(cam);
            Write();
        }

        void Place(Camera cam)
        {
            var view = cam.transform;
            Transform space = swim && swim.view ? swim.view.transform.parent : view.parent;
            int pick = -1; float best = float.NegativeInfinity; Vector3 at = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                var hand = ReefHands.Get(i);
                if (!hand.Tracked || !space) continue;
                var palm = space.TransformPoint(hand.Palm.position);
                if (palm.y > best) { best = palm.y; pick = i; at = palm; }
            }
            Vector3 pos = pick < 0
                ? view.position + view.forward * .6f - Vector3.up * .15f
                : at + view.right * (pick == 0 ? -.16f : .16f) + Vector3.up * .07f;
            var away = pos - view.position;
            panel.SetPositionAndRotation(pos, away.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(away, Vector3.up) : view.rotation);
        }

        void Write()
        {
            sb.Clear();
            sb.Append("<b>GLIDE TEST: NEW</b>  ");
            bool gliding = swim && swim.Gliding;
            sb.Append(gliding ? "<color=#7CFFB2><b>GLIDING</b></color>" : "<color=#9FB4BA>idle</color>");
            if (!ReefInput.HandsMode) sb.Append("\n<color=#FFB27C>Controllers active: hand swim not running</color>");
            sb.Append('\n');
            float reach = swim ? swim.glideReach : .42f, drop = swim ? swim.restingHandDrop : .4f;
            float minFront = swim ? swim.glideMinFront : .25f, minElev = swim ? swim.glideMinElevation : -40f;
            for (int i = 0; i < 2; i++)
            {
                var p = ReefXRSwim.Probes[i];
                sb.Append(i == 0 ? "\n<b>L</b>  " : "\n<b>R</b>  ");
                if (!p.tracked) { sb.Append("not tracked\n"); continue; }
                if (p.busy) { sb.Append("busy (grab/pinch/tool/reach)\n"); continue; }
                bool old = p.distance > reach && p.drop > -drop && p.speed < .25f;
                sb.Append("elev ").Append(Mark(p.elevation > minElev, p.elevation.ToString("F0") + "°"))
                  .Append("  front ").Append(Mark(p.front > minFront, p.front.ToString("F2")))
                  .Append("  open ").Append(Mark(p.open, p.open ? "Y" : "N"))
                  .Append("\n    dist ").Append(Mark(p.distance > reach, p.distance.ToString("F2")))
                  .Append("  y ").Append(p.drop.ToString("F2"))
                  .Append("  spd ").Append(Mark(p.speed < .25f, p.speed.ToString("F2")))
                  .Append("\n    NEW ").Append(Mark(p.armOut, p.armOut ? "glide " + p.held.ToString("F1") + "s" : "no"))
                  .Append("   OLD ").Append(Mark(old, old ? "glide" : "no"));
            }
            sb.Append("\n\n<b>Snap (R)</b>  ").Append(ReefSnapStar.LastCandidate);
            sb.Append("\n\n<size=16>NEW: open & front>").Append(minFront.ToString("F2"))
              .Append(" & elev>").Append(minElev.ToString("F0")).Append("° & dist>").Append(reach.ToString("F2"))
              .Append(" & still\nOLD: dist>").Append(reach.ToString("F2")).Append(" & y>-").Append(drop.ToString("F2")).Append(" & still</size>");
            text.text = sb.ToString();
        }

        static string Mark(bool pass, string value) =>
            (pass ? "<color=#7CFFB2>" : "<color=#FF8A8A>") + value + "</color>";
    }
}
