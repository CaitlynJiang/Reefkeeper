using System.Collections;
using System.Collections.Generic;
using Reefkeeper.Photos;
using UnityEngine;
using UnityEngine.Rendering;

namespace Reefkeeper.Corals
{
    /// <summary>
    /// The last things Lucky Cat sells, from a poster by the stall: first the observation cabin (<see cref="basicPrice"/>),
    /// then, once it stands, the poster comes back for the whale observatory (<see cref="luxuryPrice"/>), which replaces it.
    /// Until bought, neither is there. Once bought, a call and then hammering come from the building site, so the player
    /// can turn to it in their own time (the view is never moved); it slowly goes up piece by piece, and then it is there
    /// to swim into. Runs on its own: it finds the cat's shop, shows its price tag and takes the payment itself.
    /// Lives on the poster, which can be moved freely; scenes without one get it at runtime beside the stall.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ObservationCabinOffer : MonoBehaviour
    {
        [Tooltip("Scallops for the observation cabin.")] public int basicPrice = 99;
        [Tooltip("Scallops for the whale observatory, offered once the cabin stands.")] public int luxuryPrice = 199;
        [Tooltip("The part that is grabbed (has the box collider).")] public GameObject poster;
        [Tooltip("Goes away together with the poster.")] public Transform stand;
        [Tooltip("The cabin to build; found by name when empty.")] public GameObject cabin;
        public string cabinName = "V4 Observation Cabin";
        [Header("Site")]
        [Tooltip("Where both subs stand, moved from the old cabin's scene spot: x to the right and z away, as seen from the cat's stall (m).")]
        public Vector3 siteShift = new Vector3(13.2f, 0f, -4.4f);
        [Tooltip("Which way the subs lie (world yaw, degrees); their door side faces the stall at about 20.")] public float siteYaw = 20f;
        [Tooltip("Tilt the subs to follow the slope of the sand, up to this many degrees.")] [Range(0, 20)] public float maxTilt = 10f;
        [Header("Subs")]
        [Tooltip("The observation sub for the first price; loaded from Resources/Shop/SubDeck_Basic when empty.")] public GameObject basicPrefab;
        [Tooltip("The grand sub that replaces it; loaded from Resources/Shop/SubDeck_Lux when empty.")] public GameObject luxuryPrefab;
        [Tooltip("The poster picture once the cabin stands.")] public Material luxuryPicture;
        [Tooltip("A coming-soon poster (not for sale) put up once the grand sub stands; none when empty.")] public Material teaserPicture;
        [Tooltip("Turn of the observatory about the cabin's spot (degrees).")] public float luxuryYaw = 0f;
        [Tooltip("Offset of the observatory's deck from the cabin's floor, in the cabin's space (m).")] public Vector3 luxuryOffset = Vector3.zero;
        [Header("Building")]
        [Tooltip("From the call until the first piece comes down: time to look round for it (s).")] [Min(0)] public float noticeSeconds = 4f;
        [Tooltip("From the first piece to the last (s).")] [Min(2f)] public float constructionSeconds = 18f;
        [Tooltip("How long one piece takes to come down (s).")] [Min(.2f)] public float pieceSeconds = 1.1f;
        [Tooltip("How far the building can be heard (m).")] [Min(15)] public float hearingRange = 60f;
        [Tooltip("How dull it sounds while facing away (Hz; lower is duller).")] [Min(300)] public float behindCutoff = 1500f;
        [Tooltip("How far above its place a piece starts (m).")] public float dropHeight = 1.6f;
        [Range(0, 1)] public float volume = .8f;
        [Tooltip("Grand sub: from the first leg to the last lamp (s).")] [Min(6f)] public float deluxeSeconds = 24f;
        [Tooltip("Observation sub: from the first leg to the last lamp (s).")] [Min(6f)] public float basicSeconds = 17f;
        [Header("Poster")]
        [Tooltip("See-through material (URP Unlit, transparent) used while the player is inside the poster.")] public Material ghostTemplate;
        [Tooltip("The poster goes see-through when the player's head comes this close (m).")] public float ghostDistance = .5f;

        public bool Built { get; private set; }
        public bool LuxuryBuilt { get; private set; }
        public bool Building { get; private set; }
        public ShopCounterItem Item { get; private set; }

        sealed class Piece
        {
            public Transform t, holder; public Vector3 home, from, size; public Quaternion turn; public float start; public bool landed;
            public string material, source;
        }

        CoralShop shop;
        LuckyCatProgress progress;
        ReefScallopReward wallet;
        ShopPriceTag tag;
        GameObject luxury, nextPoster, teaserPoster, site, oldCabin;
        Pose posterPose;
        float nextRefusal;
        readonly List<Mesh> madeMeshes = new List<Mesh>();
        ParticleSystem bubbles;
        Mesh bubbleMesh;
        AudioSource sound, bed;
        AudioLowPassFilter soundFilter, bedFilter;
        AudioClip knock, rumble, fanfare, call, clank, tick, ping, horn;

        /// <summary>Where the poster stands relative to the stall when a scene has none (the spot chosen in the editor).</summary>
        static readonly Vector3 SpotFromStall = new Vector3(-1.02f, -.45f, .76f);
        const float YawFromStall = 12.5f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => Ensure();
            Ensure();
        }

