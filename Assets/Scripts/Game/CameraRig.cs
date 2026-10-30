using UnityEngine;
using UnityEngine.InputSystem;

namespace FriendslopHexGame.Game
{
    /// <summary>Orbit camera around the board centre: right-drag (or Q/E) turns, scroll zooms, and it can drift on its own for the menu.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public float Yaw = 0f, Pitch = 58f, Distance = 13f;
        public bool AutoSpin;
        public bool LockInput;
        Camera cam;

        public static CameraRig Ensure()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = go.AddComponent<Camera>();
            }
            var rig = cam.GetComponent<CameraRig>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig>();
            rig.cam = cam;
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.30f, 0.38f);
            return rig;
        }

        public Camera Camera => cam != null ? cam : cam = GetComponent<Camera>();

        void LateUpdate()
        {
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (AutoSpin) Yaw += 4f * Time.deltaTime;
            else if (!LockInput)
            {
                if (mouse != null && mouse.rightButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    Yaw += d.x * 0.25f;
                    Pitch = Mathf.Clamp(Pitch - d.y * 0.25f, 25f, 89f);
                }
                if (keys != null)
                {
                    if (keys.qKey.isPressed) Yaw -= 70f * Time.deltaTime;
                    if (keys.eKey.isPressed) Yaw += 70f * Time.deltaTime;
                }
                if (mouse != null)
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f) Distance = Mathf.Clamp(Distance * (scroll > 0 ? 0.9f : 1.1f), 5f, 25f);
                }
            }
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.SetPositionAndRotation(rot * new Vector3(0, 0, -Distance), rot);
        }
    }
}
