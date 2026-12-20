using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;
using Reptile;
using Revline.Common;

namespace Revline.Music
{
    internal sealed class LoopingMusicPlayer : MonoBehaviour
    {
        private const float RestartPendingHoldSeconds = 4f;
        private const float DJMaskMusicDuration = 7.5f;
        private const float DJMaskMusicFadeStart = 7f;
        private const string CreditsMusicFile = "holduback.ogg";
        private const float CreditsMusicFadeDuration = 2f;
        private const float TrackIntroMusicFadeDuration = 1f;
        private const float TrackIntroMusicLoadWaitSeconds = 1.5f;

        private sealed class TrackData
        {
            internal AudioClip Clip;
            internal AudioClip LoopClip;
            internal int SampleCount;
            internal string AudioPath;
            internal bool Looping;
            internal int LoopStartSample;
            internal int LoopEndSample;
            internal float Volume;
            internal bool FadeOut = true;
        }

        private AudioSource source;
        private AudioSource loopSource;
        private AudioSource djMaskSource;
        private AudioClip djMaskClip;
        private float djMaskClipLength;
        private AudioSource creditsSource;
        private AudioClip creditsClip;
        private Coroutine creditsLoadCoroutine;
        private bool creditsMusicActive;
        private bool raceArrivalActive;
        private bool creditsMusicFading;
        private bool creditsLetFinish;
        private bool creditsHeardPlaying;
        private float creditsMusicFadeTime;
        private TrackData trackIntroTrack;
        private TrackData customIntroTrack;
        private TrackData currentIntroTrack;
        private TrackData primaryTrack;
        private TrackData lap3Track;
        private TrackData activeTrack;
        private TrackData replayPostRaceTrack;
        private TrackData momentPostRaceTrack;
        private bool looping;
        private double loopDuration;
        private double nextLoopDspTime;
        private double scheduleLeadTime;
        private AudioSource nextLoopSource;
        private List<AudioSource> vanillaSources = new List<AudioSource>();
        private Dictionary<AudioSource, bool> vanillaMuteStates = new Dictionary<AudioSource, bool>();
        private HashSet<AudioSource> pausedVanillaSources = new HashSet<AudioSource>();
        private AudioSource vanillaOutputSource;
        private object vanillaMusicPlayer;
        private object vanillaMusicController;
        private MethodInfo playFromMethod;
        private bool interruptedVanillaWasPlaying;
        private bool vanillaMusicCaptured;
        private int interruptedVanillaTrackIndex;
        private int interruptedVanillaTrackSamples;
        private float nextStateCheckTime;
        private bool musicEnabled;
        private bool lap3Requested;
        private bool playOnBoot;
        private bool overwriteMusic;
        private bool musicNotification = true;
        private bool waitingForRaceStart;
        private bool hasKnownTrackForCurrentMap;
        private string currentTrackArtist;
        private string currentTrackName;
        private bool trackAnnouncedForCurrentRace;
        private float gameMusicVolume = 1f;
        private const float MutedChannelVolume = 0.0002f;
        private bool gamePaused;
        private bool ownsMusicChannel;
        private bool _pendingOwnershipRelease;
        private float _restartPendingHoldUntil;
        private bool countdownStarted;
        private bool raceStarted;
        private bool postRaceSequence;
        private Coroutine finalLapSwitchCoroutine;
        private double playbackStartDspTime;
        private Coroutine lapVoiceDuckCoroutine;
        private float lapVoiceVolumeScale = 1f;
        private float finalLapFadeScale = 1f;
        private int loadGeneration;
        private Func<bool> raceStartRefresh;
        private Action<bool, int, bool> postRaceMusicRequested;
        private Type netRadioType;
        private bool netRadioTypeResolved;
        private object netRadioManager;
        private FieldInfo netRadioVolumeField;
        private MethodInfo netRadioUpdateVolumeMethod;
        private float netRadioPreviousVolume = 1f;
        private bool netRadioVolumeSuppressed;
        private bool djMaskMusicActive;
        private float djMaskMusicTime;
        private bool trackIntroMusicActive;
        private bool trackIntroMusicFading;
        private float trackIntroMusicFadeTime;
        private bool trackIntroMusicHolding;
        private double trackIntroMusicEndDspTime;
        private bool customIntroLoading;
        private bool trackIntroMusicDeferred;
        private float trackIntroMusicDeferredUntil;

        private static LoopingMusicPlayer activeInstance;

        internal static bool ShouldSuppressVanillaMusic { get; private set; }

        private void Awake()
        {
            activeInstance = this;
            source = CreateAudioSource();
            loopSource = CreateAudioSource();
            djMaskSource = CreateAudioSource();
            creditsSource = CreateAudioSource();
            StartCoroutine(LoadDJMaskMusic());
            SubscribeRevlineEvents();
        }

        private void OnDestroy()
        {
            if (ReferenceEquals(activeInstance, this))
            {
                activeInstance = null;
            }
            UnsubscribeRevlineEvents();
            DestroyTrack(replayPostRaceTrack);
            DestroyTrack(momentPostRaceTrack);
            replayPostRaceTrack = null;
            momentPostRaceTrack = null;
            if (djMaskClip != null)
                Destroy(djMaskClip);
            if (creditsClip != null)
                Destroy(creditsClip);
            DestroyTrack(trackIntroTrack);
            trackIntroTrack = null;
        }

        private AudioSource CreateAudioSource()
        {
            AudioSource audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
            return audioSource;
        }

        internal void SetRaceStartRefresh(Func<bool> refresh)
        {
            raceStartRefresh = refresh;
        }

        internal void SetPostRaceMusicRequested(Action<bool, int, bool> requested)
        {
            postRaceMusicRequested = requested;
        }

        internal IEnumerator PreloadPostRaceTracks(string replayMetadataPath, string momentMetadataPath)
        {
            TrackData loadedReplay = null;
            yield return LoadPostRaceTrack(replayMetadataPath, value => loadedReplay = value);
            if (loadedReplay != null)
            {
                DestroyTrack(replayPostRaceTrack);
                replayPostRaceTrack = loadedReplay;
                Plugin.LogSource.LogInfo("Preloaded post-race music 'REPLAY'.");
            }

            TrackData loadedMoment = null;
            yield return LoadPostRaceTrack(momentMetadataPath, value => loadedMoment = value);
            if (loadedMoment != null)
            {
                DestroyTrack(momentPostRaceTrack);
                momentPostRaceTrack = loadedMoment;
                Plugin.LogSource.LogInfo("Preloaded post-race music 'THE MOMENT'.");
            }
        }

        internal IEnumerator PreloadTrackIntroTrack(string metadataPath)
        {
            TrackData loadedTrackIntro = null;
            yield return LoadPostRaceTrack(metadataPath, value => loadedTrackIntro = value);
            if (loadedTrackIntro != null)
            {
                loadedTrackIntro.Looping = false;
                DestroyTrack(trackIntroTrack);
                trackIntroTrack = loadedTrackIntro;
                Plugin.LogSource.LogInfo("Preloaded track intro music 'TRACK INTRO'.");
            }
        }

        internal bool PlayPreloadedPostRaceTrack(bool replay)
        {
            TrackData track = replay ? replayPostRaceTrack : momentPostRaceTrack;
            if (track == null || track.Clip == null)
            {
                return false;
            }

            waitingForRaceStart = false;
            playOnBoot = true;
            activeTrack = track;
            RouteThroughVanillaMusicOutput();
            RefreshMusicState();
            if (musicEnabled)
            {
                StartTrack(track);
            }
            else
            {
                TakeOverMusicChannel();
            }
            return true;
        }

        private IEnumerator LoadPostRaceTrack(string metadataPath, Action<TrackData> completed)
        {
            if (!File.Exists(metadataPath))
            {
                Plugin.LogSource.LogWarning($"Post-race music metadata not found: '{metadataPath}'.");
                completed(null);
                yield break;
            }

            if (!MusicMetadataLoader.TryLoad(metadataPath, out MusicMetadata metadata, out string error))
            {
                Plugin.LogSource.LogWarning(error);
                completed(null);
                yield break;
            }

            float volume = Mathf.Clamp01(metadata.audioFileVolume) * metadata.baseVolume;

            TrackData loadedTrack = null;
            yield return LoadTrack(metadataPath, metadata.audioFile, metadata.loop, volume, value => loadedTrack = value);
            completed(loadedTrack);
        }

