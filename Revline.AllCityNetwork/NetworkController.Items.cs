using BombRushMP.Plugin;
using Revline.Common;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public partial class NetworkController : MonoBehaviour
    {
        public static bool IsNonAuthoritativeItem(DrivableCar ownerCar)
        {
            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive)
                return false;
            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            return ownerCar == null || ownerCar != localCar;
        }
        
        public void ReportLocalItemHit(DrivableCar ownerCar, DrivableCar hitCar, bool notifyOwner = true, byte item = UnknownHitItem) // Item hit confirmation
        {
            if (ownerCar == null || hitCar == null)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive)
                return;

            var ownerPlayerId = GetPlayerIdForCar(ownerCar);
            var hitPlayerId = GetPlayerIdForCar(hitCar);
            if (ownerPlayerId == 0 || hitPlayerId == 0)
                return;
            if (!raceManager.IsMember(ownerPlayerId) || !raceManager.IsMember(hitPlayerId))
                return;

            if (ownerPlayerId == hitPlayerId)
            {
                if (hitPlayerId == LocalPlayerId)
                    LocalItemHitByPlayer?.Invoke(ownerPlayerId);
                return;
            }

            if (hitPlayerId == LocalPlayerId)
            {
                _localItemHitTimes[ownerPlayerId] = Time.unscaledTime;
                LocalItemHitByPlayer?.Invoke(ownerPlayerId);
            }

            if (ownerPlayerId == LocalPlayerId)
            {
                if (notifyOwner)
                    NotifyLocalItemHit(hitPlayerId, item);
                return;
            }

            if (!notifyOwner || hitPlayerId != LocalPlayerId || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(ItemHitConfirmPacketVersion);
            writer.Write(hitPlayerId);
            writer.Write(item);
            writer.Flush();
            ClientController.Instance.SendCustomPacketToPlayer(
                ms.ToArray(),
                ItemHitConfirmPacketGUID,
                ownerPlayerId,
                BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        public ushort GetPlayerIdForCar(DrivableCar car)
        {
            if (car == null)
                return 0;

            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (car == localCar)
                return LocalPlayerId;

            if (_playerCarsById != null)
            {
                foreach (var pair in _playerCarsById)
                {
                    if (pair.Value != null && pair.Value.Car == car)
                        return pair.Key;
                }
            }

            if (PlayerCars != null)
            {
                for (var i = 0; i < PlayerCars.Count; i++)
                {
                    var playerCar = PlayerCars[i];
                    if (playerCar != null && playerCar.Car == car)
                        return playerCar.PlayerID;
                }
            }

            return 0;
        }

        public void ReportProjectileItemHit(DrivableCar ownerCar, DrivableCar hitCar, Vector3 hitPoint, byte damageType, bool localDamageApplied = true, byte item = UnknownHitItem) 
        {
            if (ownerCar == null || hitCar == null || (damageType != ProjectileDamageSpinout && damageType != ProjectileDamageTumble))
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive)
                return;

            // Use recent local positions to verify projectile hit to compensate for the stupid network delay
            var ownerPlayerId = GetPlayerIdForCar(ownerCar);
            var hitPlayerId = GetPlayerIdForCar(hitCar);
            if (ownerPlayerId == 0 || hitPlayerId == 0)
                return;
            if (!raceManager.IsMember(ownerPlayerId) || !raceManager.IsMember(hitPlayerId))
                return;
            if (ownerPlayerId == hitPlayerId)
            {
                if (localDamageApplied)
                    ReportLocalItemHit(ownerCar, hitCar, true, item);
                return;
            }

            if (ownerPlayerId == LocalPlayerId && hitPlayerId != LocalPlayerId)
            {
                if (ClientController.Instance == null || !ClientController.Instance.Connected)
                    return;

                var claimPoint = hitCar.Rigidbody != null ? hitCar.Rigidbody.worldCenterOfMass : hitPoint;
                using var ms = new MemoryStream();
                using var writer = new BinaryWriter(ms);
                writer.Write(ProjectileHitClaimPacketVersion);
                writer.Write(hitPlayerId);
                writer.Write(damageType);
                writer.Write(claimPoint.x);
                writer.Write(claimPoint.y);
                writer.Write(claimPoint.z);
                writer.Write(item);
                writer.Flush();
                ClientController.Instance.SendCustomPacketToPlayer(
                    ms.ToArray(),
                    ProjectileHitClaimPacketGUID,
                    hitPlayerId,
                    BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
                return;
            }

            if (localDamageApplied)
                ReportLocalItemHit(ownerCar, hitCar, true, item);
        }

        private void OnProjectileHitClaimPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == LocalPlayerId || data == null || data.Length < 16)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive || !raceManager.IsMember(playerId) || !raceManager.IsMember(LocalPlayerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != ProjectileHitClaimPacketVersion)
                return;

            var targetPlayerId = reader.ReadUInt16();
            var damageType = reader.ReadByte();
            var hitPoint = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            var item = ms.Position < ms.Length ? reader.ReadByte() : UnknownHitItem;
            if (targetPlayerId != LocalPlayerId || (damageType != ProjectileDamageSpinout && damageType != ProjectileDamageTumble))
                return;
            if (!ValidateLagCompensation(hitPoint))
                return;
            if (_localItemHitTimes.TryGetValue(playerId, out var lastHitTime) && Time.unscaledTime - lastHitTime <= ProjectileLagHistoryDuration)
                return;

            var localCar = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            var ownerCar = GetPlayersCar(playerId);
            if (localCar == null || ownerCar == null)
                return;
            if (item == (byte)Revline.TrackToolbox.RevlineItemType.DJMask && localCar.DJMaskInvincibilityActive)
                return;

            var applied = damageType == ProjectileDamageSpinout
                ? localCar.TryApplySpinoutHit()
                : localCar.TryApplyMissileHit();
            if (!applied)
                return;
            LocalProjectileHitApplied?.Invoke(ownerCar, item);
            ReportLocalItemHit(ownerCar, localCar, true, item);
        }

        private bool ValidateLagCompensation(Vector3 hitPoint)
        {
            if (_projectileLagHistoryCount <= 0)
                return false;

            var now = Time.unscaledTime;
            var radiusSquared = ProjectileLagValidationRadius * ProjectileLagValidationRadius;
            for (var i = 0; i < _projectileLagHistoryCount; i++)
            {
                var index = (_projectileLagHistoryHead + _projectileLagHistoryCount - 1 - i + ProjectileLagHistoryCapacity) % ProjectileLagHistoryCapacity;
                var snapshot = _projectileLagHistory[index];
                if (now - snapshot.Time > ProjectileLagHistoryDuration)
                    break;
                if ((snapshot.Position - hitPoint).sqrMagnitude <= radiusSquared)
                    return true;
            }
            return false;
        }

        private void RecordLagSnapshot()
        {
            var raceManager = OnlineRaceManager.Instance;
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (raceManager == null || !raceManager.RaceActive || car == null || car.Rigidbody == null)
            {
                _projectileLagHistoryCount = 0;
                _projectileLagHistoryHead = 0;
                _projectileLagHistoryCar = car;
                return;
            }

            if (_projectileLagHistoryCar != car)
            {
                _projectileLagHistoryCount = 0;
                _projectileLagHistoryHead = 0;
                _projectileLagHistoryCar = car;
            }

            var writeIndex = (_projectileLagHistoryHead + _projectileLagHistoryCount) % ProjectileLagHistoryCapacity;
            _projectileLagHistory[writeIndex] = new LagCompensationSnapshot
            {
                Position = car.Rigidbody.worldCenterOfMass,
                Time = Time.unscaledTime
            };
            if (_projectileLagHistoryCount < ProjectileLagHistoryCapacity)
                _projectileLagHistoryCount++;
            else
                _projectileLagHistoryHead = (_projectileLagHistoryHead + 1) % ProjectileLagHistoryCapacity;
        }

        private void NotifyLocalItemHit(ushort hitPlayerId, byte item)
        {
            if (hitPlayerId == 0 || hitPlayerId == LocalPlayerId)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive || !raceManager.IsMember(hitPlayerId))
                return;

            LocalItemHitPlayer?.Invoke(hitPlayerId, item);
        }

        private void OnItemHitConfirmPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == LocalPlayerId || data == null || data.Length < 3)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager == null || !raceManager.RaceActive || !raceManager.IsMember(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != ItemHitConfirmPacketVersion)
                return;

            var hitPlayerId = reader.ReadUInt16();
            if (hitPlayerId != playerId)
                return;

            NotifyLocalItemHit(hitPlayerId, ms.Position < ms.Length ? reader.ReadByte() : UnknownHitItem);
        }

        // BoomBox attachment sync
        public void BroadcastBoomBoxAttach(ushort ownerPlayerId, uint instanceId, DrivableCar targetCar)
        {
            if (ownerPlayerId == 0 || instanceId == 0 || targetCar == null || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;

            var targetPlayerId = GetPlayerIdForCar(targetCar);
            if (targetPlayerId == 0 || (LocalPlayerId != ownerPlayerId && LocalPlayerId != targetPlayerId))
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.RaceActive && (!raceManager.IsMember(ownerPlayerId) || !raceManager.IsMember(LocalPlayerId) || !raceManager.IsMember(targetPlayerId)))
                return;
            if (raceManager != null && raceManager.InLobby)
            {
                raceManager.BroadcastBoomBoxAttach(ownerPlayerId, instanceId, targetPlayerId);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(BoomBoxAttachPacketVersion);
            writer.Write(ownerPlayerId);
            writer.Write(instanceId);
            writer.Write(targetPlayerId);
            writer.Flush();
            var data = ms.ToArray();
            if (raceManager != null && raceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(data, BoomBoxAttachPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(data, BoomBoxAttachPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnBoomBoxAttachPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == LocalPlayerId || data == null || data.Length < 9)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.RaceActive && !raceManager.IsMember(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != BoomBoxAttachPacketVersion)
                return;

            var ownerPlayerId = reader.ReadUInt16();
            var instanceId = reader.ReadUInt32();
            var targetPlayerId = reader.ReadUInt16();
            if (ownerPlayerId == 0 || instanceId == 0 || targetPlayerId == 0 || (playerId != ownerPlayerId && playerId != targetPlayerId))
                return;
            if (raceManager != null && raceManager.RaceActive && (!raceManager.IsMember(ownerPlayerId) || !raceManager.IsMember(targetPlayerId)))
                return;

            _pendingBoomBoxAttachTargets[GetBoomBoxAttachKey(ownerPlayerId, instanceId)] = targetPlayerId;
            BoomBoxAttached?.Invoke(ownerPlayerId, instanceId, targetPlayerId);
        }

        public void BroadcastBoomBoxDetach(ushort ownerPlayerId, uint instanceId, Vector3 velocity)
        {
            if (ownerPlayerId == 0 || instanceId == 0 || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.RaceActive && (!raceManager.IsMember(ownerPlayerId) || !raceManager.IsMember(LocalPlayerId)))
                return;
            if (raceManager != null && raceManager.InLobby)
            {
                raceManager.BroadcastBoomBoxDetach(ownerPlayerId, instanceId, velocity);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(BoomBoxDetachPacketVersion);
            writer.Write(ownerPlayerId);
            writer.Write(instanceId);
            writer.Write(velocity.x);
            writer.Write(velocity.y);
            writer.Write(velocity.z);
            writer.Flush();
            var data = ms.ToArray();
            if (raceManager != null && raceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(data, BoomBoxDetachPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(data, BoomBoxDetachPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnBoomBoxDetachPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == LocalPlayerId || data == null || data.Length < 19)
                return;

            var raceManager = OnlineRaceManager.Instance;
            if (raceManager != null && raceManager.RaceActive && !raceManager.IsMember(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != BoomBoxDetachPacketVersion)
                return;

            var ownerPlayerId = reader.ReadUInt16();
            var instanceId = reader.ReadUInt32();
            var velocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            if (ownerPlayerId == 0 || instanceId == 0)
                return;
            if (raceManager != null && raceManager.RaceActive && !raceManager.IsMember(ownerPlayerId))
                return;

            BoomBoxDetached?.Invoke(ownerPlayerId, instanceId, velocity);
        }

        public bool TryGetPendingBoomBoxAttachTarget(ushort ownerPlayerId, uint instanceId, out ushort targetPlayerId)
        {
            targetPlayerId = 0;
            return instanceId != 0 && _pendingBoomBoxAttachTargets.TryGetValue(GetBoomBoxAttachKey(ownerPlayerId, instanceId), out targetPlayerId);
        }

        public void ConsumePendingBoomBoxAttach(ushort ownerPlayerId, uint instanceId)
        {
            if (instanceId != 0)
                _pendingBoomBoxAttachTargets.Remove(GetBoomBoxAttachKey(ownerPlayerId, instanceId));
        }

        private static ulong GetBoomBoxAttachKey(ushort ownerPlayerId, uint instanceId)
        {
            return ((ulong)ownerPlayerId << 32) | instanceId;
        }

        public bool ConsumePendingBoomBoxStackRemoval(ushort ownerPlayerId, uint instanceId)
        {
            return instanceId != 0 && _pendingBoomBoxStackRemovals.Remove(GetBoomBoxAttachKey(ownerPlayerId, instanceId));
        }

        // Item and hazards sync
        public void BroadcastItemActivation(byte itemType, uint instanceId = 0, NetworkItemPlacement placement = default)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
            {
                onlineRaceManager.BroadcastItemActivation(itemType, instanceId, placement);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(ItemActivationPacketVersion);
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
            ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), ItemActivationPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnItemActivationPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 2)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            var version = reader.ReadByte();
            if (version != 0 && version != ItemActivationPacketVersion)
                return;
            var itemType = reader.ReadByte();
            var instanceId = 0u;
            var placement = NetworkItemPlacement.None;
            if (version >= 1 && ms.Position + 4 <= ms.Length)
                instanceId = reader.ReadUInt32();
            if (version >= 1 && ms.Position < ms.Length && reader.ReadBoolean() && ms.Position + 28 <= ms.Length)
            {
                placement = NetworkItemPlacement.FromPose(
                    new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                    new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
            }
            PlayerItemActivated?.Invoke(playerId, itemType, instanceId, placement);
        }

        public void BroadcastOilSpillConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (instanceId == 0 || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
            {
                onlineRaceManager.BroadcastOilSpillConsumed(ownerPlayerId, instanceId);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(OilSpillConsumedPacketVersion);
            writer.Write(ownerPlayerId);
            writer.Write(instanceId);
            writer.Flush();
            var data = ms.ToArray();
            if (OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(data, OilSpillConsumedPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(data, OilSpillConsumedPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnOilSpillConsumedPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 7)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != OilSpillConsumedPacketVersion)
                return;
            var ownerPlayerId = reader.ReadUInt16();
            var instanceId = reader.ReadUInt32();
            if (IsRaceIsolated(ownerPlayerId))
                return;
            OilSpillConsumed?.Invoke(ownerPlayerId, instanceId);
        }


        public void BroadcastProximityMineConsumed(ushort ownerPlayerId, uint instanceId)
        {
            if (instanceId == 0 || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
            {
                onlineRaceManager.BroadcastProximityMineConsumed(ownerPlayerId, instanceId);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(ProximityMineConsumedPacketVersion);
            writer.Write(ownerPlayerId);
            writer.Write(instanceId);
            writer.Flush();
            var data = ms.ToArray();
            if (OnlineRaceManager.Instance != null && OnlineRaceManager.Instance.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(data, ProximityMineConsumedPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(data, ProximityMineConsumedPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnProximityMineConsumedPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 7)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != ProximityMineConsumedPacketVersion)
                return;
            var ownerPlayerId = reader.ReadUInt16();
            var instanceId = reader.ReadUInt32();
            if (IsRaceIsolated(ownerPlayerId))
                return;
            ProximityMineConsumed?.Invoke(ownerPlayerId, instanceId);
        }

        public void BroadcastHazardStackRemoved(byte hazardType, ushort ownerPlayerId, uint instanceId)
        {
            if (hazardType > 2 || ownerPlayerId == 0 || instanceId == 0 || ClientController.Instance == null || !ClientController.Instance.Connected)
                return;

            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
            {
                onlineRaceManager.BroadcastHazardStackRemoved(hazardType, ownerPlayerId, instanceId);
                return;
            }

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(HazardStackRemovedPacketVersion);
            writer.Write(hazardType);
            writer.Write(ownerPlayerId);
            writer.Write(instanceId);
            writer.Flush();
            ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), HazardStackRemovedPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnHazardStackRemovedPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 8)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != HazardStackRemovedPacketVersion)
                return;
            var hazardType = reader.ReadByte();
            var ownerPlayerId = reader.ReadUInt16();
            var instanceId = reader.ReadUInt32();
            if (hazardType > 2 || ownerPlayerId == 0 || instanceId == 0)
                return;
            if (IsRaceIsolated(ownerPlayerId))
                return;
            if (hazardType == 2)
                _pendingBoomBoxStackRemovals.Add(GetBoomBoxAttachKey(ownerPlayerId, instanceId));
            HazardStackRemoved?.Invoke(hazardType, ownerPlayerId, instanceId);
        }
    }
}
