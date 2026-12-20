using UnityEngine;

namespace CarJack.Common
{
    public class DrivableCar : MonoBehaviour
    {
        [HideInInspector]
        [SerializeField]
        private int Version = 0;
        public string InternalName = "";
        public float CounterSteerMultiplier = 0.1f;
        public float SlipMultiplier = 0.75f;
        public bool HasSurfaceAngleLimit = true;
        public float SurfaceAngleLimit = 60f;
        public float Deacceleration = 100f;
        public float DownForce = 0.5f;
        public AnimationCurve ReverseCurve;
        public float ReverseCurveMax = 50f;
        public float BrakeForce = 1000f;
        public float HandBrakeForce = 500f;
        public AnimationCurve SteerCurve;
        public float SteerCurveMax = 50f;
        public AnimationCurve SpeedCurve;
        public float SpeedCurveMax = 50f;
        public AnimationCurve TractionCurve;
        public float TractionCurveMax = 50f;
        public LayerMask GroundMask;
        public Transform CenterOfMass;
        public float AirControlStrength = 1f;
        public float AirControlTopSpeed = 2f;
        public float AirDeacceleration = 1f;
        public float AirAerodynamics = 0f;
        public float ExtraDistance = 0f;
        public float ExtraHeight = 0f;
        public float ExtraPitch = 0f;
    }

    public class CarWheel : MonoBehaviour
    {
        public float Damping = 0f;
        public float Strength = 0f;
        public float StartLength = 0f;
        public float MaxDistance = 0f;
        public float RestDistance = 0f;
        public GameObject Mesh;
        public float MeshRadius = 0.5f;
        public float RotationAcceleration = 100f;
        public float RotationDeacceleration = 1f;
        public float RotationMultiplier = 1f;
        public float Mass = 10f;
        public float Traction = 0.5f;
        public float SteerAngle = 45f;
        public float SteerSpeed = 5f;
        public float ReverseSpeed = 400f;
        public float Speed = 10f;
        public bool Throttle = false;
        public bool Steer = false;
        public bool HandBrake = false;
    }

    public abstract class CarSeat : MonoBehaviour
    {
        public bool PlayerVisible = true;
        public RuntimeAnimatorController controller;
    }

    public class CarDriverSeat : CarSeat
    {
        public int HonkLayerIndex = -1;
        public int ReverseLayerIndex = -1;
        public float ReverseAnimationLerp = 10f;
        public float HonkAnimationLerp = 20f;
        public float SteerAnimationLerp = 5f;
    }

    public class CarPassengerSeat : CarSeat
    {
        public int SeatIndex = 0;
    }

    public class CarResources : MonoBehaviour
    {
        public AudioClip[] CrashSFX;
    }

    public class Horn : MonoBehaviour
    {
        public float LerpSpeed = 5f;
    }

    public class EngineAudio : MonoBehaviour
    {
        public float MinimumSpeed = 0f;
        public float PitchLerp = 5f;
        public AnimationCurve PitchCurve;
        public float PitchCurveMax = 100f;
        public float AddPitch = 1f;
    }

    public class EngineRestingAudio : MonoBehaviour
    {
        public float MaximumSpeed = 1f;
    }

    public class TyreAudio : MonoBehaviour
    {
        public float LerpSpeed = 5f;
    }

    public class ScrapeAudio : MonoBehaviour
    {
        public float SpeedMultiplier = 0.1f;
        public float MinimumSpeed = 5f;
        public float LerpSpeed = 10f;
    }

    public class OneShotAudioSource : MonoBehaviour
    {
    }

    public class CarAudioSource : MonoBehaviour
    {
        public enum AudioTypes
        {
            Master = 0,
            Music = 4,
            SFX = 1,
            UI = 2,
            Gameplay = 3,
            Voices = 5,
            Ambience = 6
        }

        public AudioTypes AudioType = AudioTypes.Gameplay;
    }
}

namespace CarJack.Common.Runtime
{
    public class CarAudioLOD : MonoBehaviour
    {
    }
}

namespace CarJack.Common.WhipRemix
{
    public class RecolorableCar : MonoBehaviour
    {
        public Material[] RecolorableMaterials;
    }
}