        static void Ensure()
        {
            if (FindFirstObjectByType<ObservationCabinOffer>(FindObjectsInactive.Include)) return;
            var stall = GameObject.Find("CatStall");
            var prefab = Resources.Load<GameObject>("Shop/CabinPoster");
            if (!stall || !prefab || !GameObject.Find("V4 Observation Cabin")) return;
            var t = stall.transform;
            var flat = Quaternion.Euler(0, t.eulerAngles.y, 0);
            var go = Instantiate(prefab, t.position + flat * SpotFromStall, flat * Quaternion.Euler(0, YawFromStall, 0));
            go.name = "Cabin poster 观景台海报";
            // Stand on the seabed, not on the stall's awning.
            float best = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(go.transform.position + Vector3.up * 3, Vector3.down, 8, ~0, QueryTriggerInteraction.Ignore))
                if (!hit.collider.transform.IsChildOf(t) && !hit.collider.transform.IsChildOf(go.transform) && hit.point.y > best) best = hit.point.y;
            if (best > float.NegativeInfinity) go.transform.position = new Vector3(go.transform.position.x, best, go.transform.position.z);
        }

        IEnumerator Start()
        {
            // The cat's shop sets itself up a little after the scene starts.
            while (!shop || !shop.Progress) { shop = FindFirstObjectByType<CoralShop>(); yield return null; }
            Initialize(shop.Progress, shop);
        }

        /// <summary>Hides the cabin (and the observatory) and puts the cabin poster on sale.</summary>
        public ShopCounterItem Initialize(LuckyCatProgress owner, CoralShop catShop)
        {
            if (Item) return Item;
            shop = catShop; progress = owner;
            wallet = shop.workshop ? shop.workshop.GetComponent<ReefScallopReward>() : null;
            if (!wallet) wallet = FindFirstObjectByType<ReefScallopReward>();
            if (!cabin) cabin = GameObject.Find(cabinName);
            if (!cabin || !poster) { gameObject.SetActive(false); return null; }
            // The old scene cabin only marks the spot; the subs replace it.
            oldCabin = cabin;
            oldCabin.SetActive(false);
            if (!basicPrefab) basicPrefab = Resources.Load<GameObject>("Shop/SubDeck_Basic");
            if (!luxuryPrefab || luxuryPrefab.name != "SubDeck_Lux") luxuryPrefab = Resources.Load<GameObject>("Shop/SubDeck_Lux");
            var spot = SitePose(oldCabin.transform.position);
            if (basicPrefab)
            {
                cabin = Instantiate(basicPrefab, spot.position, spot.rotation, oldCabin.transform.parent);
                cabin.name = "Observation sub (basic)";
                cabin.SetActive(false);
            }
            if (luxuryPrefab)
            {
                luxury = Instantiate(luxuryPrefab, spot.position, spot.rotation, oldCabin.transform.parent);
                luxury.name = "Grand sub lounge (luxury)";
                luxury.SetActive(false);
            }
            site = cabin;
            // The second poster waits, hidden, where the first one stands.
            posterPose = new Pose(poster.transform.localPosition, poster.transform.localRotation);
            nextPoster = Instantiate(poster, poster.transform.parent);
            nextPoster.name = "Poster (grand sub lounge)";
            nextPoster.transform.SetLocalPositionAndRotation(posterPose.position, posterPose.rotation);
            if (luxuryPicture) foreach (var r in nextPoster.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Picture") r.sharedMaterial = luxuryPicture;
            nextPoster.SetActive(false);
            if (teaserPicture)
            {
                teaserPoster = Instantiate(poster, poster.transform.parent);
                teaserPoster.name = "Poster (coming soon)";
                teaserPoster.transform.SetLocalPositionAndRotation(posterPose.position, posterPose.rotation);
                foreach (var r in teaserPoster.GetComponentsInChildren<MeshRenderer>(true)) if (r.name == "Picture") r.sharedMaterial = teaserPicture;
                teaserPoster.SetActive(false);
            }
            tag = new ShopPriceTag("Cabin poster price tag");
            MakeSounds();
            Item = SetupItem(progress, poster, ShopCounterItem.Kind.Cabin, basicPrice, false);
            return Item;
        }

        /// <summary>Makes the poster something to take from the shop (as LuckyCatProgress does for its offers).</summary>
        ShopCounterItem SetupItem(LuckyCatProgress progress, GameObject go, ShopCounterItem.Kind kind, int price, bool placeable)
        {
            go.SetActive(false);
            var body = go.AddComponent<Rigidbody>(); body.isKinematic = true; body.useGravity = false;
            var item = go.AddComponent<ShopCounterItem>();
            item.kind = kind; item.price = price; item.placeable = placeable; item.progress = progress;
            item.label = luxury && Built ? "Grand sub lounge" : "Observation sub";
            item.selectEntered.AddListener(_ => Taken(item));
            item.outlineMaterial = shop.outline;
            item.interactionManager = shop.corals.GetComponent<UnityEngine.XR.Interaction.Toolkit.XRInteractionManager>();
            item.colliders.Clear();
            item.colliders.Add(go.GetComponent<BoxCollider>());
            go.SetActive(true);
            item.BuildOutline();
            // The swimmer's body does not bump into it.
            foreach (var swimmer in FindObjectsByType<CharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var c in item.colliders) if (c && swimmer) Physics.IgnoreCollision(swimmer, c, true);
            return item;
        }

        /// <summary>Picked up: pay and start building, or say how many scallops are missing and put it back.</summary>
        /// <summary>
        /// Where the subs stand: the old cabin's spot moved by <see cref="siteShift"/> (off the shipwreck), turned to
        /// <see cref="siteYaw"/>, on the sand and tilted to follow its slope (up to <see cref="maxTilt"/>), so neither end floats.
        /// </summary>
        Pose SitePose(Vector3 from)
        {
            var stall = GameObject.Find("CatStall");
            var p = from;
            if (stall && siteShift != Vector3.zero)
            {
                var away = Vector3.ProjectOnPlane(p - stall.transform.position, Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, away);
                p += right * siteShift.x + away * siteShift.z;
            }
            var yaw = Quaternion.Euler(0, siteYaw, 0);
            Vector3 length = yaw * Vector3.forward, width = yaw * Vector3.right;
            const float halfLength = 4.2f, halfWidth = 1.8f;
            float front = Ground(p + length * halfLength), back = Ground(p - length * halfLength);
            float left = Ground(p - width * halfWidth), rightSide = Ground(p + width * halfWidth), centre = Ground(p);
            float pitch = Mathf.Clamp(Mathf.Atan2(front - back, halfLength * 2) * Mathf.Rad2Deg, -maxTilt, maxTilt);
            float roll = Mathf.Clamp(Mathf.Atan2(rightSide - left, halfWidth * 2) * Mathf.Rad2Deg, -maxTilt, maxTilt);
            var rotation = yaw * Quaternion.Euler(-pitch, 0, roll);
            // rest on the highest ground under it, measured along the tilted floor
            float lift = float.NegativeInfinity;
            foreach (var (point, g) in new[] { (length * halfLength, front), (-length * halfLength, back), (-width * halfWidth, left), (width * halfWidth, rightSide), (Vector3.zero, centre) })
                lift = Mathf.Max(lift, g - (rotation * Quaternion.Inverse(yaw) * point).y);
            if (lift > float.NegativeInfinity) p.y = lift;
            return new Pose(p, rotation);
        }

        float Ground(Vector3 p)
        {
            float best = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, p.y + 30, p.z), Vector3.down, 60, ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(oldCabin ? oldCabin.transform : cabin.transform) && !h.collider.GetComponentInParent<CharacterController>()
                    && !h.collider.GetComponentInParent<ObservationCabinOffer>() && h.point.y > best) best = h.point.y;
            return best;
        }

        void Taken(ShopCounterItem item)
        {
            if (item != Item || item.Owned || Building) return;
            if (wallet && !wallet.TrySpend(item.price, item.transform.position)) { StartCoroutine(PutBack(item)); return; }
            item.Owned = true;
            StartCoroutine(PutAway(item));
            Bought();
        }

        IEnumerator PutBack(ShopCounterItem item)
        {
            yield return null; // not from inside the select event
            if (!item) yield break;
            if (item.isSelected) item.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)item);
            item.transform.SetLocalPositionAndRotation(posterPose.position, posterPose.rotation);
            Refuse(item);
        }

        void Refuse(ShopCounterItem item)
        {
            if (Time.time < nextRefusal) return;
            nextRefusal = Time.time + 1.5f;
            int missing = item.price - (wallet ? wallet.Balance : 0);
            shop.Speak($"The {item.label.ToLowerInvariant()} is {item.price} scallops. {missing} more! Plant corals and take photos to earn some.", LuckyCat.Mood.Sad, 4f);
            if (wallet) wallet.ShowShortfall();
        }

        /// <summary>The poster goes: out of the hand, shrinking away with the stand.</summary>
        IEnumerator PutAway(ShopCounterItem item)
        {
            yield return null;
            if (!item) yield break;
            if (item.isSelected) item.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)item);
            item.enabled = false;
            var t = item.transform; var start = t.localScale;
            for (float k = 0; k < 1; k += Time.deltaTime / .4f) { t.localScale = start * (1 - k * k); yield return null; }
            Destroy(item.gameObject);
            if (Item == item) Item = null;
        }

        /// <summary>Starts building. The poster has been paid for.</summary>
        public void Bought()
        {
            if (Building || !cabin) return;
            if (!Built) { Building = true; StartCoroutine(Build(cabin, false)); }
            else if (luxury && !LuxuryBuilt) { Building = true; StartCoroutine(Build(luxury, true)); }
        }

        /// <summary>After the cabin: the stand comes back with the whale observatory poster.</summary>
        IEnumerator OfferLuxury()
        {
            yield return new WaitForSeconds(4f);
            if (!luxury || !nextPoster) yield break;
            if (stand)
            {
                stand.gameObject.SetActive(true);
                var full = Vector3.one;
                for (float t = 0; t < 1; t += Time.deltaTime / .45f) { stand.localScale = full * Mathf.SmoothStep(0, 1, t); yield return null; }
                stand.localScale = full;
            }
            poster = nextPoster; nextPoster = null;
            Item = SetupItem(progress, poster, ShopCounterItem.Kind.Cabin, luxuryPrice, false);
            var size = poster.transform.localScale;
            for (float t = 0; t < 1; t += Time.deltaTime / .45f)
            {
                poster.transform.localScale = size * (Mathf.Min(1, t * 1.6f) * (1 + Mathf.Sin(t * Mathf.PI) * .2f * (1 - t)));
                yield return null;
            }
            poster.transform.localScale = size;
            shop.Speak($"Psst! There's a deluxe one now: the grand sub lounge, {luxuryPrice} scallops. See the new poster!", LuckyCat.Mood.Beckon, 6f);
        }

        /// <summary>After the grand sub: the stand comes back with a coming-soon poster, only to look at (nothing to buy).</summary>
        IEnumerator ShowTeaser()
        {
            yield return new WaitForSeconds(4f);
            if (!teaserPoster) yield break;
            if (stand)
            {
                stand.gameObject.SetActive(true);
                for (float t = 0; t < 1; t += Time.deltaTime / .45f) { stand.localScale = Vector3.one * Mathf.SmoothStep(0, 1, t); yield return null; }
                stand.localScale = Vector3.one;
            }
            poster = teaserPoster; teaserPoster = null;
            poster.SetActive(true);
            var size = poster.transform.localScale;
            for (float t = 0; t < 1; t += Time.deltaTime / .45f)
            {
                poster.transform.localScale = size * (Mathf.Min(1, t * 1.6f) * (1 + Mathf.Sin(t * Mathf.PI) * .2f * (1 - t)));
                yield return null;
            }
            poster.transform.localScale = size;
            shop.Speak("Psst... someone's been hugging the subs at night. Look at the new poster!", LuckyCat.Mood.Beckon, 6f);
        }

        readonly List<Collider> playerColliders = new List<Collider>();
        float nextPlayerScan, ghost;
        readonly Dictionary<Renderer, Material[]> solid = new Dictionary<Renderer, Material[]>();
        readonly List<Material> ghostMaterials = new List<Material>();

        /// <summary>The poster and its stand never push the player: no collisions with any of the player's colliders.</summary>
        void KeepOutOfTheWay()
        {
            if (Time.time < nextPlayerScan) return;
            nextPlayerScan = Time.time + 1f;
            playerColliders.Clear();
            foreach (var rig in FindObjectsByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsSortMode.None)) playerColliders.AddRange(rig.GetComponentsInChildren<Collider>(true));
            foreach (var motor in FindObjectsByType<DiveMotor>(FindObjectsSortMode.None)) playerColliders.AddRange(motor.GetComponentsInChildren<Collider>(true));
            foreach (var mine in GetComponentsInChildren<Collider>(true))
                foreach (var other in playerColliders) if (other && mine) Physics.IgnoreCollision(mine, other, true);
        }

        /// <summary>Swimming through the poster: it fades to a ghost instead of filling the view.</summary>
        void Ghost()
        {
            var view = Camera.main;
            if (!view || !poster || !ghostTemplate) return;
            var box = poster.GetComponent<Collider>();
            bool inside = false;
            if (box)
            {
                var head = view.transform.position;
                inside = Vector3.Distance(box.ClosestPoint(head), head) < ghostDistance;
            }
            float target = inside ? 1 : 0;
            if (Mathf.Approximately(ghost, target)) return;
            ghost = Mathf.MoveTowards(ghost, target, Time.deltaTime * 4);
            if (ghost > 0 && solid.Count == 0)
                foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == "Shop outline") continue;
                    solid[r] = r.sharedMaterials;
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var src = r.sharedMaterials[i];
                        var m = new Material(ghostTemplate);
                        if (src && src.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                        m.SetColor("_BaseColor", src && src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                        mats[i] = m; ghostMaterials.Add(m);
                    }
                    r.sharedMaterials = mats;
                }
            foreach (var m in ghostMaterials) { var c = m.GetColor("_BaseColor"); c.a = Mathf.Lerp(1, .18f, ghost); m.SetColor("_BaseColor", c); }
            if (ghost <= 0)
            {
                foreach (var kv in solid) if (kv.Key) kv.Key.sharedMaterials = kv.Value;
                solid.Clear();
                foreach (var m in ghostMaterials) Destroy(m);
                ghostMaterials.Clear();
            }
        }

        void LateUpdate()
        {
            KeepOutOfTheWay();
            Ghost();
            if (!Item || tag == null) { tag?.Hide(); return; }
            var view = Camera.main;
            bool show = view && !Item.Owned && !Item.isSelected && (Item.Highlighted || Item.isHovered);
            if (!show) { tag.Hide(); return; }
            var box = Item.colliders.Count > 0 && Item.colliders[0] ? Item.colliders[0].bounds : new Bounds(Item.transform.position, Vector3.one * .3f);
            tag.ShowPrice(box, view, Item.price, !wallet || wallet.Balance >= Item.price);
            // Desktop: G buys what the crosshair is on.
            if (Item.Highlighted && shop.corals.CenterAimMode && UnityEngine.InputSystem.Keyboard.current != null &&
                UnityEngine.InputSystem.Keyboard.current.gKey.wasPressedThisFrame) Taken(Item);
        }

        IEnumerator Build(GameObject target, bool deluxe)
        {
            StartCoroutine(PutAwayStand());
            shop.Speak(deluxe ? "The grand sub lounge! Listen, they're starting past the shipwreck!"
                              : "Sold! Your sub is on its way. Listen, it's past the shipwreck!", LuckyCat.Mood.Happy, 6f);
            yield return new WaitForSeconds(.9f);
            site = target;
            foreach (var a in new[] { sound, bed }) if (a) a.transform.position = target.transform.position + Vector3.up;
            MakeEffects();
            var pieces = MakePieces(target);
            var centre = target.transform.TransformPoint(new Vector3(0, 1.2f, 0));
            if (deluxe) StartCoroutine(TakeDown(cabin));
            // Somebody calls from over there, twice, and the water starts to stir: look round.
            bed.Play();
            for (int i = 0; i < 2; i++)
            {
                sound.PlayOneShot(call, volume);
                for (float t = 0; t < noticeSeconds * .5f; t += Time.deltaTime)
                {
                    bed.volume = Mathf.MoveTowards(bed.volume, volume * .5f, Time.deltaTime * .2f);
                    if (Random.value < Time.deltaTime * 6) Puff(target.transform.position + Vector3.Scale(Random.insideUnitSphere, new Vector3(2, .3f, 2)), 1, .1f);
                    yield return null;
                }
            }
            if (target.GetComponent<SubDeckDoor>()) yield return SubAssembly(target, pieces, deluxe);
            else if (deluxe) yield return DeluxeAssembly(target, pieces);
            else
            {
            float elapsed = 0, lastKnock = -1, total = constructionSeconds + pieceSeconds + .3f, fall = pieceSeconds;
            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                if (elapsed > total - 1.5f) bed.volume = Mathf.MoveTowards(bed.volume, 0, Time.deltaTime * volume * .4f);
                foreach (var p in pieces)
                {
                    float t = (elapsed - p.start) / fall;
                    if (t <= 0 || p.landed) continue;
                    if (!p.t.gameObject.activeSelf) p.t.gameObject.SetActive(true);
                    float c = Mathf.Clamp01(t), back = c - 1;
                    float e = 1 + 2.2f * back * back * back + 1.2f * back * back; // a little past its place, then back
                    p.t.localPosition = Vector3.LerpUnclamped(p.from, p.home, e);
                    p.t.localRotation = Quaternion.SlerpUnclamped(p.turn, Quaternion.identity, Mathf.Clamp01(e));
                    p.t.localScale = Vector3.one * Mathf.SmoothStep(0, 1, c * 1.8f);
                    if (t < 1) continue;
                    p.landed = true;
                    p.t.localPosition = p.home; p.t.localRotation = Quaternion.identity; p.t.localScale = Vector3.one;
                    Puff(p.t.position, 3, .35f);
                    if (elapsed - lastKnock > .2f)
                    {
                        lastKnock = elapsed;
                        sound.transform.position = p.t.position; // each knock comes from the piece itself
                        sound.pitch = Random.Range(.85f, 1.2f);
                        sound.PlayOneShot(knock, volume * Random.Range(.6f, 1f));
                    }
                }
                yield return null;
            }

            }

            // Done: the real cabin takes over, gives a little hop, and everything sparkles.
            sound.pitch = 1; sound.transform.position = centre;
            target.SetActive(true);
            foreach (var p in pieces) if (p.t) Destroy(p.t.parent.gameObject);
            foreach (var m in madeMeshes) if (m) Destroy(m);
            madeMeshes.Clear();
            sound.PlayOneShot(ping, volume);
            if (deluxe) sound.PlayOneShot(horn, volume * .9f);
            sound.PlayOneShot(fanfare, volume);
            for (int i = 0; i < 60; i++) Puff(centre + Vector3.Scale(Random.onUnitSphere, new Vector3(2.4f, 1.7f, 2.4f)), 1, .1f);
            var scale = target.transform.localScale;
            for (float t = 0; t < 1; t += Time.deltaTime / .5f)
            {
                target.transform.localScale = scale * (1 + Mathf.Sin(t * Mathf.PI) * .05f * (1 - t));
                yield return null;
            }
            target.transform.localScale = scale;
            Physics.SyncTransforms();
            if (deluxe) LuxuryBuilt = true; else Built = true;
            var door = target.GetComponent<SubDeckDoor>();
            if (door) StartCoroutine(Welcome(door));
            yield return new WaitForSeconds(.6f);
            shop.Speak(deluxe ? "Your grand sub lounge is ready. The best view on the reef!"
                              : "Your observation sub is ready. Swim in through the side door!", LuckyCat.Mood.Happy, 6f);
            yield return new WaitForSeconds(3f);
            Building = false;
            if (bubbles) { Destroy(bubbles.gameObject); bubbles = null; }
            if (!deluxe) StartCoroutine(OfferLuxury());
            else StartCoroutine(ShowTeaser());
        }

        // ---------------- the whale observatory's own assembly

        enum Move { Rise, Spiral, Hinge, Drop, Draw, Bloom, Pop, Slide, Inflate }

        sealed class Step
        {
            public Piece p; public Move move; public float start, length;
            public Vector3 pivot, axis; public float angle; public Vector3 homePos; public Quaternion homeRot;
            public AudioClip landing; public bool landed;
        }

        /// <summary>
        /// The observatory goes up in stages, each part arriving its own way: the pier and struts rise out of the rock,
        /// the deck sweeps in around the centre, the mast swings up from lying flat, the glass canopy comes down
        /// turning, the cables run out from the mast top, the whale's slats open out from its spine one after another,
        /// and the lamps light in a spiral. Ends with the whale's call. The view is never moved.
        /// </summary>
        IEnumerator DeluxeAssembly(GameObject target, List<Piece> pieces)
        {
            var root = target.transform;
            var centre = root.position;
            float k = deluxeSeconds / 24f;   // the stages below are laid out on 24 s
            var steps = new List<Step>();
            var groups = new Dictionary<string, List<Piece>>();
            void Put(string g, Piece p) { if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<Piece>(); l.Add(p); }
            foreach (var p in pieces)
            {
                var lp = root.InverseTransformPoint(p.holder.position);
                bool whaleWood = p.material.StartsWith("Whale") || p.material.StartsWith("Cushion");
                float radius = new Vector2(lp.x, lp.z).magnitude;
                if (p.material.StartsWith("Cable")) Put("cables", p);
                else if (p.size.y > 3.5f) Put("mast", p);
                else if (p.material.StartsWith("Lamp")) Put("lamps", p);
                else if (lp.y > 3.1f) Put("canopy", p);
                else if (lp.y < -.15f) Put(whaleWood ? "fins" : "under", p);
                else if (whaleWood || p.material.StartsWith("Dark") && radius < 2.4f && lp.y > .3f) Put("whale", p);
                else Put("deck", p);
            }
            List<Piece> G(string g) => groups.TryGetValue(g, out var l) ? l : new List<Piece>();
            Step Add(Piece p, Move m, float start, float length, AudioClip landing = null)
            {
                var st = new Step { p = p, move = m, start = start * k, length = length * k, landing = landing,
                                    homePos = p.holder.position, homeRot = p.holder.rotation };
                steps.Add(st);
                return st;
            }
            void Spread(List<Piece> list, System.Comparison<Piece> order, Move m, float from, float to, float each, AudioClip landing)
            {
                list.Sort(order);
                for (int i = 0; i < list.Count; i++) Add(list[i], m, Mathf.Lerp(from, to, list.Count > 1 ? i / (list.Count - 1f) : 0), each, landing);
            }
            float Angle(Piece p) { var l = root.InverseTransformPoint(p.holder.position); return Mathf.Atan2(l.z, l.x); }
            float Up(Piece p) => p.holder.position.y;

            // 1. pier and struts out of the rock, 0-3.5 s
            Spread(G("under"), (a, b) => Up(a).CompareTo(Up(b)), Move.Rise, 0, 2.6f, 1.2f, knock);
            // 2. the deck sweeps in round the centre, 2.5-7 s
            Spread(G("deck"), (a, b) => Angle(a).CompareTo(Angle(b)), Move.Spiral, 2.5f, 6f, 1.3f, knock);
            // 3. the mast swings up from lying flat, 7-9.5 s
            foreach (var p in G("mast"))
            {
                var st = Add(p, Move.Hinge, 7f, 2.4f, clank);
                st.pivot = new Vector3(p.holder.position.x, p.holder.position.y - p.size.y * .5f, p.holder.position.z);
                st.axis = Vector3.Cross(Vector3.up, (centre - st.pivot).normalized).normalized;
                st.angle = -80f;
            }
            // 4. the canopy comes down turning, 9-12.5 s
            foreach (var p in G("canopy")) Add(p, Move.Drop, 9f, 3.2f, null).pivot = centre;
            // 5. the cables run out from the mast top, 12-14 s
            Vector3 mastTop = centre + Vector3.up * 6.6f;
            foreach (var p in G("mast")) mastTop = p.holder.position + Vector3.up * p.size.y * .5f;
            Spread(G("cables"), (a, b) => Angle(a).CompareTo(Angle(b)), Move.Draw, 12f, 13.4f, .9f, null);
            foreach (var st in steps) if (st.move == Move.Draw) st.pivot = mastTop;
            // 6. the whale opens out from its spine, side to side, 14-20.5 s; fins and flukes fan out at the end
            var spine = new List<Piece>(G("whale"));
            Spread(spine, (a, b) => root.InverseTransformPoint(a.holder.position).z.CompareTo(root.InverseTransformPoint(b.holder.position).z),
                   Move.Bloom, 14f, 19.2f, 1.4f, knock);
            foreach (var st in steps) if (st.move == Move.Bloom)
            {
                var l = root.InverseTransformPoint(st.p.holder.position);
                st.pivot = root.TransformPoint(new Vector3(l.x, Mathf.Max(.8f, l.y * .6f), 0));
            }
            Spread(G("fins"), (a, b) => Up(b).CompareTo(Up(a)), Move.Pop, 19.5f, 20.5f, .8f, null);
            // 7. the lamps light in a spiral from the middle, 20.5-23.5 s
            Spread(G("lamps"), (a, b) => (Vector3.Distance(a.holder.position, centre + Vector3.up * 3.5f) * 3 + Angle(a))
                   .CompareTo(Vector3.Distance(b.holder.position, centre + Vector3.up * 3.5f) * 3 + Angle(b)), Move.Pop, 20.5f, 23.4f, .35f, tick);

            float elapsed = 0, total = 24f * k + .6f, lastSound = -1;
            foreach (var st in steps) { st.p.landed = true; st.p.t.gameObject.SetActive(false); }   // the generic timeline must not touch these
            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                if (elapsed > total - 1.5f) bed.volume = Mathf.MoveTowards(bed.volume, 0, Time.deltaTime * volume * .4f);
                foreach (var st in steps)
                {
                    if (st.landed) continue;
                    float t = (elapsed - st.start) / st.length;
                    if (t <= 0) continue;
                    var go = st.p.t;
                    if (!go.gameObject.activeSelf) go.gameObject.SetActive(true);
                    float c = Mathf.Clamp01(t);
                    Place(st, c);
                    if (t < 1) continue;
                    st.landed = true;
                    go.localPosition = Vector3.zero; go.localRotation = Quaternion.identity; go.localScale = Vector3.one;
                    if (st.move != Move.Pop) Puff(st.homePos, 2, .3f);
                    if (st.landing && elapsed - lastSound > (st.landing == tick ? .06f : .18f))
                    {
                        lastSound = elapsed;
                        sound.transform.position = st.homePos;
                        sound.pitch = st.landing == tick ? Random.Range(.9f, 1.35f) : Random.Range(.85f, 1.15f);
                        sound.PlayOneShot(st.landing, volume * (st.landing == tick ? .55f : Random.Range(.6f, 1f)));
                    }
                }
                yield return null;
            }
            sound.pitch = 1;
        }

        /// <summary>
        /// A sub goes together in its own order: the legs (or the copper tentacles) come up out of the sand, the floor and
        /// seats settle, the hull panels slide in along the sub from both ends, the brass window frames open out from the
        /// middle, the glass swells into place like a bubble, the tower and mast come down turning, the door shuts, and the
        /// lamps blink on. Then a sonar ping (and, for the grand one, a horn) and the door opens to welcome the player.
        /// </summary>
        IEnumerator SubAssembly(GameObject target, List<Piece> pieces, bool deluxe)
        {
            var root = target.transform;
            float k = (deluxe ? deluxeSeconds : basicSeconds) / 24f;
            float top = 0;
            foreach (var p in pieces) top = Mathf.Max(top, root.InverseTransformPoint(p.holder.position).y + p.size.y * .5f);
            var groups = new Dictionary<string, List<Piece>>();
            void Put(string g, Piece p) { if (!groups.TryGetValue(g, out var l)) groups[g] = l = new List<Piece>(); l.Add(p); }
            foreach (var p in pieces)
            {
                var l = root.InverseTransformPoint(p.holder.position);
                string m = p.material;
                if (p.source.Contains("Door")) Put("door", p);
                else if (m.Contains("Lamp")) Put("lamps", p);
                else if (m.Contains("Glass")) Put("glass", p);
                else if (l.y < top * .2f) Put("legs", p);
                else if (l.y > top * .74f) Put("top", p);
                else if (m.Contains("seat") || m.Contains("floor")) Put("inside", p);
                else if (m.Contains("brass")) Put("frames", p);
                else Put("hull", p);
            }
            List<Piece> G(string g) => groups.TryGetValue(g, out var l) ? l : new List<Piece>();
            var steps = new List<Step>();
            Step Add(Piece p, Move mv, float start, float length, AudioClip landing)
            {
                var st = new Step { p = p, move = mv, start = start * k, length = length * k, landing = landing, homePos = p.holder.position, homeRot = p.holder.rotation };
                steps.Add(st);
                return st;
            }
            void Spread(List<Piece> list, System.Comparison<Piece> order, Move mv, float from, float to, float each, AudioClip landing)
            {
                list.Sort(order);
                for (int i = 0; i < list.Count; i++) Add(list[i], mv, Mathf.Lerp(from, to, list.Count > 1 ? i / (list.Count - 1f) : 0), each, landing);
            }
            float Z(Piece p) => root.InverseTransformPoint(p.holder.position).z;
            float Y(Piece p) => root.InverseTransformPoint(p.holder.position).y;
            var centre = root.TransformPoint(new Vector3(0, top * .45f, 0));

            Spread(G("legs"), (a, b) => Mathf.Abs(Z(a)).CompareTo(Mathf.Abs(Z(b))), Move.Rise, 0, 2.8f, 1.3f, knock);
            Spread(G("inside"), (a, b) => Y(a).CompareTo(Y(b)), Move.Rise, 2.6f, 5f, 1f, knock);
            Spread(G("hull"), (a, b) => Mathf.Abs(Z(b)).CompareTo(Mathf.Abs(Z(a))), Move.Slide, 5f, 10.5f, 1.6f, clank);
            foreach (var st in steps) if (st.move == Move.Slide) st.axis = root.forward * Mathf.Sign(Z(st.p) == 0 ? 1 : Z(st.p));
            Spread(G("frames"), (a, b) => Mathf.Abs(Z(a)).CompareTo(Mathf.Abs(Z(b))), Move.Bloom, 10f, 13f, 1.1f, tick);
            foreach (var st in steps) if (st.move == Move.Bloom) st.pivot = root.TransformPoint(new Vector3(0, top * .45f, Z(st.p)));
            Spread(G("glass"), (a, b) => Y(a).CompareTo(Y(b)), Move.Inflate, 12.5f, 15f, 1.2f, null);
            Spread(G("top"), (a, b) => Y(a).CompareTo(Y(b)), Move.Drop, 14.5f, 17.5f, 1.8f, clank);
            foreach (var st in steps) if (st.move == Move.Drop) st.pivot = st.homePos;
            Spread(G("door"), (a, b) => Y(a).CompareTo(Y(b)), Move.Pop, 18f, 19.2f, .9f, clank);
            Spread(G("lamps"), (a, b) => Z(a).CompareTo(Z(b)), Move.Pop, 19.5f, 23f, .4f, tick);

            float elapsed = 0, total = 24f * k + .6f, lastSound = -1;
            foreach (var st in steps) { st.p.landed = true; st.p.t.gameObject.SetActive(false); }
            while (elapsed < total)
            {
                elapsed += Time.deltaTime;
                if (elapsed > total - 1.5f) bed.volume = Mathf.MoveTowards(bed.volume, 0, Time.deltaTime * volume * .4f);
                foreach (var st in steps)
                {
                    if (st.landed) continue;
                    float t = (elapsed - st.start) / st.length;
                    if (t <= 0) continue;
                    var go = st.p.t;
                    if (!go.gameObject.activeSelf) go.gameObject.SetActive(true);
                    Place(st, Mathf.Clamp01(t));
                    if (t < 1) continue;
                    st.landed = true;
                    go.localPosition = Vector3.zero; go.localRotation = Quaternion.identity; go.localScale = Vector3.one;
                    if (st.move != Move.Pop) Puff(st.homePos, 2, .3f);
                    if (st.landing && elapsed - lastSound > (st.landing == tick ? .06f : .18f))
                    {
                        lastSound = elapsed;
                        sound.transform.position = st.homePos;
                        sound.pitch = st.landing == tick ? Random.Range(.9f, 1.35f) : Random.Range(.85f, 1.15f);
                        sound.PlayOneShot(st.landing, volume * (st.landing == tick ? .55f : Random.Range(.6f, 1f)));
                    }
                }
                yield return null;
            }
            sound.pitch = 1;
            sound.transform.position = centre;
        }

        /// <summary>Done: the door folds down for a while to invite the player in, then follows the player's distance.</summary>
        IEnumerator Welcome(SubDeckDoor door)
        {
            yield return new WaitForSeconds(.8f);
            door.Show(true);
        }

        /// <summary>Puts a piece where its move has it at <paramref name="c"/> (0 = start, 1 = home).</summary>
        void Place(Step st, float c)
        {
            float o = 1 - Mathf.Pow(1 - c, 3);                         // ease out
            float back = c - 1, bounce = 1 + 2.4f * back * back * back + 1.4f * back * back;   // a little past, then back
            Vector3 pos = st.homePos; Quaternion rot = st.homeRot; float scale = 1;
            switch (st.move)
            {
                case Move.Rise:
                    pos = st.homePos + Vector3.down * 2.2f * (1 - o); scale = Mathf.Lerp(.3f, 1, o); break;
                case Move.Spiral:
                {
                    var spin = Quaternion.AngleAxis(-140f * (1 - o), Vector3.up);
                    var c0 = site.transform.position;
                    pos = c0 + spin * (st.homePos - c0) + Vector3.up * .7f * (1 - o);
                    rot = spin * st.homeRot; scale = Mathf.Lerp(.2f, 1, o); break;
                }
                case Move.Hinge:
                {
                    var tilt = Quaternion.AngleAxis(st.angle * (1 - bounce), st.axis);
                    pos = st.pivot + tilt * (st.homePos - st.pivot); rot = tilt * st.homeRot; break;
                }
                case Move.Drop:
                {
                    var spin = Quaternion.AngleAxis(180f * (1 - o), Vector3.up);
                    pos = st.pivot + spin * (st.homePos - st.pivot) + Vector3.up * 4f * (1 - o);
                    rot = spin * st.homeRot; break;
                }
                case Move.Draw:
                    scale = Mathf.Max(.001f, o); pos = st.pivot + (st.homePos - st.pivot) * scale; break;
                case Move.Bloom:
                    pos = Vector3.LerpUnclamped(st.pivot, st.homePos, bounce); scale = Mathf.Lerp(.05f, 1, o); break;
                case Move.Pop:
                    scale = Mathf.Max(0, bounce); break;
                case Move.Slide:
                    pos = st.homePos + st.axis * 5f * (1 - o) + Vector3.up * .4f * (1 - o); scale = Mathf.Lerp(.5f, 1, o); break;
                case Move.Inflate:
                    scale = Mathf.Max(.02f, bounce); pos = st.homePos + Vector3.up * .25f * (1 - o); break;
            }
            // the piece sits at its holder's origin: move it in the holder's space
            var h = st.p.holder;
            st.p.t.localPosition = h.InverseTransformPoint(pos);
            st.p.t.localRotation = Quaternion.Inverse(h.rotation) * rot;
            st.p.t.localScale = Vector3.one * scale;
        }

        /// <summary>The old cabin goes while the new one comes: it sinks a little and shrinks away in bubbles.</summary>
        IEnumerator TakeDown(GameObject old)
        {
            if (!old || !old.activeSelf) yield break;
            var t = old.transform; var start = t.localScale; var at = t.position;
            for (int i = 0; i < 40; i++) Puff(at + Vector3.Scale(Random.insideUnitSphere, new Vector3(2, 1.2f, 2)) + Vector3.up, 1, .1f);
            for (float k = 0; k < 1; k += Time.deltaTime / 1.6f)
            {
                float e = k * k;
                t.localScale = start * (1 - e);
                t.position = at + Vector3.down * .6f * e;
                yield return null;
            }
            old.SetActive(false);
            t.localScale = start; t.position = at;
        }

        IEnumerator PutAwayStand()
        {
            if (!stand) yield break;
            var start = stand.localScale;
            for (float t = 0; t < 1; t += Time.deltaTime / .4f) { stand.localScale = start * (1 - t * t); yield return null; }
            stand.gameObject.SetActive(false);
        }

        // ---------------- the pieces

        /// <summary>
        /// Splits the building's meshes into their separate parts, to go up from the bottom in turn: one piece per
        /// connected part of each submesh (material). The outline hull is left to the finished building.
        /// </summary>
        List<Piece> MakePieces(GameObject target)
        {
            var pieces = new List<Piece>();
            var bottoms = new List<float>();
            foreach (var filter in target.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                var source = filter.GetComponent<MeshRenderer>();
                if (!mesh || !source || !source.enabled || !mesh.isReadable) continue;
                var vertices = mesh.vertices; var normals = mesh.normals;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                var material = sub < source.sharedMaterials.Length ? source.sharedMaterials[sub] : null;
                if (!material || material.name.Contains("Outline")) continue;
                var triangles = mesh.GetTriangles(sub);
                var parent = new int[vertices.Length];
                int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
                var welded = new Dictionary<Vector3Int, int>();
                for (int i = 0; i < vertices.Length; i++)
                {
                    parent[i] = i;
                    var key = Vector3Int.RoundToInt(vertices[i] * 1000);
                    if (welded.TryGetValue(key, out int same)) parent[i] = Find(same); else welded[key] = i;
                }
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    parent[Find(triangles[i])] = Find(triangles[i + 1]);
                    parent[Find(triangles[i + 1])] = Find(triangles[i + 2]);
                }
                var groups = new Dictionary<int, List<int>>();
                foreach (int index in triangles)
                {
                    int root = Find(index);
                    if (!groups.TryGetValue(root, out var list)) groups[root] = list = new List<int>();
                    list.Add(index);
                }
                foreach (var group in groups.Values)
                {
                    var map = new Dictionary<int, int>();
                    var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>(group.Count);
                    foreach (int index in group)
                    {
                        if (!map.TryGetValue(index, out int at))
                        {
                            map[index] = at = v.Count;
                            v.Add(vertices[index]);
                            if (normals.Length > 0) n.Add(normals[index]);
                        }
                        t.Add(at);
                    }
                    var bounds = new Bounds(v[0], Vector3.zero);
                    foreach (var p in v) bounds.Encapsulate(p);
                    for (int i = 0; i < v.Count; i++) v[i] -= bounds.center;
                    var part = new Mesh { name = "Cabin piece" };
                    part.SetVertices(v);
                    if (n.Count == v.Count) part.SetNormals(n);
                    part.SetTriangles(t, 0);
                    if (n.Count != v.Count) part.RecalculateNormals();
                    madeMeshes.Add(part);

                    // The cabin itself stays hidden until the end: each piece stands in a holder at its place.
                    var go = new GameObject("Cabin piece");
                    go.AddComponent<MeshFilter>().sharedMesh = part;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = material;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    var world = filter.transform.TransformPoint(bounds.center);
                    var holder = new GameObject("Cabin piece (place)").transform;
                    holder.SetPositionAndRotation(world, filter.transform.rotation);
                    holder.localScale = filter.transform.lossyScale;
                    go.transform.SetParent(holder, false);
                    var outward = Vector3.ProjectOnPlane(world - target.transform.position, Vector3.up);
                    var away = Vector3.up * dropHeight + Vector3.ClampMagnitude(outward, 1.4f) * .7f;
                    pieces.Add(new Piece
                    {
                        t = go.transform, holder = holder, material = material.name, source = filter.name, size = Vector3.Scale(bounds.size, filter.transform.lossyScale),
                        home = Vector3.zero, from = holder.InverseTransformVector(away),
                        turn = Quaternion.Euler(Random.Range(-50f, 50f), Random.Range(-70f, 70f), Random.Range(-50f, 50f)),
                    });
                    bottoms.Add(world.y - bounds.extents.y * .5f);
                    go.SetActive(false);
                }
                }
            }
            // Bottom first.
            var order = new List<int>(); for (int i = 0; i < pieces.Count; i++) order.Add(i);
            order.Sort((a, b) => bottoms[a].CompareTo(bottoms[b]));
            for (int i = 0; i < order.Count; i++)
                pieces[order[i]].start = order.Count > 1 ? constructionSeconds * i / (order.Count - 1f) : 0;
            return pieces;
        }

        // ---------------- bubbles and sound

        void MakeSounds()
        {
            knock = ReefPhotoSounds.BuildKnock(); rumble = ReefPhotoSounds.BuildRumble(4f);
            fanfare = ReefPhotoSounds.BuildDone(); call = ReefPhotoSounds.BuildCall();
            clank = ReefPhotoSounds.BuildClank(); tick = ReefPhotoSounds.BuildTick(); ping = ReefPhotoSounds.SonarPing(); horn = ReefPhotoSounds.SubHorn();
            sound = Source("Cabin building knocks", out soundFilter);
            bed = Source("Cabin building water", out bedFilter);
            bed.clip = rumble; bed.loop = true; bed.volume = 0;
        }

        /// <summary>Fully directional, and still clear from the far side of the reef.</summary>
        AudioSource Source(string name, out AudioLowPassFilter filter)
        {
            var go = new GameObject(name);
            go.transform.position = (site ? site : cabin).transform.position + Vector3.up;
            var a = go.AddComponent<AudioSource>();
            a.playOnAwake = false; a.spatialBlend = 1; a.spread = 0; a.dopplerLevel = 0; a.priority = 24;
            a.rolloffMode = AudioRolloffMode.Linear; a.minDistance = 10; a.maxDistance = hearingRange;
            filter = go.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 22000;
            return a;
        }

        /// <summary>
        /// Stereo panning alone can't tell ahead from behind: the sound is duller while the player faces away from it,
        /// and opens up as they turn towards it.
        /// </summary>
        void AimSound(AudioSource source, AudioLowPassFilter filter)
        {
            var view = Camera.main;
            if (!view || !source) return;
            float ahead = Vector3.Dot(view.transform.forward, (source.transform.position - view.transform.position).normalized);
            float cutoff = Mathf.Lerp(behindCutoff, 20000, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-.4f, .6f, ahead)));
            filter.cutoffFrequency = Mathf.Lerp(filter.cutoffFrequency, cutoff, 1 - Mathf.Exp(-Time.deltaTime * 8));
        }

        void Update()
        {
            if (!Building) return;
            AimSound(sound, soundFilter);
            AimSound(bed, bedFilter);
        }

        void MakeEffects()
        {
            var opening = FindFirstObjectByType<OpeningDiveSequence>(FindObjectsInactive.Include);
            var material = opening ? opening.bubbleTemplate : null;
            if (!material || bubbles) return;
            var go = new GameObject("Cabin building bubbles");
            go.transform.position = site.transform.position;
            bubbles = go.AddComponent<ParticleSystem>();
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = bubbles.main;
            main.loop = false; main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.9f, 2f);
            main.startSpeed = 0; main.startSize = new ParticleSystem.MinMaxCurve(.03f, .085f);
            main.startColor = new Color(.78f, .95f, .97f, .75f);
            main.maxParticles = 220; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = bubbles.emission; emission.enabled = false;
            var shape = bubbles.shape; shape.enabled = false;
            var velocity = bubbles.velocityOverLifetime; velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World; velocity.y = .8f;
            var size = bubbles.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .4f), new Keyframe(.4f, 1), new Keyframe(1, 0)));
            bubbleMesh = Bubble();
            var r = bubbles.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = bubbleMesh;
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off;
            bubbles.Play();
        }

        /// <summary>A small round bubble: an octahedron divided twice (128 triangles).</summary>
        static Mesh Bubble()
        {
            var v = new List<Vector3> { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            var t = new List<int> { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            for (int step = 0; step < 2; step++)
            {
                var middle = new Dictionary<(int, int), int>(); var next = new List<int>();
                int Mid(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (!middle.TryGetValue(key, out int m)) { middle[key] = m = v.Count; v.Add(((v[a] + v[b]) * .5f).normalized); }
                    return m;
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    next.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                t = next;
            }
            var mesh = new Mesh { name = "Round bubble" };
            mesh.SetVertices(v); mesh.SetNormals(v); mesh.SetTriangles(t, 0);
            return mesh;
        }

        void Puff(Vector3 at, int count, float spread)
        {
            if (!bubbles) return;
            for (int i = 0; i < count; i++) bubbles.Emit(new ParticleSystem.EmitParams { position = at + Random.insideUnitSphere * spread }, 1);
        }

        void OnDestroy()
        {
            tag?.Destroy();
            if (sound) Destroy(sound.gameObject);
            if (bed) Destroy(bed.gameObject);
            foreach (var m in madeMeshes) if (m) Destroy(m);
            if (bubbleMesh) Destroy(bubbleMesh);
            foreach (var c in new[] { knock, rumble, fanfare, call, clank, tick, ping, horn }) if (c) Destroy(c);
        }
    }
}
