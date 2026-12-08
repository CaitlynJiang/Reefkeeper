using System.Collections.Generic;
using Reefkeeper.Corals;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Reefkeeper
{
    // The scooter basket stores corals in the save slot. Seedlings and mature corals let go over
    // its mouth go into storage; taken out from the basket menu, they appear beside the basket.
    // The side hooks are only for shop items and fertilizer.
    public sealed class ReefScooterCargo : MonoBehaviour
    {
        public ReefCargoDock coralDock, fertilizerDock;
        [Tooltip("The basket opening. Falls back to a child named \"Coral return area\".")]
        public Transform basketMouth;
        [Tooltip("Optional: where taken corals appear. Defaults to above the basket, toward the player.")]
        public Transform spawnPoint;
        [Tooltip("Played where a coral is stored or taken. Falls back to the particles under the basket mouth.")]
        public ParticleSystem depositSparkle;
        public float depositRadius = .20f;

        const string MouthName = "Coral return area";
        static readonly List<ReefScooterCargo> active = new List<ReefScooterCargo>();
        ReefCoralCapsule lastCapsule;
        ShipwreckHabitat watched;

        /// <summary>The most recently spawned mature capsule, while it still exists and is unplanted.</summary>
        public ReefCoralCapsule Capsule => lastCapsule && lastCapsule.isActiveAndEnabled && !lastCapsule.IsSpent ? lastCapsule : null;
        public bool CanSpawn => isActiveAndEnabled && Mouth;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRegistry() => active.Clear();

        public Transform Mouth
        {
            get
            {
                if (basketMouth) return basketMouth;
                foreach (var t in GetComponentsInChildren<Transform>(true))
                    if (t.name == MouthName) return basketMouth = t;
                // Older scenes keep the mouth beside the cargo object, inside the same scooter.
                var scooter = GetComponentInParent<ReefScooterPrototype>(true);
                var root = scooter ? scooter.transform : transform.root;
                Transform best = null;
                float distance = float.PositiveInfinity;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name != MouthName) continue;
                    float d = (t.position - transform.position).sqrMagnitude;
                    if (d < distance) { best = t; distance = d; }
                }
                return basketMouth = best;
            }
        }

        ParticleSystem Sparkle
        {
            get
            {
                if (depositSparkle) return depositSparkle;
                var mouth = Mouth;
                var found = mouth ? mouth.GetComponentInChildren<ParticleSystem>(true) : null;
                if (!found && coralDock) found = coralDock.sparkle;
                return depositSparkle = found;
            }
        }

        void OnEnable()
        {
            if (!active.Contains(this)) active.Add(this);
            watched = ShipwreckHabitat.Instance ? ShipwreckHabitat.Instance : FindFirstObjectByType<ShipwreckHabitat>();
            if (!watched) return;
            watched.SaveLoaded += ForgetHookedCapsule;
            ForgetHookedCapsule();
        }

        void OnDisable()
        {
            active.Remove(this);
            if (watched) watched.SaveLoaded -= ForgetHookedCapsule;
            watched = null;
        }

        // Saves from before the basket stored corals may name a capsule clipped to the side hook.
        // That coral is still counted in inventory, so it simply stays in the basket now.
        void ForgetHookedCapsule()
        {
            if (watched && watched.Data != null && watched.Data.scooterCapsule >= 0) watched.SetScooterCapsule(-1);
        }

        bool OverMouth(Vector3 point)
        {
            var mouth = Mouth;
            return isActiveAndEnabled && mouth && (point - mouth.position).sqrMagnitude <= depositRadius * depositRadius;
        }

        /// <summary>Stores a coral let go over an active scooter basket. Returns true if it was taken in.</summary>
        public static bool TryDeposit(XRGrabInteractable item)
        {
            if (!item || item.isSelected || !item.isActiveAndEnabled || ReefToolMenu.BlocksWorldInput) return false;
            var point = item.attachTransform ? item.attachTransform.position : item.transform.position;
            ReefScooterCargo nearest = null;
            float best = float.PositiveInfinity;
            foreach (var cargo in active)
            {
                if (!cargo || !cargo.OverMouth(point)) continue;
                float d = (point - cargo.Mouth.position).sqrMagnitude;
                if (d < best) { nearest = cargo; best = d; }
            }
            if (!nearest) return false;
            // Where the basket and a side hook both reach, the closer one takes it.
            var hook = ReefCargoDock.NearestFree(item);
            if (hook && (point - hook.Hook.position).sqrMagnitude < best) return false;
            return nearest.Deposit(item);
        }

        bool Deposit(XRGrabInteractable item)
        {
            var habitat = ShipwreckHabitat.Instance;
            if (!habitat || habitat.Data == null) return false;
            if (item is ReefCoralCapsule capsule)
            {
                // Its coral is still in inventory: a capsule only spends it when it plants.
                if (capsule.IsSpent || capsule.Owner != habitat) return false;
                var scooter = GetComponentInParent<ReefScooterPrototype>(true);
                var lid = (scooter ? scooter.transform : transform.root).GetComponentInChildren<ReefScooterBasketLid>();
                if (!capsule.BeginReturnToBasket(lid)) return false;
                var at = capsule.transform.position;
                habitat.SetScooterCapsule(-1);
                PlaySparkle(at);
                return true;
            }
            if (item is ReefCoralFragment fragment)
            {
                // Still on the cart and not paid for.
                if (fragment.purchaseAllowed != null) return false;
                int species = habitat.SpeciesOf(fragment.gameObject);
                if (species < 0 || !habitat.StoreSeedling(species)) return false;
                var at = fragment.transform.position;
                if (fragment.CargoDock) fragment.CargoDock.Release();
                if (fragment.owner) fragment.owner.ForgetStored(fragment);
                fragment.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
                fragment.gameObject.SetActive(false);
                Destroy(fragment.gameObject);
                PlaySparkle(at);
                return true;
            }
            return false;
        }

        /// <summary>Above the basket mouth, a little toward the player, facing them.</summary>
        public Pose SpawnPose()
        {
            if (spawnPoint) return new Pose(spawnPoint.position, spawnPoint.rotation);
            var mouth = Mouth ? Mouth : transform;
            var toward = TowardPlayer();
            var position = mouth.position + Vector3.up * .18f + toward * .22f;
            return new Pose(position, Quaternion.LookRotation(-toward, Vector3.up));
        }

        Vector3 TowardPlayer()
        {
            var mouth = Mouth ? Mouth : transform;
            var view = Camera.main ? Camera.main.transform : null;
            var toward = view ? Vector3.ProjectOnPlane(view.position - mouth.position, Vector3.up) : Vector3.zero;
            if (toward.sqrMagnitude < .0001f) toward = Vector3.ProjectOnPlane(-mouth.forward, Vector3.up);
            return toward.sqrMagnitude < .0001f ? Vector3.forward : toward.normalized;
        }

        readonly Collider[] overlaps = new Collider[16];

        /// <summary>
        /// Moves a coral just taken out of the basket clear of it: out past the basket's edge on the player's
        /// side and a little above its rim, by the coral's own size, then up in small steps while it still
        /// overlaps the scooter's colliders. An authored <see cref="spawnPoint"/> is left as it is.
        /// </summary>
        void PlaceClear(Transform item)
        {
            if (spawnPoint || !item || !ItemBounds(item, out var b)) return;
            var scooter = GetComponentInParent<ReefScooterPrototype>(true);
            var root = scooter ? scooter.transform : transform.root;
            var mouth = Mouth ? Mouth.position : transform.position;
            // The basket: the scooter's meshes within 25 cm of the mouth (walls and rim). The lid is left out,
            // so the spot does not move with how far it is open; the overlap check below steps clear of it.
            var basket = new Bounds(mouth, Vector3.zero);
            var lid = root.GetComponentInChildren<ReefScooterBasketLid>(true);
            var hinge = lid ? lid.hinge : null;   // the part that swings open; the lid component sits on the whole basket
            foreach (var r in root.GetComponentsInChildren<Renderer>())
                if (r.enabled && !(r is ParticleSystemRenderer) && !r.transform.IsChildOf(item) && !(hinge && r.transform.IsChildOf(hinge))
                    && r.bounds.SqrDistance(mouth) < .0625f)
                    basket.Encapsulate(r.bounds);
            var toward = TowardPlayer();
            float Support(Bounds box, Vector3 d) => Mathf.Abs(d.x) * box.extents.x + Mathf.Abs(d.z) * box.extents.z;
            float edge = Vector3.Dot(basket.center - mouth, toward) + Support(basket, toward);
            var centre = mouth + toward * (edge + Support(b, toward) + .04f);
            centre.y = basket.max.y + b.extents.y + .02f;
            Move(item, centre - b.center);
            // Safety net for odd shapes: step up while the scooter still touches it.
            for (int i = 0; i < 15 && ItemBounds(item, out b); i++)
            {
                bool touching = false;
                int n = Physics.OverlapBoxNonAlloc(b.center, b.extents, overlaps, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n && !touching; k++)
                    touching = overlaps[k] && !overlaps[k].transform.IsChildOf(item) && overlaps[k].transform.IsChildOf(root);
                if (!touching) break;
                Move(item, Vector3.up * .02f);
            }
        }

        static void Move(Transform item, Vector3 by)
        {
            item.position += by;
            var body = item.GetComponent<Rigidbody>();
            if (body) body.position = item.position;
            Physics.SyncTransforms();
        }

        static bool ItemBounds(Transform item, out Bounds bounds)
        {
            bounds = default; bool any = false;
            foreach (var r in item.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            return any;
        }

        public ReefCoralCapsule SpawnMature(ShipwreckHabitat habitat, int species)
        {
            if (!CanSpawn || !habitat || habitat.Data == null || habitat.Count(species) < 1) return null;
            var pose = SpawnPose();
            var capsule = ReefCoralCapsule.Create(habitat, species, null, pose);
            if (!capsule) return null;
            PlaceClear(capsule.transform);
            lastCapsule = capsule;
            PlaySparkle(capsule.transform.position);
            return capsule;
        }

        public ReefCoralFragment SpawnSeedling(ShipwreckHabitat habitat, int species, ReefCoralPickup pickup)
        {
            if (!CanSpawn || !habitat || habitat.Data == null || !pickup || habitat.Seedlings(species) < 1 ||
                habitat.species == null || species < 0 || species >= habitat.species.Length || !habitat.species[species]) return null;
            var shop = FindFirstObjectByType<CoralShop>();
            var pose = SpawnPose();
            var prefab = habitat.species[species];
            var coral = Instantiate(prefab, pose.position, pose.rotation);
            coral.name = CoralRules.Species(prefab.gameObject);
            coral.SetStage(0, false);
            var manager = pickup.GetComponent<XRInteractionManager>();
            if (!manager && pickup.hand) manager = pickup.hand.interactionManager;
            var fragment = CoralSeating.MakePickable(coral, pickup, shop ? shop.outline : null, manager);
            // Same feel as a coral bought from the cart: pinch to hold, stays where it is let go.
            fragment.pinchToHold = true;
            fragment.leaveWhereReleased = true;
            CoralCart.IgnoreBodies(fragment);
            habitat.TakeSeedling(species);
            PlaceClear(fragment ? fragment.transform : coral.transform);
            PlaySparkle(coral.transform.position);
            return fragment;
        }

        // Plays a copy, so the basket's own emitter never moves.
        void PlaySparkle(Vector3 at)
        {
            var source = Sparkle;
            if (!source) return;
            var copy = Instantiate(source, at, source.transform.rotation);
            copy.gameObject.SetActive(true);
            copy.Play(true);
            var main = copy.main;
            Destroy(copy.gameObject, main.duration + main.startLifetime.constantMax + .5f);
        }
    }
}