        internal void SetMusicNotification(bool enabled)
        {
            musicNotification = enabled;
        }

        internal void SetOverwriteMusic(bool enabled)
        {
            if (overwriteMusic == enabled)
            {
                return;
            }

            overwriteMusic = enabled;
            RefreshMusicState();
            ApplyCurrentVolume();
            if (ShouldSuppressVanillaMusic)
            {
                SuppressOtherMusic();
                SuppressNetRadio();
            }
            else
            {
                RestoreOtherMusic();
                RestoreNetRadio();
            }
        }

        internal IEnumerator LoadAndPlay(string metadataPath, MusicMetadata metadata, bool raceAlreadyStarted = false, Action loadFailed = null)
        {
            bool preserveCountdownOwnership = countdownStarted && ownsMusicChannel;
            StopMusic(!preserveCountdownOwnership);
            hasKnownTrackForCurrentMap = true;
            currentTrackArtist = metadata.artist;
            currentTrackName = metadata.trackName;
            int generation = loadGeneration;
            float primaryVolume = Mathf.Clamp01(metadata.audioFileVolume) * metadata.baseVolume;
            float finalLapVolume = Mathf.Clamp01(metadata.audioFileFinalLapVolume) * metadata.baseVolume;
            playOnBoot = metadata.playOnBoot;
            waitingForRaceStart = !playOnBoot && !raceAlreadyStarted && !raceStarted;
            if (!string.IsNullOrWhiteSpace(metadata.audioFileIntro))
            {
                customIntroLoading = true;
                TrackData loadedIntro = null;
                yield return LoadTrack(metadataPath, metadata.audioFileIntro, null, Mathf.Clamp01(metadata.audioFileIntroVolume) * metadata.baseVolume, value => loadedIntro = value);
                if (generation != loadGeneration)
                {
                    DestroyTrack(loadedIntro);
                    yield break;
                }

                customIntroLoading = false;
                customIntroTrack = loadedIntro;

                if (customIntroTrack != null)
                {
                    customIntroTrack.FadeOut = metadata.audioFileIntroFadeOut;
                    Plugin.LogSource.LogDebug($"Loaded track intro '{Path.GetFileNameWithoutExtension(customIntroTrack.AudioPath)}' at volume {customIntroTrack.Volume:0.##}.");
                }
            }

            TrackData loadedPrimary = null;
            yield return LoadTrack(metadataPath, metadata.audioFile, metadata.loop, primaryVolume, value => loadedPrimary = value);
            if (generation != loadGeneration)
            {
                DestroyTrack(loadedPrimary);
                yield break;
            }

            if (loadedPrimary == null)
            {
                if (ownsMusicChannel)
                    ReleaseMusicChannelOwnership();
                StopMusic();
                loadFailed?.Invoke();
                yield break;
            }

            primaryTrack = loadedPrimary;
            bool introPlaying = trackIntroMusicActive || trackIntroMusicDeferred;
            if (!introPlaying)
            {
                activeTrack = primaryTrack;
            }
            RouteThroughVanillaMusicOutput();
            RefreshMusicState();

            if (waitingForRaceStart && countdownStarted)
            {
                TakeOverMusicChannel();
            }

            if (introPlaying)
            {
                Plugin.LogSource.LogDebug("Track intro music is playing. Revline.Music will start the map track after the intro.");
            }
            else if (musicEnabled && !waitingForRaceStart)
            {
                StartTrack(activeTrack);
            }
            else if (!musicEnabled)
            {
                Plugin.LogSource.LogDebug("BRC music is disabled. Revline.Music loaded the track but did not start playback.");
            }
            else
            {
                Plugin.LogSource.LogDebug("PlayOnBoot is disabled. Revline.Music is waiting for a Revline race to start.");
            }

            string displayName = string.IsNullOrWhiteSpace(metadata.trackName) ? Path.GetFileNameWithoutExtension(primaryTrack.AudioPath) : metadata.trackName;
            Plugin.LogSource.LogDebug($"Loaded '{displayName}' at volume {primaryTrack.Volume:0.##}." +
                (primaryTrack.Looping ? $" Loop: {primaryTrack.LoopStartSample}-{primaryTrack.LoopEndSample}." : string.Empty));

            if (!string.IsNullOrWhiteSpace(metadata.audioFileFinalLap))
            {
                TrackData loadedLap3 = null;
                yield return LoadTrack(metadataPath, metadata.audioFileFinalLap, metadata.loopFinalLap, finalLapVolume, value => loadedLap3 = value);
                if (generation != loadGeneration)
                {
                    DestroyTrack(loadedLap3);
                    yield break;
                }

                lap3Track = loadedLap3;

                if (lap3Track != null)
                {
                    Plugin.LogSource.LogDebug($"Loaded final lap track '{Path.GetFileNameWithoutExtension(lap3Track.AudioPath)}' at volume {lap3Track.Volume:0.##}." +
                        (lap3Track.Looping ? $" Loop: {lap3Track.LoopStartSample}-{lap3Track.LoopEndSample}." : string.Empty));

                    if (lap3Requested)
                    {
                        SwitchToLap3Track();
                    }
                }
            }
        }

        private IEnumerator LoadTrack(string metadataPath, string audioFile, LoopMetadata loopMetadata, float trackVolume, Action<TrackData> completed)
        {
            if (string.IsNullOrWhiteSpace(audioFile))
            {
                completed(null);
                yield break;
            }

            string audioPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(metadataPath), audioFile));
            if (!File.Exists(audioPath))
            {
                Plugin.LogSource.LogWarning($"Music file not found: '{audioPath}'.");
                completed(null);
                yield break;
            }

            bool isOgg = OggLoopReader.IsOgg(audioPath);
            AudioClip clip = null;
            yield return LoadClip(audioPath, isOgg, value => clip = value);
            if (clip == null)
            {
                completed(null);
                yield break;
            }

            if (!isOgg)
            {
                NormalizeClipPeak(clip, audioPath);
            }

            int sampleCount = isOgg && OggLoopReader.TryReadSampleCount(audioPath, out int oggSampleCount) ? oggSampleCount : clip.samples;
            ResolveLoop(audioPath, loopMetadata, clip, sampleCount, out bool trackLooping, out int loopStartSample, out int loopEndSample);

            AudioClip loopClip = null;
            if (isOgg && trackLooping)
            {
                yield return LoadClip(audioPath, true, value => loopClip = value);
                if (loopClip == null)
                {
                    Destroy(clip);
                    completed(null);
                    yield break;
                }
            }

