using UnityEngine;

namespace Revline.TrackToolbox
{
    [AddComponentMenu("Revline/Boost Pad")]
    public sealed class RevlineBoostPad : RevlineTrackMarker
    {
        public const float DefaultBoostReserveSeconds = 0.96f;
        public const float DefaultTurboReserveSeconds = 2.08f;
        public const float DefaultTurboSpeedBonus = 65f;
        public const float MinimumTurboSpeedBonus = 40f;
        public const float MaximumTurboSpeedBonus = 90f;

        public RevlineBoostPadType Type = RevlineBoostPadType.Boost;
        [Tooltip("Seconds of boost reserves this boost pad awards. Set to 0 to use the default, which is 0.96s.")]
        [Min(0f)]
        public float BoostReserveSeconds = DefaultBoostReserveSeconds;
        [Tooltip("Seconds of boost reserves this turbo pad awards. Set to 0 to use the default, which is 2.08s.")]
        [Min(0f)]
        public float TurboReserveSeconds = DefaultTurboReserveSeconds;
        [Tooltip("How much faster than normal top speed this pad will launch karts. +65% is default.")]
        [Range(MinimumTurboSpeedBonus, MaximumTurboSpeedBonus)]
        public float TurboSpeedBonus = DefaultTurboSpeedBonus;
    }
}
