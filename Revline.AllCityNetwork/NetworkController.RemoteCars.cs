using BombRushMP.Plugin;
using Revline.Common;
using Revline.Common.WhipRemix;
using Reptile;
using System;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public partial class NetworkController : MonoBehaviour
    {
        // Remote transform interpolation
        private static void AddSnapshot(PlayerCarData playerCarData, PlayerCarPacket packet, float receivedTime)
        {
            if (playerCarData.SnapshotCount == playerCarData.Snapshots.Length)
            {
                for (var i = 1; i < playerCarData.Snapshots.Length; i++)
                    playerCarData.Snapshots[i - 1] = playerCarData.Snapshots[i];
                playerCarData.SnapshotCount--;
            }

            playerCarData.Snapshots[playerCarData.SnapshotCount] = new PlayerCarSnapshot
            {
                Packet = packet,
                ReceivedTime = receivedTime
            };
            playerCarData.SnapshotCount++;
        }

        private void UpdateRemoteCarTransforms()
        {
            if (Core.Instance.IsCorePaused)
                return;

            var renderTime = Time.unscaledTime - InterpolationBackTime;
            foreach (var playerCarData in PlayerCars)
            {
                if (ShouldHideRemotePlayer(playerCarData.PlayerID))
                    continue;
                var car = playerCarData.Car;
                if (car == null || playerCarData.Seat != null || car.Rigidbody == null || playerCarData.SnapshotCount == 0)
                    continue;

                var first = playerCarData.Snapshots[0];
                var last = playerCarData.Snapshots[playerCarData.SnapshotCount - 1];
                var targetPosition = last.Packet.Position;
                var targetRotation = last.Packet.Rotation;

                if (renderTime <= first.ReceivedTime)
                {
                    targetPosition = first.Packet.Position;
                    targetRotation = first.Packet.Rotation;
                }
                else if (renderTime >= last.ReceivedTime)
                {
                    var extrapolationTime = Mathf.Clamp(renderTime - last.ReceivedTime, 0f, MaximumExtrapolationTime);
                    targetPosition = last.Packet.Position + (last.Packet.Velocity * extrapolationTime);
                    targetRotation = ExtrapolateRotation(last.Packet.Rotation, last.Packet.AngularVelocity, extrapolationTime);
                }
                else
                {
                    for (var i = 1; i < playerCarData.SnapshotCount; i++)
                    {
                        var newer = playerCarData.Snapshots[i];
                        if (newer.ReceivedTime < renderTime)
                            continue;

                        var older = playerCarData.Snapshots[i - 1];
                        var duration = newer.ReceivedTime - older.ReceivedTime;
                        var t = duration > 0.0001f
                            ? Mathf.Clamp01((renderTime - older.ReceivedTime) / duration)
                            : 1f;
                        targetPosition = Vector3.LerpUnclamped(older.Packet.Position, newer.Packet.Position, t);
                        targetRotation = Quaternion.SlerpUnclamped(older.Packet.Rotation, newer.Packet.Rotation, t);
                        break;
                    }
                }

                var interpolatedPosition = Vector3.Lerp(car.Rigidbody.position, targetPosition, Lerp * Time.deltaTime);
                var interpolatedRotation = Quaternion.Lerp(car.Rigidbody.rotation, targetRotation, Lerp * Time.deltaTime);
                if ((car.Rigidbody.position - targetPosition).sqrMagnitude >= LerpMaxDistance * LerpMaxDistance)
                {
                    car.Rigidbody.position = targetPosition;
                    car.Rigidbody.rotation = targetRotation;
                }
                else
                {
                    car.Rigidbody.MovePosition(interpolatedPosition);
                    car.Rigidbody.MoveRotation(interpolatedRotation);
                }

            }
        }


        private static Quaternion ExtrapolateRotation(Quaternion rotation, Vector3 angularVelocity, float deltaTime)
        {
            var angularSpeed = angularVelocity.magnitude;
            if (angularSpeed <= 0.0001f || deltaTime <= 0f)
                return rotation;
            var angle = angularSpeed * Mathf.Rad2Deg * deltaTime;
            return Quaternion.AngleAxis(angle, angularVelocity / angularSpeed) * rotation;
        }

        private void ApplyRemoteVisualState(PlayerCarData playerCarData)
        {
            if (playerCarData == null || playerCarData.Car == null || playerCarData.LastPacket == null)
                return;
            if (ShouldHideRemotePlayer(playerCarData.PlayerID))
            {
                playerCarData.Car.SetNetworkSteerAxis(0f);
                playerCarData.Car.SetNetworkHornHeld(false);
                playerCarData.Car.SetNetworkVisualState(false, 0f, false, 0, false, 0f, 0f, false, false);
                playerCarData.Car.SetNetworkBrakeActive(false);
                playerCarData.Car.SetTimeTrialRevState(0f, false, false);
                if (playerCarData.Car.DriverSeat != null)
                    playerCarData.Car.DriverSeat.SetSprayShakeAnimation(false);
                return;
            }
            var packet = playerCarData.LastPacket;
            playerCarData.Car.SetNetworkSteerAxis(packet.SteerAxis);
            if (playerCarData.HasSprayUseSerial && packet.SprayUseSerial != playerCarData.LastSprayUseSerial && playerCarData.Car.DriverSeat != null)
            {
                playerCarData.Car.DriverSeat.PlaySprayUseAnimation();
                if (!PlayerData.Instance.MutePlayers)
                    playerCarData.Car.DriverSeat.PlaySprayUseSfx();
            }
            playerCarData.LastSprayUseSerial = packet.SprayUseSerial;
            playerCarData.HasSprayUseSerial = true;
            if (playerCarData.Car.DriverSeat != null)
                playerCarData.Car.DriverSeat.SetSprayShakeAnimation(packet.SprayShakeActive, !PlayerData.Instance.MutePlayers);
            playerCarData.Car.SetNetworkHornHeld(packet.HornHeld);
            if (CarController.Config.ShowRemoteKartEffects)
            {
                playerCarData.Car.SetNetworkVisualState(
                    packet.PowerSliding,
                    packet.PowerSlideBoostCharge,
                    packet.PowerSlideBoostReady,
                    packet.ExhaustFireLevel,
                    packet.FlameActive,
                    packet.DriftVisualYaw,
                    packet.DriftVisualTilt,
                    packet.JumpAnimationActive,
                    packet.SpraypaintActive,
                    !PlayerData.Instance.MutePlayers);
                if (playerCarData.HasJumpAnimationSerial && packet.JumpAnimationSerial != playerCarData.LastJumpAnimationSerial && playerCarData.Car.DriverSeat != null)
                    playerCarData.Car.DriverSeat.BeginJumpAnimation(packet.JumpAnimationSetIndex);
                playerCarData.Car.SetNetworkBrakeActive(packet.BrakeActive);
                playerCarData.Car.TimeTrialControlLocked = true;
                playerCarData.Car.SetTimeTrialRevState(packet.TimeTrialRevCharge, packet.TimeTrialRevving, packet.TimeTrialRevOvercharged);
            }
            else
            {
                playerCarData.Car.SetNetworkVisualState(false, 0f, false, 0, false, 0f, 0f, false, false);
                playerCarData.Car.SetNetworkBrakeActive(false);
                playerCarData.Car.SetTimeTrialRevState(0f, false, false);
            }
            playerCarData.LastJumpAnimationSerial = packet.JumpAnimationSerial;
            playerCarData.HasJumpAnimationSerial = true;
        }

        private const string PassengerCarInternalName = "revline.bluecar";

        private static CarEntry ResolveRemoteCarEntry(PlayerCarPacket packet)
        {
            if (packet == null)
                return CarDatabase.PreferredRevKartEntry;

            if (string.Equals(packet.CarInternalName, PassengerCarInternalName, StringComparison.OrdinalIgnoreCase) &&
                CarDatabase.CarByInternalName != null &&
                CarDatabase.CarByInternalName.TryGetValue(packet.CarInternalName, out var passengerEntry))
            {
                return passengerEntry;
            }

            if (!string.IsNullOrEmpty(packet.CarNetworkId) &&
                CarDatabase.TryGetByNetworkIdentifier(packet.CarNetworkId, out var requestedEntry) &&
                requestedEntry != null &&
                !object.ReferenceEquals(requestedEntry, CarDatabase.CanonicalRevKartEntry))
            {
                return requestedEntry;
            }

            return CarDatabase.PreferredRevKartEntry;
        }

        private bool TickCar(PlayerCarData playerCarData)
        {
            var keep = true;
            if (playerCarData.LastPacket.PassengerSeat != -1)
                playerCarData.LastPacket.CarInternalName = "revline.bluecar";

            if (!ClientController.Instance.Players.ContainsKey(playerCarData.PlayerID))
            {
                var wasPassenger = playerCarData.LastPacket.PassengerSeat != -1;
                if (playerCarData.Seat != null)
                {
                    playerCarData.Seat.ExitSeat();
                    playerCarData.Seat = null;
                }
                if (!wasPassenger && playerCarData.Car != null)
                    Destroy(playerCarData.Car.gameObject);
                playerCarData.Car = null;
                playerCarData.SnapshotCount = 0;
                playerCarData.IsolatedPlayerRoot = null;
                playerCarData.IsolatedCarRoot = null;
                _isolationCustomVisibilityPlayers.Remove(playerCarData.PlayerID);
                _isolationCustomTransformPlayers.Remove(playerCarData.PlayerID);
                _isolatedPlayerRoots.Remove(playerCarData.PlayerID);
                return false;
            }
            var player = Utility.GetPlayer(playerCarData.PlayerID);
            if (ShouldHideRemotePlayer(playerCarData.PlayerID))
            {
                KeepIsolatedPlayerFrozen(playerCarData.PlayerID, player);
                if (playerCarData.Car != null)
                {
                    playerCarData.Car.SetNetworkMotion(Vector3.zero, Vector3.zero);
                    playerCarData.Car.SetNetworkVisualState(false, 0f, false, 0, false, 0f, 0f, false, false);
                    playerCarData.Car.SetNetworkBrakeActive(false);
                    playerCarData.Car.SetTimeTrialRevState(0f, false, false);
                }
                playerCarData.SnapshotCount = 0;
                ApplyRemoteIsolation(playerCarData, player);
                return keep;
            }
            if (playerCarData.LastPacket.CarInternalName == "")
            {
                if (playerCarData.Car != null)
                {
                    if (playerCarData.Seat == null)
                        Destroy(playerCarData.Car.gameObject);
                    else
                    {
                        if (playerCarData.Seat.Player == player)
                            playerCarData.Seat.ExitSeat();
                    }
                    playerCarData.Seat = null;
                    playerCarData.Car = null;
                }
                if (playerCarData.Polo != null)
                {
                    playerCarData.Polo.SetActive(true);
                }
            }
            else
            {
                var targetEntry = ResolveRemoteCarEntry(playerCarData.LastPacket);
                var currentCar = playerCarData.Car;

                if (playerCarData.LastPacket.PassengerSeat != -1)
                {
                    var pasCar = GetPlayersCar(playerCarData.LastPacket.DriverPlayerID);
                    currentCar = pasCar;
                    if (pasCar != null)
                    {
                        var targetSeat = pasCar.GetPassengerSeat(playerCarData.LastPacket.PassengerSeat);
                        if (targetSeat != null)
                        {
                            player.transform.position = targetSeat.transform.position;
                            if (targetSeat != playerCarData.Seat)
                            {
                                var oldSeat = playerCarData.Seat;
                                if (oldSeat != null)
                                {
                                    if (oldSeat.Player == player)
                                        oldSeat.ExitSeat();
                                }

                                player.characterVisual.gameObject.SetActive(false);
                                player.CompletelyStop();
                                player.DisablePlayer();
                                var playersPolo = player.transform.Find("Mascot_Polo_street(Clone)");
                                if (playersPolo != null)
                                {
                                    playerCarData.Polo = playersPolo.gameObject;
                                    playersPolo.gameObject.SetActive(false);
                                }

                                playerCarData.Seat = targetSeat;
                                targetSeat.PutInSeat(player);
                            }
                        }
                    }
                }
                else
                {
                    if (playerCarData.Seat != null)
                    {
                        if (playerCarData.Seat.Player == player)
                            playerCarData.Seat.ExitSeat();
                        playerCarData.Seat = null;
                    }
                    if (currentCar != null && targetEntry != null &&
                        !string.IsNullOrEmpty(currentCar.SelectedKartNetworkId) &&
                        !string.Equals(currentCar.SelectedKartNetworkId, targetEntry.NetworkIdentifier, StringComparison.OrdinalIgnoreCase))
                    {
                        currentCar.ExitCar();
                        Destroy(currentCar.gameObject);
                        currentCar = null;
                        playerCarData.Car = null;
                    }
                    if (targetEntry != null && currentCar == null && player != null && player.characterVisual != null)
                    {
                        GameObject carGO = null;
                        try
                        {
                            carGO = RevlineCarFactory.Instantiate(targetEntry);
                            carGO.transform.position = playerCarData.LastPacket.Position;
                            carGO.transform.rotation = playerCarData.LastPacket.Rotation;
                            currentCar = carGO.GetComponent<DrivableCar>();
                            if (currentCar == null)
                                throw new InvalidOperationException("Spawned remote kart prefab did not contain a DrivableCar component.");
                            currentCar.Initialize();
                            currentCar.Rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
                            currentCar.EnterCar(player);
                            foreach (var audioLod in carGO.GetComponentsInChildren<Revline.Common.Runtime.CarAudioLOD>(true))
                                audioLod.Refresh();
                            var playerId = playerCarData.PlayerID;
                            currentCar.OnHandleInput += () =>
                            {
                                if (_playerCarsById.TryGetValue(playerId, out var result))
                                {
                                    currentCar.ThrottleAxis = result.LastPacket.ThrottleAxis;
                                    currentCar.SteerAxis = result.LastPacket.SteerAxis;
                                }
                            };
                        }
                        catch (Exception e)
                        {
                            // Clean up failed remote kart creation so Tick cannot keep retrying a broken collidable instance
                            Debug.LogError($"[Revline] Failed to spawn remote kart for player {playerCarData.PlayerID}.\n{e}");
                            if (carGO != null)
                                Destroy(carGO);
                            currentCar = null;
                        }
                    }

                    if (currentCar != null)
                    {
                        if (player != null && player.characterVisual != null && currentCar.DriverSeat != null &&
                            (currentCar.DriverSeat.Player != player || !currentCar.DriverSeat.HasDriverVisual))
                        {
                            if (currentCar.DriverSeat.Player != null)
                                currentCar.DriverSeat.ExitSeat();
                            currentCar.EnterCar(player);
                        }
                        if (player != null && player.characterVisual != null)
                        {
                            player.characterVisual.gameObject.SetActive(false);
                            player.transform.position = currentCar.transform.position;
                            player.CompletelyStop();
                            player.DisablePlayer();
                            var playersPolo = player.transform.Find("Mascot_Polo_street(Clone)");
                            if (playersPolo != null)
                            {
                                playerCarData.Polo = playersPolo.gameObject;
                                playersPolo.gameObject.SetActive(false);
                            }
                        }
                        currentCar.Rigidbody.velocity = playerCarData.LastPacket.Velocity;
                        currentCar.Rigidbody.angularVelocity = playerCarData.LastPacket.AngularVelocity;
                        currentCar.SetNetworkMotion(playerCarData.LastPacket.Velocity, playerCarData.LastPacket.AngularVelocity);

                        ApplyRemoteVisualState(playerCarData);

                        var recolorable = currentCar.GetComponent<RecolorableCar>();
                        if (recolorable != null)
                        {
                            Recolor recolor = null;
                            if (!string.IsNullOrEmpty(playerCarData.LastPacket.RecolorGUID))
                            {
                                if (RecolorManager.RecolorsByGUID.TryGetValue(playerCarData.LastPacket.RecolorGUID, out var recResult))
                                {
                                    if (recResult.Properties.CarInternalName == currentCar.InternalName)
                                        recolor = recResult;
                                }
                            }
                            if (recolor == null && targetEntry == CarDatabase.PreferredRevKartEntry)
                            {
                                var fallbackGuid = RecolorableCar.GetRevlineKartRecolorGUID(playerCarData.LastPacket.PlayerIconColor);
                                if (!string.IsNullOrEmpty(fallbackGuid) &&
                                    RecolorManager.RecolorsByGUID.TryGetValue(fallbackGuid, out var fallbackRecolor) &&
                                    fallbackRecolor.Properties.CarInternalName == currentCar.InternalName)
                                {
                                    recolor = fallbackRecolor;
                                }
                            }

                            if (recolorable.CurrentRecolor != recolor)
                            {
                                if (recolor == null)
                                    recolorable.ApplyDefaultColor();
                                else
                                    recolorable.ApplyRecolor(recolor);
                            }
                        }
                    }
                    else
                    {
                        if (player != null)
                        {
                            player.characterVisual.gameObject.SetActive(true);
                            player.EnablePlayer();
                            if (playerCarData.Polo != null)
                                playerCarData.Polo.SetActive(true);
                        }
                    }
                }
                playerCarData.Car = currentCar;
            }
            ApplyRemoteIsolation(playerCarData, player);
            return keep;
        }
    }
}
