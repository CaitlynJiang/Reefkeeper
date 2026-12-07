using UnityEngine;

namespace Reefkeeper.Corals
{
    [DisallowMultipleComponent]
    public sealed class CoralCareEmote : MonoBehaviour
    {
        const float BlockedReactionAfterSeconds = 8f;
        const float SmileSeconds = 0.65f;
        const float HeartSeconds = 1.4f;
        const float FertilizeSuccessSeconds = 1.4f;
        const float BubbleSize = 0.17f;
        // The 512 px exports include padding: the bubble occupies 32 of 40 source units.
        const float SpriteWidthFraction = 0.8f;

        enum Mood { None, Blocked, Sad, Angry, Swirl, DoNotTouch, Fertilize, Smile, Heart, FertilizeSuccess }

        static Sprite[] icons;
        CoralNurture nurture;
        SpriteRenderer bubble;
        Mood shown;
        Mood blockedReaction;
        float blockedTime, lastCleaned, smileLeft, heartLeft, fertilizeSuccessLeft, opacity, popAge;
        bool wasBlocked;
        bool showCareCues = true;
        Transform stage;
        float stageTopOffset, stageRadius, side;

        public void Bind(CoralNurture care, bool ambientCareCues = true)
        {
            if (nurture) nurture.Grew -= OnFertilized;
            nurture = care;
            if (isActiveAndEnabled && nurture) nurture.Grew += OnFertilized;
            showCareCues = ambientCareCues;
            side = (GetInstanceID() & 2) == 0 ? -1f : 1f;
            icons ??= new[]
            {
                null, Load("Blocked"), Load("Crying"), Load("BlockedAngry"), Load("BlockedSwirl"),
                Load("DoNotTouch"), Load("Fertilize"), Load("Smile"), Load("Heart"), Load("FertilizeSuccess"),
            };
            if (bubble) return;
            var visual = new GameObject("Coral care emote");
            visual.transform.SetParent(transform, false);
            bubble = visual.AddComponent<SpriteRenderer>();
            bubble.enabled = false;
        }

        static Sprite Load(string name) => Resources.Load<Sprite>("CoralEmotes/" + name);

        void OnEnable()
        {
            if (!nurture) return;
            nurture.Grew -= OnFertilized;
            nurture.Grew += OnFertilized;
        }

        void OnDisable()
        {
            if (nurture) nurture.Grew -= OnFertilized;
            if (bubble) bubble.enabled = false;
            shown = Mood.None;
            opacity = smileLeft = heartLeft = fertilizeSuccessLeft = blockedTime = 0f;
            wasBlocked = false;
        }

        void OnFertilized(CoralNurture care)
        {
            // Grew is raised only after fertilizer was accepted, never on a failed attempt.
            fertilizeSuccessLeft = FertilizeSuccessSeconds;
            smileLeft = heartLeft = 0f;
            popAge = 0f;
        }

