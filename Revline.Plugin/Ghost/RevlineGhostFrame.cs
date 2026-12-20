using UnityEngine;

namespace Revline.Plugin.Ghost
{
    internal sealed class RevlineGhostFrame
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Velocity;
        public Vector3 AngularVelocity;
        public float ThrottleAxis;
        public float SteerAxis;
        public bool HornHeld;
        public bool PowerSliding;
        public float PowerSlideBoostCharge;
        public bool PowerSlideBoostReady;
        public int ExhaustFireLevel;
        public bool FlameActive;
        public float DriftVisualYaw;
        public float DriftVisualTilt;
        public bool JumpAnimationActive;
        public bool SpraypaintActive;
        public bool BrakeActive;
        public float RevCharge;
        public bool RevRevving;
        public bool RevOvercharged;
        public byte JumpAnimationSerial;
        public byte JumpAnimationSetIndex;
    }
}