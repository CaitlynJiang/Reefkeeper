using UnityEngine;
using Reefkeeper.Corals;
using Reefkeeper.Photos;

namespace Reefkeeper
{
    /// <summary>Release-only paid refill. Placement is consumed once, including refused payments.</summary>
    [DefaultExecutionOrder(1100)]
    public sealed class ReefFeedRefill : MonoBehaviour
    {
        public ReefScallopReward wallet;
        public ReefFeedDispenser dispenser;
        public Transform seat;
        public ParticleSystem sparkle;
        public MeshRenderer placementRing;
        public float ringRotationSpeed = 0f;
        public int price = 5;
        public float snapRadius = .17f;
        [Tooltip("First box appears after Lucky's camera/photo tutorial. The authored box stays visible in Edit mode.")]
        public bool requireCatPhotoGift = true;
        public bool GiftAvailable { get; private set; }
        public bool GiftClaimed { get; private set; }
        public int RefillCount { get; private set; }
        ReefFeedDispenser stored;
        Quaternion bottleRotation;
        Vector3 bottlePosition;
        bool capturedPose;
        MaterialPropertyBlock ringTint;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        public Quaternion RestRotation => seat.rotation * bottleRotation;
        public Vector3 RestPosition => seat.TransformPoint(bottlePosition);

        void Awake()
        {
            CapturePose();
            GiftAvailable = !requireCatPhotoGift || ReefPhotoAlbum.Has(LuckyCatProgress.CatSpecies);
            if (dispenser) dispenser.gameObject.SetActive(GiftAvailable);
            UpdatePlacementRing();
        }
        void CapturePose()
        {
            if (capturedPose || !seat || !dispenser) return;
            bottleRotation = Quaternion.Inverse(seat.rotation) * dispenser.transform.rotation;
            bottlePosition = seat.InverseTransformPoint(dispenser.transform.position);
            capturedPose = true;
        }

        internal bool InRefillPosition(ReefFeedDispenser item)
        {
            return GiftAvailable && item && item == dispenser && item.Empty && !stored &&
                Vector3.Distance(item.transform.position, RestPosition) <= snapRadius &&
                Vector3.Angle(item.transform.up, RestRotation * Vector3.up) <= 40;
        }

        public bool TryPlace(ReefFeedDispenser item)
        {
            if (!InRefillPosition(item) || item.Held || ReefToolMenu.BlocksWorldInput) return false;
            if (!wallet || !wallet.TrySpend(price, seat.position))
            {
                stored = item; StopAndSeat(item);
                if (wallet) wallet.ShowShortfall();
                return false;
            }
            // No asynchronous gap between payment and refill: grabbing during the sparkle cannot duplicate it.
            item.Fill(); stored = item;
            StopAndSeat(item); RefillCount++;
            if (sparkle) sparkle.Play();
            return true;
        }

        public void Detach(ReefFeedDispenser item) { if (stored == item) stored = null; }
        public void OnTaken(ReefFeedDispenser item)
        { if (item == dispenser && GiftAvailable) { GiftClaimed = true; Detach(item); } }
        public bool OfferFirstGift()
        {
            if (GiftAvailable || !dispenser) return false;
            GiftAvailable = true;
            dispenser.gameObject.SetActive(true);
            SeatInitially();
            if (sparkle) sparkle.Play();
            return true;
        }
        public void SeatInitially() { CapturePose(); if (!GiftAvailable) return; stored = dispenser; StopAndSeat(dispenser); }
        void LateUpdate()
        {
            if (stored)
            {
                if (stored.Held) stored = null;
                else StopAndSeat(stored);
            }
            UpdatePlacementRing();
            if (placementRing && placementRing.enabled)
                placementRing.transform.Rotate(Vector3.up, ringRotationSpeed * Time.deltaTime, Space.Self);
        }
        void UpdatePlacementRing()
        {
            if (!placementRing) return;
            placementRing.enabled = GiftAvailable && (!stored || stored.Empty);
            if (!placementRing.enabled) return;
            if (dispenser && dispenser.Held && dispenser.Empty)
            {
                if (ringTint == null) ringTint = new MaterialPropertyBlock();
                float strength = 1f - Mathf.SmoothStep(0, 1, Vector3.Distance(dispenser.transform.position, RestPosition) / .45f);
                ringTint.SetColor(BaseColorId, Color.Lerp(placementRing.sharedMaterial.GetColor(BaseColorId),
                    new Color(.55f, 1f, .65f, .85f), strength));
                placementRing.SetPropertyBlock(ringTint);
            }
            else placementRing.SetPropertyBlock(null);
        }
        void Start() => SeatInitially();
        void StopAndSeat(ReefFeedDispenser item)
        {
            if(item.CargoDock)item.CargoDock.Release();
            item.GetComponent<ReefUnderwaterThrow>()?.StopMotion();
            var body = item.GetComponent<Rigidbody>(); body.isKinematic = true;
            item.transform.SetPositionAndRotation(RestPosition, RestRotation);
            body.position = RestPosition; body.rotation = RestRotation;
        }
    }
}
