using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Reefkeeper.Hands;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The end-credits roll played (eyes closed) the first time the player sits in the grand sub: white text on black,
    /// film style, the role on the left and the name in capitals on the right, rolling slowly upward. The camera draws
    /// only the credits while it runs. Wording follows CREDITS.txt (links shortened to the site; the file keeps them).
    /// </summary>
    public static class SubDeckCredits
    {
        const string SeenKey = "Reefkeeper.SubDeck.CreditsSeen";
        public static string SeenKeyFor(int slot) => ReefSaveSlots.KeyFor(slot, SeenKey);
        public static bool Seen => PlayerPrefs.GetInt(ReefSaveSlots.Key(SeenKey), 0) == 1;
        static void MarkSeen() { PlayerPrefs.SetInt(ReefSaveSlots.Key(SeenKey), 1); PlayerPrefs.Save(); }

        enum Kind { Small, Studio, Title, Heading, Line, Pair, Gap }
        struct Row { public Kind kind; public string a, b, note; }
        static Row S(string t) => new Row { kind = Kind.Small, a = t };
        static Row H(string t) => new Row { kind = Kind.Heading, a = t };
        static Row L(string t) => new Row { kind = Kind.Line, a = t };
        static Row P(string role, string name, string note = null) => new Row { kind = Kind.Pair, a = role, b = name, note = note };
        static Row G => new Row { kind = Kind.Gap };

        static readonly Row[] Rows =
        {
            S("Developed by"), new Row { kind = Kind.Studio, a = "TWOSHOTS STUDIO" }, G, G, G,
            new Row { kind = Kind.Title, a = "LUCKY DIVE CO." }, S("Third-party resource credits"), G,
            L("Thank you to the creators whose work supports this project."), G, G,

            H("MUSIC"),
            P("“Dream Culture”", "KEVIN MACLEOD", "incompetech.com · CC BY 4.0"),
            P("‘Life Is’", "SCOTT BUCKLEY", "scottbuckley.com.au · CC BY 4.0"),
            P("‘Elementary’", "SCOTT BUCKLEY", "scottbuckley.com.au · CC BY 4.0"), G,

            H("SOUND EFFECTS AND AMBIENCE"), S("CC0 1.0"),
            P("Underwater [Loop] AMB", "DCSFX", "freesound.org"),
            P("Scrub with Stiff Brush", "CRAIG SMITH", "USC Optical Sound Effects Library Preservation"),
            P("Stone Scrape", "ALLAN LEGEMAATE", "freesound.org"),
            P("Cat Purring and Meow", "SKYMARY", "freesound.org"),
            P("Cat Meow", "QUBODUP", "based on a recording by Jofae"),
            P("Bubbles ‘Pop’", "FARFADET46", "opengameart.org"),
            P("Cute Computer Squeak", "QUBODUP", "freesound.org"), G,

            H("MODELS, TEXTURES AND GRAPHICS"),
            P("Animated Fish Pack", "QUATERNIUS", "CC0 1.0"),
            P("Moss Wood", "ROB TUYTEL", "Poly Haven · CC0 1.0"),
            P("Skyboxes 1.0", "KENNEY", "CC0 1.0"),
            P("Input Prompts 1.5A", "KENNEY", "CC0 1.0"),
            P("Emotes", "KENNEY VLEUGELS", "Kenney.nl · CC0 1.0"),
            P("3D Hands Pack", "KAT DEAK", "for FUZE Technologies Ltd"), G,

            H("FONTS"),
            P("Nunito", "THE NUNITO PROJECT AUTHORS", "SIL Open Font License 1.1"),
            P("Lilita One", "JUAN MONTOREANO", "SIL Open Font License 1.1"),
            P("Liberation Sans", "GOOGLE CORPORATION", "Red Hat, Inc. · SIL Open Font License 1.1"), G,

            H("OPEN-SOURCE WATER RENDERING"),
            P("Uber Stylized Water", "MATRIXREX", "MIT License"),
            P("URP ShaderGraph Custom Lighting", "CYANILUX", "MIT License"),
            P("URP-WaterShaders", "ANIRUDDHAHAR", "MIT License"), G, G, G,

            new Row { kind = Kind.Studio, a = "TWOSHOTS STUDIO" },
        };

        const float Distance = 4f, Speed = .32f, Window = 1.35f, Gutter = .09f;

        /// <summary>Rolls the credits in front of <paramref name="eye"/> facing <paramref name="forward"/>. The view
        /// must already be black. Pinch (desktop: G or Esc) skips after a few seconds.</summary>
        public static IEnumerator Roll(Camera view, Vector3 eye, Vector3 forward)
        {
            MarkSeen();
            int layer = FreeLayer();
            var root = new GameObject("Credits roll");
            var flat = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            root.transform.SetPositionAndRotation(eye + flat * Distance, Quaternion.LookRotation(flat, Vector3.up));
            var content = new GameObject("Content").transform; content.SetParent(root.transform, false);
            var bold = Resources.Load<Font>("ScallopReward/Nunito-ExtraBold");
            var hud = Object.FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
            var regular = hud && hud.boldFont ? hud.boldFont : bold;

            var texts = new List<(TextMesh text, float y, float alpha)>();
            void Add(string s, float x, float y, float height, TextAnchor anchor, Font font, float alpha)
            {
                var go = new GameObject(s.Length > 20 ? s.Substring(0, 20) : s) { layer = layer };
                go.transform.SetParent(content, false);
                go.transform.localPosition = new Vector3(x, y, 0);
                var t = go.AddComponent<TextMesh>();
                t.font = font; t.fontSize = 96; t.characterSize = height / 9.6f * 1.45f; t.anchor = anchor; t.alignment = TextAlignment.Center;
                t.text = s; t.color = new Color(1, 1, 1, 0);
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                texts.Add((t, y, alpha));
            }

            float y0 = 0;
            foreach (var r in Rows)
            {
                switch (r.kind)
                {
                    case Kind.Gap: y0 -= .22f; break;
                    case Kind.Small: Add(r.a, 0, y0, .075f, TextAnchor.MiddleCenter, regular, .8f); y0 -= .2f; break;
                    case Kind.Studio: y0 -= .14f; Add(r.a, 0, y0, .26f, TextAnchor.MiddleCenter, bold, 1f); y0 -= .32f; break;
                    case Kind.Title: Add(r.a, 0, y0, .17f, TextAnchor.MiddleCenter, bold, 1f); y0 -= .24f; break;
                    case Kind.Line: Add(r.a, 0, y0, .08f, TextAnchor.MiddleCenter, regular, .9f); y0 -= .16f; break;
                    case Kind.Heading: Add(r.a, 0, y0, .1f, TextAnchor.MiddleCenter, bold, .75f); y0 -= .26f; break;
                    case Kind.Pair:
                        Add(r.a, -Gutter, y0, .09f, TextAnchor.MiddleRight, regular, .9f);
                        Add(r.b, Gutter, y0, .12f, TextAnchor.MiddleLeft, bold, 1f);
                        if (!string.IsNullOrEmpty(r.note)) { Add(r.note, Gutter, y0 - .125f, .068f, TextAnchor.MiddleLeft, regular, .6f); y0 -= .11f; }
                        y0 -= .2f; break;
                }
            }
            float travel = -y0 + Window * 2;

            // the camera sees only the credits, on black
            var mask = view.cullingMask; var clear = view.clearFlags; var bg = view.backgroundColor;
            view.cullingMask = 1 << layer; view.clearFlags = CameraClearFlags.SolidColor; view.backgroundColor = Color.black;
            try
            {
                for (float t = 0, u = -Window; u < travel - Window; t += Time.deltaTime)
                {
                    u = -Window + t * Speed;
                    content.localPosition = new Vector3(0, u, 0);
                    foreach (var (text, y, alpha) in texts)
                    {
                        float at = y + u;   // height in the window
                        bool on = Mathf.Abs(at) < Window + .3f;
                        if (text.gameObject.activeSelf != on) text.gameObject.SetActive(on);
                        if (!on) continue;
                        float edge = Mathf.Clamp01((Window - Mathf.Abs(at)) / .45f);
                        text.color = new Color(1, 1, 1, alpha * edge * edge);
                    }
                    if (t > 3f && Skip()) break;
                    yield return null;
                }
            }
            finally
            {
                view.cullingMask = mask; view.clearFlags = clear; view.backgroundColor = bg;
                Object.Destroy(root);
            }
        }

        static bool Skip()
        {
            if (ReefInput.HandsMode) return ReefHands.Get(0).PinchDown || ReefHands.Get(1).PinchDown;
            var k = Keyboard.current;
            return k != null && (k.gKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame);
        }

        static int FreeLayer()
        {
            for (int i = 31; i > 7; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) return i;
            return 31;
        }
    }
}
