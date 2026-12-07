using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Reefkeeper.Corals;
using Reefkeeper.Hands;
using Reefkeeper.Photos;

namespace Reefkeeper
{
    /// <summary>First free box, then disposable boxes bought from editable counter seats.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class ReefFeedRefill : MonoBehaviour
    {
        public const string ShopSaveKey = "Reefkeeper.Fertilizer.ShopUnlocked";
        public ReefScallopReward wallet;
        public ReefFeedDispenser dispenser;
        public Transform seat;
        public ParticleSystem sparkle;
        public MeshRenderer placementRing;
        public float ringRotationSpeed;
        [Min(0)] public int price = 5;
        public float snapRadius = .17f;
        public bool requireCatPhotoGift = true;
        [Tooltip("Full box poses; move these in the Editor to arrange the counter row.")]
        public Transform[] saleSeats = new Transform[0];
        [Tooltip("Scene-only layout previews, hidden when the shop starts.")]
        public GameObject[] editPreviews = new GameObject[0];
        [Min(0)] public float restockDelay = .4f;
        public bool persist = true;
        public bool GiftAvailable { get; private set; }
        public bool GiftClaimed { get; private set; }
        public bool ShopUnlocked { get; private set; }
        public int RefillCount { get; private set; }
        public int StockCount => stock.Count(item => item);
        ReefFeedDispenser stored;
        ReefFeedDispenser[] stock = new ReefFeedDispenser[0];
        GameObject template;
        Quaternion bottleRotation;
        Vector3 bottlePosition;
        bool capturedPose;
        ShopPriceTag tag;
        ReefCoralPickup pickup;
        readonly RaycastHit[] hits = new RaycastHit[32];
        float nextRefusal;
        public Quaternion RestRotation => seat.rotation * bottleRotation;
        public Vector3 RestPosition => seat.TransformPoint(bottlePosition);

        void Awake()
        {
            CapturePose();
            foreach (var preview in editPreviews) if (preview) preview.SetActive(false);
            stock = new ReefFeedDispenser[saleSeats.Length];
            // Keep an inactive, uninitialized copy after the free box is consumed.
            var holder = new GameObject("Fertilizer template (runtime)");
            holder.transform.SetParent(transform, false);
            holder.SetActive(false);
            template = Instantiate(dispenser.gameObject, holder.transform);
            template.SetActive(false);
            pickup = dispenser.workshop.GetComponent<ReefCoralPickup>();
            ShopUnlocked = persist && PlayerPrefs.GetInt(ReefSaveSlots.Key(ShopSaveKey), 0) != 0;
            GiftAvailable = ShopUnlocked || !requireCatPhotoGift || ReefPhotoAlbum.Has(LuckyCatProgress.CatSpecies);
            GiftClaimed = ShopUnlocked;
            dispenser.gameObject.SetActive(GiftAvailable && !ShopUnlocked);
            if (placementRing) placementRing.enabled = false;
        }

        void Start()
        {
            tag = new ShopPriceTag("Fertilizer price");
            if (ShopUnlocked) ShowStock();
            else SeatInitially();
        }

        void CapturePose()
        {
            if (capturedPose || !seat || !dispenser) return;
            bottleRotation = Quaternion.Inverse(seat.rotation) * dispenser.transform.rotation;
            bottlePosition = seat.InverseTransformPoint(dispenser.transform.position);
            capturedPose = true;
        }

        public bool IsStock(ReefFeedDispenser item) => item && System.Array.IndexOf(stock, item) >= 0;
        public bool CanTake(ReefFeedDispenser item) => item && !item.Consumed && GiftAvailable &&
            (!IsStock(item) || (wallet && wallet.isActiveAndEnabled && wallet.Balance >= price));

        // Compatibility for old callers: empty boxes are consumed, never refilled.
        internal bool InRefillPosition(ReefFeedDispenser item) => false;
        public bool TryPlace(ReefFeedDispenser item) => false;
        public void Detach(ReefFeedDispenser item) { if (stored == item) stored = null; }

        public bool OnTaken(ReefFeedDispenser item)
        {
            if (!item || item.Consumed || !GiftAvailable) return false;
            int slot = System.Array.IndexOf(stock, item);
            if (slot >= 0)
            {
                // Charge once, before freeing the stock slot or spawning its replacement.
                if (!wallet || !wallet.TrySpend(price, item.transform.position))
                { if (wallet) wallet.ShowShortfall(); return false; }
                stock[slot] = null;
                item.SetShopAim(false);
                RefillCount++;
                StartCoroutine(Restock(slot, item));
            }
            if (item == dispenser) GiftClaimed = true;
            Detach(item);
            return true;
        }

        public void OnDepleted(ReefFeedDispenser item)
        {
            if (item != dispenser || ShopUnlocked) return;
            GiftClaimed = ShopUnlocked = true;
            if (persist)
            {
                PlayerPrefs.SetInt(ReefSaveSlots.Key(ShopSaveKey), 1);
                PlayerPrefs.Save();
            }
            ShowStock();
        }

        public bool OfferFirstGift()
        {
            if (GiftAvailable || !dispenser) return false;
            GiftAvailable = true;
            dispenser.gameObject.SetActive(true);
            SeatInitially();
            Flash(RestPosition);
            return true;
        }

        public void SeatInitially()
        {
            CapturePose();
            if (!GiftAvailable || ShopUnlocked || !dispenser || dispenser.Consumed) return;
            stored = dispenser;
            Seat(dispenser, RestPosition, RestRotation);
        }

        void ShowStock()
        {
            for (int i = 0; i < stock.Length; i++) if (!stock[i]) Spawn(i);
        }

        IEnumerator Restock(int slot, ReefFeedDispenser taken)
        {
            yield return new WaitForSeconds(restockDelay);
            // Don't spawn a duplicate underneath the held box.
            while (taken && Vector3.Distance(taken.transform.position, saleSeats[slot].position) < .2f)
                yield return null;
            if (!stock[slot]) Spawn(slot);
        }

        void Spawn(int slot)
        {
            if (!template || !saleSeats[slot]) return;
            var go = Instantiate(template, transform);
            go.name = "Fertilizer for sale " + (slot + 1);
            var item = go.GetComponent<ReefFeedDispenser>();
            item.refill = this;
            stock[slot] = item;
            Seat(item, saleSeats[slot].position, saleSeats[slot].rotation);
            go.SetActive(true);
            Flash(saleSeats[slot].position);
        }

        void Flash(Vector3 position)
        {
            if (!sparkle) return;
            // Existing world-space sparkle pool supports simultaneous replenishment.
            var emit = new ParticleSystem.EmitParams { position = position + Vector3.up * .1f };
            sparkle.Emit(emit, 24);
        }

        void LateUpdate()
        {
            if (stored && !stored.Held && !stored.Consumed) Seat(stored, RestPosition, RestRotation);
            for (int i = 0; i < stock.Length; i++)
                if (stock[i] && !stock[i].Held) Seat(stock[i], saleSeats[i].position, saleSeats[i].rotation);
            UpdatePrice();
        }

        void UpdatePrice()
        {
            if (tag == null) return;
            var view = pickup ? pickup.View : null;
            ReefFeedDispenser aimed = null;
            if (ShopUnlocked && view && !ReefToolMenu.BlocksWorldInput)
            {
                var ray = new Ray(view.transform.position, view.transform.forward);
                if (!pickup.CenterAimMode && ReefEyeGaze.TryGetRay(ReefInput.HandTrackingSpace, out var eye)) ray = eye;
                int n = Physics.SphereCastNonAlloc(ray, .025f, hits, 4f, ~0, QueryTriggerInteraction.Collide);
                float nearest = float.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    var hit = hits[i];
                    if (hit.collider.GetComponentInParent<CharacterController>()) continue;
                    var item = hit.collider.GetComponentInParent<ReefFeedDispenser>();
                    if (hit.collider.isTrigger && !item) continue;
                    if (hit.distance >= nearest) continue;
                    nearest = hit.distance;
                    aimed = IsStock(item) ? item : null;
                }
                if (!aimed) aimed = stock.FirstOrDefault(item => item && item.isHovered);
            }
            foreach (var item in stock) if (item) item.SetShopAim(item == aimed);
            if (!aimed) { tag.Hide(); return; }
            bool affordable = CanTake(aimed);
            tag.ShowPrice(aimed.GetComponent<Collider>().bounds, view, price, affordable);
            bool tried = Keyboard.current?.gKey.wasPressedThisFrame == true || ReefHands.Get(0).GrabDown || ReefHands.Get(1).GrabDown;
            if (!affordable && tried && Time.unscaledTime >= nextRefusal)
            { nextRefusal = Time.unscaledTime + 1f; if (wallet) wallet.ShowShortfall(); }
        }

        static void Seat(ReefFeedDispenser item, Vector3 position, Quaternion rotation)
        {
            if (item.CargoDock) item.CargoDock.Release();
            item.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            var body = item.GetComponent<Rigidbody>();
            body.isKinematic = true;
            item.transform.SetPositionAndRotation(position, rotation);
            body.position = position; body.rotation = rotation;
        }

        void OnDisable() { tag?.Hide(); }
        void OnDestroy() { tag?.Destroy(); }
    }
}
