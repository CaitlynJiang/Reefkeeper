using System;
using System.Threading.Tasks;
using UnityEngine;
using Reefkeeper;
using Object = UnityEngine.Object;

public static class CheckCollisionAudio
{
    public static async Task<string> Main()
    {
        if (!Application.isPlaying) throw new Exception("Play Mode required");
        for (int variant = 0; variant < 2; variant++)
        {
            var player = new GameObject("Temporary collision audio check");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                player.transform.position = new Vector3(0, -50, 0);
                wall.transform.position = new Vector3(0, -50, .65f);
                wall.transform.localScale = new Vector3(4, 4, .1f);
                var controller = player.AddComponent<CharacterController>();
                controller.radius = .2f; controller.height = .4f; controller.skinWidth = .01f;
                var cameraObject = new GameObject("Temporary view");
                cameraObject.transform.SetParent(player.transform, false);
                var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
                Action<Vector3, float> move;
                Func<Vector3> velocity;
                if (variant == 0)
                {
                    var motor = player.AddComponent<ReefXRSwim>(); motor.Automated = true; motor.view = camera;
                    move = motor.MovePropelled; velocity = () => motor.Velocity;
                }
                else
                {
                    var motor = player.AddComponent<DiveMotor>(); motor.Automated = true; motor.view = camera;
                    move = motor.MovePropelled; velocity = () => motor.Velocity;
                }
                var feedback = player.GetComponent<ReefCollisionAudio>();
                if (!feedback.clip || Mathf.Abs(feedback.clip.length - .43f) > .02f) throw new Exception("Clip import failed");
                player.GetComponent<AudioSource>().mute = true;
                Physics.SyncTransforms();
                for (int i = 0; i < 12; i++) move(Vector3.forward * 2, .05f);
                if (feedback.PlayedCount != 1) throw new Exception("Expected one real collision cue, got " + feedback.PlayedCount);
                if (velocity().z > .01f) throw new Exception("Collision response changed");
                // Sustained pressure beyond cooldown must not repeat the sound.
                for (int i = 0; i < 10; i++) { await Task.Delay(100); move(Vector3.forward * 2, .05f); }
                if (feedback.PlayedCount != 1) throw new Exception("Wall contact repeats cue");
                await Task.Delay(300);
                move(Vector3.back * 2, .05f);
                feedback.Contact(Vector3.right * 2, Vector3.back);
                if (feedback.PlayedCount != 1) throw new Exception("Tangential movement makes impact cue");
                await Task.Delay(300);
                move(Vector3.back * 2, .05f);
                feedback.Contact(Vector3.forward * .1f, Vector3.back);
                if (feedback.PlayedCount != 1) throw new Exception("Tiny movement makes impact cue");
                await Task.Delay(300);
                controller.enabled = false; player.transform.position = new Vector3(0, -50, 0); controller.enabled = true;
                Physics.SyncTransforms();
                move(Vector3.back * 2, .05f);
                for (int i = 0; i < 12; i++) move(Vector3.forward * 2, .05f);
                if (feedback.PlayedCount != 2) throw new Exception("Separate collision did not rearm");
            }
            finally { Object.DestroyImmediate(player); Object.DestroyImmediate(wall); }
        }
        return "PASS: XR and desktop real wall hits play once; continuous contact, tangential and tiny movements stay silent; separate impact rearms; collision response preserved; 0.43s clip imported.";
    }
}
