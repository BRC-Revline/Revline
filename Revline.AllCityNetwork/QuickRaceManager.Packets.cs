using BombRushMP.Common;
using BombRushMP.Common.Networking;
using BombRushMP.Common.Packets;
using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class QuickRaceManager : MonoBehaviour
    {
        private void OnPacketReceived(ushort senderId, byte[] data)
        {
            if (data == null || data.Length < 2 || data[0] != PacketVersion || !Connected || senderId == Client.LocalID)
                return;
            try
            {
                using (var ms = new MemoryStream(data, 2, data.Length - 2))
                using (var reader = new BinaryReader(ms))
                    HandlePacket(senderId, data[1], ms, reader);
            }
            catch (EndOfStreamException)
            {
            }
        }

        private void HandlePacket(ushort senderId, byte type, MemoryStream ms, BinaryReader reader)
        {
            var now = Time.unscaledTime;
            var online = Online;
            var fromLobby = online != null && online.InLobby && online.IsMember(senderId);
            var fromLobbyHost = fromLobby && senderId == online.HostId;
            var fromTargetHost = senderId == _targetHostId;
            switch (type)
            {
                case PacketQuery:
                {
                    var kind = ms.Length >= 1 ? reader.ReadByte() : KindQuick;
                    if (kind == KindQuick && !IsSameQuickRaceRevision(ms, reader))
                        return;
                    if (kind == KindQuick && HostingIntermission)
                    {
                        var intermissionTotal = online.MemberCount + _lateJoiners.Count;
                        if (intermissionTotal < OnlineRaceManager.MaximumPlayers && GetTargetGuid() != Guid.Empty)
                            SendToPlayer(senderId, PacketAdvert, AdvertPayload(intermissionTotal));
                        return;
                    }
                    if (!AcceptingJoins || !_hosting || kind != Kind || _noPlayersTime >= 0f || GetTargetGuid() == Guid.Empty)
                        return;
                    if (_custom && !_lobbyOpen)
                        return;
                    var total = 1 + RemoteCount();
                    if (total < OnlineRaceManager.MaximumPlayers)
                        SendToPlayer(senderId, PacketAdvert, AdvertPayload(total));
                    return;
                }
                case PacketAdvert:
                {
                    var guid = new Guid(reader.ReadBytes(16));
                    var hostToken = reader.ReadUInt32();
                    var count = (int)reader.ReadByte();
                    var kind = reader.ReadByte();
                    reader.ReadBoolean();
                    var hostName = reader.ReadString();
                    var intermission = ms.Position < ms.Length && reader.ReadBoolean();
                    if (kind == KindQuick && !IsSameQuickRaceRevision(ms, reader))
                        return;
                    var hasStage = _stageByGuid.TryGetValue(guid, out var stage);
                    if ((!hasStage && kind != KindCustom) || count >= OnlineRaceManager.MaximumPlayers)
                        return;
                    if (kind == KindQuick && !_custom && _hosting && _state == QuickRaceState.Gathering && hasStage && hostToken != _token && RemoteCount() == 0 && _noPlayersTime < 0f && (intermission || (stage == _targetStage && (count > 1 || hostToken > _token))))
                    {
                        MergeIntoLobby(senderId);
                        return;
                    }
                    if (kind == KindQuick && _state == QuickRaceState.Searching && !_custom)
                    {
                        if (FindCandidate(hostToken) != null)
                            return;
                        _candidates.Add(new Candidate
                        {
                            HostId = senderId,
                            Stage = stage,
                            LobbyId = hostToken,
                            Count = count,
                            Local = false,
                            Intermission = intermission
                        });
                        return;
                    }
                    if (kind != KindCustom || !IsBrowsing)
                        return;
                    for (var i = 0; i < _browseResults.Count; i++)
                    {
                        if (_browseResults[i].HostToken == hostToken)
                            return;
                    }
                    _browseResults.Add(new CustomRaceLobbyInfo
                    {
                        HostId = senderId,
                        HostToken = hostToken,
                        Stage = hasStage ? stage : int.MinValue,
                        TrackName = !hasStage ? "Missing track!!" : _trackNames.TryGetValue(stage, out var trackName) ? trackName : "Unknown Track",
                        HostName = string.IsNullOrEmpty(hostName) ? "Player" : hostName,
                        Count = count
                    });
                    BrowseVersion++;
                    return;
                }
                case PacketJoinRequest:
                {
                    var token = reader.ReadUInt32();
                    var kind = reader.ReadByte();
                    var name = reader.ReadString();
                    if (kind == KindQuick && !IsSameQuickRaceRevision(ms, reader))
                    {
                        SendToPlayer(senderId, PacketJoinReject, null);
                        return;
                    }
                    if (kind == KindQuick && HostingIntermission)
                    {
                        AcceptLateJoiner(senderId, token, name, now);
                        return;
                    }
                    if (!IsHostingLobby || kind != Kind || _noPlayersTime >= 0f)
                    {
                        SendToPlayer(senderId, PacketJoinReject, null);
                        return;
                    }
                    var participant = FindRemote(token);
                    var total = 1 + RemoteCount();
                    if (participant == null)
                    {
                        if (!AcceptingJoins || total >= OnlineRaceManager.MaximumPlayers || (_custom && !_lobbyOpen))
                        {
                            SendToPlayer(senderId, PacketJoinReject, null);
                            return;
                        }
                        participant = new Participant { Token = token, Remote = true };
                        _participants.Add(participant);
                        total++;
                        StatusVersion++;
                    }
                    participant.PlayerId = senderId;
                    participant.LastSeen = now;
                    participant.Name = name;
                    SendToPlayer(senderId, PacketJoinAccept, AdvertPayload(total));
                    return;
                }
                case PacketJoinAccept:
                {
                    var guid = new Guid(reader.ReadBytes(16));
                    var hostToken = reader.ReadUInt32();
                    var count = (int)reader.ReadByte();
                    reader.ReadByte();
                    var open = reader.ReadBoolean();
                    var hostName = reader.ReadString();
                    if (_state == QuickRaceState.Queued && (fromTargetHost || (hostToken != 0 && hostToken == _targetHostToken)))
                    {
                        _migrateUntil = 0f;
                        _targetHostId = senderId;
                        _playerCount = count;
                        _lastStatusTime = now;
                        StatusVersion++;
                        return;
                    }
                    var hasStage = _stageByGuid.TryGetValue(guid, out var stage);
                    if (_state != QuickRaceState.Joining || _joiningLocal || !fromTargetHost || (!hasStage && !_custom))
                    {
                        SendToPlayer(senderId, PacketLeave, TokenPayload());
                        return;
                    }
                    if (!hasStage)
                    {
                        SendToPlayer(senderId, PacketLeave, TokenPayload());
                        Fail(MissingTrackJoinMessage);
                        return;
                    }
                    _targetStage = hasStage ? stage : int.MinValue;
                    _targetLobbyId = 0;
                    _targetHostToken = hostToken;
                    _playerCount = count;
                    _lobbyOpen = open;
                    _hostName = hostName;
                    _lastStatusTime = now;
                    _lastLocalId = Client.LocalID;
                    SetState(QuickRaceState.Queued);
                    return;
                }
                case PacketJoinReject:
                    if (!fromTargetHost)
                        return;
                    if (_state == QuickRaceState.Joining && !_joiningLocal)
                    {
                        if (_custom)
                            Fail("Could not join that race lobby.");
                        else
                            TryNextCandidate();
                    }
                    else if (_state == QuickRaceState.Queued && _migrateUntil <= 0f)
                    {
                        Fail(_custom ? "The race lobby is no longer available." : "The quick race is no longer available.");
                    }
                    return;
                case PacketStatus:
                {
                    var count = (int)reader.ReadByte();
                    var seconds = (int)reader.ReadUInt16();
                    var statusToken = reader.ReadUInt32();
                    var guid = new Guid(reader.ReadBytes(16));
                    var laps = (int)reader.ReadByte();
                    var open = reader.ReadBoolean();
                    var stayAfterRace = reader.ReadBoolean();
                    var starting = reader.ReadBoolean();
                    var successorToken = reader.ReadUInt32();
                    var successorId = reader.ReadUInt16();
                    var nameCount = Mathf.Min(reader.ReadByte(), OnlineRaceManager.MaximumPlayers);
                    var names = new List<string>(nameCount);
                    for (var i = 0; i < nameCount; i++)
                        names.Add(reader.ReadString());
                    var itemsEnabled = ms.Position >= ms.Length || reader.ReadBoolean();
                    if ((_state == QuickRaceState.Idle || _missingTrackDropPending) && _droppedHostToken != 0 && statusToken == _droppedHostToken)
                    {
                        _droppedHostToken = 0;
                        SendToPlayer(senderId, PacketLeave, System.BitConverter.GetBytes(_droppedToken));
                        return;
                    }
                    if (_missingTrackDropPending)
                        return;
                    if (_custom && !_hosting && starting && (_state == QuickRaceState.Queued || _state == QuickRaceState.Launched) && statusToken != 0 && statusToken == _targetHostToken && guid != Guid.Empty && !_stageByGuid.ContainsKey(guid))
                    {
                        _targetHostId = senderId;
                        _hostStarting = true;
                        _hostStartingNewTrack = true;
                        BeginMissingTrackDrop(senderId, statusToken);
                        UpdateSearchPopup();
                        return;
                    }
                    var fromHost = fromTargetHost || (statusToken != 0 && statusToken == _targetHostToken);
                    if (!_custom && _hosting && _state == QuickRaceState.Gathering && statusToken != 0 && statusToken == _formerHostToken)
                    {
                        SendToPlayer(senderId, PacketMerge, TokenPayload());
                        return;
                    }
                    if (_hostTraveling && fromHost && senderId != _hostTravelId)
                        _hostTraveling = false;
                    if (_custom && _state == QuickRaceState.Launched && !_hosting && statusToken != 0 && statusToken == _targetHostToken)
                    {
                        _targetHostId = senderId;
                        _stayAfterRace = stayAfterRace;
                        var newTrack = !_stageByGuid.TryGetValue(guid, out var hostStage) || hostStage != CurrentStage;
                        if (_hostStarting != starting || _hostStartingNewTrack != newTrack)
                        {
                            if (_hostStarting && !starting)
                                LaunchSequence++;
                            _hostStarting = starting;
                            _hostStartingNewTrack = newTrack;
                            UpdateSearchPopup();
                        }
                        _playerCount = count;
                        _lobbyNames.Clear();
                        _lobbyNames.AddRange(names);
                        StatusVersion++;
                        SendToPlayer(senderId, PacketAck, AckPayload(guid));
                        return;
                    }
                    var queued = _state == QuickRaceState.Queued && fromHost;
                    var member = _state == QuickRaceState.Gathering && !_hosting && fromLobbyHost;
                    if (!queued && !member)
                        return;
                    if (queued)
                    {
                        _targetHostId = senderId;
                        _migrateUntil = 0f;
                        _successorToken = successorToken;
                        _successorId = successorId;
                        if (_custom)
                        {
                            _targetStage = _stageByGuid.TryGetValue(guid, out var stage) ? stage : int.MinValue;
                            _lapCount = Mathf.Clamp(laps, 0, MaximumLapCount);
                            _itemsEnabled = itemsEnabled;
                            _lobbyOpen = open;
                            _stayAfterRace = stayAfterRace;
                            if (!starting)
                                _hostStartPending = false;
                            if (_hostStarting != starting)
                            {
                                _hostStarting = starting;
                                UpdateSearchPopup();
                            }
                        }
                    }
                    _playerCount = count;
                    _lobbyNames.Clear();
                    _lobbyNames.AddRange(names);
                    _statusSeconds = seconds;
                    _statusSecondsTime = now;
                    _lastStatusTime = now;
                    StatusVersion++;
                    if (queued)
                        SendToPlayer(senderId, PacketAck, AckPayload(guid));
                    return;
                }
                case PacketAck:
                {
                    var ackToken = reader.ReadUInt32();
                    var lateJoiner = FindLateJoiner(ackToken);
                    if (lateJoiner != null)
                    {
                        lateJoiner.PlayerId = senderId;
                        lateJoiner.LastSeen = now;
                        return;
                    }
                    if (!IsHostingLobby)
                        return;
                    var participant = FindRemote(ackToken);
                    if (participant == null)
                        return;
                    participant.PlayerId = senderId;
                    participant.LastSeen = now;
                    participant.MissingTrack = ms.Length - ms.Position >= 16 ? new Guid(reader.ReadBytes(16)) : Guid.Empty;
                    return;
                }
                case PacketLeave:
                {
                    var leaveToken = reader.ReadUInt32();
                    var leavingJoiner = FindLateJoiner(leaveToken);
                    if (leavingJoiner != null)
                    {
                        _lateJoiners.Remove(leavingJoiner);
                        StatusVersion++;
                        return;
                    }
                    var hostingRace = (_hosting && _state == QuickRaceState.Preparing) || (_state == QuickRaceState.Launched && online != null && online.IsHost);
                    if (!IsHostingLobby && !hostingRace)
                        return;
                    var participant = hostingRace ? FindRaceParticipant(leaveToken, senderId) : FindRemote(leaveToken);
                    if (participant == null)
                        return;
                    RemoveRemoteParticipant(participant);
                    return;
                }
                case PacketCancel:
                    if (!fromTargetHost)
                        return;
                    if (_custom && !_hosting)
                    {
                        CloseByHost();
                        return;
                    }
                    if (_state == QuickRaceState.Queued && _migrateUntil <= 0f)
                        OnQueuedHostLost(now);
                    else if (_state == QuickRaceState.Queued || (_state == QuickRaceState.Joining && !_joiningLocal))
                        OnHostLeft();
                    else if (_custom && !_hosting)
                        _targetHostToken = 0;
                    return;
                case PacketMerge:
                {
                    var hostToken = reader.ReadUInt32();
                    if (_custom || !_hosting || _state != QuickRaceState.Gathering || FindRemote(hostToken) == null)
                        return;
                    MergeIntoHost(senderId, hostToken, now);
                    return;
                }
                case PacketKick:
                    if (!fromTargetHost || !_custom || _hosting)
                        return;
                    KickedFromLobby();
                    return;
                case PacketLaunch:
                {
                    if (_missingTrackDropPending)
                        return;
                    var quickRelaunch = !_custom && _state == QuickRaceState.Launched && QuickRaceEnding && KeepRacing && fromLobbyHost;
                    if (!quickRelaunch && (!fromTargetHost || (_state != QuickRaceState.Queued && !(_custom && !_hosting && _state == QuickRaceState.Launched))))
                    {
                        if ((fromTargetHost || fromLobbyHost) && _state != QuickRaceState.Traveling)
                            SendToPlayer(senderId, PacketLeave, TokenPayload());
                        return;
                    }
                    if (quickRelaunch)
                    {
                        _hosting = false;
                        _targetHostId = senderId;
                        _raceEndAt = 0f;
                        _nextSearchAt = 0f;
                        _finishedRaceLobbyId = 0;
                    }
                    _participants.Clear();
                    if (!_stageByGuid.TryGetValue(new Guid(reader.ReadBytes(16)), out var stage))
                    {
                        BeginMissingTrackDrop(senderId, reader.ReadUInt32());
                        return;
                    }
                    _targetStage = stage;
                    _targetLobbyId = 0;
                    _targetHostToken = reader.ReadUInt32();
                    _slot = reader.ReadByte();
                    _lapCount = Mathf.Clamp(reader.ReadByte(), 0, MaximumLapCount);
                    _stayAfterRace = reader.ReadBoolean();
                    _itemsEnabled = ms.Position >= ms.Length || reader.ReadBoolean();
                    if (ms.Position < ms.Length)
                        ReadParticipants(reader, ms.Length - ms.Position);
                    _hostStarting = false;
                    _hostStartPending = false;
                    _pendingPlacement = default;
                    if (!_returnPoint.Valid)
                        SaveReturnPoint();
                    _arrivedTime = -1f;
                    SetState(QuickRaceState.Traveling);
                    if (CurrentStage != _targetStage)
                        ExitStage((Stage)_targetStage);
                    return;
                }
                case PacketParticipants:
                    if (fromLobbyHost && !online.IsHost)
                        OnParticipantsReceived(online, reader, ms.Length, now);
                    return;
                case PacketGridDeadline:
                    if (fromLobbyHost && !online.IsHost && _state == QuickRaceState.Launched)
                        _gridDeadline = now + reader.ReadSingle();
                    return;
                case PacketReady:
                    if (!fromLobby || _state != QuickRaceState.Launched)
                        return;
                    MarkReady(reader.ReadUInt32(), senderId);
                    return;
                case PacketEndRace:
                {
                    if (_missingTrackDropPending)
                        return;
                    var hostToken = reader.ReadUInt32();
                    if (!_custom || _hosting || _state != QuickRaceState.Launched || hostToken == 0 || hostToken != _targetHostToken || online == null || !online.InLobby)
                        return;
                    _quitKeepKart = true;
                    if (_hostStarting)
                        RevlineRaceEvents.RaiseRaceRestartPending();
                    else
                        Notify(HostEndedRaceMessage);
                    online.QuitRace(true);
                    return;
                }
                case PacketHostTravel:
                {
                    var hostToken = reader.ReadUInt32();
                    if (!_custom || _hosting || hostToken == 0 || hostToken != _targetHostToken)
                        return;
                    _hostTraveling = true;
                    _hostTravelId = senderId;
                    return;
                }
                case PacketNextTrack:
                {
                    if (!fromLobbyHost || _custom || _state != QuickRaceState.Launched)
                        return;
                    if (_stageByGuid.TryGetValue(new Guid(reader.ReadBytes(16)), out var nextStage))
                    {
                        _nextStage = nextStage;
                        _nextStageFromHost = true;
                        StatusVersion++;
                    }
                    return;
                }
                case PacketTooLate:
                    if (fromLobbyHost && _state == QuickRaceState.Launched)
                        Fail("The race has already started.");
                    return;
            }
        }

        private void OnParticipantsReceived(OnlineRaceManager online, BinaryReader reader, long length, float now)
        {
            if (length < 1)
                return;
            var count = Mathf.Min(reader.ReadByte(), OnlineRaceManager.MaximumPlayers);
            if (length < 1 + count * 8)
                return;
            if (_state == QuickRaceState.Idle || (_state == QuickRaceState.Joining && _joiningLocal))
            {
                if (online.RaceActive || !online.IsQuickRace || online.IsCustomRace || online.CurrentLobbyId == _ignoredLobbyId)
                    return;
                if (_state == QuickRaceState.Idle)
                {
                    ResetSession();
                    _token = NewToken();
                }
                EnterGatheringAsMember(online);
            }
            var localId = online.LocalPlayerId;
            var localSlot = -1;
            _participants.Clear();
            for (var i = 0; i < count; i++)
            {
                var participant = ReadParticipant(reader);
                _participants.Add(participant);
                if (participant.PlayerId == localId)
                    localSlot = participant.Slot;
            }
            if (_state != QuickRaceState.Gathering || _hosting)
                return;
            if (localSlot < 0)
            {
                Fail("Could not join the quick race.");
                return;
            }
            if (!_returnPoint.Valid)
                SaveReturnPoint();
            BeginLaunched(localSlot, now);
            StartGrid(online);
        }

        private void ReadParticipants(BinaryReader reader, long remaining)
        {
            var count = Mathf.Min(reader.ReadByte(), OnlineRaceManager.MaximumPlayers);
            if (remaining < 1 + count * 8)
                return;
            _participants.Clear();
            for (var i = 0; i < count; i++)
                _participants.Add(ReadParticipant(reader));
        }

        private static Participant ReadParticipant(BinaryReader reader)
        {
            return new Participant
            {
                PlayerId = reader.ReadUInt16(),
                Token = reader.ReadUInt32(),
                Slot = (sbyte)reader.ReadByte(),
                Ready = reader.ReadBoolean()
            };
        }

        private Participant FindRemote(uint token)
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote && _participants[i].Token == token)
                    return _participants[i];
            }
            return null;
        }

        private Participant FindRaceParticipant(uint token, ushort playerId)
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                var participant = _participants[i];
                if (participant.PlayerId != Client.LocalID && ((token != 0 && participant.Token == token) || participant.PlayerId == playerId))
                    return participant;
            }
            return null;
        }

        private Participant FindRemoteByPlayer(ushort playerId)
        {
            for (var i = 0; i < _participants.Count; i++)
            {
                if (_participants[i].Remote && _participants[i].PlayerId == playerId)
                    return _participants[i];
            }
            return null;
        }

        private Participant FindLateJoiner(uint token)
        {
            for (var i = 0; i < _lateJoiners.Count; i++)
            {
                if (_lateJoiners[i].Token == token)
                    return _lateJoiners[i];
            }
            return null;
        }

        private void AcceptLateJoiner(ushort senderId, uint token, string name, float now)
        {
            var online = Online;
            var joiner = FindLateJoiner(token);
            var total = online.MemberCount + _lateJoiners.Count;
            if (joiner == null)
            {
                if (total >= OnlineRaceManager.MaximumPlayers)
                {
                    SendToPlayer(senderId, PacketJoinReject, null);
                    return;
                }
                joiner = new Participant { Token = token, Remote = true };
                _lateJoiners.Add(joiner);
                total++;
                if (_aloneAfterRace && !_rescueBonusUsed)
                {
                    _rescueBonusUsed = true;
                    _raceEndAt = now + LoneRescueDelay;
                }
                StatusVersion++;
            }
            joiner.PlayerId = senderId;
            joiner.LastSeen = now;
            joiner.Name = name;
            SendToPlayer(senderId, PacketJoinAccept, AdvertPayload(total));
            _playerCount = total;
            _nextStatusTime = now + StatusInterval;
            SendStatus();
        }

        private void StepLateJoiners(float now)
        {
            for (var i = _lateJoiners.Count - 1; i >= 0; i--)
            {
                if (now - _lateJoiners[i].LastSeen > RemoteTimeout)
                {
                    _lateJoiners.RemoveAt(i);
                    StatusVersion++;
                }
            }
            if (_lateJoiners.Count == 0 || now < _nextStatusTime)
                return;
            _nextStatusTime = now + StatusInterval;
            _playerCount = Online.MemberCount + _lateJoiners.Count;
            SendStatus();
        }

        private byte[] AdvertPayload(int count)
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(GetTargetGuid().ToByteArray());
                writer.Write(_token);
                writer.Write((byte)Mathf.Clamp(count, 0, byte.MaxValue));
                writer.Write(Kind);
                writer.Write(_lobbyOpen);
                writer.Write(GetLocalName());
                writer.Write(HostingIntermission);
                writer.Write(QuickRaceRevision);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private static bool IsSameQuickRaceRevision(MemoryStream ms, BinaryReader reader)
        {
            return ms.Length - ms.Position >= 4 && reader.ReadInt32() == QuickRaceRevision;
        }

        private static byte[] BuildQuickQueryPayload()
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(KindQuick);
                writer.Write(QuickRaceRevision);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private byte[] JoinRequestPayload()
        {
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(_token);
                writer.Write(Kind);
                writer.Write(GetLocalName());
                writer.Write(QuickRaceRevision);
                writer.Flush();
                return ms.ToArray();
            }
        }

        private static string GetLocalName()
        {
            var name = Utility.GetLocalPlayerDisplayName();
            return string.IsNullOrEmpty(name) ? "Player" : name;
        }

        private Guid GetTargetGuid()
        {
            var stage = HostingIntermission && _guidByStage.ContainsKey(_nextStage) ? _nextStage : _targetStage;
            return _guidByStage.TryGetValue(stage, out var guid) ? guid : Guid.Empty;
        }

        private byte[] TokenPayload()
        {
            return System.BitConverter.GetBytes(_token);
        }

        private byte[] AckPayload(Guid guid)
        {
            if (guid == Guid.Empty || _stageByGuid.ContainsKey(guid))
                return TokenPayload();
            var payload = new byte[20];
            System.BitConverter.GetBytes(_token).CopyTo(payload, 0);
            guid.ToByteArray().CopyTo(payload, 4);
            return payload;
        }

        private static byte[] BuildPacket(byte type, byte[] payload)
        {
            var length = payload != null ? payload.Length : 0;
            var data = new byte[2 + length];
            data[0] = PacketVersion;
            data[1] = type;
            if (length > 0)
                System.Buffer.BlockCopy(payload, 0, data, 2, length);
            return data;
        }

        private static void SendToPlayer(ushort playerId, byte type, byte[] payload)
        {
            if (!Connected || playerId == 0)
                return;
            Client.SendCustomPacketToPlayer(BuildPacket(type, payload), PacketGuid, playerId, IMessage.SendModes.ReliableUnordered);
        }

        private static void BroadcastToLobby(byte type, byte[] payload)
        {
            var online = Online;
            if (!Connected || online == null || !online.InLobby)
                return;
            Client.BroadcastCustomPacketToCurrentLobby(BuildPacket(type, payload), PacketGuid, IMessage.SendModes.ReliableUnordered);
        }

        private static void SendGlobal(byte type, byte[] payload)
        {
            if (!Connected)
                return;
            var packet = new ClientCustomPacket
            {
                CustomPacketId = Compression.HashString(PacketGuid),
                Data = BuildPacket(type, payload),
                SendMode = IMessage.SendModes.ReliableUnordered,
                TargetMode = GlobalTarget
            };
            Client.SendPacket(packet, IMessage.SendModes.ReliableUnordered, NetChannels.Custom);
        }

        private static uint NewToken()
        {
            return (uint)UnityEngine.Random.Range(1, int.MaxValue);
        }

        private static void Notify(string message)
        {
            if (Core.Instance != null && Core.Instance.UIManager != null)
                Core.Instance.UIManager.ShowNotification(message);
        }

        private static void ClosePhone()
        {
            if (!CarController.IsPhoneOut())
                return;
            var phone = WorldHandler.instance.GetCurrentPlayer().phone;
            phone.ReturnToHome();
            phone.TurnOff(false);
        }

        private static void NotifyClosed(string message)
        {
            ClosePhone();
            Notify(message);
        }
    }
}
