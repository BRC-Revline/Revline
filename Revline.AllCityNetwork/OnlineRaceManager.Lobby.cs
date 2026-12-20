using BombRushMP.Common;
using BombRushMP.Common.Networking;
using BombRushMP.Common.Packets;
using BombRushMP.Plugin;
using BombRushMP.Plugin.Gamemodes;
using Revline.Common;
using Reptile;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        public void CreateLobby(bool quickRace = false, uint quickRaceToken = 0, bool customRace = false)
        {
            _lapCountOverride = 0;
            _itemsEnabled = true;
            _quickRaceLobby = quickRace;
            _customRaceLobby = quickRace && customRace;
            _quickRaceToken = quickRace ? quickRaceToken : 0u;
            var native = NativeLobbyManager;
            if (native == null || !native.CanJoinLobby())
                return;
            if (native.CurrentLobby != null)
                native.LeaveLobby();
            _hostCreatePending = true;
            _discardCreatedLobbyUntil = 0f;
            SetRaceActive(false);
            ResetRaceProgress();
            _lobbyOpen = !quickRace;
            SendCreateTaggedLobby();
        }

        public void JoinLobby(uint lobbyId)
        {
            var native = NativeLobbyManager;
            if (native == null)
                return;
            OnlineRaceLobbyInfo target = null;
            for (var i = 0; i < _lobbies.Count; i++)
            {
                if (_lobbies[i].LobbyId == lobbyId)
                {
                    target = _lobbies[i];
                    break;
                }
            }
            if (target == null || target.MemberCount >= MaximumPlayers)
                return;
            SetRaceActive(false);
            ResetRaceProgress();
            native.JoinLobby(lobbyId);
        }

        public void LeaveLobby()
        {
            var raceWasActive = _raceActive;
            SetRaceActive(false);
            ResetRaceProgress();
            _hostCreatePending = false;
            _localLeavePending = true;
            NativeLobbyManager?.LeaveLobby();
            if (raceWasActive)
            {
                LeavingLocally = true;
                try
                {
                    LocalRaceEnded?.Invoke();
                }
                finally
                {
                    LeavingLocally = false;
                }
            }
        }

        public void CloseLobby()
        {
            if (!IsHost)
                return;
            BroadcastControl(PacketCloseLobby, null);
            LeaveLobby();
        }

        public void CancelLobbyCreate()
        {
            var current = CurrentNativeLobby;
            if ((_hostCreatePending || _quickRaceLobby) && current != null && current.LobbyState != null && current.LobbyState.HostId == LocalPlayerId && current.LobbyState.Gamemode == GamemodeIDs.ProSkaterScoreBattle)
            {
                _hostCreatePending = false;
                _localLeavePending = true;
                NativeLobbyManager?.LeaveLobby();
                return;
            }
            if (!_hostCreatePending)
                return;
            _hostCreatePending = false;
            _discardCreatedLobbyUntil = Time.unscaledTime + DiscardCreatedLobbySeconds;
        }

        public void SetLobbyOpen(bool open)
        {
            if (!IsHost)
                return;
            _lobbyOpen = open;
            TagCurrentLobby();
            RefreshLobbies();
        }

        public bool KickPlayer(ushort playerId)
        {
            if (!IsHost || playerId == 0 || playerId == LocalPlayerId || CurrentNativeLobby == null || playerId == CurrentNativeLobby.LobbyState.HostId)
                return false;
            try
            {
                NativeLobbyManager?.KickPlayer(playerId);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Revline] Failed to kick player from online race lobby: " + ex.Message); 
                return false;
            }
        }

        public List<ushort> GetKickablePlayerIds()
        {
            var result = new List<ushort>();
            var state = CurrentNativeLobby?.LobbyState;
            if (!IsHost || state?.Players == null)
                return result;

            foreach (var player in state.Players)
            {
                var playerId = player.Key;
                if (playerId == 0 || playerId == LocalPlayerId || playerId == state.HostId)
                    continue;
                result.Add(playerId);
            }
            return result;
        }

        public string GetPlayerDisplayName(ushort playerId)
        {
            try
            {
                if (ClientController.Instance != null &&
                    ClientController.Instance.Players != null &&
                    ClientController.Instance.Players.TryGetValue(playerId, out var player))
                {
                    var name = Utility.SanitizeDisplayName(MPUtility.GetPlayerDisplayName(player.ClientState));
                    if (!string.IsNullOrWhiteSpace(name))
                        return name;
                }
            }
            catch
            {
            }
            return "Player " + playerId;
        }


        public void SetLapCountOverride(int lapCount)
        {
            if (!IsHost || _raceStartSyncPending)
                return;
            _lapCountOverride = Mathf.Clamp(lapCount, 0, 9);
        }

        public void SetQuickRaceLapCount(int lapCount)
        {
            if (!IsQuickRace || _raceStartSyncPending)
                return;
            _lapCountOverride = Mathf.Clamp(lapCount, 0, 9);
        }

        public void SetQuickRaceItemsEnabled(bool enabled)
        {
            if (!IsQuickRace || _raceStartSyncPending)
                return;
            _itemsEnabled = enabled;
        }


        public void EndRaceForNextGrid()
        {
            if (!_raceActive || QuickRaceGridActive || _raceStartSyncPending)
                return;
            var currentCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (currentCar != null)
                currentCar.PrepareForRaceRestart();
            RevlineRaceEvents.RaiseRaceRestartPending();
            SetRaceActive(false);
            ResetRaceProgress();
            LocalRaceEnded?.Invoke();
        }

        public void RestartRace()
        {
            if (!IsHost || !InLobby || _raceStartSyncPending)
                return;
            if (_raceActive)
            {
                var currentCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
                if (currentCar != null)
                    currentCar.PrepareForRaceRestart();
                RevlineRaceEvents.RaiseRaceRestartPending();
                SetRaceActive(false);
                ResetRaceProgress();
                LocalRaceEnded?.Invoke();
            }
            StartCoroutine(SynchronizeAndStartRace());
        }

        public void QuitRace()
        {
            QuitRace(false);
        }

        public void QuitRace(bool keepCar)
        {
            if (!InLobby)
                return;
            _suppressExitHandling = true;
            try
            {
                if (IsQuickRace)
                {
                    BroadcastHostMigration();
                    LeaveLobby();
                }
                else if (IsHost)
                    CloseLobby();
                else
                    LeaveLobby();
                if (!keepCar && CarController.Instance != null && CarController.Instance.CurrentCar != null)
                    CarController.Instance.ExitCar();
            }
            finally
            {
                _suppressExitHandling = false;
            }
        }
        public static void TimeOutChat()
        {
            var chatUI = ChatUI.Instance;
            if (chatUI == null || chatUI.State == ChatUI.States.Focused)
                return;
            if (_chatHideMessagesMethod == null)
                _chatHideMessagesMethod = typeof(ChatUI).GetMethod("HideMessages", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
            _chatHideMessagesMethod?.Invoke(chatUI, null);
        }

        public bool IsMember(ushort playerId)
        {
            if (!InLobby || CurrentNativeLobby.LobbyState.Players == null)
                return false;
            return CurrentNativeLobby.LobbyState.Players.ContainsKey(playerId);
        }

        private void OnLobbyChanged()
        {
            var previousHostId = _lastRevlineLobbyHostId;
            var previousLobbyId = _lastRevlineLobbyId;
            var wasInRevlineLobby = _wasInRevlineLobby;
            var localWasHost = wasInRevlineLobby && previousHostId == LocalPlayerId;
            var raceWasActive = _raceActive;
            var current = CurrentNativeLobby;
            var inRevlineLobby = current != null && IsRevlineLobby(current);
            var currentHostId = inRevlineLobby && current.LobbyState != null ? current.LobbyState.HostId : (ushort)0;
            var connectionLost = raceWasActive && wasInRevlineLobby && !_localLeavePending && !inRevlineLobby &&
                (ClientController.Instance == null || !ClientController.Instance.Connected);
            var hostLeft = !connectionLost && raceWasActive && wasInRevlineLobby && !localWasHost && !_localLeavePending &&
                (!inRevlineLobby || currentHostId != previousHostId);

            if (connectionLost)
            {
                CancelHostMigration();
                ShowConnectionLostNotification();
            }
            else if (hostLeft && _wasQuickRaceLobby && !_allRacersFinished && !_migrationPending && NativeLobbyManager != null && !NativeLobbyManager.Lobbies.ContainsKey(previousLobbyId))
                BeginHostMigration(previousHostId, 0);
            else if (hostLeft && !_migrationPending && !(_wasQuickRaceLobby && _allRacersFinished))
                ShowHostClosedNotification();

            var ownCreatedLobby = current != null && current.LobbyState != null && current.LobbyState.HostId == LocalPlayerId;
            var discardCreatedLobby = Time.unscaledTime < _discardCreatedLobbyUntil;
            if ((_hostCreatePending || discardCreatedLobby) && ownCreatedLobby && current.LobbyState.Gamemode != GamemodeIDs.ProSkaterScoreBattle)
            {
                _hostCreatePending = false;
                _discardCreatedLobbyUntil = 0f;
                discardCreatedLobby = false;
            }
            if (discardCreatedLobby && ownCreatedLobby && !inRevlineLobby)
            {
                _discardCreatedLobbyUntil = 0f;
                _localLeavePending = true;
                NativeLobbyManager?.LeaveLobby();
            }
            else if (_hostCreatePending && ownCreatedLobby)
            {
                _hostCreatePending = false;
                _lobbyOpen = !_migrationPending && !_quickRaceLobby;
                TagCurrentLobby();
                if (_migrationPending)
                    SendMigrateLobby(current.LobbyState.Id);
            }
            if (!inRevlineLobby && !_migrationPending)
            {
                if (raceWasActive && wasInRevlineLobby && !_localLeavePending && !connectionLost)
                    _lobbyLostAt = Time.unscaledTime;
                SetRaceActive(false);
                ResetRaceProgress();
                if (raceWasActive)
                    LocalRaceEnded?.Invoke();
            }

            _wasInRevlineLobby = inRevlineLobby;
            _lastRevlineLobbyHostId = currentHostId;
            _lastRevlineLobbyId = inRevlineLobby && current.LobbyState != null ? current.LobbyState.Id : 0u;
            if (inRevlineLobby)
            {
                _wasQuickRaceLobby = IsQuickRaceLobby(current);
                _wasCustomRaceLobby = IsCustomRaceLobby(current);
                _lastQuickRaceToken = GetQuickRaceToken(current);
            }
            _localLeavePending = false;
            RefreshLobbies();
            CheckMigrationComplete();
        }

        private void OnLobbiesUpdated()
        {
            RefreshLobbies();
            var current = CurrentNativeLobby;
            if (current != null && current.LobbyState != null && IsRevlineLobby(current))
            {
                _wasInRevlineLobby = true;
                _lastRevlineLobbyHostId = current.LobbyState.HostId;
                _lastRevlineLobbyId = current.LobbyState.Id;
                _wasQuickRaceLobby = IsQuickRaceLobby(current);
                _wasCustomRaceLobby = IsCustomRaceLobby(current);
                _lastQuickRaceToken = GetQuickRaceToken(current);
            }
            CheckMigrationComplete();
            CheckDepartedRacers();
        }

        private void OnServerDisconnected()
        {
            if (_raceActive && (_wasInRevlineLobby || _migrationPending))
            {
                CancelHostMigration();
                _hostCreatePending = false;
                if (NativeLobbyManager != null && NativeLobbyManager.QueuedLobby != 0)
                    NativeLobbyManager.QueueJoinLobby(0);
                SetRaceActive(false);
                ResetRaceProgress();
                ShowConnectionLostNotification();
                LocalRaceEnded?.Invoke();
                return;
            }
            if (Time.unscaledTime - _lobbyLostAt <= ConnectionLostWindowSeconds)
                ShowConnectionLostNotification();
        }

        private void ShowConnectionLostNotification()
        {
            _lobbyLostAt = -100f;
            if (Core.Instance != null && Core.Instance.UIManager != null)
                Core.Instance.UIManager.ShowNotification(ConnectionLostMessage);
        }

        private static void ShowHostClosedNotification()
        {
            if (Core.Instance != null && Core.Instance.UIManager != null)
                Core.Instance.UIManager.ShowNotification("The host has closed the race lobby.");
        }

        private byte[] BuildLobbySettings()
        {
            var baseSettings = GamemodeFactory.GetGamemodeSettings(GamemodeIDs.ProSkaterScoreBattle);
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms, Encoding.UTF8))
            {
                baseSettings.Write(writer);
                writer.Write(LobbyMagic);
                writer.Write(LobbyVersion);
                writer.Write(_lobbyOpen);
                writer.Write((byte)(_quickRaceLobby ? (_customRaceLobby ? 2 : 1) : 0));
                writer.Write(_quickRaceToken);
                writer.Write(_raceActive);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private void SendCreateTaggedLobby()
        {
            try
            {
                ClientController.Instance.SendPacket(
                    new ClientLobbyCreate(GamemodeIDs.ProSkaterScoreBattle, BuildLobbySettings()),
                    IMessage.SendModes.ReliableUnordered,
                    NetChannels.ClientAndLobbyUpdates);
            }
            catch (Exception ex)
            {
                _hostCreatePending = false;
                Debug.LogWarning("[Revline] Failed to create online race lobby: " + ex.Message);
            }
        }

        private void TagCurrentLobby()
        {
            var native = CurrentNativeLobby;
            if (native == null || native.LobbyState == null)
                return;
            try
            {
                var bytes = BuildLobbySettings();
                ClientController.Instance.SendPacket(
                    new ClientLobbySetGamemode(GamemodeIDs.ProSkaterScoreBattle, bytes),
                    IMessage.SendModes.ReliableUnordered,
                    NetChannels.ClientAndLobbyUpdates);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Revline] Failed to tag online race lobby: " + ex.Message);
            }
        }

        public int OtherRaceMembersVersion { get; private set; }

        public bool IsInOtherActiveRace(ushort playerId)
        {
            return _otherRaceMembers.Contains(playerId);
        }

        private void RefreshOtherRaceMembers()
        {
            _otherRaceMembersScratch.Clear();
            var native = NativeLobbyManager;
            if (native != null)
            {
                var current = CurrentNativeLobby;
                var currentId = current != null && current.LobbyState != null ? current.LobbyState.Id : 0u;
                foreach (var pair in native.Lobbies)
                {
                    var lobby = pair.Value;
                    if (lobby == null || lobby.LobbyState == null || lobby.LobbyState.Players == null || lobby.LobbyState.Id == currentId || !GetRevlineLobbyRaceActive(lobby))
                        continue;
                    foreach (var playerId in lobby.LobbyState.Players.Keys)
                        _otherRaceMembersScratch.Add(playerId);
                }
            }
            if (_otherRaceMembersScratch.SetEquals(_otherRaceMembers))
                return;
            _otherRaceMembers.Clear();
            _otherRaceMembers.UnionWith(_otherRaceMembersScratch);
            OtherRaceMembersVersion++;
        }

        private static bool GetRevlineLobbyRaceActive(Lobby lobby)
        {
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return false;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) != LobbyMagic || bytes[i + 4] != LobbyVersion)
                    continue;
                return i + 11 < bytes.Length && bytes[i + 11] != 0;
            }
            return false;
        }

        private void RefreshLobbies()
        {
            RefreshOtherRaceMembers();
            _lobbies.Clear();
            var native = NativeLobbyManager;
            if (native == null)
                return;
            foreach (var pair in native.Lobbies)
            {
                var lobby = pair.Value;
                if (!IsRevlineLobby(lobby) || lobby.LobbyState == null || !GetRevlineLobbyOpen(lobby))
                    continue;
                var count = lobby.LobbyState.Players != null ? lobby.LobbyState.Players.Count : 0;
                if (count >= MaximumPlayers)
                    continue;
                var hostName = GetHostDisplayName(lobby.LobbyState.HostId);
                var quickRace = IsQuickRaceLobby(lobby);
                var customRace = IsCustomRaceLobby(lobby);
                _lobbies.Add(new OnlineRaceLobbyInfo
                {
                    LobbyId = lobby.LobbyState.Id,
                    HostId = lobby.LobbyState.HostId,
                    MemberCount = count,
                    DisplayName = hostName + (quickRace && !customRace ? "'s Quick Race (" : "'s Race (") + count + "/" + MaximumPlayers + ")",
                    QuickRace = quickRace && !customRace
                });
            }
            _lobbies.Sort((a, b) => a.LobbyId.CompareTo(b.LobbyId));
        }

        private static string GetHostDisplayName(ushort hostId)
        {
            try
            {
                if (ClientController.Instance != null &&
                    ClientController.Instance.Players != null &&
                    ClientController.Instance.Players.TryGetValue(hostId, out var player))
                {
                    var name = Utility.SanitizeDisplayName(MPUtility.GetPlayerDisplayName(player.ClientState));
                    if (!string.IsNullOrWhiteSpace(name))
                        return name;
                }
            }
            catch
            {
            }

            return "Player " + hostId;
        }

        private static bool IsRevlineLobby(Lobby lobby)
        {
            if (lobby == null || lobby.LobbyState == null)
                return false;
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return false;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) == LobbyMagic && bytes[i + 4] == LobbyVersion)
                    return true;
            }
            return false;
        }

        private static bool GetRevlineLobbyOpen(Lobby lobby)
        {
            if (lobby == null || lobby.LobbyState == null)
                return false;
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return false;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) != LobbyMagic || bytes[i + 4] != LobbyVersion)
                    continue;
                return i + 5 >= bytes.Length || bytes[i + 5] != 0;
            }
            return false;
        }

        private static bool IsQuickRaceLobby(Lobby lobby)
        {
            if (lobby == null || lobby.LobbyState == null)
                return false;
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return false;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) != LobbyMagic || bytes[i + 4] != LobbyVersion)
                    continue;
                return i + 6 < bytes.Length && bytes[i + 6] != 0;
            }
            return false;
        }

        private static bool IsCustomRaceLobby(Lobby lobby)
        {
            if (lobby == null || lobby.LobbyState == null)
                return false;
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return false;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) != LobbyMagic || bytes[i + 4] != LobbyVersion)
                    continue;
                return i + 6 < bytes.Length && bytes[i + 6] == 2;
            }
            return false;
        }

        private static uint GetQuickRaceToken(Lobby lobby)
        {
            if (lobby == null || lobby.LobbyState == null)
                return 0;
            var bytes = lobby.LobbyState.GamemodeSettings;
            if (bytes == null || bytes.Length < 5)
                return 0;
            for (var i = bytes.Length - 5; i >= 0; i--)
            {
                if (BitConverter.ToInt32(bytes, i) != LobbyMagic || bytes[i + 4] != LobbyVersion)
                    continue;
                return i + 11 <= bytes.Length ? BitConverter.ToUInt32(bytes, i + 7) : 0u;
            }
            return 0;
        }

        public uint FindQuickRaceLobby(bool openOnly, uint token = 0, bool customRace = false)
        {
            var native = NativeLobbyManager;
            if (native == null)
                return 0;
            foreach (var pair in native.Lobbies)
            {
                var lobby = pair.Value;
                if (!IsRevlineLobby(lobby) || !IsQuickRaceLobby(lobby) || IsCustomRaceLobby(lobby) != customRace)
                    continue;
                if (token != 0 && GetQuickRaceToken(lobby) != token)
                    continue;
                if (openOnly && (!GetRevlineLobbyOpen(lobby) || lobby.LobbyState.Players == null || lobby.LobbyState.Players.Count >= MaximumPlayers))
                    continue;
                return lobby.LobbyState.Id;
            }
            return 0;
        }

        public List<ushort> GetLobbyMembers()
        {
            return GetCurrentMembers();
        }

        private List<ushort> GetCurrentMembers()
        {
            var result = new List<ushort>();
            var state = CurrentNativeLobby?.LobbyState;
            if (state?.Players == null)
                return result;
            foreach (var player in state.Players)
                result.Add(player.Key);
            result.Sort();
            if (result.Remove(state.HostId))
                result.Insert(0, state.HostId);
            return result;
        }
    }
}
