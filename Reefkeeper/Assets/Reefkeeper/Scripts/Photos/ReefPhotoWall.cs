using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Reefkeeper.Photos
{
    /// <summary>
    /// A standing photo board by the cat stall (Blender: photo_board.blend). There are two: one for animals,
    /// one for corals (<see cref="shows"/>). Each of a board's 16 photos belongs to one species of that kind
    /// (<see cref="ReefSpecies.All"/> order, filling the top row first). Until that species is
    /// photographed the slot shows a faded silhouette and "???"; the first photo replaces it with a pop.
    /// The prefab root faces +Z (towards the viewer), built by PhotoBoardBuilder.
    /// </summary>
    public sealed class ReefPhotoWall : MonoBehaviour
    {
        [Tooltip("Which species hang on this board.")]
        public ReefSpecies.Kind shows = ReefSpecies.Kind.Animal;
        [Tooltip("Picture quads (the *_Pic meshes), strand by strand.")]
        public Renderer[] slots = new Renderer[0];
        [Tooltip("The paper card each picture is on; it pops when a new photo arrives.")]
        public Transform[] cards = new Transform[0];
        [Min(.05f)] public float collectionDistance = .4f;
        [Min(.1f)] public float revealSeconds = .8f;
        static readonly HashSet<ReefPhotoWall> activeWalls = new HashSet<ReefPhotoWall>();
        Material developMaterial;
        Material[] originalMaterials;
        Coroutine[] reveals;
        bool ready;
        Vector3[] slotFront, slotUp;
        int[] speciesAt; // slot -> index in ReefSpecies.All, or -1 for a spare card
        static readonly int Reveal = Shader.PropertyToID("_Reveal"), PlaceholderMap = Shader.PropertyToID("_PlaceholderMap");

        void OnEnable() => activeWalls.Add(this);
        void OnDisable()
        {
            activeWalls.Remove(this);
            if (ready) for (int i = 0; i < slots.Length; i++) Show(i, false);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetWalls() => activeWalls.Clear();

        public bool TryGetSlotPose(string species, out Pose pose)
        {
            pose = default;
            int i = SlotOf(species);
            if (!ready || i < 0 || !slots[i] || !slots[i].enabled || !slots[i].gameObject.activeInHierarchy) return false;
            Vector3 front=slots[i].transform.TransformDirection(slotFront[i]);
            Vector3 up=slots[i].transform.TransformDirection(slotUp[i]);
            pose = new Pose(slots[i].bounds.center + front * .025f, Quaternion.LookRotation(-front, up));
            return true;
        }

        int SlotOf(string species)
        {
            int s = ReefSpecies.IndexOf(species);
            return s < 0 || speciesAt == null ? -1 : System.Array.IndexOf(speciesAt, s);
        }

        /// <summary>The board that has this species' slot, or null.</summary>
        public static ReefPhotoWall For(string species)
        {
            foreach (var wall in activeWalls) if (wall && wall.isActiveAndEnabled && wall.TryGetSlotPose(species, out _)) return wall;
            return null;
        }

        /// <summary>Spreads this board's species over the cards: the top photo of every strand, then the second, then the third.</summary>
        void AssignSpecies()
        {
            speciesAt = new int[slots.Length];
            for (int i = 0; i < speciesAt.Length; i++) speciesAt[i] = -1;
            var order = new List<int>();
            for (int row = 0; row < 10; row++)
                for (int i = 0; i < slots.Length; i++)
                    if (RowOf(i) == row) order.Add(i);
            int next = 0;
            for (int s = 0; s < ReefSpecies.Count; s++)
            {
                if (ReefSpecies.All[s].kind != shows) continue;
                if (next < order.Count) speciesAt[order[next]] = s;
                else Debug.LogWarning($"[Photos] No card left on the {shows} board for {ReefSpecies.All[s].id}.", this);
                next++;
            }
        }

        int RowOf(int i) // cards are named Photo_S1_R1 ... Photo_S6_R2
        {
            var card = i < cards.Length ? cards[i] : null;
            if (!card) return 9;
            char last = card.name[card.name.Length - 1];
            return char.IsDigit(last) ? last - '0' : 9;
        }

        /// <summary>
        /// The board a print held at <paramref name="position"/> is pinned to. Either board takes any photo:
        /// held up to the wrong one, it flies over to its own slot on the other.
        /// </summary>
        public static bool TryFindDeposit(string species, Vector3 position, out ReefPhotoWall wall)
        {
            wall = null;
            float nearest = float.PositiveInfinity;
            foreach (var candidate in activeWalls)
            {
                if (!candidate || !candidate.isActiveAndEnabled || !candidate.ready) continue;
                foreach (var slot in candidate.slots)
                {
                    if (!slot || !slot.enabled || !slot.gameObject.activeInHierarchy) continue;
                    if (Vector3.Dot(position - slot.bounds.center, candidate.transform.forward) < 0) continue; // behind the board
                    float distance = (slot.bounds.ClosestPoint(position) - position).sqrMagnitude;
                    if (distance <= candidate.collectionDistance * candidate.collectionDistance && distance < nearest)
                    { nearest = distance; wall = candidate; }
                }
            }
            if (wall && !wall.TryGetSlotPose(species, out _)) wall = For(species);
            return wall;
        }
        [Tooltip("Write the species name under each photo.")] public bool labels = true;

        static readonly int BaseMap = Shader.PropertyToID("_BaseMap"), BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_Emission");
        static readonly Color Paper = new Color(.84f, .87f, .86f);
        TextMesh[] names;
        Texture[] placeholders;
        MaterialPropertyBlock block;

        void Start()
        {
            block = new MaterialPropertyBlock();
            names = new TextMesh[slots.Length];
            placeholders = new Texture[slots.Length];
            reveals = new Coroutine[slots.Length];
            originalMaterials = new Material[slots.Length];
            slotFront=new Vector3[slots.Length];slotUp=new Vector3[slots.Length];
            developMaterial = new Material(Resources.Load<Shader>("Photos/PhotoDevelop"));
            for (int i = 0; i < slots.Length; i++) if (slots[i])
            {
                slotFront[i]=slots[i].transform.InverseTransformDirection(transform.forward);
                slotUp[i]=slots[i].transform.InverseTransformDirection(transform.up);
                originalMaterials[i] = slots[i].sharedMaterial; slots[i].sharedMaterial = developMaterial;
                KeepPaperReadable(i);
            }
            AssignSpecies();
            ready = true;
            for (int i = 0; i < slots.Length; i++) Show(i, false);
            // More photos on the board than species: take the spare cards (and their clips) down.
            for (int i = 0; i < cards.Length; i++)
            {
                if (!cards[i] || (i < speciesAt.Length && speciesAt[i] >= 0)) continue;
                cards[i].gameObject.SetActive(false);
                var clipName = "Pb_Clip_" + cards[i].name.Substring("Photo_".Length);
                var clip = cards[i].parent ? cards[i].parent.Find(clipName) : null;
                if (!clip && cards[i].parent && cards[i].parent.parent) clip = cards[i].parent.parent.Find(clipName);
                if (clip) clip.gameObject.SetActive(false);
            }
            ReefPhotoAlbum.Changed += OnPhoto;
        }

        void OnDestroy()
        {
            ReefPhotoAlbum.Changed -= OnPhoto;
            activeWalls.Remove(this);
            if (originalMaterials != null) for (int i = 0; i < slots.Length; i++)
                if (slots[i]) slots[i].sharedMaterial = originalMaterials[i];
            if (developMaterial) Destroy(developMaterial);
            if (placeholders != null) foreach (var t in placeholders) if (t) Destroy(t);
        }

        void OnPhoto(string species)
        {
            if (species == null) { for (int i = 0; i < slots.Length; i++) Show(i, false); return; }
            int index = SlotOf(species);
            if (index >= 0) Show(index, true);
        }

        void Show(int i, bool pop)
        {
            var slot = slots[i];
            if (!slot || speciesAt[i] < 0) return;
            var (id, displayName, _) = ReefSpecies.All[speciesAt[i]];
            var photo = ReefPhotoAlbum.Get(id);
            slot.GetPropertyBlock(block);
            block.SetTexture(BaseMap, photo ? photo : Placeholder(i, id));
            block.SetTexture(PlaceholderMap, Placeholder(i, id));
            block.SetFloat(Reveal, pop && photo ? 0 : 1);
            block.SetColor(BaseColor, Color.white);
            block.SetFloat(Emission, photo ? .45f : .2f);
            slot.SetPropertyBlock(block);
            if (labels) Label(i, photo ? displayName : "???");
            Note(i, photo ? MucusNote(id) : null);
            if (reveals[i] != null) { StopCoroutine(reveals[i]); reveals[i] = null; }
            if (pop && photo && isActiveAndEnabled) reveals[i] = StartCoroutine(Develop(i));
        }

        /// <summary>Paper-coloured card with the species' sticker as a faded silhouette (corals), or blank.</summary>
        Texture Placeholder(int i, string id)
        {
            if (placeholders[i]) return placeholders[i];
            var rt = new RenderTexture(300, 200, 0, RenderTextureFormat.ARGB32) { name = "Photo placeholder " + id };
            rt.Create();
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, Paper);
            var icon = Resources.Load<Texture2D>("DiveCards/CoralStickers/" + id + "_S3")
                ?? (id == "Fish1" ? Resources.Load<Texture2D>("DiveCards/Marine/Visitor0") : id == "Fish3" ? Resources.Load<Texture2D>("DiveCards/Marine/Visitor1")
                    : id == "LuckyCat" ? Resources.Load<Texture2D>("DiveCards/LuckyCatStamp") : null)
                ?? Resources.Load<Texture2D>("DiveCards/Marine/" + id);   // an animal's own capture, e.g. SealPup
            if (icon)
            {
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, 300, 200, 0);
                float h = 170, w = Mathf.Min(270, h * icon.width / icon.height);
                h = w * icon.height / icon.width;
                // Graphics.DrawTexture halves the tint; this gives a soft, see-through grey-blue ghost.
                Graphics.DrawTexture(new Rect(150 - w * .5f, 100 - h * .5f, w, h), icon, new Rect(0, 0, 1, 1), 0, 0, 0, 0, new Color(.2f, .28f, .34f, .3f));
                GL.PopMatrix();
            }
            RenderTexture.active = previous;
            placeholders[i] = rt;
            return rt;
        }

        [Tooltip("Pin a small note beside the photos of corals that make mucus.")] public bool mucusNotes = true;
        GameObject[] notes;
        TextMesh[] noteTexts;

        /// <summary>The note for corals whose grown colonies make collectable mucus, or null.</summary>
        string MucusNote(string id)
        {
            if (!mucusNotes) return null;
            if (id == Mucus.MucusProducer.BranchCoral) return "When grown:\nmakes mucus.\nCollect it!";
            if (id == Mucus.MucusProducer.TendrilCoral) return "When grown:\nmakes mucus.\nAt night it glows!";
            return null;
        }

        /// <summary>A yellow sticky note stuck on the card's upper corner, tilted a little; null text takes it down.</summary>
        void Note(int i, string text)
        {
            notes ??= new GameObject[slots.Length];
            if (text == null) { if (notes[i]) { notes[i].SetActive(false); noteTexts[i].gameObject.SetActive(false); } return; }
            if (!notes[i])
            {
                var slot = slots[i];
                var b = slot.bounds;
                var parent = i < cards.Length && cards[i] ? cards[i] : slot.transform;
                var note = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(note.GetComponent<Collider>());
                note.name = "Mucus note " + ReefSpecies.All[speciesAt[i]].id;
                note.transform.SetParent(parent, true);
                var facing = ReefPhotoCaption.FacingRotation(slot, transform.forward, transform.up);
                // the viewer's right is the board's -right; the note overlaps the card's top corner
                note.transform.SetPositionAndRotation(b.center - transform.right * (b.extents.magnitude * .55f) + transform.up * .055f + transform.forward * .012f,
                    facing * Quaternion.Euler(0, 0, -9f));
                var scale = new Vector3(.085f, .068f, .002f);
                var p = note.transform.parent.lossyScale;
                note.transform.localScale = new Vector3(scale.x / p.x, scale.y / p.y, scale.z / p.z);
                var r = note.GetComponent<MeshRenderer>();
                var m = new Material(Shader.Find("Reefkeeper/UnderWater/Toon") ?? Shader.Find("Universal Render Pipeline/Unlit"));
                m.SetColor("_BaseColor", new Color(.98f, .88f, .48f));
                if (m.HasProperty("_Emission")) m.SetFloat("_Emission", .45f);
                r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                // The text sits beside the note under the same parent (like the card's name), so it isn't squashed by the note's scale.
                var label = new GameObject("Mucus note text").AddComponent<TextMesh>();
                label.transform.SetParent(note.transform.parent, false);
                label.transform.SetPositionAndRotation(note.transform.position + transform.forward * .0022f, note.transform.rotation);
                label.transform.localScale = Vector3.one;
                var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
                label.font = hud && hud.boldFont ? hud.boldFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center; label.fontSize = 64;
                label.gameObject.AddComponent<ReefPhotoCaption>().Bind(label);
                notes[i] = note;
                noteTexts ??= new TextMesh[slots.Length];
                noteTexts[i] = label;
            }
            notes[i].SetActive(true);
            var text3d = noteTexts[i];
            text3d.gameObject.SetActive(true);
            var area = ReefPhotoCaption.BoundsIn(notes[i].GetComponent<Renderer>(), text3d.transform).size;
            text3d.GetComponent<ReefPhotoCaption>().SetCaption(text, new Vector2(area.x * .86f, area.y * .8f), .0045f);
        }

        void Label(int i, string text)
        {
            if (!names[i])
            {
                var slot = slots[i];
                var b = slot.bounds;
                var go = new GameObject("Name " + ReefSpecies.All[speciesAt[i]].id);
                go.transform.SetParent(i < cards.Length && cards[i] ? cards[i] : slot.transform, true);
                // Under the picture on the paper's bottom margin, facing out like the picture.
                go.transform.SetPositionAndRotation(b.center + transform.forward * .004f,
                    ReefPhotoCaption.FacingRotation(slot, transform.forward, transform.up));
                var t = go.AddComponent<TextMesh>();
                var hud = FindFirstObjectByType<ReefCleaningHUD>(FindObjectsInactive.Include);
                t.font = hud && hud.boldFont ? hud.boldFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                t.anchor = TextAnchor.MiddleCenter; t.alignment = TextAlignment.Center;
                t.fontSize = 64;
                go.AddComponent<ReefPhotoCaption>().Bind(t);
                names[i] = t;
            }
            var label = names[i];
            var fitter = label.GetComponent<ReefPhotoCaption>();
            // The label shares the card's parent scale. Compute its available area in its own plane.
            label.transform.localScale = Vector3.one;
            var pictureBounds = ReefPhotoCaption.BoundsIn(slots[i], label.transform);
            var paperRenderer = i < cards.Length && cards[i] ? cards[i].GetComponent<Renderer>() : null;
            Vector2 available = new Vector2(pictureBounds.size.x * .92f, pictureBounds.size.y * .18f);
            if (paperRenderer)
            {
                var paperBounds = ReefPhotoCaption.BoundsIn(paperRenderer, label.transform);
                float margin = pictureBounds.min.y - paperBounds.min.y;
                if (margin > .001f)
                {
                    label.transform.position = label.transform.TransformPoint(new Vector3(paperBounds.center.x,
                        paperBounds.min.y + margin * .5f, 0));
                    available = new Vector2(paperBounds.size.x * .88f, margin * .72f);
                }
            }
            fitter.SetCaption(text, available, .0045f);
        }

        void KeepPaperReadable(int i)
        {
            var paper = i < cards.Length && cards[i] ? cards[i].GetComponent<Renderer>() : null;
            if (!paper) return;
            var materials = paper.sharedMaterials;
            for (int m = 0; m < materials.Length; m++)
            {
                if (!materials[m] || !materials[m].name.StartsWith("Pb_paper")) continue;
                var properties = new MaterialPropertyBlock();
                paper.GetPropertyBlock(properties, m);
                properties.SetFloat(Emission, .8f);
                properties.SetFloat("_CausticsAmount", 0);
                paper.SetPropertyBlock(properties, m);
            }
        }

        IEnumerator Develop(int i)
        {
            // Develop onto the existing paper; no new particles, cameras or UI panels.
            for (float t = 0; t < 1; t += Time.deltaTime / revealSeconds)
            {
                slots[i].GetPropertyBlock(block);
                block.SetFloat(Reveal, Mathf.SmoothStep(0, 1, t));
                slots[i].SetPropertyBlock(block);
                yield return null;
            }
            slots[i].GetPropertyBlock(block); block.SetFloat(Reveal, 1); slots[i].SetPropertyBlock(block);
            reveals[i] = null;
        }

        /// <summary>
        /// Scenes saved without a board get it at runtime, from Resources/Photos/PhotoBoard:
        /// the animal board beside the cat stall, the coral board on its other side, past the cart.
        /// </summary>
        public static void EnsureInScene()
        {
            var stall = GameObject.Find("CatStall");
            var prefab = Resources.Load<GameObject>("Photos/PhotoBoard");
            if (!stall || !prefab) return;
            ReefPhotoWall animals = null, corals = null;
            foreach (var w in FindObjectsByType<ReefPhotoWall>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (w.shows == ReefSpecies.Kind.Coral) corals = w; else animals = w;
            if (!animals)
            {
                animals = Instantiate(prefab).GetComponent<ReefPhotoWall>();
                animals.name = BoardName;
                PlaceBeside(animals.transform, stall.transform);
            }
            if (!corals)
            {
                corals = Instantiate(prefab).GetComponent<ReefPhotoWall>();
                corals.shows = ReefSpecies.Kind.Coral;
                corals.name = CoralBoardName;
                PlaceByCart(corals.transform, stall.transform);
            }
        }

        public const string BoardName = "Photo board 照片墙", CoralBoardName = "Photo board - corals 珊瑚照片墙";

        /// <summary>Stands the coral board on the other side of the stall, past the coral cart, turned a little toward its customers.</summary>
        public static void PlaceByCart(Transform board, Transform stall)
        {
            var front = Vector3.ProjectOnPlane(stall.forward, Vector3.up).normalized;
            if (front.sqrMagnitude < .01f) front = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, front);
            var spot = stall.position - right * 4.7f + front * .3f;
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(spot + Vector3.up * 6, Vector3.down, 20, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(board) && !hit.collider.GetComponentInParent<CharacterController>() && hit.point.y > best) best = hit.point.y;
            if (best > float.NegativeInfinity) spot.y = best;
            board.SetPositionAndRotation(spot, Quaternion.LookRotation((front + right * .35f).normalized, Vector3.up));
        }

        /// <summary>Stands the board on the seabed to the right of the stall (past the basket), turned a little toward its customers.</summary>
        public static void PlaceBeside(Transform board, Transform stall)
        {
            // CatStall faces its +Z (the cat stands behind the counter, on the -Z side).
            var front = Vector3.ProjectOnPlane(stall.forward, Vector3.up).normalized;
            if (front.sqrMagnitude < .01f) front = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, front);
            var spot = stall.position + right * 3.1f + front * .2f;
            if (Physics.Raycast(spot + Vector3.up * 6, Vector3.down, out var hit, 20, ~0, QueryTriggerInteraction.Ignore)) spot.y = hit.point.y;
            board.SetPositionAndRotation(spot, Quaternion.LookRotation((front - right * .35f).normalized, Vector3.up));
        }
    }
}
