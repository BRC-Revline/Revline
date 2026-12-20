using BombRushMP.Common.Networking;
using BombRushMP.Plugin;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public sealed partial class OnlineRaceManager : MonoBehaviour
    {
        // Race Packets
        private void BroadcastControl(byte packetType, byte[] payload)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(PacketVersion);
                writer.Write(packetType);
                if (payload != null)
                    writer.Write(payload);
                writer.Flush();
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), PacketGuid, IMessage.SendModes.ReliableUnordered);
            }
        }

        // Item Packets
        public void BroadcastItemActivation(byte itemType, uint instanceId = 0, NetworkItemPlacement placement = default)
        {
            if (!InLobby)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(itemType);
                writer.Write(instanceId);
                writer.Write(placement.HasValue);
                if (placement.HasValue)
                {
                    writer.Write(placement.Position.x);
                    writer.Write(placement.Position.y);
                    writer.Write(placement.Position.z);
                    writer.Write(placement.Rotation.x);
                    writer.Write(placement.Rotation.y);
                    writer.Write(placement.Rotation.z);
                    writer.Write(placement.Rotation.w);
                }
                writer.Flush();
                BroadcastControl(PacketItemActivation, ms.ToArray());
            }
        }

        public void BroadcastOilSpillConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (!InLobby || instanceId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(ownerPlayerId);
                writer.Write(instanceId);
                writer.Flush();
                BroadcastControl(PacketOilSpillConsumed, ms.ToArray());
            }
        }

        public void BroadcastMissileTarget(uint instanceId, ushort targetPlayerId)
        {
            if (!InLobby || instanceId == 0 || targetPlayerId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(instanceId);
                writer.Write(targetPlayerId);
                writer.Flush();
                BroadcastControl(PacketMissileTarget, ms.ToArray());
            }
        }

        public void BroadcastProximityMineConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (!InLobby || instanceId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(ownerPlayerId);
                writer.Write(instanceId);
                writer.Flush();
                BroadcastControl(PacketProximityMineConsumed, ms.ToArray());
            }
        }

        public void BroadcastHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (!InLobby || instanceId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(hazardType);
                writer.Write(ownerPlayerId);
                writer.Write(instanceId);
                writer.Flush();
                BroadcastControl(PacketHazardStackRemoved, ms.ToArray());
            }
        }

        public void BroadcastBoomBoxAttach(ushort ownerPlayerId, uint instanceId, ushort targetPlayerId)
        {
            if (!InLobby || ownerPlayerId == 0 || instanceId == 0 || targetPlayerId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(ownerPlayerId);
                writer.Write(instanceId);
                writer.Write(targetPlayerId);
                writer.Flush();
                BroadcastControl(PacketBoomBoxAttach, ms.ToArray());
            }
        }

        public void BroadcastBoomBoxDetach(ushort ownerPlayerId, uint instanceId, Vector3 velocity)
        {
            if (!InLobby || ownerPlayerId == 0 || instanceId == 0)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(ownerPlayerId);
                writer.Write(instanceId);
                writer.Write(velocity.x);
                writer.Write(velocity.y);
                writer.Write(velocity.z);
                writer.Flush();
                BroadcastControl(PacketBoomBoxDetach, ms.ToArray());
            }
        }

        public void BroadcastItemBoxBroken(Vector3 position)
        {
            if (!InLobby)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(position.x);
                writer.Write(position.y);
                writer.Write(position.z);
                writer.Flush();
                BroadcastControl(PacketItemBoxBroken, ms.ToArray());
            }
        }

        public void BroadcastActivationGroup(int activeGroup, int inactiveGroup)
        {
            if (!InLobby || !_raceActive)
                return;
            BroadcastControl(PacketActivationGroup, new[] { (byte)activeGroup, (byte)inactiveGroup });
        }

        private void SendControlToPlayer(ushort playerId, byte packetType, byte[] payload)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            using (var ms = new MemoryStream())
            using (var writer = new BinaryWriter(ms))
            {
                writer.Write(PacketVersion);
                writer.Write(packetType);
                if (payload != null)
                    writer.Write(payload);
                writer.Flush();
                ClientController.Instance.SendCustomPacketToPlayer(ms.ToArray(), PacketGuid, playerId, IMessage.SendModes.ReliableUnordered);
            }
        }


        private static double GetMonotonicSeconds()
        {
            return System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;
        }

        private void OnPacketReceived(ushort senderId, byte[] data)
        {
            if (data == null || data.Length < 2 || senderId == LocalPlayerId)
                return;
            if (!InLobby)
            {
                if (_raceActive)
                    OnMigrationPacketReceived(senderId, data);
                return;
            }
            if (!IsMember(senderId))
                return;
            using (var ms = new MemoryStream(data))
            using (var reader = new BinaryReader(ms))
            {
                if (reader.ReadByte() != PacketVersion)
                    return;
                var type = reader.ReadByte();
                if (type == PacketItemActivation)
                {
                    if (ms.Position + 5 > ms.Length)
                        return;
                    var itemType = reader.ReadByte();
                    var instanceId = reader.ReadUInt32();
                    var placement = NetworkItemPlacement.None;
                    if (ms.Position < ms.Length && reader.ReadBoolean() && ms.Position + 28 <= ms.Length)
                    {
                        placement = NetworkItemPlacement.FromPose(
                            new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                            new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                    }
                    PlayerItemActivated?.Invoke(senderId, itemType, instanceId, placement);
                    return;
                }
                if (type == PacketMissileTarget)
                {
                    if (ms.Position + 6 > ms.Length)
                        return;
                    var instanceId = reader.ReadUInt32();
                    var targetPlayerId = reader.ReadUInt16();
                    if (instanceId == 0 || !IsMember(targetPlayerId))
                        return;
                    MissileTargetLocked?.Invoke(senderId, instanceId, targetPlayerId);
                    return;
                }
                if (type == PacketOilSpillConsumed)
                {
                    if (ms.Position + 6 > ms.Length)
                        return;
                    var ownerPlayerId = reader.ReadUInt16();
                    var instanceId = reader.ReadUInt32();
                    if (instanceId == 0 || !IsMember(ownerPlayerId))
                        return;
                    OilSpillConsumed?.Invoke(ownerPlayerId, instanceId);
                    return;
                }
                if (type == PacketProximityMineConsumed)
                {
                    if (ms.Position + 6 > ms.Length)
                        return;
                    var ownerPlayerId = reader.ReadUInt16();
                    var instanceId = reader.ReadUInt32();
                    if (instanceId == 0 || !IsMember(ownerPlayerId))
                        return;
                    ProximityMineConsumed?.Invoke(ownerPlayerId, instanceId);
                    return;
                }
                if (type == PacketHazardStackRemoved)
                {
                    if (ms.Position + 7 > ms.Length)
                        return;
                    var hazardType = reader.ReadByte();
                    var ownerPlayerId = reader.ReadUInt16();
                    var instanceId = reader.ReadUInt32();
                    if (hazardType > 2 || instanceId == 0 || !IsMember(ownerPlayerId))
                        return;
                    HazardStackRemoved?.Invoke(hazardType, ownerPlayerId, instanceId);
                    return;
                }
                if (type == PacketBoomBoxAttach)
                {
                    if (ms.Position + 8 > ms.Length)
                        return;
                    var ownerPlayerId = reader.ReadUInt16();
                    var instanceId = reader.ReadUInt32();
                    var targetPlayerId = reader.ReadUInt16();
                    if (ownerPlayerId == 0 || instanceId == 0 || targetPlayerId == 0 || !IsMember(ownerPlayerId) || !IsMember(targetPlayerId))
                        return;
                    if (senderId != ownerPlayerId && senderId != targetPlayerId)
                        return;
                    BoomBoxAttached?.Invoke(senderId, ownerPlayerId, instanceId, targetPlayerId);
                    return;
                }
                if (type == PacketBoomBoxDetach)
                {
                    if (ms.Position + 18 > ms.Length)
                        return;
                    var ownerPlayerId = reader.ReadUInt16();
                    var instanceId = reader.ReadUInt32();
                    var velocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    if (ownerPlayerId == 0 || instanceId == 0 || !IsMember(ownerPlayerId))
                        return;
                    BoomBoxDetached?.Invoke(senderId, ownerPlayerId, instanceId, velocity);
                    return;
                }
                if (type == PacketActivationGroup)
                {
                    if (!_raceActive || ms.Position + 2 > ms.Length)
                        return;
                    var activeGroup = (int)reader.ReadByte();
                    var inactiveGroup = (int)reader.ReadByte();
                    if (activeGroup < 1 || activeGroup > 9 || inactiveGroup < 1 || inactiveGroup > 9 || activeGroup == inactiveGroup)
                        return;
                    ActivationGroupChanged?.Invoke(activeGroup, inactiveGroup);
                    return;
                }
                if (type == PacketItemBoxBroken)
                {
                    if (ms.Position + 12 > ms.Length)
                        return;
                    var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    ItemBoxBroken?.Invoke(senderId, position);
                    return;
                }
                if (type == PacketRaceProgress)
                {
                    if (!_raceActive || !_raceProgressActive || ms.Position + 17 > ms.Length)
                        return;
                    var state = new RaceProgressState
                    {
                        CompletedLaps = reader.ReadInt32(),
                        CheckpointIndex = reader.ReadInt32(),
                        SegmentProgress = Mathf.Clamp01(reader.ReadSingle()),
                        Finished = reader.ReadBoolean(),
                        RaceTime = reader.ReadSingle(),
                        ReceivedAt = Time.unscaledTime
                    };
                    state.FinishTime = state.Finished ? state.RaceTime : 0f;
                    _raceProgress.TryGetValue(senderId, out var previousState);
                    if (previousState != null && previousState.Finished)
                    {
                        state.Finished = true;
                        state.FinishTime = previousState.FinishTime;
                        state.FinishPlace = previousState.FinishPlace;
                    }
                    UpdateContinuousProgress(state, previousState);
                    var justFinished = state.Finished && (previousState == null || !previousState.Finished);
                    _raceProgress[senderId] = state;
                    RecalculateRacePosition();
                    if (justFinished)
                        _nextProgressBroadcastTime = 0f;
                    if (justFinished && IsHost)
                        QueueFinishPlacementFinalization(senderId);
                    return;
                }

                if (type == PacketFinishPlacement)
                {
                    if (CurrentNativeLobby.LobbyState.HostId != senderId || !_raceActive || !_raceProgressActive || ms.Position + 1 > ms.Length)
                        return;
                    var placementCount = reader.ReadByte();
                    for (var i = 0; i < placementCount && ms.Position + 10 <= ms.Length; i++)
                        ApplyHostFinishPlacement(reader.ReadUInt16(), reader.ReadInt32(), reader.ReadSingle());
                    return;
                }
                if (type == PacketIntroSkipped)
                {
                    if (!IsHost || !_raceActive || _raceProgressActive)
                        return;
                    _raceIntroSkippedPlayers.Add(senderId);
                    TryAccelerateRaceStart();
                    return;
                }
                if (type == PacketAccelerateRaceStart)
                {
                    if (CurrentNativeLobby.LobbyState.HostId != senderId || ms.Position + 8 > ms.Length)
                        return;
                    AdjustScheduledRaceStart(reader.ReadDouble());
                    return;
                }
                if (type == PacketSpecialItemCooldown)
                {
                    SpecialItemCooldownReset?.Invoke();
                    return;
                }

                if (type == PacketClockReply)
                {
                    if (!IsHost || ms.Position + 29 > ms.Length)
                        return;
                    var session = reader.ReadInt32();
                    reader.ReadByte();
                    var hostSend = reader.ReadDouble();
                    var clientReceive = reader.ReadDouble();
                    var clientSend = reader.ReadDouble();
                    if (session != _clockSyncSession || !_clockSyncStates.TryGetValue(senderId, out var syncState))
                        return;
                    var hostReceive = GetMonotonicSeconds();
                    var roundTrip = (hostReceive - hostSend) - (clientSend - clientReceive);
                    if (roundTrip < 0d)
                        roundTrip = 0d;
                    var offset = ((clientReceive - hostSend) + (clientSend - hostReceive)) * 0.5d;
                    syncState.Samples++;
                    if (roundTrip < syncState.BestRoundTripSeconds)
                    {
                        syncState.BestRoundTripSeconds = roundTrip;
                        syncState.BestOffsetSeconds = offset;
                    }
                    return;
                }

                if (CurrentNativeLobby.LobbyState.HostId != senderId)
                    return;
                if (type == PacketItemTargets)
                {
                    if (!_raceActive || ms.Position + 4 > ms.Length)
                        return;
                    var sourcePlayerId = reader.ReadUInt16();
                    var itemType = reader.ReadByte();
                    var targetCount = Mathf.Min(reader.ReadByte(), MaximumPlayers);
                    _itemTargets.Clear();
                    for (var i = 0; i < targetCount && ms.Position + 2 <= ms.Length; i++)
                        _itemTargets.Add(reader.ReadUInt16());
                    ItemTargetsResolved?.Invoke(sourcePlayerId, itemType, _itemTargets);
                    return;
                }
                if (type == PacketHostMigrate)
                {
                    if (!_raceActive || ms.Position + 2 > ms.Length)
                        return;
                    _migrationNewHostId = reader.ReadUInt16();
                    return;
                }
                if (type == PacketClockProbe)
                {
                    if (ms.Position + 13 > ms.Length)
                        return;
                    var clientReceive = GetMonotonicSeconds();
                    _lastClockProbeTime = Time.unscaledTime;
                    var session = reader.ReadInt32();
                    var probe = reader.ReadByte();
                    var hostSend = reader.ReadDouble();
                    var clientSend = GetMonotonicSeconds();
                    using (var replyStream = new MemoryStream())
                    using (var replyWriter = new BinaryWriter(replyStream))
                    {
                        replyWriter.Write(session);
                        replyWriter.Write(probe);
                        replyWriter.Write(hostSend);
                        replyWriter.Write(clientReceive);
                        replyWriter.Write(clientSend);
                        replyWriter.Flush();
                        SendControlToPlayer(senderId, PacketClockReply, replyStream.ToArray());
                    }
                    return;
                }
                if (type == PacketCloseLobby)
                {
                    if (_raceActive)
                        ShowHostClosedNotification();
                    LeaveLobby();
                    return;
                }
                if (type != PacketStartRace || ms.Position + 12 > ms.Length)
                    return;
                var countdownStartMonotonic = reader.ReadDouble();
                var count = Mathf.Clamp(reader.ReadInt32(), 0, MaximumPlayers);
                var members = new List<ushort>(count);
                for (var i = 0; i < count && ms.Position + 2 <= ms.Length; i++)
                    members.Add(reader.ReadUInt16());
                _lapCountOverride = ms.Position < ms.Length ? Mathf.Clamp((int)reader.ReadByte(), 0, 9) : 0;
                _itemsEnabled = ms.Position >= ms.Length || reader.ReadBoolean();
                BeginRace(members, countdownStartMonotonic);
            }
        }
    }
}
