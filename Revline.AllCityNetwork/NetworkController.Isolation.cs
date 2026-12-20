using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public partial class NetworkController : MonoBehaviour
    {
        // Online race isolation
        private void UpdateRemoteIsolationState()
        {
            var inSequence = IsLocalPlayerInSequence();
            UpdateTimeTrialNameplates(inSequence);
            if (CarController.Config == null)
                return;
            var onlineManager = OnlineRaceManager.Instance;
            var raceActive = onlineManager != null && onlineManager.InLobby && onlineManager.RaceActive;
            var onlineRace = raceActive;
            var onlineMembers = raceActive ? onlineManager.MemberCount : -1;
            var hidePlayers = CarController.TimeTrialActive || inSequence;
            var hiddenIgnoresLobby = CarController.TimeTrialActive && CarController.Config.TimeTrialIsolation == TimeTrialIsolationMode.Hidden;
            var hiddenIsolation = hiddenIgnoresLobby || (onlineRace && (CarController.Config.OnlineRaceIsolation == OnlineRaceIsolationMode.Hidden || (onlineManager.IsQuickRace && !onlineManager.IsCustomRace)));
            var ignoreCollision = CarController.Config.IgnorePlayerCollision || hidePlayers || raceActive;
            var freeRoamIsolation = CarController.Config.FreeRoamIsolation != FreeRoamIsolationMode.Off && !raceActive && !hidePlayers && onlineManager != null;
            var freeRoamHidden = freeRoamIsolation && CarController.Config.FreeRoamIsolation == FreeRoamIsolationMode.Hidden;
            var freeRoamVersion = freeRoamIsolation ? onlineManager.OtherRaceMembersVersion : -1;
            var localCar = CarController.Instance == null ? null : CarController.Instance.CurrentCar;
            var stateChanged = hidePlayers != _remotePlayersHidden || ignoreCollision != _remoteCollisionIgnored || onlineRace != _onlineRaceIsolationActive || hiddenIsolation != _hiddenIsolationActive || hiddenIgnoresLobby != _hiddenIsolationIgnoresLobby || onlineMembers != _onlineRaceMemberCount || (ignoreCollision && localCar != _collisionLocalCar) || freeRoamIsolation != _freeRoamIsolationActive || freeRoamHidden != _freeRoamHiddenActive || freeRoamVersion != _freeRoamIsolationVersion;

            // Hide and Freeze players not in lobby
            if (stateChanged)
            {
                RestoreRemoteRenderers();
                if ((!ignoreCollision && _remoteCollisionIgnored) || (ignoreCollision && localCar != _collisionLocalCar))
                    RestoreRemoteCollisionPairs();

                _remotePlayersHidden = hidePlayers;
                _onlineRaceIsolationActive = onlineRace;
                if (!hiddenIsolation || hiddenIgnoresLobby != _hiddenIsolationIgnoresLobby)
                    _hiddenIsolationNames.Clear();
                _hiddenIsolationActive = hiddenIsolation;
                _hiddenIsolationIgnoresLobby = hiddenIgnoresLobby;
                if (hiddenIsolation)
                    RefreshHiddenIsolationNames();
                _onlineRaceMemberCount = onlineMembers;
                _freeRoamIsolationActive = freeRoamIsolation;
                _freeRoamHiddenActive = freeRoamHidden;
                _freeRoamIsolationVersion = freeRoamVersion;
                _remoteCollisionIgnored = ignoreCollision;
                _collisionLocalCar = ignoreCollision ? localCar : null;
            }

            foreach (var playerCarData in PlayerCars)
            {
                var player = Utility.GetPlayer(playerCarData.PlayerID);
                ApplyRemoteIsolation(playerCarData, player, stateChanged);
            }
        }

        internal static bool LocalSequenceIsolated => IsLocalPlayerInSequence();

        private static bool IsLocalPlayerInSequence()
        {
            if (CarController.Config == null || !CarController.Config.CutsceneIsolation)
                return false;
            var worldHandler = WorldHandler.instance;
            var player = worldHandler != null ? worldHandler.GetCurrentPlayer() : null;
            return player != null && player.IsBusyWithSequence();
        }

        private bool ShouldHideRemotePlayer(ushort playerId)
        {
            if (_remotePlayersHidden)
                return true;
            if (_onlineRaceIsolationActive)
                return OnlineRaceManager.Instance == null || !OnlineRaceManager.Instance.IsMember(playerId);
            return _freeRoamIsolationActive && OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.IsInOtherActiveRace(playerId);
        }

        private bool IsRaceIsolated(ushort playerId)
        {
            var manager = OnlineRaceManager.Instance;
            if (manager == null)
                return false;
            if (manager.RaceActive)
                return !manager.IsMember(playerId);
            return _freeRoamIsolationActive && manager.IsInOtherActiveRace(playerId);
        }

        public static bool IsPlayerIsolated(ushort playerId)
        {
            return Instance != null && Instance.ShouldHideRemotePlayer(playerId);
        }

        public static bool IsHiddenIsolationActive => Instance != null && (Instance._hiddenIsolationActive || Instance._freeRoamHiddenActive);

        public static bool IsPlayerNonexistent(ushort playerId)
        {
            if (Instance == null || (!Instance._hiddenIsolationActive && !Instance._freeRoamHiddenActive))
                return false;
            var client = ClientController.Instance;
            if (client == null || playerId == client.LocalID)
                return false;
            if (!Instance._hiddenIsolationActive)
                return Instance.ShouldHideRemotePlayer(playerId);
            return Instance._hiddenIsolationIgnoresLobby || OnlineRaceManager.Instance == null || !OnlineRaceManager.Instance.IsMember(playerId);
        }

        public static bool IsHiddenIsolationAuthorAllowed(string author)
        {
            if (Instance == null || string.IsNullOrEmpty(author))
                return true;
            if (Instance._hiddenIsolationActive)
            {
                Instance.RefreshHiddenIsolationNames();
                return Instance._hiddenIsolationNames.Contains(author);
            }
            if (!Instance._freeRoamHiddenActive)
                return true;
            var client = ClientController.Instance;
            if (client == null || client.Players == null)
                return true;
            foreach (var pair in client.Players)
            {
                var clientState = pair.Value == null ? null : pair.Value.ClientState;
                if (clientState != null && clientState.Name == author && pair.Key != client.LocalID && Instance.ShouldHideRemotePlayer(pair.Key))
                    return false;
            }
            return true;
        }

        private void RefreshHiddenIsolationNames()
        {
            var settings = MPSettings.Instance;
            if (settings != null && !string.IsNullOrEmpty(settings.PlayerName))
                _hiddenIsolationNames.Add(settings.PlayerName);
            var client = ClientController.Instance;
            if (client == null || client.Players == null)
                return;
            var onlineManager = OnlineRaceManager.Instance;
            foreach (var pair in client.Players)
            {
                var clientState = pair.Value == null ? null : pair.Value.ClientState;
                if (clientState == null || string.IsNullOrEmpty(clientState.Name))
                    continue;
                if (pair.Key == client.LocalID || (!_hiddenIsolationIgnoresLobby && onlineManager != null && onlineManager.IsMember(pair.Key)))
                    _hiddenIsolationNames.Add(clientState.Name);
            }
        }

        private List<MinimapMarkerInfo> CollectMinimapMarkers()
        {
            var markers = _minimapMarkers;
            markers.Clear();
            if (PlayerCars == null)
                return markers;

            for (var i = 0; i < PlayerCars.Count; i++)
            {
                var playerCarData = PlayerCars[i];
                if (playerCarData == null || playerCarData.Car == null)
                    continue;
                if (ShouldHideRemotePlayer(playerCarData.PlayerID))
                    continue;

                var player = Utility.GetPlayer(playerCarData.PlayerID);
                markers.Add(new MinimapMarkerInfo
                {
                    PlayerID = playerCarData.PlayerID,
                    WorldPosition = playerCarData.Car.transform.position,
                    Color = GetPlayerIconColor(playerCarData.PlayerID),
                    Character = player != null ? player.character : Characters.dj,
                    Position = OnlineRaceManager.Instance != null ? OnlineRaceManager.Instance.GetRacePosition(playerCarData.PlayerID) : 0
                });
            }

            return markers;
        }

        private static int GetLocalRacePosition()
        {
            return OnlineRaceManager.Instance != null ? OnlineRaceManager.Instance.CurrentRacePosition : 0;
        }

        private static int? GetChatCanvasSortingOrder()
        {
            var chatUI = ChatUI.Instance;
            if (chatUI == null)
                return null;
            var canvasTransform = chatUI.transform.Find("Canvas");
            if (canvasTransform == null)
                return null;
            var canvas = canvasTransform.GetComponent<Canvas>();
            return canvas != null ? canvas.sortingOrder : (int?)null;
        }

        private static bool GetIsChatFocused()
        {
            var chatUI = ChatUI.Instance;
            return chatUI != null && chatUI.State == ChatUI.States.Focused;
        }

        private void ApplyConnectedPlayerIsolation()
        {
            var client = ClientController.Instance;
            if (client == null || client.Players == null)
                return;

            foreach (var pair in client.Players)
            {
                var playerId = pair.Key;
                if (playerId == client.LocalID)
                    continue;
                var mpPlayer = pair.Value;
                if (mpPlayer == null)
                    continue;
                var player = mpPlayer.Player;
                if (ShouldHideRemotePlayer(playerId))
                {
                    _isolationCustomVisibilityPlayers.Add(playerId);
                    _isolationCustomTransformPlayers.Add(playerId);
                    mpPlayer.CustomVisibility = true;
                    mpPlayer.CustomTransform = true;
                    KeepIsolatedPlayerFrozen(playerId, player);
                }
                else
                {
                    var hasRemoteCar = _playerCarsById.TryGetValue(playerId, out var playerCarData) &&
                        playerCarData != null && playerCarData.LastPacket != null &&
                        (!string.IsNullOrEmpty(playerCarData.LastPacket.CarInternalName) || playerCarData.LastPacket.DriverPlayerID != ushort.MaxValue);
                    if (_isolationCustomVisibilityPlayers.Remove(playerId))
                    {
                        mpPlayer.CustomVisibility = hasRemoteCar;
                        if (!hasRemoteCar && player != null && player.characterVisual != null)
                            player.characterVisual.gameObject.SetActive(true);
                    }
                    if (_isolationCustomTransformPlayers.Remove(playerId))
                    {
                        _isolatedPlayerRoots.Remove(playerId);
                        mpPlayer.CustomTransform = hasRemoteCar;
                        if (!hasRemoteCar && player != null)
                        {
                            player.EnablePlayer();
                            UnmutePlayerAudio(player);
                        }
                    }
                }
            }
        }

        private void RestoreIsolationCustomVisibility()
        {
            var client = ClientController.Instance;
            if (client != null && client.Players != null)
            {
                foreach (var playerId in _isolationCustomVisibilityPlayers)
                {
                    if (!client.Players.TryGetValue(playerId, out var mpPlayer) || mpPlayer == null)
                        continue;
                    var hasRemoteCar = _playerCarsById != null && _playerCarsById.TryGetValue(playerId, out var playerCarData) &&
                        playerCarData != null && playerCarData.LastPacket != null &&
                        (!string.IsNullOrEmpty(playerCarData.LastPacket.CarInternalName) || playerCarData.LastPacket.DriverPlayerID != ushort.MaxValue);
                    mpPlayer.CustomVisibility = hasRemoteCar;
                    if (!hasRemoteCar && mpPlayer.Player != null && mpPlayer.Player.characterVisual != null)
                        mpPlayer.Player.characterVisual.gameObject.SetActive(true);
                }
            }
            _isolationCustomVisibilityPlayers.Clear();
        }

        private void RestoreIsolationCustomTransform()
        {
            var client = ClientController.Instance;
            if (client != null && client.Players != null)
            {
                foreach (var playerId in _isolationCustomTransformPlayers)
                {
                    if (!client.Players.TryGetValue(playerId, out var mpPlayer) || mpPlayer == null)
                        continue;
                    var hasRemoteCar = _playerCarsById != null && _playerCarsById.TryGetValue(playerId, out var playerCarData) &&
                        playerCarData != null && playerCarData.LastPacket != null &&
                        (!string.IsNullOrEmpty(playerCarData.LastPacket.CarInternalName) || playerCarData.LastPacket.DriverPlayerID != ushort.MaxValue);
                    mpPlayer.CustomTransform = hasRemoteCar;
                    if (!hasRemoteCar && mpPlayer.Player != null)
                        mpPlayer.Player.EnablePlayer();
                }
            }
            _isolationCustomTransformPlayers.Clear();
            _isolatedPlayerRoots.Clear();
        }

        private void KeepIsolatedPlayerFrozen(ushort playerId, Player player)
        {
            var playerRoot = player != null ? player.gameObject : null;
            if (!_isolatedPlayerRoots.TryGetValue(playerId, out var isolatedRoot) || isolatedRoot != playerRoot)
            {
                FreezeIsolatedPlayer(player);
                _isolatedPlayerRoots[playerId] = playerRoot;
            }
            else if (player != null)
            {
                player.CompletelyStop();
                player.DisablePlayer();
                if (player.characterVisual != null && player.characterVisual.gameObject.activeSelf)
                    player.characterVisual.gameObject.SetActive(false);
            }
        }

        private void FreezeIsolatedPlayer(Player player)
        {
            if (player == null)
                return;
            player.CompletelyStop();
            player.DisablePlayer();
            if (player.characterVisual != null && player.characterVisual.gameObject.activeSelf)
                player.characterVisual.gameObject.SetActive(false);
            var particles = player.GetComponentsInChildren<ParticleSystem>(true);
            for (var i = 0; i < particles.Length; i++)
            {
                if (particles[i] == null)
                    continue;
                particles[i].Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            var trails = player.GetComponentsInChildren<TrailRenderer>(true);
            for (var i = 0; i < trails.Length; i++)
            {
                if (trails[i] != null)
                    trails[i].Clear();
            }
            var playerAudioSources = player.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < playerAudioSources.Length; i++)
            {
                if (playerAudioSources[i] != null)
                    playerAudioSources[i].mute = true;
            }
            SetRemoteRenderersHidden(player.gameObject);
        }

        private void UnmutePlayerAudio(Player player)
        {
            if (player == null)
                return;
            var playerAudioSources = player.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < playerAudioSources.Length; i++)
            {
                if (playerAudioSources[i] != null)
                    playerAudioSources[i].mute = false;
            }
        }

        private void ApplyRemoteIsolation(PlayerCarData playerCarData, Player player, bool force = false)
        {
            if (playerCarData == null)
                return;
            var playerRoot = player == null ? null : player.gameObject;
            var carRoot = playerCarData.Car == null ? null : playerCarData.Car.gameObject;
            var playerRootChanged = force || playerCarData.IsolatedPlayerRoot != playerRoot;
            var carRootChanged = force || playerCarData.IsolatedCarRoot != carRoot;

            var hideThisPlayer = ShouldHideRemotePlayer(playerCarData.PlayerID);
            if (hideThisPlayer)
            {
                if (playerRootChanged)
                    SetRemoteRenderersHidden(playerRoot);
                if (carRootChanged)
                {
                    SetRemoteRenderersHidden(carRoot);
                    MuteIsolatedCarAudio(playerCarData.Car);
                    if (playerCarData.Car != null)
                        playerCarData.Car.PlayNetworkDeathRespawnMask(false);
                }
                FreezeIsolatedCar(playerCarData.Car);
            }
            else if (carRootChanged)
            {
                UnfreezeIsolatedCar(playerCarData.Car);
                UnmuteIsolatedCarAudio(playerCarData.Car);
            }

            if (_remoteCollisionIgnored && _collisionLocalCar != null)
            {
                if (playerRootChanged)
                    IgnoreRemoteRootCollision(playerRoot);
                if (carRootChanged)
                    IgnoreRemoteRootCollision(carRoot);
            }

            playerCarData.IsolatedPlayerRoot = playerRoot;
            playerCarData.IsolatedCarRoot = carRoot;
        }

        private void FreezeIsolatedCar(DrivableCar car)
        {
            if (car == null || car.Rigidbody == null || car.Rigidbody.isKinematic)
                return;
            car.Rigidbody.velocity = Vector3.zero;
            car.Rigidbody.angularVelocity = Vector3.zero;
            car.Rigidbody.isKinematic = true;
        }

        private void UnfreezeIsolatedCar(DrivableCar car)
        {
            if (car == null || car.Rigidbody == null || !car.Rigidbody.isKinematic || car.NetworkTransformControlled)
                return;
            car.Rigidbody.isKinematic = false;
        }

        private void MuteIsolatedCarAudio(DrivableCar car)
        {
            if (car == null)
                return;
            var carAudioSources = car.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < carAudioSources.Length; i++)
            {
                if (carAudioSources[i] != null)
                    carAudioSources[i].mute = true;
            }
        }

        private void UnmuteIsolatedCarAudio(DrivableCar car)
        {
            if (car == null)
                return;
            var carAudioSources = car.GetComponentsInChildren<AudioSource>(true);
            for (var i = 0; i < carAudioSources.Length; i++)
            {
                if (carAudioSources[i] != null)
                    carAudioSources[i].mute = false;
            }
        }

        private void SetRemoteRenderersHidden(GameObject root)
        {
            if (root == null)
                return;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null)
                    continue;
                if (!_remoteRendererStates.ContainsKey(renderer))
                    _remoteRendererStates.Add(renderer, renderer.enabled);
                renderer.enabled = false;
            }
            foreach (var collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null)
                    continue;
                if (!_remoteColliderStates.ContainsKey(collider))
                    _remoteColliderStates.Add(collider, collider.enabled);
                collider.enabled = false;
            }
        }

        private void RestoreRemoteRenderers()
        {
            foreach (var state in _remoteRendererStates)
            {
                if (state.Key != null)
                    state.Key.enabled = state.Value;
            }
            _remoteRendererStates.Clear();
            foreach (var state in _remoteColliderStates)
            {
                if (state.Key != null)
                    state.Key.enabled = state.Value;
            }
            _remoteColliderStates.Clear();
        }


        private void UpdateTimeTrialNameplates(bool inSequence)
        {
            var settings = MPSettings.Instance;
            if (settings == null)
                return;

            if (CarController.TimeTrialActive || inSequence)
            {
                if (!_timeTrialNameplatesOverridden)
                {
                    _timeTrialPreviousShowNameplates = settings.ShowNamePlates;
                    _timeTrialNameplatesOverridden = true;
                }
                if (settings.ShowNamePlates)
                    HideNameplatesWithoutSaving(settings);
            }
            else
            {
                RestoreTimeTrialNameplates();
            }
        }

        private static void HideNameplatesWithoutSaving(MPSettings settings)
        {
            var entry = ShowNamePlatesEntry(settings);
            var configFile = entry.ConfigFile;
            var saveOnConfigSet = configFile.SaveOnConfigSet;
            configFile.SaveOnConfigSet = false;
            try
            {
                entry.Value = false;
            }
            finally
            {
                configFile.SaveOnConfigSet = saveOnConfigSet;
            }
        }

        private void RestoreTimeTrialNameplates()
        {
            if (!_timeTrialNameplatesOverridden)
                return;
            var settings = MPSettings.Instance;
            if (settings != null)
                settings.ShowNamePlates = _timeTrialPreviousShowNameplates;
            _timeTrialNameplatesOverridden = false;
        }

        private void IgnoreRemoteRootCollision(GameObject remoteRoot)
        {
            if (remoteRoot == null || _collisionLocalCar == null)
                return;
            var localColliders = _collisionLocalCar.GetComponentsInChildren<Collider>(true);
            var remoteColliders = remoteRoot.GetComponentsInChildren<Collider>(true);
            foreach (var localCollider in localColliders)
            {
                if (localCollider == null)
                    continue;
                foreach (var remoteCollider in remoteColliders)
                {
                    if (remoteCollider == null || remoteCollider == localCollider)
                        continue;
                    var first = localCollider.GetInstanceID();
                    var second = remoteCollider.GetInstanceID();
                    var minimum = Math.Min(first, second);
                    var maximum = Math.Max(first, second);
                    var key = ((long)minimum << 32) ^ (uint)maximum;
                    if (_remoteCollisionPairs.ContainsKey(key))
                        continue;
                    Physics.IgnoreCollision(localCollider, remoteCollider, true);
                    _remoteCollisionPairs.Add(key, new RemoteCollisionPair
                    {
                        Local = localCollider,
                        Remote = remoteCollider
                    });
                }
            }
        }

        private void RestoreRemoteCollisionPairs()
        {
            foreach (var pair in _remoteCollisionPairs.Values)
            {
                if (pair.Local != null && pair.Remote != null)
                    Physics.IgnoreCollision(pair.Local, pair.Remote, false);
            }
            _remoteCollisionPairs.Clear();
        }
    }
}