            completed(new TrackData
            {
                Clip = clip,
                LoopClip = loopClip,
                SampleCount = sampleCount,
                AudioPath = audioPath,
                Looping = trackLooping,
                LoopStartSample = loopStartSample,
                LoopEndSample = loopEndSample,
                Volume = trackVolume
            });
        }

        private static IEnumerator LoadClip(string audioPath, bool isOgg, Action<AudioClip> completed)
        {
            string uri = new Uri(audioPath).AbsoluteUri;
            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(uri, isOgg ? AudioType.OGGVORBIS : AudioType.WAV))
            {
                DownloadHandlerAudioClip handler = request.downloadHandler as DownloadHandlerAudioClip;
                if (handler != null)
                {
                    handler.streamAudio = isOgg;
                }

                request.timeout = 30;
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success)
                {
                    Plugin.LogSource.LogWarning($"Could not load '{audioPath}': {request.error}");
                    completed(null);
                    yield break;
                }

                AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip == null)
                {
                    completed(null);
                    yield break;
                }

                clip.LoadAudioData();
                float deadline = Time.realtimeSinceStartup + 30f;
                while (clip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }

                if (clip.loadState == AudioDataLoadState.Failed || clip.loadState == AudioDataLoadState.Loading)
                {
                    Plugin.LogSource.LogWarning($"Unity could not finish loading '{audioPath}'.");
                    Destroy(clip);
                    completed(null);
                    yield break;
                }

                completed(clip);
            }
        }

        internal void StopMusic(bool releaseOwnership = true)
        {
            loadGeneration++;
            StopPlayback(releaseOwnership);
            DestroyTrack(primaryTrack);
            DestroyTrack(lap3Track);
            DestroyTrack(customIntroTrack);
            primaryTrack = null;
            lap3Track = null;
            customIntroTrack = null;
            customIntroLoading = false;
            activeTrack = null;
            lap3Requested = false;
            waitingForRaceStart = false;
            if (releaseOwnership)
            {
                countdownStarted = false;
                raceStarted = false;
                postRaceSequence = false;
                hasKnownTrackForCurrentMap = false;
                currentTrackArtist = null;
                currentTrackName = null;
                trackAnnouncedForCurrentRace = false;
            }
            if (finalLapSwitchCoroutine != null)
            {
                StopCoroutine(finalLapSwitchCoroutine);
                finalLapSwitchCoroutine = null;
            }
            if (lapVoiceDuckCoroutine != null)
            {
                StopCoroutine(lapVoiceDuckCoroutine);
                lapVoiceDuckCoroutine = null;
            }
            lapVoiceVolumeScale = 1f;
            finalLapFadeScale = 1f;
            if (releaseOwnership)
            {
                ShouldSuppressVanillaMusic = false;
                RestoreOtherMusic();
                RestoreNetRadio();
            }
            vanillaSources.Clear();
            vanillaOutputSource = null;
            vanillaMusicPlayer = null;
            vanillaMusicController = null;
            playFromMethod = null;
            interruptedVanillaWasPlaying = false;
            interruptedVanillaTrackIndex = 0;
            interruptedVanillaTrackSamples = 0;
        }

        private void Update()
        {
            if (ShouldSuppressVanillaMusic)
            {
                SuppressCoreMusicSources();
                SuppressCachedMusicSources();
            }
            else if (raceArrivalActive && overwriteMusic)
            {
                SuppressCoreMusicSources();
            }

            UpdateDJMaskMusic();
            UpdateTrackIntroMusic();
            UpdateCreditsMusic();

            if (activeTrack == null)
            {
                return;
            }

            if (looping && nextLoopSource != null && UnityEngine.AudioSettings.dspTime >= nextLoopDspTime - scheduleLeadTime)
            {
                ScheduleLoop(nextLoopSource, nextLoopDspTime);
                nextLoopSource = nextLoopSource == source ? loopSource : source;
                nextLoopDspTime += loopDuration;
            }

            if (Time.unscaledTime >= nextStateCheckTime)
            {
                nextStateCheckTime = Time.unscaledTime + 0.25f;
                bool wasEnabled = musicEnabled;
                RefreshMusicState();

                ApplyCurrentVolume();

                bool interruptedLoop = looping && !gamePaused && !AudioListener.pause &&
                    UnityEngine.AudioSettings.dspTime > playbackStartDspTime + 1d;
                if ((!wasEnabled || interruptedLoop) && musicEnabled && !waitingForRaceStart && !IsCustomMusicPlaying())
                {
                    StartTrack(activeTrack);
                }
            }

        }


        private void SubscribeRevlineEvents()
        {
            RevlineRaceEvents.CountdownStarted += OnRevlineCountdownStarted;
            RevlineRaceEvents.RaceStarted += OnRevlineRaceStarted;
            RevlineRaceEvents.FinalLapStarted += OnRevlineFinalLapStarted;
            RevlineRaceEvents.LapVoiceStarted += OnRevlineLapVoiceStarted;
            RevlineRaceEvents.RaceEnded += OnRevlineRaceEnded;
            RevlineRaceEvents.SessionExited += OnRevlineSessionExited;
            RevlineRaceEvents.RaceCompleted += OnRevlineRaceCompleted;
            RevlineRaceEvents.RaceRestartPending += OnRevlineRaceRestartPending;
            RevlineRaceEvents.DJMaskMusicOverrideChanged += OnDJMaskMusicOverrideChanged;
            RevlineRaceEvents.TrackIntroMusicChanged += OnTrackIntroMusicChanged;
            RevlineRaceEvents.TrackIntroMusicSkipped += OnTrackIntroMusicSkipped;
            RevlineRaceEvents.CreditsMusicChanged += OnCreditsMusicChanged;
            RevlineRaceEvents.CreditsMusicRequested += OnCreditsMusicRequested;
            RevlineRaceEvents.RaceArrivalChanged += OnRaceArrivalChanged;
            CarController.OnPlayerExitingCar += OnPlayerExitingCar;
            Plugin.LogSource.LogInfo("Connected to Revline race music events.");
        }

        private void UnsubscribeRevlineEvents()
        {
            RevlineRaceEvents.CountdownStarted -= OnRevlineCountdownStarted;
            RevlineRaceEvents.RaceStarted -= OnRevlineRaceStarted;
            RevlineRaceEvents.FinalLapStarted -= OnRevlineFinalLapStarted;
            RevlineRaceEvents.LapVoiceStarted -= OnRevlineLapVoiceStarted;
            RevlineRaceEvents.RaceEnded -= OnRevlineRaceEnded;
            RevlineRaceEvents.SessionExited -= OnRevlineSessionExited;
            RevlineRaceEvents.RaceCompleted -= OnRevlineRaceCompleted;
            RevlineRaceEvents.RaceRestartPending -= OnRevlineRaceRestartPending;
            RevlineRaceEvents.DJMaskMusicOverrideChanged -= OnDJMaskMusicOverrideChanged;
            RevlineRaceEvents.TrackIntroMusicChanged -= OnTrackIntroMusicChanged;
            RevlineRaceEvents.TrackIntroMusicSkipped -= OnTrackIntroMusicSkipped;
            RevlineRaceEvents.CreditsMusicChanged -= OnCreditsMusicChanged;
            RevlineRaceEvents.CreditsMusicRequested -= OnCreditsMusicRequested;
            RevlineRaceEvents.RaceArrivalChanged -= OnRaceArrivalChanged;
            CarController.OnPlayerExitingCar -= OnPlayerExitingCar;
        }

        private IEnumerator LoadDJMaskMusic()
        {
            string assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string audioPath = Path.Combine(assemblyDirectory, "music", "chromebies.ogg");
            if (!File.Exists(audioPath))
            {
                Plugin.LogSource.LogWarning($"DJMask music file not found: '{audioPath}'.");
                yield break;
            }

            using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(new Uri(audioPath).AbsoluteUri, AudioType.OGGVORBIS))
            {
                DownloadHandlerAudioClip handler = request.downloadHandler as DownloadHandlerAudioClip;
                if (handler != null)
                    handler.streamAudio = true;

                request.timeout = 30;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    Plugin.LogSource.LogWarning($"Could not load DJMask music '{audioPath}': {request.error}");
                    yield break;
                }

                djMaskClip = DownloadHandlerAudioClip.GetContent(request);
                if (djMaskClip == null)
                    yield break;

                djMaskClip.LoadAudioData();
                float deadline = Time.realtimeSinceStartup + 30f;
                while (djMaskClip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartup < deadline)
                    yield return null;

                if (djMaskClip.loadState == AudioDataLoadState.Failed || djMaskClip.loadState == AudioDataLoadState.Loading)
                {
                    Destroy(djMaskClip);
                    djMaskClip = null;
                    yield break;
                }

                djMaskClipLength = OggLoopReader.TryReadSampleCount(audioPath, out int djMaskSampleCount) ? djMaskSampleCount / (float)djMaskClip.frequency : djMaskClip.length;

                if (djMaskMusicActive)
                    StartDJMaskMusic();
            }
        }

        private void OnDJMaskMusicOverrideChanged(bool active)
        {
            RefreshMusicState();
            if (active)
            {
                djMaskMusicActive = true;
                djMaskMusicTime = 0f;
                StartDJMaskMusic();
            }
            else
            {
                StopDJMaskMusic();
            }
            ApplyCurrentVolume();
        }

        private void StartDJMaskMusic()
        {
            if (djMaskSource == null || djMaskClip == null)
                return;

            RouteMusicOutput(djMaskSource);
            djMaskSource.Stop();
            djMaskSource.clip = djMaskClip;
            djMaskSource.loop = false;
            djMaskSource.time = Mathf.Min(djMaskMusicTime, Mathf.Max(0f, djMaskClipLength - 0.01f));
            djMaskSource.volume = GetDJMaskMusicVolume();
            djMaskSource.Play();
        }

        private void StopDJMaskMusic()
        {
            djMaskMusicActive = false;
            djMaskMusicTime = 0f;
            if (djMaskSource != null)
            {
                djMaskSource.Stop();
                djMaskSource.clip = null;
                djMaskSource.volume = 0f;
            }
        }

        private void UpdateDJMaskMusic()
        {
            if (!djMaskMusicActive)
                return;

            djMaskMusicTime += Time.unscaledDeltaTime;
            if (djMaskMusicTime >= DJMaskMusicDuration)
            {
                StopDJMaskMusic();
                ApplyCurrentVolume();
                return;
            }

            if (djMaskSource != null)
                djMaskSource.volume = GetDJMaskMusicVolume();
            ApplyCurrentVolume();
        }

        private float GetDJMaskMusicVolume()
        {
            float fade = djMaskMusicTime <= DJMaskMusicFadeStart
                ? 1f
                : 1f - Mathf.InverseLerp(DJMaskMusicFadeStart, DJMaskMusicDuration, djMaskMusicTime);
            return Mathf.Clamp01(gameMusicVolume * (gamePaused ? 0.3f : 1f) * fade * GetCreditsPriorityScale());
        }

        private void OnCreditsMusicChanged(bool active)
        {
            RefreshMusicState();
            if (active)
                ActivateCreditsMusic(true);
            else if (creditsMusicActive)
            {
                creditsMusicFading = true;
                creditsMusicFadeTime = 0f;
            }
            ApplyCurrentVolume();
        }

        private void OnCreditsMusicRequested(CreditsMusicRequest request)
        {
            RefreshMusicState();
            if (request == CreditsMusicRequest.Hold)
                ActivateCreditsMusic(false);
            else if (request == CreditsMusicRequest.LetFinish)
                creditsLetFinish = creditsMusicActive;
            else if (creditsMusicActive)
            {
                vanillaMusicCaptured = false;
                pausedVanillaSources.Clear();
                StopCreditsMusic();
            }
            ApplyCurrentVolume();
        }

        private void ActivateCreditsMusic(bool play)
        {
            creditsMusicActive = true;
            creditsMusicFading = false;
            creditsMusicFadeTime = 0f;
            creditsLetFinish = false;
            creditsHeardPlaying = false;
            if (!vanillaMusicCaptured)
                CaptureVanillaMusicState();
            UpdateSuppressionState();
            RefreshSuppressedMusicSources();
            SuppressCoreMusicSources();
            SuppressCachedMusicSources();
            SuppressNetRadio();
            if (!play)
                return;
            if (creditsClip != null)
                StartCreditsMusic();
            else if (creditsLoadCoroutine == null)
                creditsLoadCoroutine = StartCoroutine(LoadCreditsMusic());
        }

        private IEnumerator LoadCreditsMusic()
        {
            string audioPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "music", "credits", CreditsMusicFile);
            if (!File.Exists(audioPath))
            {
                Plugin.LogSource.LogWarning($"Credits music file not found: '{audioPath}'.");
                creditsLoadCoroutine = null;
                yield break;
            }

            AudioClip loaded = null;
            yield return LoadClip(audioPath, true, clip => loaded = clip);
            creditsLoadCoroutine = null;
            if (loaded == null)
                yield break;
            if (!creditsMusicActive || creditsMusicFading)
            {
                Destroy(loaded);
                yield break;
            }

            creditsClip = loaded;
            StartCreditsMusic();
        }

        private void StartCreditsMusic()
        {
            if (creditsSource == null || creditsClip == null)
                return;

            RouteMusicOutput(creditsSource);
            creditsSource.Stop();
            creditsSource.clip = creditsClip;
            creditsSource.loop = false;
            creditsSource.time = 0f;
            creditsSource.volume = GetCreditsMusicVolume();
            creditsSource.Play();
        }

        private void StopCreditsMusic()
        {
            creditsLetFinish = false;
            creditsHeardPlaying = false;
            creditsMusicFading = false;
            creditsMusicFadeTime = 0f;
            if (creditsSource != null)
            {
                creditsSource.Stop();
                creditsSource.clip = null;
                creditsSource.volume = 0f;
            }
            if (creditsClip != null)
            {
                Destroy(creditsClip);
                creditsClip = null;
            }
            if (!ownsMusicChannel || !overwriteMusic)
            {
                RestoreOtherMusic();
                RestoreNetRadio();
                ResumeVanillaMusic();
            }
            creditsMusicActive = false;
            UpdateSuppressionState();
            ApplyCurrentVolume();
        }

        private void UpdateCreditsMusic()
        {
            if (!creditsMusicActive)
                return;

            gameMusicVolume = GetGameMusicVolume();
            gamePaused = GetGamePaused();

            if (creditsMusicFading)
            {
                creditsMusicFadeTime += Time.unscaledDeltaTime;
                if (creditsMusicFadeTime >= CreditsMusicFadeDuration)
                {
                    StopCreditsMusic();
                    return;
                }
            }
            else if (creditsSource != null && creditsSource.isPlaying)
                creditsHeardPlaying = true;
            else if (creditsLetFinish && !gamePaused && creditsLoadCoroutine == null &&
                (creditsSource == null || creditsSource.clip == null || creditsHeardPlaying))
            {
                vanillaMusicCaptured = false;
                pausedVanillaSources.Clear();
                StopCreditsMusic();
                RestartStageMusic();
                return;
            }

            if (creditsSource != null && creditsSource.clip != null)
                creditsSource.volume = GetCreditsMusicVolume();
            ApplyCurrentVolume();
        }

        private void RestartStageMusic()
        {
            if (ownsMusicChannel && overwriteMusic)
                return;
            var baseModule = Core.Instance != null ? Core.Instance.BaseModule : null;
            if (baseModule == null || baseModule.StageManager == null)
                return;
            try
            {
                baseModule.StageManager.StartMusicForStage(baseModule.CurrentStage, 0);
            }
            catch (Exception exception)
            {
                Plugin.LogSource.LogWarning($"Could not restart stage music after the intro: {exception.Message}");
            }
        }

        private float GetCreditsMusicVolume()
        {
            return Mathf.Clamp01(gameMusicVolume * (gamePaused ? 0.3f : 1f) * (1f - GetCreditsPriorityScale()));
        }

        private float GetCreditsPriorityScale()
        {
            if (!creditsMusicActive)
                return 1f;
            return creditsMusicFading ? Mathf.Clamp01(creditsMusicFadeTime / CreditsMusicFadeDuration) : 0f;
        }

        private void RouteMusicOutput(AudioSource target)
        {
            if (target == null)
                return;

            AudioSource output = vanillaOutputSource;
            if (output == null)
            {
                Core core = Core.Instance;
                if (core != null)
                    output = core.musicAudioSource != null ? core.musicAudioSource : core.musicBlendingAudioSource;
            }

            if (output != null)
                ApplyVanillaOutput(target, output);
        }

        private void OnRaceArrivalChanged(bool active)
        {
            raceArrivalActive = active;
            if (!active && !ShouldSuppressVanillaMusic)
            {
                RestoreOtherMusic();
            }
        }

        private void OnTrackIntroMusicChanged(bool active)
        {
            if (active)
            {
                raceStartRefresh?.Invoke();
            }
            RefreshMusicState();
            if (active)
            {
                StartTrackIntroMusic();
            }
            else if (trackIntroMusicDeferred)
            {
                trackIntroMusicDeferred = false;
            }
            else if (trackIntroMusicActive && !trackIntroMusicFading && !trackIntroMusicHolding)
            {
                if (currentIntroTrack != null && !currentIntroTrack.FadeOut)
                {
                    trackIntroMusicHolding = true;
                }
                else
                {
                    trackIntroMusicFading = true;
                    trackIntroMusicFadeTime = 0f;
                }
            }
            ApplyCurrentVolume();
        }

        private void OnTrackIntroMusicSkipped()
        {
            if (trackIntroMusicDeferred)
            {
                trackIntroMusicDeferred = false;
                return;
            }
            if (!trackIntroMusicActive || trackIntroMusicFading)
                return;
            trackIntroMusicHolding = false;
            trackIntroMusicFading = true;
            trackIntroMusicFadeTime = 0f;
            ApplyCurrentVolume();
        }

        private void StartTrackIntroMusic(bool waitForCustomIntro = true)
        {
            if (waitForCustomIntro && customIntroLoading && (customIntroTrack == null || customIntroTrack.Clip == null))
            {
                if (!trackIntroMusicDeferred)
                {
                    trackIntroMusicDeferred = true;
                    trackIntroMusicDeferredUntil = Time.unscaledTime + TrackIntroMusicLoadWaitSeconds;
                }
                return;
            }

            trackIntroMusicDeferred = false;
            TrackData introTrack = customIntroTrack != null && customIntroTrack.Clip != null ? customIntroTrack : trackIntroTrack;
            if (introTrack == null || introTrack.Clip == null)
            {
                Plugin.LogSource.LogWarning("Track intro music was requested but trackintro.music.json has not been loaded.");
                return;
            }

            trackIntroMusicActive = true;
            trackIntroMusicFading = false;
            trackIntroMusicFadeTime = 0f;
            trackIntroMusicHolding = false;
            trackIntroMusicEndDspTime = UnityEngine.AudioSettings.dspTime + introTrack.SampleCount / (double)introTrack.Clip.frequency;
            currentIntroTrack = introTrack;
            activeTrack = introTrack;
            RouteThroughVanillaMusicOutput();
            if (musicEnabled)
            {
                StartTrack(introTrack, 0d);
            }
            Plugin.LogSource.LogDebug("Started track intro music.");
        }

        private void StopTrackIntroMusic()
        {
            if (!trackIntroMusicActive)
                return;

            trackIntroMusicActive = false;
            trackIntroMusicFading = false;
            trackIntroMusicFadeTime = 0f;
            trackIntroMusicHolding = false;
            if (activeTrack == currentIntroTrack)
            {
                activeTrack = primaryTrack;
                StopPlayback(!hasKnownTrackForCurrentMap);
                if (activeTrack != null && musicEnabled && !waitingForRaceStart)
                {
                    StartTrack(activeTrack);
                }
            }
            ApplyCurrentVolume();
        }

        private void UpdateTrackIntroMusic()
        {
            if (trackIntroMusicDeferred && (!customIntroLoading || Time.unscaledTime >= trackIntroMusicDeferredUntil))
            {
                StartTrackIntroMusic(false);
            }

            if (!trackIntroMusicActive)
                return;

            if (trackIntroMusicHolding)
            {
                if (UnityEngine.AudioSettings.dspTime >= trackIntroMusicEndDspTime)
                {
                    StopTrackIntroMusic();
                }
                return;
            }

            if (!trackIntroMusicFading)
                return;

            trackIntroMusicFadeTime += Time.unscaledDeltaTime;
            if (trackIntroMusicFadeTime >= TrackIntroMusicFadeDuration)
            {
                StopTrackIntroMusic();
                return;
            }

            ApplyCurrentVolume();
        }

        private void OnRevlineCountdownStarted()
        {
            if (postRaceSequence)
            {
                StopPlayback(false);
                activeTrack = primaryTrack;
                lap3Requested = false;
                waitingForRaceStart = true;
            }

            postRaceSequence = false;
            raceStarted = false;
            countdownStarted = true;
            raceStartRefresh?.Invoke();
            if (hasKnownTrackForCurrentMap)
            {
                BindCurrentVanillaMusicPlayer();
                TakeOverMusicChannel();
                if (ShouldSuppressVanillaMusic)
                {
                    RouteThroughVanillaMusicOutput();
                    SuppressNetRadio(true);
                }
            }
        }

        private void OnRevlineRaceStarted()
        {
            raceStarted = true;
            countdownStarted = false;

            if (trackIntroMusicHolding)
            {
                StopTrackIntroMusic();
            }

            if (hasKnownTrackForCurrentMap && !trackAnnouncedForCurrentRace && overwriteMusic && musicNotification && !string.IsNullOrWhiteSpace(currentTrackName))
            {
                trackAnnouncedForCurrentRace = true;
                RevlineRaceEvents.RaiseMusicTrackAnnounced(currentTrackArtist, currentTrackName);
            }

            if (!waitingForRaceStart)
            {
                return;
            }

            waitingForRaceStart = false;
            if (activeTrack != null && musicEnabled)
            {
                StartTrack(activeTrack);
            }

            Plugin.LogSource.LogDebug("Revline race started. Starting map music.");
        }


        private void OnRevlineRaceCompleted(bool onlineRace, int placement, bool newPersonalBest)
        {
            postRaceSequence = true;
            StopForRaceEnd();
            postRaceMusicRequested?.Invoke(onlineRace, placement, newPersonalBest);
        }

        private void OnRevlineRaceRestartPending()
        {
            // An online race restart involves a network clock-sync round trip before the
            // next race's countdown fires, so the usual same-frame release/reclaim isn't
            // enough here. Hold the pending release for a generous window so vanilla
            // music/NetRadio never actually comes back mid-sync; TakeOverMusicChannel()
            // still cancels the release immediately once the new race reclaims the channel.
            _restartPendingHoldUntil = Time.unscaledTime + RestartPendingHoldSeconds;
        }

        private void OnRevlineRaceEnded()
        {
            if (postRaceSequence)
                return;
            StopForRaceEnd();
        }

        private void OnPlayerExitingCar()
        {
            postRaceSequence = false;
            StopForRaceEnd();
        }

        private void OnRevlineSessionExited()
        {
            postRaceSequence = false;
            StopForRaceEnd();
        }

        private void StopForRaceEnd()
        {
            if (finalLapSwitchCoroutine != null)
            {
                StopCoroutine(finalLapSwitchCoroutine);
                finalLapSwitchCoroutine = null;
            }
            if (lapVoiceDuckCoroutine != null)
            {
                StopCoroutine(lapVoiceDuckCoroutine);
                lapVoiceDuckCoroutine = null;
            }
            lapVoiceVolumeScale = 1f;
            finalLapFadeScale = 1f;

            StopPlayback();
            activeTrack = primaryTrack;
            lap3Requested = false;
            countdownStarted = false;
            raceStarted = false;
            waitingForRaceStart = true;
            trackAnnouncedForCurrentRace = false;
        }

        private void OnRevlineLapVoiceStarted(float cueDuration)
        {
            if (lapVoiceDuckCoroutine != null)
            {
                StopCoroutine(lapVoiceDuckCoroutine);
            }

            lapVoiceDuckCoroutine = StartCoroutine(DuckForLapVoice(Mathf.Max(0f, cueDuration)));
        }

        private IEnumerator DuckForLapVoice(float cueDuration)
        {
            const float duckScale = 0.7f;
            const float fadeDownDuration = 0.12f;
            const float fadeUpDuration = 0.25f;
            float elapsed = 0f;

            while (elapsed < fadeDownDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                lapVoiceVolumeScale = Mathf.Lerp(1f, duckScale, Mathf.Clamp01(elapsed / fadeDownDuration));
                ApplyCurrentVolume();
                yield return null;
            }

            lapVoiceVolumeScale = duckScale;
            ApplyCurrentVolume();
            float holdDuration = Mathf.Max(0f, cueDuration - fadeDownDuration - fadeUpDuration);
            if (holdDuration > 0f)
            {
                yield return new WaitForSecondsRealtime(holdDuration);
            }

            elapsed = 0f;
            while (elapsed < fadeUpDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                lapVoiceVolumeScale = Mathf.Lerp(duckScale, 1f, Mathf.Clamp01(elapsed / fadeUpDuration));
                ApplyCurrentVolume();
                yield return null;
            }

            lapVoiceVolumeScale = 1f;
            ApplyCurrentVolume();
            lapVoiceDuckCoroutine = null;
        }

        private void OnRevlineFinalLapStarted(float cueDuration)
        {
            if (lap3Requested)
            {
                return;
            }

            lap3Requested = true;
            if (finalLapSwitchCoroutine != null)
            {
                StopCoroutine(finalLapSwitchCoroutine);
                finalLapSwitchCoroutine = null;
            }

            if (lap3Track == null)
            {
                if (activeTrack != null && !waitingForRaceStart && musicEnabled)
                {
                    finalLapSwitchCoroutine = StartCoroutine(FadeForFinalLap(Mathf.Max(0f, cueDuration)));
                }
                return;
            }

            StopPlayback(false);
            finalLapSwitchCoroutine = StartCoroutine(SwitchToLap3AfterCue(Mathf.Max(0f, cueDuration)));
        }

        private IEnumerator FadeForFinalLap(float cueDuration)
        {
            const float fadeDownDuration = 0.25f;
            const float fadeUpDuration = 0.5f;
            float elapsed = 0f;

            while (elapsed < fadeDownDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                finalLapFadeScale = 1f - Mathf.Clamp01(elapsed / fadeDownDuration);
                ApplyCurrentVolume();
                yield return null;
            }

            finalLapFadeScale = 0f;
            ApplyCurrentVolume();
            float holdDuration = Mathf.Max(0f, cueDuration - fadeDownDuration - fadeUpDuration);
            if (holdDuration > 0f)
            {
                yield return new WaitForSecondsRealtime(holdDuration);
            }

            elapsed = 0f;
            while (elapsed < fadeUpDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                finalLapFadeScale = Mathf.Clamp01(elapsed / fadeUpDuration);
                ApplyCurrentVolume();
                yield return null;
            }

            finalLapFadeScale = 1f;
            ApplyCurrentVolume();
            finalLapSwitchCoroutine = null;
        }

        private IEnumerator SwitchToLap3AfterCue(float cueDuration)
        {
            float delay = Mathf.Max(0f, cueDuration - 0.25f);
            if (delay > 0f)
            {
                yield return new WaitForSecondsRealtime(delay);
            }

            finalLapSwitchCoroutine = null;
            SwitchToLap3Track();
        }

        private void LateUpdate()
        {
            if (_pendingOwnershipRelease)
            {
                if (Time.unscaledTime < _restartPendingHoldUntil)
                {
                    // A restart signaled it's about to reclaim the channel -- keep holding
                    // the release until it does (TakeOverMusicChannel clears this flag) or
                    // the hold window runs out, whichever comes first.
                }
                else
                {
                    _pendingOwnershipRelease = false;
                    ReleaseMusicChannelOwnership();
                }
            }

            if (!ShouldSuppressVanillaMusic)
            {
                return;
            }

            SuppressCoreMusicSources();
            SuppressCachedMusicSources();
            SuppressNetRadio();
        }

        private void SwitchToLap3Track()
        {
            if (lap3Track == null || activeTrack == lap3Track)
            {
                return;
            }

            activeTrack = lap3Track;
            if (!waitingForRaceStart && musicEnabled)
            {
                StartTrack(activeTrack);
            }
            else if (ownsMusicChannel)
            {
                StopPlayback();
            }

            Plugin.LogSource.LogDebug("Switched to the final lap music track.");
        }

        private void StartTrack(TrackData track, double startDelay = 0.35d, int startSample = 0)
        {
            bool retainOwnership = ownsMusicChannel;
            StopPlayback(!retainOwnership);
            source.clip = track.Clip;
            loopSource.clip = track.LoopClip != null ? track.LoopClip : track.Clip;
            ApplyCurrentVolume();

            TakeOverMusicChannel();

            if (track.Looping)
            {
                StartScheduledLoopPlayback(track, startDelay, startSample);
            }
            else
            {
                double startDspTime = UnityEngine.AudioSettings.dspTime + startDelay;
                source.timeSamples = startSample;
                source.PlayScheduled(startDspTime);
                playbackStartDspTime = startDspTime - startSample / (double)track.Clip.frequency;
            }
        }

        private void TakeOverMusicChannel()
        {
            _pendingOwnershipRelease = false;
            _restartPendingHoldUntil = 0f;
            if (!ownsMusicChannel)
            {
                CaptureVanillaMusicState();
            }

            ownsMusicChannel = true;
            UpdateSuppressionState();
            if (ShouldSuppressVanillaMusic)
            {
                SuppressCoreMusicSources();
                SuppressCachedMusicSources();
                SuppressNetRadio();
            }
        }

        private void ReleaseMusicChannelOwnership()
        {
            ownsMusicChannel = false;
            UpdateSuppressionState();
            RestoreOtherMusic();
            RestoreNetRadio();
            ResumeVanillaMusic();
        }

        private void StopPlayback(bool releaseOwnership = true)
        {
            looping = false;
            nextLoopSource = null;
            if (releaseOwnership)
            {
                // Don't restore vanilla music/NetRadio immediately -- if a new race is
                // beginning right after this one ends (a restart), TakeOverMusicChannel()
                // will run again before this frame's LateUpdate and cancel the release, so
                // vanilla audio is never actually let back in for that brief window.
                _pendingOwnershipRelease = true;
            }

            if (source != null)
            {
                source.Stop();
                source.clip = null;
            }

            if (loopSource != null)
            {
                loopSource.Stop();
                loopSource.clip = null;
            }
        }

        private void StartScheduledLoopPlayback(TrackData track, double startDelay, int startSample = 0)
        {
            looping = true;
            double startDspTime = UnityEngine.AudioSettings.dspTime + startDelay;
            loopDuration = (track.LoopEndSample - track.LoopStartSample) / (double)track.Clip.frequency;
            scheduleLeadTime = Math.Min(1.5d, Math.Max(0.25d, loopDuration * 0.25d));

            source.timeSamples = startSample;
            source.PlayScheduled(startDspTime);
            playbackStartDspTime = startDspTime - startSample / (double)track.Clip.frequency;

            double firstLoopDspTime = startDspTime + (track.LoopEndSample - startSample) / (double)track.Clip.frequency;
            source.SetScheduledEndTime(firstLoopDspTime);
            ScheduleLoop(loopSource, firstLoopDspTime);

            nextLoopSource = source;
            nextLoopDspTime = firstLoopDspTime + loopDuration;
        }

        private void ScheduleLoop(AudioSource audioSource, double startDspTime)
        {
            audioSource.timeSamples = activeTrack.LoopStartSample;
            audioSource.PlayScheduled(startDspTime);
            audioSource.SetScheduledEndTime(startDspTime + loopDuration);
        }

        private void RouteThroughVanillaMusicOutput()
        {
            object musicPlayer = FindGameMusicPlayer();
            vanillaMusicPlayer = musicPlayer;
            CacheVanillaMusicController();
            vanillaSources.Clear();
            if (musicPlayer != null)
            {
                MergeAudioSources(vanillaSources, GetMusicAudioSources(musicPlayer));
            }

            Core core = Core.Instance;
            if (core != null)
            {
                AddAudioSource(vanillaSources, core.musicAudioSource);
                AddAudioSource(vanillaSources, core.musicBlendingAudioSource);
            }
            vanillaOutputSource = null;

            foreach (AudioSource vanillaSource in vanillaSources)
            {
                if (vanillaSource == null || vanillaSource == source || vanillaSource == loopSource)
                {
                    continue;
                }

                if (vanillaOutputSource == null || vanillaSource.outputAudioMixerGroup != null)
                {
                    vanillaOutputSource = vanillaSource;
                }

                if (ShouldSuppressVanillaMusic)
                {
                    SuppressMusicSource(vanillaSource);
                }
            }

            if (vanillaOutputSource == null)
            {
                Plugin.LogSource.LogWarning("BRC's music player did not expose an AudioSource. The custom track will use Unity's default audio output.");
                return;
            }

            ApplyVanillaOutput(source, vanillaOutputSource);
            ApplyVanillaOutput(loopSource, vanillaOutputSource);
            ApplyVanillaOutput(djMaskSource, vanillaOutputSource);
            Plugin.LogSource.LogDebug(ShouldSuppressVanillaMusic ? "Stopped the active BRC music and routed Revline.Music through the vanilla music output." : "Routed Revline.Music through the vanilla music output.");
        }

        private void RefreshMusicState()
        {
            gameMusicVolume = GetGameMusicVolume();
            gamePaused = GetGamePaused();
            musicEnabled = overwriteMusic && AudioListener.volume > 0.0001f && gameMusicVolume > 0.0001f;

            UpdateSuppressionState();
            if (ShouldSuppressVanillaMusic)
            {
                SuppressCoreMusicSources();
                SuppressCachedMusicSources();
            }
        }


        private void UpdateSuppressionState()
        {
            ShouldSuppressVanillaMusic = (overwriteMusic && ownsMusicChannel) || creditsMusicActive;
        }

        internal static bool HandleVanillaMusicPlayerUpdate(MusicPlayer musicPlayer)
        {
            LoopingMusicPlayer instance = activeInstance;
            if (instance == null)
            {
                return true;
            }

            instance.ObserveVanillaMusicPlayer(musicPlayer);
            if (!ShouldSuppressVanillaMusic)
            {
                return true;
            }

            instance.SuppressCachedMusicSources();
            return false;
        }

        private void ObserveVanillaMusicPlayer(MusicPlayer musicPlayer)
        {
            if (musicPlayer == null || ReferenceEquals(vanillaMusicPlayer, musicPlayer))
            {
                return;
            }

            vanillaMusicPlayer = musicPlayer;
            vanillaMusicController = musicPlayer;
            vanillaSources.Clear();
            MergeAudioSources(vanillaSources, GetMusicAudioSources(musicPlayer));

            Type controllerType = musicPlayer.GetType();
            playFromMethod = controllerType.GetMethod(
                "PlayFrom",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(int), typeof(int) },
                null);

            if (ShouldSuppressVanillaMusic)
            {
                SuppressCachedMusicSources();
            }
        }

        private void BindCurrentVanillaMusicPlayer()
        {
            object currentMusicPlayer = FindGameMusicPlayer();
            if (currentMusicPlayer == null)
            {
                return;
            }

            vanillaMusicPlayer = currentMusicPlayer;
            vanillaMusicController = currentMusicPlayer;
            vanillaSources.Clear();
            MergeAudioSources(vanillaSources, GetMusicAudioSources(currentMusicPlayer));

            Core core = Core.Instance;
            if (core != null)
            {
                AddAudioSource(vanillaSources, core.musicAudioSource);
                AddAudioSource(vanillaSources, core.musicBlendingAudioSource);
            }

            Type controllerType = currentMusicPlayer.GetType();
            playFromMethod = controllerType.GetMethod(
                "PlayFrom",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                null,
                new[] { typeof(int), typeof(int) },
                null);
        }

        private void CacheVanillaMusicController()
        {
            vanillaMusicController = FindGameMusicPlayer();

            if (vanillaMusicController != null)
            {
                Type controllerType = vanillaMusicController.GetType();
                playFromMethod = controllerType.GetMethod(
                    "PlayFrom",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    new[] { typeof(int), typeof(int) },
                    null);
            }
        }


        private void CaptureVanillaMusicState()
        {
            if (!overwriteMusic && !creditsMusicActive)
            {
                return;
            }

            if (vanillaMusicController == null)
            {
                CacheVanillaMusicController();
            }

            interruptedVanillaWasPlaying = GetBoolMember(vanillaMusicController, "IsPlaying", false);
            interruptedVanillaTrackIndex = GetIntMember(vanillaMusicController, "CurrentTrackIndex", 0);
            interruptedVanillaTrackSamples = GetIntMember(vanillaMusicController, "CurrentTrackSamples", 0);
            vanillaMusicCaptured = true;
        }

        private void ResumeVanillaMusic()
        {
            if (!vanillaMusicCaptured)
            {
                return;
            }

            bool resumed = false;
            if ((overwriteMusic || creditsMusicActive) && vanillaMusicController != null && playFromMethod != null)
            {
                try
                {
                    if (interruptedVanillaWasPlaying)
                    {
                        playFromMethod.Invoke(vanillaMusicController, new object[] { interruptedVanillaTrackIndex, interruptedVanillaTrackSamples });
                    }
                    else
                    {
                        playFromMethod.Invoke(vanillaMusicController, new object[] { 0, 0 });
                    }
                    resumed = true;
                }
                catch
                {
                }
            }

            if (!resumed)
            {
                foreach (AudioSource pausedSource in pausedVanillaSources)
                {
                    if (pausedSource != null)
                    {
                        pausedSource.UnPause();
                    }
                }
            }

            pausedVanillaSources.Clear();
            interruptedVanillaWasPlaying = false;
            vanillaMusicCaptured = false;
        }

        private void SuppressCoreMusicSources()
        {
            Core core = Core.Instance;
            if (core == null)
            {
                return;
            }

            SuppressMusicSource(core.musicAudioSource);
            SuppressMusicSource(core.musicBlendingAudioSource);
        }

        private bool IsCustomMusicPlaying()
        {
            return source != null && source.isPlaying || loopSource != null && loopSource.isPlaying;
        }

        private void SuppressOtherMusic()
        {
            RefreshSuppressedMusicSources();
            SuppressCachedMusicSources();
        }

        private void RefreshSuppressedMusicSources()
        {
            object currentMusicPlayer = FindGameMusicPlayer();
            if (currentMusicPlayer != null && !ReferenceEquals(vanillaMusicPlayer, currentMusicPlayer))
            {
                vanillaMusicPlayer = currentMusicPlayer;
            }

            if (vanillaMusicPlayer != null)
            {
                MergeAudioSources(vanillaSources, GetMusicAudioSources(vanillaMusicPlayer));
            }

            Core core = Core.Instance;
            if (core != null)
            {
                AddAudioSource(vanillaSources, core.musicAudioSource);
                AddAudioSource(vanillaSources, core.musicBlendingAudioSource);
            }

        }

        private void SuppressCachedMusicSources()
        {
            foreach (AudioSource vanillaSource in vanillaSources)
            {
                SuppressMusicSource(vanillaSource);
            }
        }

        private void SuppressMusicSource(AudioSource vanillaSource)
        {
            if (vanillaSource == null || vanillaSource == source || vanillaSource == loopSource)
            {
                return;
            }

            if (!vanillaMuteStates.ContainsKey(vanillaSource))
            {
                vanillaMuteStates[vanillaSource] = vanillaSource.mute;
            }

            vanillaSource.mute = true;
        }

        private void RestoreOtherMusic()
        {
            foreach (KeyValuePair<AudioSource, bool> pair in vanillaMuteStates)
            {
                if (pair.Key != null)
                {
                    pair.Key.mute = pair.Value;
                }
            }

            vanillaMuteStates.Clear();
        }


        private void SuppressNetRadio(bool force = false)
        {
            if (!netRadioTypeResolved)
            {
                netRadioType = FindType("NetRadio.NetRadio");
                netRadioTypeResolved = true;
                netRadioUpdateVolumeMethod = netRadioType?.GetMethod("UpdateGlobalRadioVolume", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            }

            if (netRadioType == null)
            {
                return;
            }

            object manager = GetStaticMember(netRadioType, "GlobalRadio");
            if (manager == null)
            {
                return;
            }

            if (!force && ReferenceEquals(netRadioManager, manager) && netRadioVolumeSuppressed)
            {
                return;
            }

            if (!ReferenceEquals(netRadioManager, manager))
            {
                RestoreNetRadio();
                netRadioManager = manager;
                netRadioVolumeField = manager.GetType().GetField("volume", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }

            if (netRadioVolumeField == null)
            {
                return;
            }

            try
            {
                object value = netRadioVolumeField.GetValue(manager);
                if (!netRadioVolumeSuppressed)
                {
                    netRadioPreviousVolume = value is float volume ? volume : 1f;
                }
                netRadioVolumeField.SetValue(manager, 0f);
                netRadioVolumeSuppressed = true;

                if (GetBoolMember(manager, "playing", false))
                {
                    netRadioUpdateVolumeMethod?.Invoke(null, null);
                }
            }
            catch
            {
            }
        }

        private void RestoreNetRadio()
        {
            if (netRadioManager != null && netRadioVolumeSuppressed && netRadioVolumeField != null)
            {
                try
                {
                    netRadioVolumeField.SetValue(netRadioManager, netRadioPreviousVolume);
                    if (GetBoolMember(netRadioManager, "playing", false))
                    {
                        netRadioUpdateVolumeMethod?.Invoke(null, null);
                    }
                }
                catch
                {
                }
            }

            netRadioManager = null;
            netRadioVolumeField = null;
            netRadioPreviousVolume = 1f;
            netRadioVolumeSuppressed = false;
        }

        private void ApplyCurrentVolume()
        {
            float trackVolume = activeTrack == null ? 1f : activeTrack.Volume;
            float djMaskTrackScale = !djMaskMusicActive || djMaskMusicTime >= DJMaskMusicDuration
                ? 1f
                : djMaskMusicTime <= DJMaskMusicFadeStart
                    ? 0f
                    : Mathf.InverseLerp(DJMaskMusicFadeStart, DJMaskMusicDuration, djMaskMusicTime);
            float trackIntroTrackScale = trackIntroMusicActive && trackIntroMusicFading && activeTrack == currentIntroTrack ? 1f - Mathf.Clamp01(trackIntroMusicFadeTime / TrackIntroMusicFadeDuration) : 1f;
            float volume = trackVolume * gameMusicVolume * (gamePaused ? 0.3f : 1f) * lapVoiceVolumeScale * finalLapFadeScale * djMaskTrackScale * trackIntroTrackScale * GetCreditsPriorityScale();
            if (!overwriteMusic)
                volume = 0f;
            source.volume = volume;
            loopSource.volume = volume;
        }

        private static bool GetGamePaused()
        {
            Core core = Core.Instance;
            if (core == null)
            {
                return false;
            }

            return (core.BaseModule != null && core.BaseModule.IsInGamePaused) || core.IsCorePaused;
        }

        private static float GetGameMusicVolume()
        {
            Core core = Core.Instance;
            AudioManager audioManager = core == null ? null : core.AudioManager as AudioManager;
            if (audioManager == null || audioManager.audioSubSystem == null)
            {
                return 0f;
            }

            float musicVolume = audioManager.audioSubSystem.GetChannelVolumeScale(AudioChannelID.Music, audioManager.musicAudioMaxVolume01Clamped);
            float masterVolume = audioManager.audioSubSystem.GetChannelVolumeScale(AudioChannelID.Master, audioManager.masterAudioMaxVolume01Clamped);
            if (musicVolume <= MutedChannelVolume || masterVolume <= MutedChannelVolume)
            {
                return 0f;
            }

            return Mathf.Clamp01(musicVolume * masterVolume);
        }

        private static void ApplyVanillaOutput(AudioSource target, AudioSource outputSource)
        {
            target.outputAudioMixerGroup = null;
            target.priority = outputSource.priority;
            target.mute = false;
            target.bypassEffects = true;
            target.bypassListenerEffects = true;
            target.bypassReverbZones = true;
        }

        private static void DestroyTrack(TrackData track)
        {
            if (track != null && track.Clip != null)
            {
                Destroy(track.Clip);
            }

            if (track != null && track.LoopClip != null)
            {
                Destroy(track.LoopClip);
            }
        }

        private static object FindGameMusicPlayer()
        {
            return activeInstance?.vanillaMusicPlayer;
        }

        private static void MergeAudioSources(List<AudioSource> target, List<AudioSource> additions)
        {
            foreach (AudioSource audioSource in additions)
            {
                AddAudioSource(target, audioSource);
            }
        }

        private static List<AudioSource> GetMusicAudioSources(object musicPlayer)
        {
            List<AudioSource> result = new List<AudioSource>();
            Component component = musicPlayer as Component;
            if (component != null)
            {
                AudioSource[] childSources = component.GetComponentsInChildren<AudioSource>(true);
                foreach (AudioSource childSource in childSources)
                {
                    AddAudioSource(result, childSource);
                }
            }


            Core core = Core.Instance;
            if (core != null)
            {
                AddAudioSource(result, core.musicAudioSource);
                AddAudioSource(result, core.musicBlendingAudioSource);
            }

            return result;
        }

        private static void AddAudioSource(List<AudioSource> sources, AudioSource audioSource)
        {
            if (audioSource != null && !sources.Contains(audioSource))
            {
                sources.Add(audioSource);
            }
        }

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }

                if (fullName.IndexOf('.') < 0)
                {
                    try
                    {
                        foreach (Type candidate in assembly.GetTypes())
                        {
                            if (candidate.Name == fullName)
                            {
                                return candidate;
                            }
                        }
                    }
                    catch (ReflectionTypeLoadException exception)
                    {
                        foreach (Type candidate in exception.Types)
                        {
                            if (candidate != null && candidate.Name == fullName)
                            {
                                return candidate;
                            }
                        }
                    }
                }
            }

            return null;
        }

        private static object GetStaticMember(Type type, string name)
        {
            if (type == null)
            {
                return null;
            }

            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null)
            {
                return property.GetValue(null, null);
            }

            FieldInfo field = type.GetField(name, flags);
            return field?.GetValue(null);
        }

        private static object GetMember(object instance, string name)
        {
            if (instance == null)
            {
                return null;
            }

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type type = instance.GetType();
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.GetIndexParameters().Length == 0)
            {
                try
                {
                    return property.GetValue(instance, null);
                }
                catch
                {
                }
            }

            FieldInfo field = type.GetField(name, flags);
            return field?.GetValue(instance);
        }


        private static bool GetBoolMember(object instance, string name, bool fallback)
        {
            object value = GetMember(instance, name);
            return value is bool result ? result : fallback;
        }

        private static int GetIntMember(object instance, string name, int fallback)
        {
            object value = GetMember(instance, name);
            if (value == null)
            {
                return fallback;
            }

            try
            {
                return Convert.ToInt32(value);
            }
            catch
            {
                return fallback;
            }
        }


        private static void NormalizeClipPeak(AudioClip clip, string audioPath)
        {
            if (clip == null || clip.samples <= 0 || clip.channels <= 0)
            {
                return;
            }

            const float targetPeak = 0.95f;
            const float maximumGain = 4f;
            const int chunkFrames = 32768;
            int channels = clip.channels;
            int totalFrames = clip.samples;
            float peak = 0f;
            float[] buffer = new float[Math.Min(chunkFrames, totalFrames) * channels];

            for (int offset = 0; offset < totalFrames; offset += chunkFrames)
            {
                int frames = Math.Min(chunkFrames, totalFrames - offset);
                int values = frames * channels;
                if (buffer.Length != values)
                {
                    buffer = new float[values];
                }

                if (!clip.GetData(buffer, offset))
                {
                    return;
                }

                for (int index = 0; index < values; index++)
                {
                    float sample = Mathf.Abs(buffer[index]);
                    if (sample > peak)
                    {
                        peak = sample;
                    }
                }
            }

            if (peak <= 0.000001f || peak >= targetPeak)
            {
                return;
            }

            float gain = Mathf.Min(targetPeak / peak, maximumGain);
            for (int offset = 0; offset < totalFrames; offset += chunkFrames)
            {
                int frames = Math.Min(chunkFrames, totalFrames - offset);
                int values = frames * channels;
                if (buffer.Length != values)
                {
                    buffer = new float[values];
                }

                if (!clip.GetData(buffer, offset))
                {
                    return;
                }

                for (int index = 0; index < values; index++)
                {
                    buffer[index] = Mathf.Clamp(buffer[index] * gain, -1f, 1f);
                }

                if (!clip.SetData(buffer, offset))
                {
                    return;
                }
            }

            float gainDb = 20f * Mathf.Log10(gain);
            Plugin.LogSource.LogDebug($"Normalized '{Path.GetFileName(audioPath)}' by {gainDb:0.0} dB.");
        }

        private static bool TryReadEmbeddedLoop(string audioPath, out WaveLoopInfo loop)
        {
            return OggLoopReader.IsOgg(audioPath) ? OggLoopReader.TryRead(audioPath, out loop) : WaveLoopReader.TryRead(audioPath, out loop);
        }

        private static void ResolveLoop(string audioPath, LoopMetadata loopMetadata, AudioClip clip, int sampleCount, out bool enabled, out int startSample, out int endSample)
        {
            enabled = loopMetadata != null && loopMetadata.enabled;
            startSample = 0;
            endSample = sampleCount;

            if (!enabled)
            {
                return;
            }

            if (loopMetadata.startSample >= 0 && loopMetadata.endSample > loopMetadata.startSample)
            {
                startSample = loopMetadata.startSample;
                endSample = loopMetadata.endSample;
            }
            else if (loopMetadata.startSeconds >= 0f && loopMetadata.endSeconds > loopMetadata.startSeconds)
            {
                startSample = Mathf.RoundToInt(loopMetadata.startSeconds * clip.frequency);
                endSample = Mathf.RoundToInt(loopMetadata.endSeconds * clip.frequency);
            }
            else if (loopMetadata.useEmbeddedWaveLoop && TryReadEmbeddedLoop(audioPath, out WaveLoopInfo embeddedLoop))
            {
                startSample = embeddedLoop.StartSample;
                endSample = embeddedLoop.EndSample;
            }

            startSample = Mathf.Clamp(startSample, 0, Math.Max(0, sampleCount - 1));
            endSample = Mathf.Clamp(endSample, startSample + 1, sampleCount);
        }
    }
}
