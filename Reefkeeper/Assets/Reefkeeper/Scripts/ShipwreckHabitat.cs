using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Reefkeeper
{
    [DefaultExecutionOrder(130)]
    public sealed class ShipwreckHabitat : MonoBehaviour
    {
        public static ShipwreckHabitat Instance { get; private set; }
        public CoralGrowth[] species;
        public MeshCollider deck;
        [HideInInspector] public Transform[] slots; // Source transforms for pre-free-placement saves.
        public GameObject[] visitors;
        public Transform visitorCenter;
        public bool persist = true;
        public string saveKey = "Reefkeeper.V4.Habitat.1";
        [Min(.02f)] public float harvestGrabReach = .10f;
        [Min(0)] public float harvestTransformDelay = 1f;

        [Serializable]
        public sealed class DeckPlant
        {
            public int species;
            public Vector3 localPosition;
            public Vector3 localNormal;
        }

        [Serializable]
        public sealed class State
        {
            public int[] inventory;
            public List<DeckPlant> plants;
            public int[] placed; // Legacy five-slot saves only.
            public bool[] unlocked;
            public bool testKitUsed; // Preserve the old one-time V4 grant flag in existing saves.
            // Mature coral clipped to the scooter (-1 = none). Inventory is only spent when the
            // capsule plants, so this is a loadout, not a reservation: it can't lose or dupe coral.
            public int scooterCapsule = -1;
            // Seedlings stored in the scooter basket, per species. Old saves load with zeros.
            public int[] seedlings;
        }

        public State Data { get; private set; }
        public string Prompt { get; private set; } = "";
        public string Notice { get; private set; } = "";
        public int Revision { get; private set; }
        public int UnlockedCount => Data.unlocked.Count(x => x);
        public readonly string[] VisitorNames = { "Reef shoal", "Striped reef fish" };
        public readonly string[] Recipes = { "2 Branch Coral + 1 Mushroom Coral", "2 Lemon Tube Sponge + 1 Mushroom Coral" };
        public event Action SaveReloading;
        /// <summary>Raised after this save slot's data is (re)loaded, so scene objects can restore from it.</summary>
        public event Action SaveLoaded;
        public int ScooterCapsule => Data != null && Data.scooterCapsule >= 0 && Count(Data.scooterCapsule) > 0 ? Data.scooterCapsule : -1;
        public void SetScooterCapsule(int id)
        {
            if (Data == null) return;
            if (id < 0 || id >= species.Length) id = -1;
            if (Data.scooterCapsule == id) return;
            Data.scooterCapsule = id;
            Changed();
        }
        readonly Dictionary<DeckPlant, HabitatSpot> displays = new Dictionary<DeckPlant, HabitatSpot>();
        readonly List<GameObject> visitorGroups = new List<GameObject>();
        readonly RaycastHit[] hits = new RaycastHit[80];
        ReefWorkshop workshop;
        ReefCoralPickup pickup;
        CoralPlanting nursery;
        float noticeUntil;

        public int Count(int i) => Data?.inventory != null && i >= 0 && i < Data.inventory.Length ? Data.inventory[i] : 0;
        public int Seedlings(int i) => Data?.seedlings != null && i >= 0 && i < Data.seedlings.Length ? Data.seedlings[i] : 0;
        public int SpeciesOf(GameObject coral) => coral ? Id(CoralRules.Species(coral)) : -1;
        public bool StoreSeedling(int id)
        {
            if (Data?.seedlings == null || id < 0 || id >= Data.seedlings.Length || !species[id]) return false;
            Data.seedlings[id]++;
            Changed();
            return true;
        }
        public bool TakeSeedling(int id)
        {
            if (Seedlings(id) < 1) return false;
            Data.seedlings[id]--;
            Changed();
            return true;
        }
        public int Id(string name) => Array.FindIndex(species, p => p && p.name == name);
        public string Name(int i) => CoralRules.DisplayName(species[i].name);
        public Texture2D Icon(int i)
        {
            string path = "DiveCards/CoralStickers/" + species[i].name + "_S";
            var mature = Resources.Load<Texture2D>(path + species[i].StageCount);
            return mature ? mature : Resources.Load<Texture2D>(path + "3");
        }
        public Texture2D VisitorIcon(int i) => Resources.Load<Texture2D>("DiveCards/Marine/Visitor" + i);

        void Awake()
        {
            Instance = this;
            workshop = FindFirstObjectByType<ReefWorkshop>();
            pickup = workshop ? workshop.GetComponent<ReefCoralPickup>() : null;
            nursery = FindFirstObjectByType<CoralPlanting>();
#if UNITY_EDITOR
            if (workshop && !UnityEngine.XR.XRSettings.isDeviceActive)
            {
                workshop.xrGroup.SetActive(false);
                workshop.desktopPlayer.SetActive(true);
            }
#endif
        }

        IEnumerator Start()
        {
            Load();
            Rebuild();
            SaveLoaded?.Invoke();
            yield return null;
            if (DiveCardMock.Instance) DiveCardMock.Instance.Available = true;
        }

        void Load()
        {
            var json = persist ? PlayerPrefs.GetString(ReefSaveSlots.Key(saveKey), "") : "";
            Data = null;
            if (json.Length != 0)
            {
                try { Data = JsonUtility.FromJson<State>(json); }
                catch (ArgumentException) { }
            }
            Data ??= new State();
            Array.Resize(ref Data.inventory, species.Length);
            Array.Resize(ref Data.unlocked, VisitorNames.Length);
            Array.Resize(ref Data.seedlings, species.Length);
            for (int i = 0; i < Data.inventory.Length; i++) Data.inventory[i] = Mathf.Max(0, Data.inventory[i]);
            for (int i = 0; i < Data.seedlings.Length; i++) Data.seedlings[i] = Mathf.Max(0, Data.seedlings[i]);
            Data.plants ??= new List<DeckPlant>();
            if (Data.scooterCapsule < -1 || Data.scooterCapsule >= species.Length) Data.scooterCapsule = -1;
            Data.plants.RemoveAll(p => p == null || p.species < 0 || p.species >= species.Length);
            if (Data.placed == null || Data.placed.Length == 0) return;

            for (int i = 0; i < Data.placed.Length; i++)
            {
                int id = Data.placed[i];
                if (id < 0 || id >= species.Length) continue;
                if (!deck || slots == null || i >= slots.Length || !slots[i])
                {
                    Data.inventory[id]++;
                    continue;
                }
                var old = slots[i];
                Vector3 point = old.position, normal = old.up;
                var probe = new Ray(point + Vector3.up * .24f, Vector3.down);
                if (deck.Raycast(probe, out var hit, .48f))
                {
                    point = hit.point;
                    normal = hit.normal;
                }
                Data.plants.Add(PlantAt(id, point, normal));
            }
            Data.placed = null;
            Changed();
        }

        DeckPlant PlantAt(int id, Vector3 point, Vector3 normal) => new DeckPlant
        {
            species = id,
            localPosition = deck.transform.InverseTransformPoint(point),
            localNormal = deck.transform.localToWorldMatrix.transpose.MultiplyVector(normal).normalized
        };

        void Changed()
        {
            Revision++;
            if (!persist) return;
            PlayerPrefs.SetString(ReefSaveSlots.Key(saveKey), JsonUtility.ToJson(Data));
            PlayerPrefs.Save();
        }

        public void ReloadSave()
        {
            SaveReloading?.Invoke();
            Load();
            Revision++;
            Rebuild();
            SaveLoaded?.Invoke();
        }

        public void ResetPrototype()
        {
            SaveReloading?.Invoke();
            Data = new State { inventory = new int[species.Length], unlocked = new bool[VisitorNames.Length], plants = new List<DeckPlant>(),
                seedlings = new int[species.Length] };
            Changed();
            Rebuild();
            SaveLoaded?.Invoke();
        }

        public void Say(string text)
        {
            Notice = text;
            noticeUntil = Time.unscaledTime + ReefUITiming.Get.Hold(5, text);
        }

        public bool Harvest(CoralNurture nurture)
        {
            if (!nurture || !nurture.FullyGrown || nurture.Paused) return false;
            if (Mucus.MucusProducer.BlocksHarvest(nurture)) return false;
            if (!Photos.ReefPhotoAlbum.WasPhotographed(nurture.species)) return false;
            int id = Id(nurture.species);
            if (id < 0) return false;
            if (nurture.GetComponentsInChildren<RackSocket>().Any(s => s.occupant))
            {
                Say("Move dependent corals first");
                return false;
            }
            if (!nursery || !nursery.Harvest(nurture)) return false;
            Data.inventory[id]++;
            Changed();
            Say(Name(id) + " collected!");
            return true;
        }

        // The capsule is the carried representation of an inventory item, not a second item.
        // Save on pickup so quitting during the transformation cannot lose the harvested coral.
        public bool GrabMatureCoral(CoralNurture nurture,
            UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor hand = null)
        {
            if (!nurture || !nurture.FullyGrown || nurture.Paused || !nursery ||
                !nursery.Planted.Contains(nurture) || ReefToolMenu.BlocksWorldInput ||
                !Photos.ReefPhotoAlbum.WasPhotographed(nurture.species) ||
                Mucus.MucusProducer.BlocksHarvest(nurture) ||
                nurture.GetComponentsInChildren<RackSocket>().Any(s => s.occupant) ||
                !ReefCoralCapsule.CanIssue(this) || Id(nurture.species) < 0) return false;
            if (hand != null && hand.hasSelection) return false;
            var item = ReefCoralCapsule.CreateHarvest(this, Id(nurture.species), nurture.coral.Current,
                hand, harvestTransformDelay);
            if (!item) return false;
            if (Harvest(nurture)) return true;
            item.CancelHarvest();
            return false;
        }

        public bool Select(int id) => Count(id) > 0 && ReefCoralCapsule.Create(this, id, null);

        public bool IsDeckSurface(Collider surface, Vector3 worldPoint, Vector3 worldNormal)
        {
            if (!deck || surface != deck || worldNormal.sqrMagnitude < .01f) return false;
            var normal = worldNormal.normalized;
            // Reconfirm the physical top face, including holes between broken planks.
            if (!deck.Raycast(new Ray(worldPoint + normal * .04f, -normal), out var hit, .08f) ||
                (hit.point - worldPoint).sqrMagnitude > .025f * .025f || Vector3.Dot(hit.normal, normal) < .85f)
                return false;
            var localPoint = deck.transform.InverseTransformPoint(hit.point);
            var localNormal = deck.transform.localToWorldMatrix.transpose.MultiplyVector(hit.normal).normalized;
            return ShipwreckDeckPlanks.Contains(localPoint, localNormal);
        }

        public bool TryPlantCapsule(int id, Collider surface, Vector3 worldPoint, Vector3 worldNormal)
        {
            if (Count(id) <= 0 || !species[id] || !IsDeckSurface(surface, worldPoint, worldNormal)) return false;
            foreach (var existing in Data.plants)
                if ((deck.transform.TransformPoint(existing.localPosition) - worldPoint).sqrMagnitude < .45f * .45f)
                    return false;
            var plant = PlantAt(id, worldPoint, worldNormal);
            Data.inventory[id]--;
            Data.scooterCapsule = -1;
            Data.plants.Add(plant);
            AddDisplay(plant, true);
            for (int i = 0; i < VisitorNames.Length; i++)
            {
                if (Data.unlocked[i] || !Matches(i)) continue;
                Data.unlocked[i] = true;
                SpawnVisitor(i);
                Say("Discovered: " + VisitorNames[i] + "!");
            }
            Changed();
            return true;
        }

        public bool Retrieve(int index)
        {
            if (index < 0 || index >= Data.plants.Count) return false;
            var plant = Data.plants[index];
            Data.inventory[plant.species]++;
            Data.plants.RemoveAt(index);
            if (displays.TryGetValue(plant, out var marker))
            {
                displays.Remove(plant);
                RemoveObject(marker.gameObject);
            }
            Changed();
            Say(Name(plant.species) + " returned to collection");
            return true;
        }

        public bool Matches(int visitor)
        {
            int a = Id(visitor == 0 ? "BranchCoral" : "TubeSponge_Lemon");
            int b = Id("DiscCoral");
            return a >= 0 && b >= 0 && Data.plants.Count(p => p.species == a) >= 2 && Data.plants.Any(p => p.species == b);
        }

        public bool GiveTestKit()
        {
            if (Data == null) return false;
            int[] specimens = { Id("BranchCoral"), Id("DiscCoral"), Id("TubeSponge_Lemon") };
            if (Array.Exists(specimens, id => id < 0)) return false;
            bool added = false;
            foreach (int id in specimens)
            {
                if (Count(id) > 0) continue;
                Data.inventory[id] = 1;
                added = true;
            }
            if (added) Changed();
            return added;
        }

        void Update()
        {
            if (Time.unscaledTime > noticeUntil) Notice = "";
            Prompt = "";
            if (Data == null || !pickup || ReefToolMenu.BlocksWorldInput) return;
            if (pickup.CenterAimMode && Camera.main)
            {
                if (ReefFeedDispenser.AnyHeld || ReefCoralCapsule.OwnsDesktopAim(Camera.main)) return;
                var view = Camera.main.transform;
                Aim(new Ray(view.position, view.forward), Keyboard.current?.gKey.wasPressedThisFrame == true,
                    Keyboard.current?.gKey.wasPressedThisFrame == true);
            }
            else
            {
                bool bareHands = ReefInput.HandsMode;
                if (!bareHands && ReefFeedDispenser.AnyHeld) return;
                bool rightFirst = ReefInput.UseDown(1) && !ReefInput.UseDown(0);
                for (int n = 0; n < 2; n++)
                {
                    int hand = rightFirst ? 1 - n : n;
                    if (bareHands && ReefInput.HandBusy(hand)) continue;
                    if (Mucus.MucusBall.OwnsHand(hand)) continue;   // that press is for the mucus ball
                    bool use = ReefInput.UseDown(hand);
                    // Bare hands harvest a grown coral with a pinch at the coral, like every other pickup.
                    bool grip = bareHands ? ReefHands.Get(hand).PinchDown : ReefInput.TalkDown(hand);
                    if (grip && TryGetHarvestPoint(hand, bareHands, out var palm) &&
                        !Photos.ReefPhotoMode.OwnsHands &&
                        !(ReefScooterPrototype.Active && ReefScooterPrototype.Active.OwnsHand(hand)))
                    {
                        var near = NearbyMatureCoral(palm);
                        var root = ReefInput.DeviceRoot(hand);
                        var interactor = root ? root.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>() : null;
                        if (near && interactor && GrabMatureCoral(near, interactor)) return;
                    }
                    var origin = ReefInput.RayOrigin(hand);
                    if (origin && Aim(new Ray(origin.position, origin.forward), use, false)) return;
                }
            }
        }

        static bool TryGetHarvestPoint(int hand, bool bareHands, out Vector3 point)
        {
            if (bareHands && ReefHands.Get(hand).Tracked && ReefInput.HandTrackingSpace is { } space)
            {
                point = space.TransformPoint(ReefHands.Get(hand).PinchPoint);
                return true;
            }
            return ReefInput.TryGetPosition(hand, out point);
        }

        internal CoralNurture NearbyMatureCoral(Vector3 pinchPoint)
        {
            if (!nursery || Data == null) return null;
            CoralNurture nearest = null;
            float distance = harvestGrabReach;
            foreach (var plant in nursery.Planted)
            {
                if (!plant || !plant.FullyGrown || plant.Paused ||
                    !plant.TryGetComponent<CoralTouchReaction>(out var touch)) continue;
                float d = touch.DistanceToCoral(pinchPoint);
                if (d > distance || (d == distance && nearest && !plant.transform.IsChildOf(nearest.transform))) continue;
                distance = d;
                nearest = plant;
            }
            return nearest;
        }

        bool Aim(Ray ray, bool retrieve, bool harvest)
        {
            int count = Physics.RaycastNonAlloc(ray, hits, 5, ~0, QueryTriggerInteraction.Collide);
            RaycastHit best = default;
            float distance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var c = hits[i].collider;
                if (hits[i].distance >= distance ||
                    c.transform.IsChildOf(workshop.desktopPlayer.transform) || c.transform.IsChildOf(workshop.xrGroup.transform) ||
                    c.GetComponentInParent<ReefBrush>() || c.GetComponentInParent<ReefCoralFragment>()) continue;
                if (c.isTrigger && !c.GetComponentInParent<HabitatSpot>() && !c.GetComponentInParent<CoralNurture>())
                {
                    var rack = c.GetComponentInParent<RackSocket>();
                    if (!rack || !rack.occupant) continue;
                }
                best = hits[i];
                distance = best.distance;
            }
            if (!best.collider) return false;
            var spot = best.collider.GetComponentInParent<HabitatSpot>();
            if (spot && spot.plant != null)
            {
                Prompt = "return coral";
                if (retrieve) Retrieve(Data.plants.IndexOf(spot.plant));
                return true;
            }
            var nurture = best.collider.GetComponentInParent<CoralNurture>();
            if (!nurture)
            {
                var socket = best.collider.GetComponentInParent<RackSocket>();
                if (socket && socket.occupant) nurture = socket.occupant.GetComponent<CoralNurture>();
            }
            // A grown coral bearing mucus balls is not harvested by aiming at it.
            if (nurture && Mucus.MucusProducer.BlocksHarvest(nurture)) return true;
            if (!nurture || !nurture.FullyGrown) return false;
            // The existing nearby-species photo hint guides the first discovery.
            if (!Photos.ReefPhotoAlbum.WasPhotographed(nurture.species)) return true;
            Prompt = "harvest " + nurture.DisplayName;
            if (harvest) GrabMatureCoral(nurture);
            return true;
        }

        void AddDisplay(DeckPlant plant, bool bloom = false)
        {
            if (!deck || !species[plant.species]) return;
            var holder = new GameObject(Name(plant.species)).AddComponent<HabitatSpot>();
            holder.plant = plant;
            var root = holder.transform;
            root.SetParent(deck.transform, false);
            root.localPosition = plant.localPosition;
            root.localRotation = Quaternion.FromToRotation(Vector3.up, plant.localNormal);
            var s = root.lossyScale;
            root.localScale = new Vector3(1 / s.x, 1 / s.y, 1 / s.z);
            var coral = Instantiate(species[plant.species], root);
            coral.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            coral.transform.localScale = Vector3.one;
            coral.SetStage(coral.StageCount - 1, false);
            coral.enabled = false;
            foreach (var c in coral.GetComponentsInChildren<Collider>(true)) { c.enabled = false; Destroy(c); }
            foreach (var socket in coral.GetComponentsInChildren<RackSocket>(true)) { socket.enabled = false; Destroy(socket); }
            var bounds = CoralSeating.LocalBounds(root, coral.Current);
            float scale = .65f / Mathf.Max(.001f, bounds.size.x, bounds.size.y, bounds.size.z);
            coral.transform.localScale = Vector3.one * scale;
            coral.transform.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * scale;
            var box = holder.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = bounds.size * scale;
            box.center = Vector3.up * (box.size.y * .5f);
            displays.Add(plant, holder);
            if (bloom) holder.StartCoroutine(holder.Bloom());
        }

        void SpawnVisitor(int i)
        {
            if (visitors == null || i >= visitors.Length || !visitors[i] || !visitorCenter) return;
            var group = new GameObject(VisitorNames[i] + " habitat visitors");
            group.transform.SetParent(transform);
            group.transform.position = visitorCenter.position + Vector3.up * (.7f + i * .8f);
            var school = group.AddComponent<ReefFishSchool>();
            school.orbit = new Vector2(2.6f + i, 1.7f + i * .3f);
            school.fish = new Transform[3];
            for (int j = 0; j < school.fish.Length; j++)
            {
                var fish = Instantiate(visitors[i], group.transform);
                fish.transform.localScale = Vector3.one * .38f;
                school.fish[j] = fish.transform;
            }
            visitorGroups.Add(group);
        }

        static void RemoveObject(GameObject target)
        {
            target.SetActive(false);
            Destroy(target);
        }

        void Rebuild()
        {
            foreach (var display in displays.Values) if (display) RemoveObject(display.gameObject);
            displays.Clear();
            foreach (var plant in Data.plants) AddDisplay(plant);
            foreach (var group in visitorGroups) if (group) RemoveObject(group);
            visitorGroups.Clear();
            for (int i = 0; i < Data.unlocked.Length; i++) if (Data.unlocked[i]) SpawnVisitor(i);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            foreach (var display in displays.Values) if (display) RemoveObject(display.gameObject);
        }
    }
}
