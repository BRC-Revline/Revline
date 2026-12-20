namespace Revline.Common
{
    public enum EngineType
    {
        Speed,
        Acceleration,
        Balanced,
        Turning,
        Drift,
        Fusion
    }

    public enum DefaultEngineType
    {
        Speed,
        Acceleration,
        Balanced,
        Turning,
        Drift
    }

    public static class EngineTypeTuning
    {
        public static EngineType Current
        {
            get
            {
                if (PlayerData.Instance != null)
                    return PlayerData.Instance.EngineType;
                if (CarController.Config != null)
                    return ToEngineType(CarController.Config.DefaultEngine);
                return EngineType.Balanced;
            }
        }

        public static EngineType ToEngineType(DefaultEngineType engineType)
        {
            return (EngineType)engineType;
        }

        public static float AccelerationMultiplier
        {
            get
            {

                // ACCEL_CLASS_STAT_OFFSET
                // Speed 448/480
                // Acceleration 544/480
                // Turning 512/480
                // Drift 432/480
                // Balanced 480/480
                // Fusion 480/480

                switch (Current)
                {
                    case EngineType.Speed: return 0.933f;
                    case EngineType.Acceleration: return 1.133f;
                    case EngineType.Turning: return 1.067f;
                    case EngineType.Drift: return 0.9f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 1f;
                    default: return 1f;
                }
            }
        }

        public static float SpeedMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 1.02f;
                    case EngineType.Acceleration: return 0.992f;
                    case EngineType.Turning: return 0.95f;
                    case EngineType.Drift: return 0.985f;
                    case EngineType.Balanced: return 0.964f;
                    case EngineType.Fusion: return 1.02f;
                    default: return 1f;
                }
            }
        }

       
        public static float TurnMultiplier
        {
            get
            {
                // TURN_RATE_OFFSET normalized against Balanced 28
                // Speed 24/28
                // Acceleration 26/28
                // Turning 30/28
                // Drift 28/28
                // Balanced 28/28
                // Fusion 28.56/28
                switch (Current)
                {
                    case EngineType.Speed: return 0.8f;
                    case EngineType.Acceleration: return 0.929f;
                    case EngineType.Turning: return 1.071f;
                    case EngineType.Drift: return 1f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 1.02f;
                    default: return 1f;
                }
            }
        }

        public static float SteeringResponseMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 0.8f;
                    case EngineType.Acceleration: return 0.9f;
                    case EngineType.Turning: return 1.1f;
                    case EngineType.Drift: return 1f;
                    default: return 1f;
                }
            }
        }

        public static float UTurnResponseMultiplier
        {
            get
            {
                // TURN_INPUT_DELAY_OFFSET normalized against Balanced 5000
                // Speed 4000/5000
                // Acceleration 4500/5000
                // Turning 5500/5000
                // Drift 5250/5000
                // Balanced 5000/5000
                // Fusion 5000/5000
                // BACKWARD_TURN_RATE_OFFSET stays 48
                switch (Current)
                {
                    case EngineType.Speed: return 4000f / 5000f;
                    case EngineType.Acceleration: return 4500f / 5000f;
                    case EngineType.Turning: return 5500f / 5000f;
                    case EngineType.Drift: return 5250f / 5000f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 1f;
                    default: return 1f;
                }
            }
        }

        public static float DriftTurnMultiplier
        {
            get
            {
                // DRIFT_TURN_BASE_OFFSET normalized against Balanced 14
                // Speed 5/14
                // Acceleration 10/14
                // Turning 18/14
                // Drift 16.52/14
                // Balanced 14/14
                // Fusion 14.56/14
                switch (Current)
                {
                    case EngineType.Speed: return 0.357f;
                    case EngineType.Acceleration: return 0.714f;
                    case EngineType.Turning: return 1.286f;
                    case EngineType.Drift: return 1.18f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 1.04f;
                    default: return 1f;
                }
            }
        }

        public static float CTRDriftTurnBase
        {
            get
            {
                // DRIFT_TURN_BASE_OFFSET is 5/10/14/18
                switch (Current)
                {
                    case EngineType.Speed: return 5f;
                    case EngineType.Acceleration: return 10f;
                    case EngineType.Turning: return 18f;
                    case EngineType.Drift: return 16.5f;
                    case EngineType.Balanced: return 14f;
                    case EngineType.Fusion: return 14.5f;
                    default: return 14f;
                }
            }
        }

        // Reuse TURN_RATE_OFFSET ratios for drift steering response
        public static float DriftSteeringResponseMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 24f / 28f;
                    case EngineType.Acceleration: return 26f / 28f;
                    case EngineType.Turning: return 30f / 28f;
                    case EngineType.Drift: return 29f / 28f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 1f;
                    default: return 1f;
                }
            }
        }

        public static float SteeringSpeedLossMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 1.39f;
                    case EngineType.Acceleration: return 2.225f;
                    case EngineType.Turning: return 1.778f;
                    case EngineType.Drift: return 1.55f;
                    case EngineType.Balanced: return 1f;
                    case EngineType.Fusion: return 0.8f;
                    default: return 1f;
                }
            }
        }

        public static float CoastingFrictionMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 0.72f;
                    case EngineType.Acceleration: return 0.78f;
                    case EngineType.Turning: return 0.76f;
                    case EngineType.Drift: return 0.7f;
                    case EngineType.Balanced: return 0.68f;
                    default: return 1f;
                }
            }
        }

        private const float FrictionToDeceleration = 1000f / 13140f;

        public static float GroundBrakeDeceleration
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 300f * FrictionToDeceleration;
                    case EngineType.Acceleration: return 320f * FrictionToDeceleration;
                    case EngineType.Turning: return 340f * FrictionToDeceleration;
                    case EngineType.Drift: return 280f * FrictionToDeceleration;
                    default: return 320f * FrictionToDeceleration;
                }
            }
        }

        public static float ReserveGainMultiplier => Current == EngineType.Drift ? 1.01f : 1f;
        public static float PowerSlideSteerThresholdMultiplier => Current == EngineType.Drift ? 0.45f : 1f;

        // COLLISION_WEIGHT_OFFSET uses 8-bit fixed point
        // Speed 300/256
        // Balanced/Acceleration 256/256
        // Turning 200/256
        public static float CollisionWeightMultiplier
        {
            get
            {
                switch (Current)
                {
                    case EngineType.Speed: return 300f / 256f;
                    case EngineType.Turning: return 300f / 256f; // 200f / 256f
                    case EngineType.Drift: return 300f / 256f; // 228f / 256f
                    default: return 300f / 256f; // 1f
                }
            }
        }


    }

}
