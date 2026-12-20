#if PLUGIN
using DG.Tweening;
using Rewired;
#endif
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Video;
using UnityEngine.SceneManagement;

namespace Revline.Common
{
    public partial class DrivableCar : MonoBehaviour
    {
        private Reptile.Player GetDriverPlayer()
        {
            var player = DriverSeat != null ? DriverSeat.Player : null;
            if (player == null && WorldHandler.instance != null)
                player = WorldHandler.instance.GetCurrentPlayer();
            return player;
        }

        private static bool IsUsableAudioSource(AudioSource source)
        {
            return source != null && source.enabled && source.gameObject != null && source.gameObject.activeInHierarchy;
        }

        private static FieldInfo FindPlayerField(Type playerType, string fieldName)
        {
            while (playerType != null)
            {
                var field = playerType.GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null)
                    return field;
                playerType = playerType.BaseType;
            }
            return null;
        }

        private static PropertyInfo FindPlayerProperty(Type playerType, string propertyName)
        {
            while (playerType != null)
            {
                var property = playerType.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (property != null)
                    return property;
                playerType = playerType.BaseType;
            }
            return null;
        }

        private static void CachePlayerReflection(Type playerType)
        {
            if (_cachedPlayerReflectionType == playerType)
                return;

            _cachedPlayerReflectionType = playerType;
            _cachedPlayerOneShotAudioSourceField = FindPlayerField(playerType, "playerOneShotAudioSource");
            _cachedPlayerOneShotAudioSourceProperty = FindPlayerProperty(playerType, "playerOneShotAudioSource");
            var bindings = new List<VoiceMethodBinding>();
            var methods = playerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var method in methods)
            {
                if (method.Name != "PlayVoice")
                    continue;

                var parameters = method.GetParameters();
                var compatible = true;
                var hasClip = false;
                var requiresAudioSource = false;
                var score = 0;
                foreach (var parameter in parameters)
                {
                    var parameterType = parameter.ParameterType;
                    if (parameterType.IsByRef)
                        parameterType = parameterType.GetElementType();

                    if (parameterType == typeof(AudioClipID))
                    {
                        hasClip = true;
                        score += 8;
                    }
                    else if (parameterType == typeof(VoicePriority))
                    {
                        score += 4;
                    }
                    else if (typeof(AudioSource).IsAssignableFrom(parameterType))
                    {
                        requiresAudioSource = !parameter.IsOptional;
                        score += 3;
                    }
                    else if (parameterType == typeof(bool))
                    {
                        score += 1;
                    }
                    else if (!parameter.IsOptional)
                    {
                        compatible = false;
                        break;
                    }
                }

                if (compatible && hasClip)
                {
                    bindings.Add(new VoiceMethodBinding
                    {
                        Method = method,
                        Parameters = parameters,
                        Score = score,
                        RequiresAudioSource = requiresAudioSource
                    });
                }

            }
            bindings.Sort((left, right) =>
            {
                var sourceComparison = right.RequiresAudioSource.CompareTo(left.RequiresAudioSource);
                return sourceComparison != 0 ? sourceComparison : right.Score.CompareTo(left.Score);
            });
            _cachedPlayVoiceBindings = bindings.ToArray();

        }

        // BRC audiosource
        private AudioSource ResolvePlayerAudioSource(Reptile.Player player)
        {
            if (player == null)
                return null;

            CachePlayerReflection(player.GetType());
            object sourceObject = null;
            try
            {
                if (_cachedPlayerOneShotAudioSourceField != null)
                    sourceObject = _cachedPlayerOneShotAudioSourceField.GetValue(player);
                else if (_cachedPlayerOneShotAudioSourceProperty != null)
                    sourceObject = _cachedPlayerOneShotAudioSourceProperty.GetValue(player, null);
            }
            catch
            {
                sourceObject = null;
            }

            var source = sourceObject as AudioSource;
            return IsUsableAudioSource(source) ? source : null;
        }

        private AudioSource ResolveDriverAudioSource(Reptile.Player player)
        {
            if (IsUsableAudioSource(_driverAudioSource))
                return _driverAudioSource;
            return ResolvePlayerAudioSource(player);
        }

        private AudioSource ResolveDriverVoiceAudioSource(Reptile.Player player)
        {
            if (!IsUsableAudioSource(_revlineDriverVoiceSource))
            {
                _revlineDriverVoiceSource = gameObject.AddComponent<AudioSource>();
                _revlineDriverVoiceSource.playOnAwake = false;
                _revlineDriverVoiceSource.loop = false;
                _revlineDriverVoiceSource.spatialBlend = 0f;
                _revlineDriverVoiceSource.volume = 1f;
                _revlineDriverVoiceSource.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            }
            return _revlineDriverVoiceSource;
        }


        private void PlayDriverSfx(AudioClipID clip)
        {
            var player = GetDriverPlayer();
            if (player == null || player.audioManager == null)
                return;

            var source = ResolveDriverAudioSource(player);
            if (source != null)
                player.audioManager.PlaySfxGameplay(SfxCollectionID.GenericMovementSfx, clip, source, 0f);
            else
                player.audioManager.PlaySfxGameplay(SfxCollectionID.GenericMovementSfx, clip, 0f);
        }

        public void PlayPickupSfx(SfxCollectionID collection, AudioClipID clip)
        {
            var player = GetDriverPlayer();
            if (player == null || player.audioManager == null)
                return;

            var source = ResolveDriverAudioSource(player);
            if (source != null)
                player.audioManager.PlaySfxGameplay(collection, clip, source, 0f);
            else
                player.audioManager.PlaySfxGameplay(collection, clip, 0f);
        }

        private bool TryPlayDriverVoice(AudioClipID clip, VoicePriority priority, bool voiceFlag = false)
        {
            if (!CanPlayDriverVoice(clip))
                return false;
            if (!PlayDriverVoiceInternal(clip, priority, false))
                return false;

            CommitDriverVoiceCooldown(clip);
            OnDriverVoicePlayed?.Invoke(this, clip, priority);
            return true;
        }

        public bool PlayNetworkDriverVoice(AudioClipID clip, VoicePriority priority)
        {
            if (!CanPlayDriverVoice(clip))
                return false;
            if (!PlayDriverVoiceInternal(clip, priority, true))
                return false;

            CommitDriverVoiceCooldown(clip);
            return true;
        }

        private bool CanPlayDriverVoice(AudioClipID clip)
        {
            var frequency = CarController.Config != null ? CarController.Config.VoiceFrequency : VoiceFrequency.Normal;
            if (frequency == VoiceFrequency.Off)
                return false;
            return clip != AudioClipID.VoiceBoostTrick || _boostVoiceCooldown <= 0f;
        }

        private void CommitDriverVoiceCooldown(AudioClipID clip)
        {
            if (clip != AudioClipID.VoiceBoostTrick)
                return;
            var frequency = CarController.Config != null ? CarController.Config.VoiceFrequency : VoiceFrequency.Normal;
            if (frequency == VoiceFrequency.MuchMore)
                _boostVoiceCooldown = BoostVoiceCooldownDuration;
            else if (frequency == VoiceFrequency.More)
                _boostVoiceCooldown = MoreVoiceCooldownDuration;
            else if (frequency == VoiceFrequency.Less)
                _boostVoiceCooldown = LessVoiceCooldownDuration;
            else
                _boostVoiceCooldown = NormalVoiceCooldownDuration;
        }

        private bool PlayDriverVoiceInternal(AudioClipID clip, VoicePriority priority, bool spatialized)
        {
            var player = spatialized ? DriverSeat?.Player : GetDriverPlayer();
            if (player == null || player.audioManager == null)
                return false;

            var source = ResolveDriverVoiceAudioSource(player);
            if (source == null)
                return false;

            source.spatialBlend = spatialized ? 1f : 0f;
            source.dopplerLevel = 0f;
            var voiceVolume = 1.5f;
            source.volume = voiceVolume;
            if (spatialized)
            {
                source.rolloffMode = AudioRolloffMode.Linear;
                source.minDistance = 3f;
                source.maxDistance = 55f;
            }

            try
            {
                player.audioManager.PlayVoice(ref player.currentVoicePriority, player.character, clip, source, priority);
                source.volume = voiceVolume;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void PlayBoostVoice()
        {
            TryPlayDriverVoice(AudioClipID.VoiceBoostTrick, VoicePriority.BOOST_TRICK);
        }

        private void PlayFallVoice()
        {
            var player = GetDriverPlayer();
            if (player != null)
                player.currentVoicePriority = default(VoicePriority);
            TryPlayDriverVoice(AudioClipID.VoiceDieFall, VoicePriority.DIE);
        }

        private void PlayMissedPowerSlideSfx(int step)
        {
            PlayRevlineSfx("driftmeterfail" + Mathf.Clamp(step, 1, 3), 1.75f);
        }

        private AudioSource CreateRevlineSfxSource(string name, bool loop)
        {
            var sourceObject = new GameObject(name);
            sourceObject.transform.SetParent(Chassis != null ? Chassis.transform : transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.volume = 1f;

            source.outputAudioMixerGroup = Core.Instance.AudioManager.mixerGroups[(int)CarAudioSource.AudioTypes.SFX];
            return source;

        }


        private void CreateRevlineSfxSources()
        {
            if (_revlineSfxSource == null)
                _revlineSfxSource = CreateRevlineSfxSource("Revline SFX", false);
            if (_revlineCollisionSource == null)
            {
                _revlineCollisionSource = CreateRevlineSfxSource("Revline Collision SFX", false);
                _revlineCollisionSource.spatialBlend = 1f;
                _revlineCollisionSource.rolloffMode = AudioRolloffMode.Linear;
                _revlineCollisionSource.minDistance = 3f;
                _revlineCollisionSource.maxDistance = 45f;
                _revlineCollisionSource.dopplerLevel = 0f;
            }
            if (_revlineBoostPadSource == null)
                _revlineBoostPadSource = CreateRevlineSfxSource("Revline Boost Pad SFX", false);
            if (_revlineBoostSweetenerSource == null)
                _revlineBoostSweetenerSource = CreateRevlineSfxSource("Revline Boost Sweetener SFX", false);
            if (_revlineLoopSource == null)
                _revlineLoopSource = CreateRevlineSfxSource("Revline Loop SFX", true);
            if (_revlineNetworkSfxSource == null)
            {
                _revlineNetworkSfxSource = CreateRevlineSfxSource("Revline Network SFX", false);
                ConfigureNetworkWorldAudio(_revlineNetworkSfxSource);
            }
            if (_revlineNetworkLoopSource == null)
            {
                _revlineNetworkLoopSource = CreateRevlineSfxSource("Revline Network Loop SFX", true);
                ConfigureNetworkWorldAudio(_revlineNetworkLoopSource);
            }
        }

        private static void ConfigureNetworkWorldAudio(AudioSource source)
        {
            if (source == null)
                return;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 3f;
            source.maxDistance = 45f;
            source.dopplerLevel = 0f;
        }

        private void PlayRevlineSfx(string clipName, float volumeScale = 1f)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip == null)
                return;
            CreateRevlineSfxSources();
            _revlineSfxSource.PlayOneShot(clip, volumeScale);
        }

        private void PlayCrowdAwwSfx()
        {
            var clip = RevlineSfx.Get("crowd_aww");
            if (clip == null)
                return;
            if (_revlineCrowdSource == null)
                _revlineCrowdSource = CreateRevlineSfxSource("Revline Crowd SFX", false);
            _revlineCrowdSource.PlayOneShot(clip);
        }

        private void PlayNetworkedKartSfx(NetworkKartSfxCue cue, string clipName, float volumeScale = 1f)
        {
            PlayRevlineSfx(clipName, volumeScale);
            OnKartSfxPlayed?.Invoke(this, cue);
        }

        public void PlayNetworkKartSfx(NetworkKartSfxCue cue)
        {
            CreateRevlineSfxSources();
            switch (cue)
            {
                case NetworkKartSfxCue.Jump:
                    PlayNetworkRevlineOneShot("jump");
                    break;
                case NetworkKartSfxCue.FastFall:
                    PlayNetworkFastFallSfx();
                    break;
                case NetworkKartSfxCue.FlameBurst1:
                    PlayNetworkRevlineOneShot("flameburst1");
                    break;
                case NetworkKartSfxCue.FlameBurst2:
                    PlayNetworkRevlineOneShot("flameburst2");
                    break;
                case NetworkKartSfxCue.FlameBurst3:
                    PlayNetworkRevlineOneShot("flameburst3");
                    break;
                case NetworkKartSfxCue.Land1:
                    PlayNetworkRevlineOneShot("land1");
                    break;
                case NetworkKartSfxCue.Land2:
                    PlayNetworkRevlineOneShot("land2");
                    break;
                case NetworkKartSfxCue.Land3:
                    PlayNetworkRevlineOneShot("land3");
                    break;
                case NetworkKartSfxCue.Squished1:
                    PlayNetworkRevlineOneShot("squished1");
                    break;
                case NetworkKartSfxCue.SquishedSweetener:
                    PlayNetworkRevlineOneShot("squished_sweetener");
                    break;
                case NetworkKartSfxCue.SquishedPop:
                    PlayNetworkRevlineOneShot("squished_pop3");
                    break;
                case NetworkKartSfxCue.SkidChirp:
                    PlayNetworkRevlineOneShot("skid_chirp");
                    break;
            }

        }
        private void PlayNetworkRevlineOneShot(string clipName, float volumeScale = 1f)
        {
            var clip = RevlineSfx.Get(clipName);
            if (clip == null)
                return;
            CreateRevlineSfxSources();
            _revlineNetworkSfxSource.PlayOneShot(clip, volumeScale);
        }

        private void PlayNetworkFastFallSfx()
        {
            var player = DriverSeat != null ? DriverSeat.Player : null;
            if (player != null && player.audioManager != null)
            {
                if (!IsUsableAudioSource(_fastFallSfxSource))
                    _fastFallSfxSource = CreateRevlineSfxSource("Revline Fast Fall SFX", false);
                ConfigureNetworkWorldAudio(_fastFallSfxSource);
                _fastFallSfxSource.volume = 2f;
                player.audioManager.PlaySfxGameplay(SfxCollectionID.GenericMovementSfx, AudioClipID.jump_special, _fastFallSfxSource, 0f);
            }
            PlayNetworkRevlineOneShot("fastfall");
        }

        public void SetNetworkSacredFireLoop(bool active)
        {
            CreateRevlineSfxSources();
            if (!active)
            {
                if (_revlineNetworkLoopSource.isPlaying)
                    _revlineNetworkLoopSource.Stop();
                _revlineNetworkLoopSource.clip = null;
                _revlineNetworkLoopSource.volume = 1f;
                return;
            }

            var clip = RevlineSfx.Get("flameloop");
            if (clip == null)
                return;
            _revlineNetworkLoopSource.volume = 1f;
            if (_revlineNetworkLoopSource.clip != clip || !_revlineNetworkLoopSource.isPlaying)
            {
                _revlineNetworkLoopSource.Stop();
                _revlineNetworkLoopSource.clip = clip;
                _revlineNetworkLoopSource.Play();
            }
        }
        private void PlayCollisionSfx(float volumeScale = 1f)
        {
            PlayCollisionSfxInternal(volumeScale, true);
        }

        public void PlayNetworkCollisionSfx(float volumeScale)
        {
            PlayCollisionSfxInternal(volumeScale, false);
        }

        private void PlayCollisionSfxInternal(float volumeScale, bool notifyNetwork)
        {
            var clip = RevlineSfx.Get("collision");
            if (clip == null)
                return;
            CreateRevlineSfxSources();
            _revlineCollisionSource.PlayOneShot(clip, volumeScale);
            if (notifyNetwork)
                OnCollisionSfxPlayed?.Invoke(this, volumeScale);
        }

        private void PlayBoostPadSfx()
        {
            CreateRevlineSfxSources();
            var sweetenerClip = RevlineSfx.Get("boost_sweetener");
            var boostPadClip = RevlineSfx.Get("boostpad");
            _revlineBoostSweetenerSource.Stop();
            _revlineBoostPadSource.Stop();
            _revlineBoostSweetenerSource.clip = sweetenerClip;
            _revlineBoostPadSource.clip = boostPadClip;
            if (sweetenerClip != null)
                _revlineBoostSweetenerSource.Play();
            if (boostPadClip != null)
                _revlineBoostPadSource.Play();
        }

        private void UpdateSacredFireLoop()
        {
            CreateRevlineSfxSources();
            var shouldPlay = _damageState == DamageState.None && ReserveFireActive && _fireTier >= FireTier.Sacred;
            if (!shouldPlay)
            {
                if (_revlineLoopSource.isPlaying)
                {
                    _revlineLoopSource.volume = Mathf.MoveTowards(_revlineLoopSource.volume, 0f, Time.fixedDeltaTime / SacredFireLoopFadeDuration);
                    if (_revlineLoopSource.volume <= 0f)
                    {
                        _revlineLoopSource.Stop();
                        _revlineLoopSource.clip = null;
                        _revlineLoopSource.volume = 1f;
                    }
                }
                return;
            }

            var clip = RevlineSfx.Get("flameloop");
            if (clip == null)
                return;
            _revlineLoopSource.volume = 1f;
            if (_revlineLoopSource.clip != clip || !_revlineLoopSource.isPlaying)
            {
                _revlineLoopSource.Stop();
                _revlineLoopSource.clip = clip;
                _revlineLoopSource.Play();
            }

        }

        private bool IsLocalRumbleCar()
        {
            if (!Driving || !InCar || _respawning || DriverSeat == null || DriverSeat.Player == null)
                return false;
#if PLUGIN
            if (ExternalDriver != null || (CarController.IsChatFocused != null && CarController.IsChatFocused()))
                return false;
#endif
            var controller = CarController.Instance;
            if (controller == null || controller.CurrentCar != this)
                return false;
            var worldHandler = WorldHandler.instance;
            return worldHandler != null && DriverSeat.Player == worldHandler.GetCurrentPlayer();
        }

        private static bool IsVanillaRumbleEnabled()
        {
            var core = Core.Instance;
            var saveManager = core != null ? core.SaveManager : null;
            var settings = saveManager != null ? saveManager.Settings : null;
            if (settings == null)
                return true;

            object value = settings.gameplaySettings.rumble;
            if (value is bool)
                return (bool)value;
            try
            {
                return Convert.ToSingle(value) > 0f;
            }
            catch
            {
                return true;
            }
        }

        private static void ResolveControllerVibrationMethods()
        {
            if (_controllerVibrationMethodsResolved)
                return;
            _controllerVibrationMethodsResolved = true;
            var core = Core.Instance;
            var gameInput = core != null ? core.GameInput : null;
            if (gameInput == null)
                return;
            var methods = gameInput.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            for (var i = 0; i < methods.Length; i++)
            {
                var method = methods[i];
                if (method.Name == "SetVibrationOnCurrentController")
                {
                    var parameters = method.GetParameters();
                    if (parameters.Length == 2 && _setVibrationOnCurrentControllerMethod == null)
                        _setVibrationOnCurrentControllerMethod = method;
                }
                else if (method.Name == "StopVibrationOnCurrentController" && method.GetParameters().Length == 0 && _stopVibrationOnCurrentControllerMethod == null)
                {
                    _stopVibrationOnCurrentControllerMethod = method;
                }
            }

        }

        private static void ResolveMotorVibrationMethods(object controller)
        {
            if (controller == null)
                return;
            var controllerType = controller.GetType();
            if (_resolvedRumbleControllerType == controllerType)
                return;
            _resolvedRumbleControllerType = controllerType;
            _setControllerMotorVibrationMethod = null;
            _stopControllerMotorVibrationMethod = null;
            var methods = controllerType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (var i = 0; i < methods.Length; i++)
            {
                var method = methods[i];
                if (method.Name == "SetVibration")
                {
                    var parameters = method.GetParameters();
                    if (parameters.Length == 2 && parameters[0].ParameterType == typeof(int))
                        _setControllerMotorVibrationMethod = method;
                }
                else if (method.Name == "StopVibration" && method.GetParameters().Length == 0)
                {
                    _stopControllerMotorVibrationMethod = method;
                }
            }
        }

        private static object ConvertRumbleMotorValue(Type type, float value)
        {
            value = Mathf.Clamp01(value);
            if (type == typeof(double))
                return (double)value;
            if (type == typeof(int))
                return Mathf.RoundToInt(value);
            return value;
        }

        private bool TrySetControllerMotorRumble(float left, float right)
        {
            var gamepad = GetGamepad();
            var controller = gamepad != null ? gamepad.controller : null;
            if (controller == null)
                return false;
            ResolveMotorVibrationMethods(controller);
            if (_setControllerMotorVibrationMethod == null)
                return false;
            try
            {
                var parameters = _setControllerMotorVibrationMethod.GetParameters();
                _setControllerMotorVibrationMethod.Invoke(controller, new object[] { 0, ConvertRumbleMotorValue(parameters[1].ParameterType, left) });
                _setControllerMotorVibrationMethod.Invoke(controller, new object[] { 1, ConvertRumbleMotorValue(parameters[1].ParameterType, right) });
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void SetControllerRumble(float left, float right)
        {
            left = Mathf.Clamp01(left);
            right = Mathf.Clamp01(right);
            if (Mathf.Abs(_controllerRumbleLeft - left) < 0.005f && Mathf.Abs(_controllerRumbleRight - right) < 0.005f)
                return;
            if (TrySetControllerMotorRumble(left, right))
            {
                _controllerRumbleLeft = left;
                _controllerRumbleRight = right;
                return;
            }
            ResolveControllerVibrationMethods();
            var core = Core.Instance;
            var gameInput = core != null ? core.GameInput : null;
            if (gameInput == null || _setVibrationOnCurrentControllerMethod == null)
                return;
            try
            {
                var parameters = _setVibrationOnCurrentControllerMethod.GetParameters();
                var target = _setVibrationOnCurrentControllerMethod.IsStatic ? null : (object)gameInput;
                _setVibrationOnCurrentControllerMethod.Invoke(target, new[]
                {
                    ConvertRumbleMotorValue(parameters[0].ParameterType, left),
                    ConvertRumbleMotorValue(parameters[1].ParameterType, right)
                });
                _controllerRumbleLeft = left;
                _controllerRumbleRight = right;
            }
            catch
            {
            }

        }

        private void StopControllerRumble()
        {
            if (_controllerRumbleLeft <= 0f && _controllerRumbleRight <= 0f)
                return;
            var stopped = false;
            var gamepad = GetGamepad();
            var controller = gamepad != null ? gamepad.controller : null;
            if (controller != null)
            {
                ResolveMotorVibrationMethods(controller);
                if (_stopControllerMotorVibrationMethod != null)
                {
                    try
                    {
                        _stopControllerMotorVibrationMethod.Invoke(controller, null);
                        stopped = true;
                    }
                    catch
                    {
                    }
                }
                if (!stopped && _setControllerMotorVibrationMethod != null)
                {
                    try
                    {
                        var parameters = _setControllerMotorVibrationMethod.GetParameters();
                        _setControllerMotorVibrationMethod.Invoke(controller, new object[] { 0, ConvertRumbleMotorValue(parameters[1].ParameterType, 0f) });
                        _setControllerMotorVibrationMethod.Invoke(controller, new object[] { 1, ConvertRumbleMotorValue(parameters[1].ParameterType, 0f) });
                        stopped = true;
                    }
                    catch
                    {
                    }
                }
            }
            if (!stopped)
            {
                ResolveControllerVibrationMethods();
                var core = Core.Instance;
                var gameInput = core != null ? core.GameInput : null;
                if (gameInput != null && _stopVibrationOnCurrentControllerMethod != null)
                {
                    try
                    {
                        var target = _stopVibrationOnCurrentControllerMethod.IsStatic ? null : (object)gameInput;
                        _stopVibrationOnCurrentControllerMethod.Invoke(target, null);
                    }
                    catch
                    {
                    }
                }
            }
            _controllerRumbleLeft = 0f;
            _controllerRumbleRight = 0f;

        }

        private void TriggerControllerRumblePulse(float left, float right, float duration)
        {
            if (!IsLocalRumbleCar() || !IsVanillaRumbleEnabled())
                return;
            if (duration >= _controllerRumblePulseTimer || left + right >= _controllerRumblePulseLeft + _controllerRumblePulseRight)
            {
                _controllerRumblePulseLeft = Mathf.Clamp01(left);
                _controllerRumblePulseRight = Mathf.Clamp01(right);
            }
            _controllerRumblePulseTimer = Mathf.Max(_controllerRumblePulseTimer, duration);
            UpdateControllerRumble();
        }

        private void UpdateControllerRumble()
        {
            if (!IsLocalRumbleCar() || Core.Instance == null || Core.Instance.IsCorePaused || !IsVanillaRumbleEnabled())
            {
                _controllerRumblePulseTimer = 0f;
                _controllerRumblePulseLeft = 0f;
                _controllerRumblePulseRight = 0f;
                StopControllerRumble();
                return;
            }

            if (_controllerRumblePulseTimer > 0f)
            {
                _controllerRumblePulseTimer = Mathf.Max(0f, _controllerRumblePulseTimer - Time.fixedDeltaTime);
                if (_controllerRumblePulseTimer <= 0f)
                {
                    _controllerRumblePulseLeft = 0f;
                    _controllerRumblePulseRight = 0f;
                }
            }

            var baseLeft = 0f;
            var baseRight = 0f;
            if (UltraSacredFireActive)
            {
                baseLeft = 0.84f;
                baseRight = 0.94f;
            }
            else if (SacredFireActive)
            {
                baseLeft = 0.10f;
                baseRight = 0.15f;
            }
            else if (TimeTrialControlLocked && _timeTrialRevCharge > 0f)
            {
                var normalizedRevCharge = Mathf.Clamp01(_timeTrialRevCharge);
                var revRumble = normalizedRevCharge * normalizedRevCharge;
                baseLeft = Mathf.Lerp(0.015f, 0.28f, revRumble);
                baseRight = Mathf.Lerp(0.02f, 0.42f, revRumble);
            }

            var targetLeft = Mathf.Max(baseLeft, _controllerRumblePulseLeft);
            var targetRight = Mathf.Max(baseRight, _controllerRumblePulseRight);
            if (targetLeft <= 0f && targetRight <= 0f)
                StopControllerRumble();
            else
                SetControllerRumble(targetLeft, targetRight);

        }

        private void StopEngineAudioForDeathRespawn()
        {
            _deathRespawnEngineSources.Clear();
            _deathRespawnEngineSources.AddRange(_damageEngineSources);
            _damageEngineSources.Clear();
            var engineAudioComponents = Chassis.GetComponentsInChildren<EngineAudio>(true);
            foreach (var engineAudio in engineAudioComponents)
            {
                var source = engineAudio != null ? engineAudio.GetComponent<AudioSource>() : null;
                if (source == null || !source.isPlaying || _deathRespawnEngineSources.Contains(source))
                    continue;
                _deathRespawnEngineSources.Add(source);
                source.Stop();
            }

            var restingAudioComponents = Chassis.GetComponentsInChildren<EngineRestingAudio>(true);
            foreach (var restingAudio in restingAudioComponents)
            {
                var source = restingAudio != null ? restingAudio.GetComponent<AudioSource>() : null;
                if (source == null || !source.isPlaying || _deathRespawnEngineSources.Contains(source))
                    continue;
                _deathRespawnEngineSources.Add(source);
                source.Stop();
            }
        }

        private void StopEngineAudioForDamage()
        {
            _damageEngineSources.Clear();
            var engineAudioComponents = Chassis.GetComponentsInChildren<EngineAudio>(true);
            foreach (var engineAudio in engineAudioComponents)
            {
                var source = engineAudio != null ? engineAudio.GetComponent<AudioSource>() : null;
                if (source == null || _damageEngineSources.Contains(source))
                    continue;
                _damageEngineSources.Add(source);
                source.Stop();
            }

            var restingAudioComponents = Chassis.GetComponentsInChildren<EngineRestingAudio>(true);
            foreach (var restingAudio in restingAudioComponents)
            {
                var source = restingAudio != null ? restingAudio.GetComponent<AudioSource>() : null;
                if (source == null || _damageEngineSources.Contains(source))
                    continue;
                _damageEngineSources.Add(source);
                source.Stop();
            }
        }

        private void KeepEngineAudioStoppedForDamage()
        {
            foreach (var source in _damageEngineSources)
            {
                if (source != null && source.isPlaying)
                    source.Stop();
            }
        }

        private void RestoreEngineAudioAfterDamage()
        {
            foreach (var source in _damageEngineSources)
            {
                if (source != null && !source.isPlaying)
                    source.Play();
            }
            _damageEngineSources.Clear();
        }

        private void StopBoostAudioForDeathRespawn()
        {
            if (_revlineSfxSource != null)
                _revlineSfxSource.Stop();
            if (_revlineCrowdSource != null)
                _revlineCrowdSource.Stop();
            if (_revlineBoostPadSource != null)
                _revlineBoostPadSource.Stop();
            if (_revlineBoostSweetenerSource != null)
                _revlineBoostSweetenerSource.Stop();
            if (_revlineLoopSource != null)
            {
                _revlineLoopSource.Stop();
                _revlineLoopSource.clip = null;
                _revlineLoopSource.volume = 1f;
            }
            if (_driverAudioSource != null)
                _driverAudioSource.Stop();
        }

        private void RestoreEngineAudioAfterDeathRespawn()
        {
            foreach (var source in _deathRespawnEngineSources)
            {
                if (source != null && !source.isPlaying)
                    source.Play();
            }
            _deathRespawnEngineSources.Clear();
        }



    }
}
