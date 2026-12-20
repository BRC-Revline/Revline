using BombRushMP.Plugin;
using Revline.Common;
using Reptile;
using System.IO;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public partial class NetworkController : MonoBehaviour
    {
        // Remote kart SFX
        private void OnLocalCollisionSfxPlayed(DrivableCar car, float volumeScale)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(CollisionSfxPacketVersion);
            writer.Write(volumeScale);
            writer.Flush();

            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), CollisionSfxPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), CollisionSfxPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnCollisionSfxPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 5)
                return;
            if (PlayerData.Instance.MutePlayers)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != CollisionSfxPacketVersion)
                return;

            var car = GetPlayersCar(playerId);
            if (car == null)
                return;

            car.PlayNetworkCollisionSfx(reader.ReadSingle());
        }

        private void OnLocalKartSfxPlayed(DrivableCar car, NetworkKartSfxCue cue)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(KartSfxPacketVersion);
            writer.Write((byte)cue);
            writer.Flush();

            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), KartSfxPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), KartSfxPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnKartSfxPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 2)
                return;
            if (PlayerData.Instance.MutePlayers)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != KartSfxPacketVersion)
                return;

            var cueValue = reader.ReadByte();
            if (cueValue > (byte)NetworkKartSfxCue.SkidChirp)
                return;

            var car = GetPlayersCar(playerId);
            if (car == null)
                return;

            car.PlayNetworkKartSfx((NetworkKartSfxCue)cueValue);
        }

        private void OnLocalDeathRespawnMaskStarted(DrivableCar car)
        {
            BroadcastRespawnMaskState(car, true);
        }

        private void OnLocalDeathRespawnMaskEnded(DrivableCar car)
        {
            BroadcastRespawnMaskState(car, false);
        }

        private void BroadcastRespawnMaskState(DrivableCar car, bool started)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(RespawnMaskPacketVersion);
            writer.Write(started);
            writer.Flush();

            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), RespawnMaskPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), RespawnMaskPacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnRespawnMaskPacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 2)
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != RespawnMaskPacketVersion)
                return;

            var started = reader.ReadBoolean();
            if (started)
            {
                var onlineRaceManager = OnlineRaceManager.Instance;
                if (ShouldHideRemotePlayer(playerId) || (onlineRaceManager != null && onlineRaceManager.InLobby && !onlineRaceManager.IsMember(playerId)))
                    return;
            }

            var car = GetPlayersCar(playerId);
            if (car == null)
                return;

            car.PlayNetworkDeathRespawnMask(started);
        }

        private void OnLocalDriverVoicePlayed(DrivableCar car, AudioClipID clip, VoicePriority priority)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            using var ms = new MemoryStream();
            using var writer = new BinaryWriter(ms);
            writer.Write(DriverVoicePacketVersion);
            writer.Write((int)clip);
            writer.Write((int)priority);
            writer.Flush();

            var onlineRaceManager = OnlineRaceManager.Instance;
            if (onlineRaceManager != null && onlineRaceManager.InLobby)
                ClientController.Instance.BroadcastCustomPacketToCurrentLobby(ms.ToArray(), DriverVoicePacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
            else
                ClientController.Instance.BroadcastCustomPacket(ms.ToArray(), DriverVoicePacketGUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnDriverVoicePacketReceived(ushort playerId, byte[] data)
        {
            if (ClientController.Instance == null || playerId == ClientController.Instance.LocalID || data == null || data.Length < 9)
                return;
            if (PlayerData.Instance.MutePlayers)
                return;
            if (_remotePlayersHidden || IsRaceIsolated(playerId))
                return;

            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            if (reader.ReadByte() != DriverVoicePacketVersion)
                return;

            var clip = (AudioClipID)reader.ReadInt32();
            var priority = (VoicePriority)reader.ReadInt32();
            var car = GetPlayersCar(playerId);
            if (car == null)
                return;

            car.PlayNetworkDriverVoice(clip, priority);
        }

        // Remote damage and respawn
        private void OnLocalDamageAnimationStarted(DrivableCar car, byte damageState, float spinDirection)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            PlayerCarVisualImpact?.Invoke(ClientController.Instance.LocalID);
            var packet = new PlayerCarDamagePacket
            {
                DamageState = damageState,
                SpinDirection = spinDirection
            };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            packet.Serialize(writer);
            writer.Flush();
            ClientController.Instance.BroadcastCustomPacket(stream.ToArray(), PlayerCarDamagePacket.GUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnLocalDeathPlaneTriggered(DrivableCar car)
        {
            if (ClientController.Instance == null || !ClientController.Instance.Connected)
                return;
            if (CarController.Instance == null || car != CarController.Instance.CurrentCar || !car.Driving)
                return;

            PlayerCarVisualImpact?.Invoke(ClientController.Instance.LocalID);
            var packet = new PlayerCarDamagePacket
            {
                DamageState = DeathPlaneVisualEvent,
                SpinDirection = 0f
            };
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            packet.Serialize(writer);
            writer.Flush();
            ClientController.Instance.BroadcastCustomPacket(stream.ToArray(), PlayerCarDamagePacket.GUID, BombRushMP.Common.Networking.IMessage.SendModes.Reliable);
        }

        private void OnPlayerCarDamagePacketReceived(ushort playerId, byte[] data)
        {
            if (playerId == ClientController.Instance.LocalID)
                return;
            if (IsRaceIsolated(playerId))
                return;

            using var stream = new MemoryStream(data);
            using var reader = new BinaryReader(stream);
            var packet = new PlayerCarDamagePacket();
            packet.Deserialize(reader);
            PlayerCarVisualImpact?.Invoke(playerId);
            if (packet.DamageState == DeathPlaneVisualEvent)
                return;
            if (!_playerCarsById.TryGetValue(playerId, out var playerCarData) || playerCarData.Car == null)
                return;
            playerCarData.Car.PlayNetworkDamageAnimation(packet.DamageState, packet.SpinDirection);
        }

        private void OnPlayerCarDataPacketReceived(ushort playerId, byte[] data)
        {
            if (playerId == ClientController.Instance.LocalID) return;
            if (IsRaceIsolated(playerId)) return;
            using var ms = new MemoryStream(data);
            using var reader = new BinaryReader(ms);
            var packet = new PlayerCarPacket();
            packet.Deserialize(reader);
            var newPlayerCar = false;
            if (!_playerCarsById.TryGetValue(playerId, out var playerCarData))
            {
                newPlayerCar = true;
                playerCarData = new PlayerCarData();
                playerCarData.PlayerID = playerId;
                PlayerCars.Add(playerCarData);
                _playerCarsById[playerId] = playerCarData;
            }
            else if (playerCarData.LastPacket != null && packet.Sequence <= playerCarData.LastPacket.Sequence)
            {
                // Drop duplicate/out-of-order unreliable packets so stale car/seat state cannot reappear and flicker
                return;
            }
            var hadRevlinePlayerState = playerCarData.LastPacket != null &&
                (playerCarData.LastPacket.CarInternalName != "" || playerCarData.LastPacket.DriverPlayerID != ushort.MaxValue);
            playerCarData.LastPacket = packet;
            _lastPlayerIconColors[playerId] = packet.PlayerIconColor;
            playerCarData.LastPacketReceivedTime = Time.unscaledTime;
            AddSnapshot(playerCarData, packet, playerCarData.LastPacketReceivedTime);
            ApplyRemoteVisualState(playerCarData);
            if (newPlayerCar)
                ApplyRemoteIsolation(playerCarData, Utility.GetPlayer(playerId), true);
            if (packet.CarInternalName != "" || packet.DriverPlayerID != ushort.MaxValue)
            {
                if (ClientController.Instance.Players.TryGetValue(playerId, out var mpPlayer))
                {
                    mpPlayer.CustomTransform = true;
                    mpPlayer.CustomVisibility = true;
                }
            }
            else if (hadRevlinePlayerState)
            {
                if (ClientController.Instance.Players.TryGetValue(playerId, out var mpPlayer))
                {
                    var representedByCarJack = IsPlayerRepresentedByCarJack(playerId);
                    mpPlayer.CustomTransform = representedByCarJack;
                    mpPlayer.CustomVisibility = representedByCarJack;
                }
            }
        }
    }
}
