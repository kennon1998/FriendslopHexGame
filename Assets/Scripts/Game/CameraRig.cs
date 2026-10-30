using UnityEngine;
using UnityEngine.InputSystem;

namespace FriendslopHexGame.Game
{
    /// <summary>
    /// Orbit camera around the board centre: right-drag (or Q/E) turns, scroll zooms, and it can drift on its own for the menu.
    /// Each player has a seat at one of the six table sides; Space eases the view back to it.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public float Yaw = 0f, Pitch = 58f, Distance = 13f;
        public bool AutoSpin;
        public bool LockInput;
        Camera cam;

        // Seat view: a tall player sitting at one side of the hexagon (yaw 0 faces the side toward -Z), eye about
        // 10 units above the table and just behind its edge, looking down over the whole board. Tested at 40° vertical FOV.
        const float SeatPitch = 27f, SeatDistanceStandard = 16f, SeatDistanceExtended = 18.5f, ReturnSpeed = 8f;   // seated: board plus the players across the table
        /// <summary>How far the look-at point sits toward the player, so the board clears the card hand at the bottom.</summary>
        const float SeatFocusTowardPlayer = 0.4f, SeatFocusHeight = 1.4f;
        const float TopDownPitch = 90f, TopDownDistanceStandard = 26f, TopDownDistanceExtended = 31f, TopDownFocusTowardPlayer = 1.5f;
        /// <summary>The point the camera orbits and looks at.</summary>
        public Vector3 Focus;
        static readonly int[][] SeatSides =
        {
            new[] { 0 }, new[] { 0, 3 }, new[] { 0, 2, 4 }, new[] { 0, 1, 3, 4 }, new[] { 0, 1, 2, 3, 4 }, new[] { 0, 1, 2, 3, 4, 5 },
        };
        float seatYaw, seatPitch, seatDistance;
        bool hasSeat, returning;
        bool extendedSeat, appliedTopDown;

        /// <summary>Table side (0-5) for a player seat, spreading the players evenly around the hexagon.</summary>
        public static int SeatSide(int seat, int players)
        {
            var sides = SeatSides[Mathf.Clamp(players, 1, SeatSides.Length) - 1];
            return sides[Mathf.Clamp(seat, 0, sides.Length - 1)];
        }

        /// <summary>Puts the camera at this player's side of the table and remembers it for Space.</summary>
        public void SetSeat(int seat, int players, bool extendedBoard)
        {
            seatYaw = 60f * SeatSide(seat, players);
            extendedSeat = extendedBoard;
            hasSeat = true;
            ApplyView();
        }

        void ApplyView()
        {
            appliedTopDown = GameSettings.TopDownView;
            seatPitch = appliedTopDown ? TopDownPitch : SeatPitch;
            seatDistance = appliedTopDown ? (extendedSeat ? TopDownDistanceExtended : TopDownDistanceStandard) : (extendedSeat ? SeatDistanceExtended : SeatDistanceStandard);
            returning = false;
            Focus = Quaternion.Euler(0, seatYaw, 0) * (appliedTopDown ? new Vector3(0, 0, -TopDownFocusTowardPlayer) : new Vector3(0, SeatFocusHeight, -SeatFocusTowardPlayer));
            Yaw = seatYaw;
            Pitch = seatPitch;
            Distance = seatDistance;
        }

        /// <summary>Eases back to the player's seat (Space does the same).</summary>
        public void ReturnToSeat() => returning = hasSeat;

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
            cam.backgroundColor = new Color(0.07f, 0.06f, 0.06f); // dark room around the table
            return rig;
        }

        public Camera Camera => cam != null ? cam : cam = GetComponent<Camera>();

        void LateUpdate()
        {
            if (hasSeat && appliedTopDown != GameSettings.TopDownView) ApplyView();
            var mouse = Mouse.current;
            var keys = Keyboard.current;
            if (AutoSpin) Yaw += 4f * Time.deltaTime;
            else if (!LockInput)
            {
                if (mouse != null && mouse.rightButton.isPressed)
                {
                    var d = mouse.delta.ReadValue();
                    Yaw += d.x * 0.25f * GameSettings.OrbitSensitivity;
                    if (!appliedTopDown) Pitch = Mathf.Clamp(Pitch - d.y * 0.25f * GameSettings.OrbitSensitivity * (GameSettings.InvertY ? -1 : 1), 25f, 89f);
                    returning = false;
                }
                if (keys != null)
                {
                    if (keys.qKey.isPressed || keys.eKey.isPressed) returning = false;
                    if (keys.qKey.isPressed) Yaw -= 70f * GameSettings.OrbitSensitivity * Time.deltaTime;
                    if (keys.eKey.isPressed) Yaw += 70f * GameSettings.OrbitSensitivity * Time.deltaTime;
                    if (keys.spaceKey.wasPressedThisFrame) ReturnToSeat();
                }
                if (mouse != null)
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f) Distance = Mathf.Clamp(Distance * Mathf.Pow(scroll > 0 ? 0.9f : 1.1f, GameSettings.ZoomSpeed), 5f, appliedTopDown ? 45f : 25f);
                }
                if (returning)
                {
                    float t = 1f - Mathf.Exp(-ReturnSpeed * Time.deltaTime);
                    Yaw = Mathf.LerpAngle(Yaw, seatYaw, t);
                    Pitch = Mathf.Lerp(Pitch, seatPitch, t);
                    Distance = Mathf.Lerp(Distance, seatDistance, t);
                    if (Mathf.Abs(Mathf.DeltaAngle(Yaw, seatYaw)) < 0.05f && Mathf.Abs(Pitch - seatPitch) < 0.05f && Mathf.Abs(Distance - seatDistance) < 0.01f)
                    {
                        Yaw = seatYaw; Pitch = seatPitch; Distance = seatDistance;
                        returning = false;
                    }
                }
            }
            if (hasSeat && appliedTopDown) Pitch = TopDownPitch;
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            transform.SetPositionAndRotation(Focus + rot * new Vector3(0, 0, -Distance), rot);
        }
    }
}
