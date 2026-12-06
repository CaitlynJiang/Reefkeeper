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
            public bool testKitUsed;
        }

        public State Data { get; private set; }
        public string Prompt { get; private set; } = "";
        public string Notice { get; private set; } = "";
        public int Revision { get; private set; }
        public int UnlockedCount => Data.unlocked.Count(x => x);
        public readonly string[] VisitorNames = { "Reef shoal", "Striped reef fish" };
        public readonly string[] Recipes = { "2 Branch Coral + 1 Mushroom Coral", "2 Lemon Tube Sponge + 1 Mushroom Coral" };
        public event Action SaveReloading;
        readonly Dictionary<DeckPlant, HabitatSpot> displays = new Dictionary<DeckPlant, HabitatSpot>();
        readonly List<GameObject> visitorGroups = new List<GameObject>();
        readonly RaycastHit[] hits = new RaycastHit[80];
        ReefWorkshop workshop;
        ReefCoralPickup pickup;
        float noticeUntil;

        public int Count(int i) => Data?.inventory != null && i >= 0 && i < Data.inventory.Length ? Data.inventory[i] : 0;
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
            for (int i = 0; i < Data.inventory.Length; i++) Data.inventory[i] = Mathf.Max(0, Data.inventory[i]);
            Data.plants ??= new List<DeckPlant>();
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
        }

        public void ResetPrototype()
        {
            SaveReloading?.Invoke();
            Data = new State { inventory = new int[species.Length], unlocked = new bool[VisitorNames.Length], plants = new List<DeckPlant>() };
            Changed();
            Rebuild();
        }

        public void Say(string text)
        {
            Notice = text;
            noticeUntil = Time.unscaledTime + 5;
        }

        public bool Harvest(CoralNurture nurture)
        {
            if (!nurture || !nurture.FullyGrown || nurture.Paused) return false;
            int id = Id(nurture.species);
            if (id < 0) return false;
            if (nurture.GetComponentsInChildren<RackSocket>().Any(s => s.occupant))
            {
                Say("Move dependent corals first");
                return false;
            }
            var nursery = FindFirstObjectByType<CoralPlanting>();
            if (!nursery || !nursery.Harvest(nurture)) return false;
            Data.inventory[id]++;
            Changed();
            Say(Name(id) + " collected!");
            return true;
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
            if (Data.testKitUsed) return false;
            int branch = Id("BranchCoral"), lemon = Id("TubeSponge_Lemon"), disc = Id("DiscCoral");
            if (branch < 0 || lemon < 0 || disc < 0) return false;
            Data.inventory[branch] += 2;
            Data.inventory[lemon] += 2;
            Data.inventory[disc]++;
            Data.testKitUsed = true;
            Changed();
            return true;
        }

        void Update()
        {
            if (Time.unscaledTime > noticeUntil) Notice = "";
            Prompt = "";
            if (Data == null || !pickup || ReefToolMenu.BlocksWorldInput || ReefFeedDispenser.AnyHeld) return;
            if (pickup.CenterAimMode && Camera.main)
            {
                if (ReefCoralCapsule.OwnsDesktopAim(Camera.main)) return;
                var view = Camera.main.transform;
                Aim(new Ray(view.position, view.forward), Keyboard.current?.gKey.wasPressedThisFrame == true,
                    Mouse.current?.leftButton.wasPressedThisFrame == true);
            }
            else for (int hand = 0; hand < 2; hand++)
            {
                var origin = ReefInput.RayOrigin(hand);
                if (!origin || Mucus.MucusBall.OwnsHand(hand)) continue;   // that press is for the mucus ball
                bool use = ReefInput.UseDown(hand);
                if (Aim(new Ray(origin.position, origin.forward), use, use)) break;
            }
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
                if (c.isTrigger && !c.GetComponentInParent<HabitatSpot>() && !c.GetComponentInParent<CoralNurture>()) continue;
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
            Prompt = "harvest " + nurture.DisplayName;
            if (harvest) Harvest(nurture);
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
            var bounds = LocalBounds(root, coral.Current);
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

        static Bounds LocalBounds(Transform parent, Transform stage)
        {
            var bounds = new Bounds();
            bool hasCorner = false;
            if (!stage) return bounds;
            foreach (var r in stage.GetComponentsInChildren<Renderer>())
            {
                var toParent = parent.worldToLocalMatrix * r.localToWorldMatrix;
                var b = r.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var p = toParent.MultiplyPoint3x4(new Vector3((corner & 1) == 0 ? b.min.x : b.max.x,
                        (corner & 2) == 0 ? b.min.y : b.max.y, (corner & 4) == 0 ? b.min.z : b.max.z));
                    if (hasCorner) bounds.Encapsulate(p);
                    else { bounds = new Bounds(p, Vector3.zero); hasCorner = true; }
                }
            }
            return bounds;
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
