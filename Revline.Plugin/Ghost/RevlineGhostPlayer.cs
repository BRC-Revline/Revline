using Revline.Common;
using Revline.Common.WhipRemix;
using Revline.Plugin;
using Revline.Revette;
using Reptile;
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Revline.Plugin.Ghost
{
    internal sealed class RevlineGhostPlayer
    {
        private const float GhostAlpha = 0.5f;
        private static readonly int ColorPropertyId = Shader.PropertyToID("_Color");
        private static readonly int TintColorPropertyId = Shader.PropertyToID("_TintColor");
        private static readonly int BaseColorPropertyId = Shader.PropertyToID("_BaseColor");
        private static readonly int MainTexPropertyId = Shader.PropertyToID("_MainTex");
        private static readonly int EmissionPropertyId = Shader.PropertyToID("_Emission");
        private static readonly int BlendSrcPropertyId = Shader.PropertyToID("_BlendSrc");
        private static readonly int BlendDstPropertyId = Shader.PropertyToID("_BlendDst");
        private static readonly int ZWritePropertyId = Shader.PropertyToID("_ZWrite");
        private static readonly int GhostAlphaPropertyId = Shader.PropertyToID("_GhostAlpha");

        private RevlineGhost _ghost;
        private DrivableCar _ghostCar;
        private int _frameIndex;
        private int _raceStartFrameIndex = -1;
        private byte _lastJumpAnimationSerial;
        private bool _hasJumpAnimationSerial;

        public bool Active { get; private set; }
        public bool HasSynchronizedCountdown { get; private set; }
        public Vector3? GhostWorldPosition => Active && _ghostCar != null ? _ghostCar.transform.position : (Vector3?)null;
        public FavoriteColor GhostColor => _ghost != null ? _ghost.PlayerIconColor : FavoriteColor.Red;
        public Characters GhostCharacter => ResolveGhostCharacter();

        public void Begin(RevlineGhost ghost, float countdownDuration)
        {
            End();
            if (ghost == null || ghost.Frames.Count == 0)
                return;

            _ghost = ghost;
            _frameIndex = 0;
            HasSynchronizedCountdown = ghost.Version >= 5;
            if (ghost.Version >= 6 && ghost.RaceStartFrameIndex >= 0)
                _raceStartFrameIndex = Mathf.Clamp(ghost.RaceStartFrameIndex, 0, ghost.Frames.Count);
            else if (ghost.Version >= 5)
                _raceStartFrameIndex = Mathf.Clamp(Mathf.RoundToInt(countdownDuration / Mathf.Max(Time.fixedDeltaTime, 0.0001f)), 0, ghost.Frames.Count);
            else
                _raceStartFrameIndex = 0;
            try
            {
                _ghostCar = SpawnGhostCar(ghost);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Revline] Failed to spawn ghost kart.\n{e}");
                _ghostCar = null;
            }
            Active = _ghostCar != null;
            if (!Active)
                Debug.LogWarning("[Revline] Ghost was selected but could not be spawned.");
        }

        public void TickCountdown()
        {
            if (!Active || !HasSynchronizedCountdown || _frameIndex >= _raceStartFrameIndex)
                return;
            TickFrame();
        }

        public void SynchronizeRaceStart()
        {
            if (!Active)
                return;
            _frameIndex = Mathf.Clamp(_raceStartFrameIndex, 0, _ghost != null ? _ghost.Frames.Count : 0);
            _hasJumpAnimationSerial = false;
        }

        public void Tick()
        {
            TickFrame();
        }

        private void TickFrame()
        {
            if (!Active || _ghostCar == null || _ghostCar.Rigidbody == null)
                return;

            if (_frameIndex >= _ghost.Frames.Count)
            {
                End();
                return;
            }

            var frame = _ghost.Frames[_frameIndex];
            _ghostCar.Rigidbody.MovePosition(frame.Position);
            _ghostCar.Rigidbody.MoveRotation(frame.Rotation);
            _ghostCar.SetNetworkMotion(frame.Velocity, frame.AngularVelocity);
            _ghostCar.SetNetworkVisualState(
                frame.PowerSliding,
                frame.PowerSlideBoostCharge,
                frame.PowerSlideBoostReady,
                frame.ExhaustFireLevel,
                frame.FlameActive,
                frame.DriftVisualYaw,
                frame.DriftVisualTilt,
                frame.JumpAnimationActive,
                frame.SpraypaintActive);
            if (_ghost.Version >= 10)
            {
                if (_hasJumpAnimationSerial && frame.JumpAnimationSerial != _lastJumpAnimationSerial && _ghostCar.DriverSeat != null)
                    _ghostCar.DriverSeat.BeginJumpAnimation(frame.JumpAnimationSetIndex);
                _lastJumpAnimationSerial = frame.JumpAnimationSerial;
                _hasJumpAnimationSerial = true;
            }
            _ghostCar.SetNetworkBrakeActive(frame.BrakeActive);
            _ghostCar.SetTimeTrialRevState(frame.RevCharge, frame.RevRevving, frame.RevOvercharged);
            _ghostCar.ThrottleAxis = frame.ThrottleAxis;
            _ghostCar.SteerAxis = frame.SteerAxis;
            _ghostCar.SetNetworkHornHeld(frame.HornHeld);
            _frameIndex++;
        }

        public void End()
        {
            Active = false;
            HasSynchronizedCountdown = false;
            _ghost = null;
            _frameIndex = 0;
            _raceStartFrameIndex = -1;
            _hasJumpAnimationSerial = false;
            if (_ghostCar != null)
            {
                Object.Destroy(_ghostCar.gameObject);
                _ghostCar = null;
            }
        }

        private static DrivableCar SpawnGhostCar(RevlineGhost ghost)
        {
            var entry = ResolveCarEntry(ghost.CarInternalName);
            if (entry == null || entry.Prefab == null)
            {
                Debug.LogWarning("[Revline] No kart entry could be resolved for ghost playback.");
                return null;
            }

            var firstFrame = ghost.Frames[0];
            var carObject = RevlineCarFactory.Instantiate(entry);
            carObject.transform.SetPositionAndRotation(firstFrame.Position, firstFrame.Rotation);

            var car = carObject.GetComponent<DrivableCar>();
            if (car == null)
            {
                Debug.LogWarning("[Revline] Ghost kart prefab did not contain a DrivableCar component.");
                Object.Destroy(carObject);
                return null;
            }

            car.Initialize();
            if (car.Rigidbody != null)
                car.Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            car.TimeTrialControlLocked = true;
            var recolorableCar = carObject.GetComponentInChildren<RecolorableCar>(true);
            if (recolorableCar != null)
                recolorableCar.ApplyExplicitFavoriteColor(ghost.PlayerIconColor);

            try
            {
                var driver = SpawnGhostDriver(ghost, car.transform);
                if (driver != null)
                {
                    car.EnterCar(driver);
                    var driverVisual = car.DriverSeat != null ? car.DriverSeat.GetComponentInChildren<CharacterVisual>(true) : null;
                    if (driverVisual != null)
                        RevetteCharacter.KeepLoaded(driverVisual.gameObject, driver.character);
                    RemoveGhostDriver(driver);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Revline] Ghost driver could not be seated; the kart will still play back without a rider.\n{e}");
            }

            car.SetNetworkTransformControlled(true);
            DisableCollisions(carObject);
            MuteAudio(carObject);
            ApplyGhostTranslucency(carObject, car);
            return car;
        }

        private static CarEntry ResolveCarEntry(string internalName)
        {
            if (!string.IsNullOrEmpty(internalName) && CarDatabase.CarByInternalName != null &&
                CarDatabase.CarByInternalName.TryGetValue(internalName, out var exact))
                return exact;
            return CarDatabase.PreferredRevKartEntry ?? CarDatabase.CanonicalRevKartEntry;
        }

        private Characters ResolveGhostCharacter()
        {
            return _ghost != null ? ResolveGhostCharacter(_ghost) : RevetteCharacter.Get();
        }

        private static Characters ResolveGhostCharacter(RevlineGhost ghost)
        {
            if (ghost.Character > (int)Characters.MAX && ghost.CharacterGuid != Guid.Empty)
                return RevlineCrewBoomSupport.TryGetCharacter(ghost.CharacterGuid, out var crewBoomCharacter) ? (Characters)crewBoomCharacter : RevetteCharacter.Get();
            if (ghost.Character >= 0 && ghost.Character <= (int)Characters.MAX)
                return (Characters)ghost.Character;
            return RevetteCharacter.Get();
        }

        private static Player SpawnGhostDriver(RevlineGhost ghost, Transform spawnTransform)
        {
            var worldHandler = WorldHandler.instance;
            if (worldHandler == null)
                return null;

            var character = ResolveGhostCharacter(ghost);
            var outfit = 0;
            if (ghost.Character > (int)Characters.MAX && ghost.CharacterGuid != Guid.Empty)
            {
                if (RevlineCrewBoomSupport.TryGetCharacter(ghost.CharacterGuid, out var crewBoomCharacter))
                    outfit = ghost.Outfit >= 0 ? ghost.Outfit : 0;
                else
                    outfit = 0;
            }
            else if (ghost.Character >= 0 && ghost.Character <= (int)Characters.MAX)
            {
                outfit = ghost.Outfit >= 0 ? ghost.Outfit : 0;
            }

            Player driver;
            try
            {
                driver = worldHandler.SetupAIPlayerAt(spawnTransform, character, PlayerType.NONE, outfit, MoveStyle.ON_FOOT);
            }
            catch (Exception)
            {
                character = RevetteCharacter.Get();
                try
                {
                    driver = worldHandler.SetupAIPlayerAt(spawnTransform, character, PlayerType.NONE, 0, MoveStyle.ON_FOOT);
                }
                catch (Exception)
                {
                    return null;
                }
            }
            if (driver != null)
                RevetteCharacter.WaitForLoad(driver, character);
            return driver;
        }

        private static void RemoveGhostDriver(Player driver)
        {
            var worldHandler = WorldHandler.instance;
            if (worldHandler != null && worldHandler.SceneObjectsRegister != null && worldHandler.SceneObjectsRegister.players != null)
                worldHandler.SceneObjectsRegister.players.Remove(driver);
            Object.Destroy(driver.gameObject);
        }

        private static void DisableCollisions(GameObject carObject)
        {
            foreach (var collider in carObject.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
        }

        private static void MuteAudio(GameObject carObject)
        {
            foreach (var carAudioSource in carObject.GetComponentsInChildren<CarAudioSource>(true))
                carAudioSource.AlwaysMuted = true;
            foreach (var audioSource in carObject.GetComponentsInChildren<AudioSource>(true))
                audioSource.mute = true;
        }

        // Ghost Transparency Effect
        private static void ApplyGhostTranslucency(GameObject carObject, DrivableCar car)
        {
            var driverSeatTransform = car != null && car.DriverSeat != null ? car.DriverSeat.transform : null;
            var characterShader = RevlineGhostShaders.CharacterShader;
            var environmentShader = RevlineGhostShaders.EnvironmentShader;

            foreach (var renderer in carObject.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is TrailRenderer || renderer is ParticleSystemRenderer)
                    continue;
                if (string.Equals(renderer.gameObject.name, "boostMesh", StringComparison.OrdinalIgnoreCase))
                    continue;

                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var isDriver = driverSeatTransform != null && renderer.transform.IsChildOf(driverSeatTransform);
                var forcedShader = isDriver ? characterShader : environmentShader;

                var sourceMaterials = renderer.sharedMaterials;
                if (forcedShader != null)
                {
                    var newMaterials = new Material[sourceMaterials.Length];
                    for (var i = 0; i < sourceMaterials.Length; i++)
                    {
                        var matchingShader = RevlineGhostShaders.GetMatchingGhostShader(sourceMaterials[i]);
                        newMaterials[i] = matchingShader != null
                            ? CreateMatchingGhostMaterial(sourceMaterials[i], matchingShader)
                            : CreateForcedGhostMaterial(sourceMaterials[i], forcedShader);
                    }
                    renderer.materials = newMaterials;
                }
                else
                {
                    var materials = renderer.materials;
                    foreach (var material in materials)
                        MakeMaterialTranslucent(material);
                }
            }
        }

        private static Material CreateMatchingGhostMaterial(Material source, Shader shader)
        {
            var material = new Material(source);
            material.shader = shader;
            material.SetFloat(GhostAlphaPropertyId, GhostAlpha);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        private static Material CreateForcedGhostMaterial(Material source, Shader shader)
        {
            var material = new Material(shader);

            if (source != null)
            {
                if (source.HasProperty(MainTexPropertyId) && material.HasProperty(MainTexPropertyId))
                {
                    var mainTexture = source.GetTexture(MainTexPropertyId);
                    if (mainTexture != null)
                    {
                        material.SetTexture(MainTexPropertyId, mainTexture);
                        material.SetTextureScale(MainTexPropertyId, source.GetTextureScale(MainTexPropertyId));
                        material.SetTextureOffset(MainTexPropertyId, source.GetTextureOffset(MainTexPropertyId));
                    }
                }
                if (source.HasProperty(EmissionPropertyId) && material.HasProperty(EmissionPropertyId))
                {
                    var emissionTexture = source.GetTexture(EmissionPropertyId);
                    if (emissionTexture != null)
                        material.SetTexture(EmissionPropertyId, emissionTexture);
                }
            }

            var color = Color.white;
            if (source != null && source.HasProperty(ColorPropertyId))
                color = source.GetColor(ColorPropertyId);
            color.a = GhostAlpha;
            if (material.HasProperty(ColorPropertyId))
                material.SetColor(ColorPropertyId, color);

            if (material.HasProperty(BlendSrcPropertyId))
                material.SetFloat(BlendSrcPropertyId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty(BlendDstPropertyId))
                material.SetFloat(BlendDstPropertyId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty(ZWritePropertyId))
                material.SetFloat(ZWritePropertyId, 0f);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        private static void MakeMaterialTranslucent(Material material)
        {
            if (material.HasProperty(ColorPropertyId))
            {
                var color = material.GetColor(ColorPropertyId);
                color.a *= GhostAlpha;
                material.SetColor(ColorPropertyId, color);
            }
            if (material.HasProperty(TintColorPropertyId))
            {
                var color = material.GetColor(TintColorPropertyId);
                color.a *= GhostAlpha;
                material.SetColor(TintColorPropertyId, color);
            }
            if (material.HasProperty(BaseColorPropertyId))
            {
                var color = material.GetColor(BaseColorPropertyId);
                color.a *= GhostAlpha;
                material.SetColor(BaseColorPropertyId, color);
            }

            if (material.HasProperty(BlendSrcPropertyId))
                material.SetFloat(BlendSrcPropertyId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty(BlendDstPropertyId))
                material.SetFloat(BlendDstPropertyId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty(ZWritePropertyId))
                material.SetFloat(ZWritePropertyId, 0f);
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

    }
}
