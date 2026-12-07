using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Reefkeeper
{
    // A view-space diorama driven by the player's swim and brake inputs.
    public sealed class SwimLesson : MonoBehaviour
    {
        static SwimLesson active;
        public static bool Running => active && active.gameObject.activeInHierarchy;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActive() => active = null;
        static readonly (string title, Vector3 direction, string hands, string controller, string key, string simKey)[] Steps = {
            ("Swim forward", Vector3.forward, "Hands together, reach straight ahead.", "Left stick forward", "W", "W"),
            ("Full stop", Vector3.zero, "Make two fists and bring them together.", "Release both sticks", "X", "B"),
            ("Swim back", Vector3.back, "Open hands: Push your palms forward", "Left stick back", "S", "S"),
            ("Swim left", Vector3.left, "Open hands: Push water to your right", "Left stick left", "A", "A"),
            ("Swim right", Vector3.right, "Open hands: Push water to your left", "Left stick right", "D", "D"),
            ("Swim up", Vector3.up, "Open hands: Press your palms down", "Right stick up", "Space", "E"),
            ("Swim down", Vector3.down, "Open hands: Lift your palms up", "Right stick down", "C", "Q")
        };
        const float StepDistance = .28f;
        internal const float ModelScale = 1.8f;
        readonly Transform[] hands = new Transform[2];
        readonly Transform[] fists = new Transform[2];
        static readonly int FingerCurl = Shader.PropertyToID("_FingerCurl");
        Material palmMaterial;
        readonly Renderer[][] palmRenderers = new Renderer[2][];
        MaterialPropertyBlock recordedCurl;
        SwimHandTake playingTake, recordingTake;
        float recordStart, nextSample, replayStart;
        Quaternion trackingToView;
        Vector3 trackingHead;
        bool anchored;
        static readonly string[] TakeNames = { "SwimForward", "FullStop", "SwimBack", "SwimLeft", "SwimRight", "SwimUp", "SwimDown" };
#if UNITY_ANDROID && !UNITY_EDITOR
        internal static int ExportSavedTakes()
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var exporter = new AndroidJavaClass("com.reefkeeper.export.SwimTakeExport");
            return exporter.CallStatic<int>("toDownloads", activity, SwimHandTake.Folder, TakeNames);
        }
#endif
        enum RecorderState { Off, Ready, Capture, Review }
        RecorderState recorder;
        enum LessonMode { Practice, Record, Compare }
        LessonMode mode;
        public static bool Practicing => Running && active.mode == LessonMode.Practice && active.enabled;
        public static bool RecordingTutorial => Running && active.mode == LessonMode.Record && active.enabled;
        public static bool Comparing => Running && active.mode == LessonMode.Compare;
        public static bool UsingHandAuthoring => RecordingTutorial || Comparing;
        SwimReplayModels.Rig[] replayRigs;
        bool individualFingers;
        readonly bool[] pinchArmed = new bool[2];
        Text retryChoice, nextChoice;
        Transform motor;
        ReefXRSwim xr;
        DiveMotor desktop;
        Camera view;
        Text headingLabel, actionLabel;
        CanvasGroup textGroup;   // fades the card's text between steps
        bool modelsOpen, modelsClosed, modelsArticulated, modelsPending, finished;
        static readonly Color HintYellow = new Color(.953f, .808f, .388f);
        static readonly Color Cream = new Color(.97f, .93f, .81f);
        static readonly Color Success = new Color(.55f, 1f, .84f);
        Vector3 previousPosition;
        int step, shownMode = -1, shownStep = -1;
        float progress, phase, pause, reveal;

        /// <summary>Raised when the last step is done.</summary>
        public static event System.Action Completed;
        public static int StepCount => Steps.Length;

        /// <summary>Title and instruction of one lesson step, for the input the camera's rig is using now.</summary>
        public static void Describe(int step, Camera camera, out string title, out string hint)
        {
            var s = Steps[Mathf.Clamp(step, 0, Steps.Length - 1)];
            var desktop = camera ? camera.GetComponentInParent<DiveMotor>() : null;
            var xr = camera ? camera.GetComponentInParent<ReefXRSwim>() : null;
            bool simulator = xr && xr.simulator && xr.simulator.manipulatingFPS;
            int mode = desktop || simulator ? 2 : Hands.ReefInput.HandsMode ? 0 : 1;
            bool stop = s.direction == Vector3.zero;
            title = s.title;
            hint = mode == 0 ? s.hands : mode == 1 ? s.controller : (stop ? "Hold " : "Press ") + (simulator ? s.simKey : s.key);
        }

        public static bool Begin(Camera camera) => Begin(camera, LessonMode.Practice);
        public static bool BeginRecording(Camera camera) => Begin(camera, LessonMode.Record);
        public static bool BeginComparison(Camera camera) => !RecordingTutorial && Begin(camera, LessonMode.Compare);

        static bool Begin(Camera camera, LessonMode mode)
        {
            if (!camera) return false;
            if (mode == LessonMode.Practice && active && active.view == camera && Running) return true;
            Stop();
            var root = new GameObject("Swim lesson");
            root.transform.SetParent(camera.transform, false);
            root.transform.localPosition = new Vector3(0, -.04f, 1.05f);
            var lesson = root.AddComponent<SwimLesson>();
            active = lesson;
            lesson.mode = mode;
            lesson.view = camera;
            lesson.desktop = camera.GetComponentInParent<DiveMotor>();
            lesson.xr = camera.GetComponentInParent<ReefXRSwim>();
            lesson.motor = lesson.desktop ? lesson.desktop.transform : lesson.xr ? lesson.xr.transform : null;
            if (!lesson.motor && mode == LessonMode.Practice) { Stop(); return false; }
            if (lesson.motor) lesson.previousPosition = lesson.motor.position;
            var glove = Resources.Load<Material>("SwimLesson/SwimGlove");
            if (!glove)
            {
                Debug.LogError("Missing swim lesson artwork.", root);
                Stop();
                return false;
            }
            lesson.palmMaterial = new Material(glove);
            lesson.recordedCurl = new MaterialPropertyBlock();
            for (int i = 0; i < 2; i++)
            {
                var side = i == 0 ? "Left" : "Right";
                var palm = Resources.Load<GameObject>("SwimLesson/Fuze" + side + "Palm");
                var fist = Resources.Load<GameObject>("SwimLesson/Fuze" + side + "Fist");
                if (!palm || !fist)
                {
                    Debug.LogError("Missing swim lesson " + side + " hand poses.", root);
                    Stop();
                    return false;
                }
                lesson.hands[i] = lesson.Model(palm, lesson.palmMaterial);
                lesson.palmRenderers[i] = lesson.hands[i].GetComponentsInChildren<Renderer>();
                lesson.fists[i] = lesson.Model(fist, glove);
                lesson.fists[i].gameObject.SetActive(false);
            }
            var models = Resources.Load<SwimReplayModels>("SwimLesson/ReplayModels");
            if (models)
                lesson.replayRigs = new[] { models.Create(0, root.transform), models.Create(1, root.transform) };
            lesson.ShowModels(false, false);
            lesson.BuildInstructionCard();
            if (mode == LessonMode.Practice)
            {
                // Fade the first instruction in rather than popping it up.
                lesson.textGroup.alpha = 0;
                lesson.reveal = ReefUITiming.Get.stepFadeInSeconds;
            }
            if (mode == LessonMode.Record) lesson.StartTake();
            if (mode == LessonMode.Compare)
            {
                if (lesson.replayRigs == null) { Debug.LogError("Missing swim comparison models."); Stop(); return false; }
                lesson.step = 3;
                lesson.playingTake = SwimHandTake.Load(TakeNames[lesson.step]);
                if (lesson.playingTake == null)
                {
                    lesson.StartTake();
                }
                else lesson.StartComparisonPlayback();
            }
            return true;
        }

        public static void Stop()
        {
            if (!active) return;
            var lesson = active;
            active = null;
            // Stopped during the closing card: the lesson was still completed.
            if (lesson.finished) { lesson.finished = false; Completed?.Invoke(); }
            // Hide immediately, even if the next toggle happens before deferred destruction.
            lesson.gameObject.SetActive(false);
            Destroy(lesson.gameObject);
        }

        void OnDestroy()
        {
            if (active == this) active = null;
            if (palmMaterial) Destroy(palmMaterial);
        }

        void BuildInstructionCard()
        {
            var card = new GameObject("Swim instruction", typeof(RectTransform), typeof(Canvas), typeof(Image));
            var rect = (RectTransform)card.transform;
            rect.SetParent(transform, false);
            var canvas = card.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = view;
            rect.localPosition = Vector3.down * .23f;
            rect.localScale = Vector3.one * .00085f;
            rect.sizeDelta = new Vector2(820, 140);

            var hud = FindFirstObjectByType<Corals.CoralGameplayHUD>(FindObjectsInactive.Include);
            var panel = card.GetComponent<Image>();
            panel.raycastTarget = false;
            panel.color = new Color(.15f, .22f, .28f, .94f);
            if (hud && hud.panel)
            {
                panel.sprite = hud.panel;
                panel.type = Image.Type.Sliced;
                panel.pixelsPerUnitMultiplier = 2;
            }
            var font = hud && hud.font ? hud.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var bold = hud && hud.boldFont ? hud.boldFont : font;
            var text = new GameObject("Text", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            text.SetParent(rect, false);
            text.anchorMin = Vector2.zero; text.anchorMax = Vector2.one;
            text.offsetMin = text.offsetMax = Vector2.zero;
            textGroup = text.GetComponent<CanvasGroup>();
            textGroup.interactable = false; textGroup.blocksRaycasts = false;
            headingLabel = CardLabel(text, "Direction", 30, 54, 40, bold, HintYellow);
            actionLabel = CardLabel(text, "Action", -26, 58, 32, font, Cream);
        }

        internal static Text CardLabel(RectTransform card, string name, float y, float height, int size, Font font, Color color)
        {
            var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            var rect = label.rectTransform;
            rect.SetParent(card, false);
            rect.anchorMin = new Vector2(0, .5f);
            rect.anchorMax = new Vector2(1, .5f);
            rect.sizeDelta = new Vector2(-84, height);
            rect.anchoredPosition = new Vector2(0, y);
            label.font = font;
            label.fontSize = size;
            label.color = color;
            label.alignment = TextAnchor.MiddleLeft;
            label.raycastTarget = false;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, .04f, .05f, .35f);
            shadow.effectDistance = new Vector2(0, -2);
            return label;
        }

        Transform Model(GameObject model, Material material)
        {
            var part = Instantiate(model, transform, false);
            part.transform.localScale = Vector3.one * ModelScale;
            foreach (var renderer in part.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return part.transform;
        }

        void LateUpdate()
        {
            if (recorder != RecorderState.Off)
            {
                if (!DiveCardMock.Instance || !DiveCardMock.Instance.IsOpen) UpdateRecorder();
                else if (recorder == RecorderState.Capture) StartTake();
                return;
            }
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            var delta = motor.position - previousPosition;
            previousPosition = motor.position;
            var heading = Quaternion.Euler(0, view.transform.eulerAngles.y, 0);
            var local = Quaternion.Inverse(heading) * delta;
            var velocity = Quaternion.Inverse(heading) * (desktop ? desktop.Velocity : xr.Velocity);
            var timing = ReefUITiming.Get;
            if (pause > 0)
            {
                // "Well done!" stays, then fades out. The next step waits on an empty card (see reveal).
                pause -= dt;
                textGroup.alpha = Mathf.Clamp01(pause / timing.stepFadeOutSeconds);
                if (pause > 0) return;
                step++;
                if (step == Steps.Length) { Finish(); return; }
                progress = phase = 0;
                ShowModels(false, false);
                reveal = timing.stepGapSeconds + timing.stepFadeInSeconds;
            }

            bool simulator = xr && xr.simulator && xr.simulator.manipulatingFPS;
            int mode = desktop || simulator ? 2 : Hands.ReefInput.HandsMode ? 0 : 1;
            var current = Steps[step];
            bool stop = current.direction == Vector3.zero;
            if (shownStep != step || shownMode != mode)
            {
                if (shownStep != step)
                {
                    playingTake = SwimHandTake.Load(TakeNames[step]);
                    replayStart = Time.unscaledTime;
                    for (int i = 0; i < hands.Length; i++)
                    {
                        hands[i].localScale = Vector3.one * ModelScale;
                        foreach (var renderer in palmRenderers[i]) renderer.SetPropertyBlock(null);
                    }
                }
                string hint = mode == 0 ? current.hands : mode == 1 ? current.controller :
                    (stop ? "Hold " : "Press ") + (simulator ? current.simKey : current.key);
                headingLabel.text = $"{step + 1}/{Steps.Length}   {current.title}";
                actionLabel.text = hint;
                actionLabel.color = Cream;
                shownStep = step; shownMode = mode;
                modelsOpen = !stop || playingTake != null;
                modelsClosed = stop && playingTake == null;
                modelsArticulated = playingTake != null;
                modelsPending = reveal > timing.stepFadeInSeconds;
                if (!modelsPending) ShowModels(modelsOpen, modelsClosed, modelsArticulated);
            }
            if (reveal > 0)
            {
                // A short empty pause to get ready, then the next instruction fades in.
                reveal -= dt;
                textGroup.alpha = 1 - Mathf.Clamp01(reveal / timing.stepFadeInSeconds);
                if (reveal > timing.stepFadeInSeconds) return;
                if (modelsPending)
                {
                    modelsPending = false;
                    replayStart = Time.unscaledTime;
                    ShowModels(modelsOpen, modelsClosed, modelsArticulated);
                }
            }

            phase = Mathf.Repeat(phase + dt / 1.65f, 1f);
            if (playingTake != null)
                PlayTake();
            else if (step == 0 || stop) ShowTogetherPose(stop);
            else if (current.direction == Vector3.back) ShowBackStroke();
            else ShowDirectionalStroke(-current.direction);

            if (reveal > 0) return;   // still fading in: swimming does not count yet
            if (DiveCardMock.Instance && DiveCardMock.Instance.IsOpen && step >= 3) return;
            if (stop)
            {
                bool braking = desktop ? desktop.Braking : xr.Braking;
                if ((mode == 1 || braking) && velocity.sqrMagnitude < .0001f) CompleteStep();
                return;
            }
            if (step == 0 && mode == 0 && !xr.GlidingTogether) return;
            // Ignore recenter/teleport jumps and motion unrelated to swimming (such as snap turns).
            float along = Vector3.Dot(local, current.direction);
            if (Vector3.Dot(velocity, current.direction) > .08f && local.magnitude <= 5f * dt + .01f)
                progress = Mathf.Max(0, progress + along);
            if (progress >= StepDistance) CompleteStep();
        }

        void CompleteStep()
        {
            actionLabel.text = "Well done!";
            actionLabel.color = Success;
            textGroup.alpha = 1;
            reveal = 0;
            var timing = ReefUITiming.Get;
            pause = timing.wellDoneSeconds + timing.stepFadeOutSeconds;
        }

        void Finish()
        {
            headingLabel.text = "Enjoy Diving";
            headingLabel.color = Success;
            headingLabel.alignment = TextAnchor.MiddleCenter;
            headingLabel.rectTransform.anchoredPosition = Vector2.zero;
            actionLabel.enabled = false;
            ShowModels(false, false);
            enabled = false;
            finished = true;
            StartCoroutine(Farewell());
        }

        IEnumerator Farewell()
        {
            var timing = ReefUITiming.Get;
            yield return new WaitForSeconds(timing.stepGapSeconds * .5f);
            for (float a = 0; a < 1; a += Time.deltaTime / timing.stepFadeInSeconds) { textGroup.alpha = a; yield return null; }
            textGroup.alpha = 1;
            yield return new WaitForSeconds(timing.finishSeconds);
            for (float a = 1; a > 0; a -= Time.deltaTime / timing.fadeOutSeconds) { textGroup.alpha = a; yield return null; }
            textGroup.alpha = 0;
            // The tour waits for this, so its first card never covers "Enjoy Diving".
            finished = false;
            Completed?.Invoke();
            Destroy(gameObject);
        }

        void ShowModels(bool open, bool closed, bool articulated = false)
        {
            bool showRig = articulated && replayRigs != null;
            if (replayRigs != null)
                foreach (var rig in replayRigs) rig.Show(showRig);
            foreach (var hand in hands) hand.gameObject.SetActive(open && !showRig);
            foreach (var fist in fists) fist.gameObject.SetActive(closed);
        }

        void PlayTake()
        {
            playingTake.Play(Time.unscaledTime - replayStart, hands, recordedCurl, FingerCurl, palmRenderers,
                step == 1 ? fists : null, replayRigs);
        }

        Text ReviewChoice(string label, float x)
        {
            var rect = new GameObject(label, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            rect.SetParent(headingLabel.transform.parent, false);
            rect.sizeDelta = new Vector2(390, 92);
            rect.anchoredPosition = new Vector2(x, -130);
            var image = rect.GetComponent<Image>();
            image.color = x < 0 ? new Color(.30f, .22f, .19f, .96f) : new Color(.11f, .32f, .29f, .96f);
            image.raycastTarget = false;
            var text = CardLabel(rect, label, 0, 88, 30, headingLabel.font, Cream);
            text.rectTransform.sizeDelta = new Vector2(-8, 88);
            text.text = label;
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }

        void StartTake()
        {
            if (!retryChoice)
            {
                retryChoice = ReviewChoice("Left pinch\nRe-record", -204);
                nextChoice = ReviewChoice("Right pinch\nNext", 204);
            }
            retryChoice.transform.parent.gameObject.SetActive(false);
            nextChoice.transform.parent.gameObject.SetActive(false);
            recorder = RecorderState.Ready;
            recordingTake = new SwimHandTake();
            playingTake = null;
            anchored = false;
            ShowModels(false, false);
            headingLabel.text = $"Record {step + 1}/{Steps.Length}   {Steps[step].title}";
            actionLabel.text = "Show both hands to start";
            if (mode == LessonMode.Compare)
            {
                headingLabel.text = "Swim left   /   Test recording";
                actionLabel.text = "Show both hands to record one stroke";
            }
        }

        void UpdateRecorder()
        {
            if (recorder == RecorderState.Review) { ReviewTake(); return; }
            if (recorder == RecorderState.Ready)
            {
                if (!Hands.ReefHands.Get(0).Tracked || !Hands.ReefHands.Get(1).Tracked) return;
                recordStart = Time.unscaledTime + 3;
                nextSample = recordStart;
                recorder = RecorderState.Capture;
            }
            RecordFrame();
        }

        void RecordFrame()
        {
            float now = Time.unscaledTime;
            float elapsed = now - recordStart;
            if (elapsed < 0)
            {
                actionLabel.text = Mathf.CeilToInt(-elapsed) + "   " + Steps[step].hands;
                return;
            }
            var space = Hands.ReefInput.HandTrackingSpace;
            if (!anchored && space)
            {
                trackingHead = space.InverseTransformPoint(view.transform.position);
                trackingToView = Quaternion.Inverse(view.transform.rotation) * space.rotation;
                anchored = true;
            }
            if (elapsed < SwimHandTake.Duration)
            {
                if (now >= nextSample)
                {
                    nextSample = now + 1f / 30f;
                    bool tracked = anchored && space && recordingTake.Sample(elapsed, trackingToView, trackingHead);
                    actionLabel.text = tracked ? "Recording your hands..." : "Keep both hands in view";
                }
                return;
            }
            playingTake = recordingTake.Prepare() ? recordingTake : null;
            recordingTake = null;
            if (mode == LessonMode.Compare && playingTake != null)
            {
                // A/B records only when no valid take is available. Make that stroke exportable too.
                try { playingTake.Save(TakeNames[step]); }
                catch (System.Exception e)
                {
                    Debug.LogWarning("Cannot save A/B swim take: " + e.Message);
                    StartComparisonPlayback();
                    actionLabel.text = "Preview only: save failed";
                    return;
                }
                StartComparisonPlayback();
                return;
            }
            recorder = RecorderState.Review;
            replayStart = now;
            pinchArmed[0] = pinchArmed[1] = false;
            ShowModels(playingTake != null, false, playingTake != null);
            actionLabel.text = playingTake != null ? "Watch your take" : "Tracking lost. Pinch to re-record.";
            nextChoice.text = step == Steps.Length - 1 ? "Right pinch\nFinish" : "Right pinch\nNext";
        }

        void StartComparisonPlayback()
        {
            recorder = RecorderState.Review;
            replayStart = Time.unscaledTime;
            pinchArmed[0] = pinchArmed[1] = false;
            individualFingers = true;
            SetComparisonModel();
        }

        void SetComparisonModel()
        {
            ShowModels(true, false, individualFingers);
            headingLabel.text = individualFingers ? "Swim left   /   XR fingers" : "Swim left   /   FUZE glove";
            actionLabel.text = desktop ? "Space: switch model    Esc: exit" : "Left pinch: exit    Right pinch: switch";
        }

        void ReviewTake()
        {
            if (mode == LessonMode.Compare && playingTake != null)
            {
                var keys = UnityEngine.InputSystem.Keyboard.current;
                if (ReviewPinch(0) || keys?.escapeKey.wasPressedThisFrame == true) { Stop(); return; }
                if (ReviewPinch(1) || keys?.spaceKey.wasPressedThisFrame == true)
                {
                    individualFingers = !individualFingers;
                    SetComparisonModel();
                }
                playingTake.Play(Time.unscaledTime - replayStart, hands, recordedCurl, FingerCurl, palmRenderers,
                    rigs: individualFingers ? replayRigs : null);
                return;
            }
            if (playingTake != null)
            {
                PlayTake();
                if (Time.unscaledTime - replayStart < SwimHandTake.Duration) return;
                if (!retryChoice.transform.parent.gameObject.activeSelf) actionLabel.text = "Pinch thumb and index to choose";
            }
            retryChoice.transform.parent.gameObject.SetActive(true);
            nextChoice.transform.parent.gameObject.SetActive(playingTake != null);
            bool retry = ReviewPinch(0);
            bool accept = ReviewPinch(1);
            if (retry && !accept) { StartTake(); return; }
            if (!accept || retry || playingTake == null) return;
            try { playingTake.Save(TakeNames[step]); }
            catch (System.Exception e)
            {
                Debug.LogWarning("Cannot save swim take: " + e.Message);
                actionLabel.text = "Save failed. Right pinch to try again.";
                return;
            }
            if (++step < Steps.Length) { StartTake(); return; }
            recorder = RecorderState.Off;
            ShowModels(false, false);
            retryChoice.transform.parent.gameObject.SetActive(false);
            nextChoice.transform.parent.gameObject.SetActive(false);
            headingLabel.text = "Tutorial recorded";
            actionLabel.text = "All seven takes saved.";
            enabled = false;
            Destroy(gameObject, 2f);
        }

        bool ReviewPinch(int side)
        {
            var hand = Hands.ReefHands.Get(side);
            if (!hand.Tracked) { pinchArmed[side] = false; return false; }
            if (!hand.Pinch) { pinchArmed[side] = true; return false; }
            bool pressed = pinchArmed[side] && hand.PinchDown;
            pinchArmed[side] = false;
            return pressed;
        }

        void ShowTogetherPose(bool stop)
        {
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(phase, 1 - phase) * 4);
            var models = stop ? fists : hands;
            for (int i = 0; i < models.Length; i++)
            {
                float side = i == 0 ? -1 : 1;
                models[i].localPosition = new Vector3(side * Mathf.Lerp(.12f, stop ? .049f : .0475f, blend) * ModelScale,
                    -.10f, stop ? -.04f : Mathf.Lerp(-.09f, .09f, blend));
                models[i].localRotation = Quaternion.Euler(stop ? 14f : 48f, side * (stop ? -135f : 8f), 0);
            }
        }

        void ShowDirectionalStroke(Vector3 push)
        {
            // Keep the palm planted through the stroke. Only the fingers soften on the return.
            const float endPush = .55f, startReturn = .64f, endReturn = .91f;
            float travel = Mathf.SmoothStep(0, 1, phase / endPush)
                - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(startReturn, endReturn, phase));
            float curl = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(endPush, startReturn, phase))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(endReturn, 1, phase)));
            palmMaterial.SetFloat(FingerCurl, curl);

            // A fixed three-quarter view keeps the fingers visible, including on the vertical strokes.
            Vector3 fingers = push.y == 0 ? Vector3.up : Vector3.forward;
            var facing = Quaternion.LookRotation(push + Vector3.back * .4f, fingers);
            for (int i = 0; i < hands.Length; i++)
            {
                float x = i == 0 ? -.17f : .17f;
                hands[i].localPosition = new Vector3(x, -.03f, 0) + push * ((travel - .5f) * .16f);
                hands[i].localRotation = facing;
            }
        }

        void ShowBackStroke()
        {
            // Slow edge-on recovery, then a quicker push with the palm facing the water.
            bool pushing = phase < .42f;
            float travel = pushing ? Mathf.SmoothStep(0, 1, phase / .42f)
                : 1f - Mathf.SmoothStep(0, 1, (phase - .42f) / .58f);
            float roll = Mathf.SmoothStep(0, 1, Mathf.Clamp01((phase - .42f) / .09f)) *
                Mathf.SmoothStep(0, 1, Mathf.Clamp01((1 - phase) / .09f));
            for (int i = 0; i < hands.Length; i++)
            {
                float side = i == 0 ? -1 : 1;
                hands[i].localPosition = new Vector3(side * .17f, -.03f, (travel - .5f) * .16f);
                hands[i].localRotation = Quaternion.Euler(0, side * 80 * roll, 0);
            }
        }
    }
}