        void LateUpdate()
        {
            if (!nurture || !bubble) return;
            float dt = Time.deltaTime;
            var patch = nurture.socket ? nurture.socket.moss : null;
            bool blocked = nurture.Paused && !nurture.FullyGrown;
            float cleaned = patch ? patch.Cleaned : 0f;

            smileLeft -= dt;
            heartLeft -= dt;
            fertilizeSuccessLeft -= dt;
            // Keep the initial exclamation, then hold one random face for this blockage.
            // Cleaning/touch feedback can interrupt it without rerolling every frame.
            if (blocked && !wasBlocked)
                blockedReaction = (Mood)Random.Range((int)Mood.Sad, (int)Mood.Swirl + 1);
            blockedTime = blocked ? blockedTime + dt : 0f;
            if (patch && cleaned > lastCleaned && (blocked || wasBlocked))
            {
                if (blocked) smileLeft = SmileSeconds;
                else if (patch.Complete) heartLeft = HeartSeconds;
            }
            lastCleaned = cleaned;
            wasBlocked = blocked;

            Mood mood = Mood.None;
            if (nurture.TouchPaused) mood = Mood.DoNotTouch;
            else if (showCareCues && fertilizeSuccessLeft > 0f) mood = Mood.FertilizeSuccess;
            else if (showCareCues && blocked)
            {
                if (smileLeft > 0f) mood = Mood.Smile;
                else mood = blockedTime >= BlockedReactionAfterSeconds ? blockedReaction : Mood.Blocked;
            }
            else if (showCareCues && heartLeft > 0f) mood = Mood.Heart;
            else if (showCareCues && nurture.Ready) mood = Mood.Fertilize;

            if (mood != Mood.None && mood != shown)
            {
                shown = mood;
                bubble.sprite = icons[(int)mood];
                popAge = 0f;
            }
            float targetOpacity = mood == Mood.Heart ? Mathf.Clamp01(heartLeft / 0.45f)
                : mood == Mood.FertilizeSuccess ? Mathf.Clamp01(fertilizeSuccessLeft / 0.45f)
                : mood == Mood.None ? 0f : 1f;
            opacity = Mathf.MoveTowards(opacity, targetOpacity, dt * 7f);
            if (opacity <= 0f) shown = Mood.None;
            var camera = Camera.main;
            bubble.enabled = opacity > 0f && bubble.sprite && camera;
            if (!bubble.enabled) return;

            popAge += dt;
            PlaceBubble(camera.transform);
            bubble.color = new Color(1f, 1f, 1f, opacity);
        }

        void PlaceBubble(Transform viewer)
        {
            var current = nurture.coral.Current;
            if (stage != current)
            {
                stage = current;
                stageTopOffset = 0f;
                stageRadius = 0f;
                if (stage)
                {
                    foreach (var mesh in stage.GetComponentsInChildren<MeshRenderer>())
                    {
                        stageTopOffset = Mathf.Max(stageTopOffset, mesh.bounds.max.y - transform.position.y);
                        Vector3 extent = mesh.bounds.extents;
                        Vector3 offset = mesh.bounds.center - transform.position;
                        stageRadius = Mathf.Max(stageRadius,
                            new Vector2(Mathf.Abs(offset.x) + extent.x, Mathf.Abs(offset.z) + extent.z).magnitude);
                    }
                }
            }

            float phase = Time.time * 2.2f + transform.position.x;
            float drift = Mathf.Sin(phase) * 0.014f;
            float rise = shown == Mood.Heart || shown == Mood.FertilizeSuccess
                ? Mathf.Clamp01(popAge / (shown == Mood.Heart ? HeartSeconds : FertilizeSuccessSeconds)) * 0.09f : 0f;
            var visual = bubble.transform;
            Vector3 lateral = Vector3.ProjectOnPlane(viewer.right, Vector3.up).normalized;
            float sideOffset = Mathf.Clamp(stageRadius * 0.65f, 0.13f, 0.34f);
            visual.position = transform.position + Vector3.up * (stageTopOffset + 0.13f + drift + rise)
                + lateral * (side * sideOffset);
            var forward = visual.position - viewer.position;
            if (forward.sqrMagnitude > 0.0001f)
                visual.rotation = Quaternion.LookRotation(forward, viewer.up)
                    * Quaternion.Euler(0f, 0f, Mathf.Sin(phase) * 4f);

            float t = Mathf.Clamp01(popAge / 0.28f);
            float pop = Mathf.Lerp(0.55f, 1f, t) + Mathf.Sin(t * Mathf.PI) * 0.16f;
            float size = BubbleSize * pop * (1f + Mathf.Sin(phase) * 0.045f)
                / (bubble.sprite.bounds.size.x * SpriteWidthFraction);
            Vector3 parentScale = transform.lossyScale;
            visual.localScale = new Vector3(size / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
                size / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)),
                size / Mathf.Max(0.001f, Mathf.Abs(parentScale.z)));
        }
    }
}
