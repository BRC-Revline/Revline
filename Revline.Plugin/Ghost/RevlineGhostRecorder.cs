using Revline.Common;
using Reptile;
using System;
using System.Collections.Generic;

namespace Revline.Plugin.Ghost
{
    internal sealed class RevlineGhostRecorder
    {
        private DrivableCar _car;
        private RevlineGhost _ghost;

        public bool Recording { get; private set; }

        public void Begin(DrivableCar car, Stage stage)
        {
            _car = car;
            _ghost = new RevlineGhost();
            var trackInfo = RevlineGhostOnline.GetTrackInfo(stage);
            _ghost.TrackGuid = trackInfo.Guid;
            _ghost.LeaderboardRevision = trackInfo.LeaderboardRevision;
            _ghost.MapVersion = trackInfo.MapVersion;
            _ghost.Version = RevlineGhost.SaveVersion;
            _ghost.RevlineVersion = PluginInfo.PLUGIN_VERSION;
            _ghost.PhysicsVersion = RevlineGhostOnline.PhysicsVersion;
            Recording = true;
        }

        public void MarkRaceStarted()
        {
            if (!Recording || _ghost == null || _ghost.RaceStartFrameIndex >= 0)
                return;
            _ghost.RaceStartFrameIndex = _ghost.Frames.Count;
        }

        public void Tick()
        {
            if (!Recording || _car == null || _car.Rigidbody == null)
                return;

            _ghost.Frames.Add(new RevlineGhostFrame
            {
                Position = _car.Rigidbody.position,
                Rotation = _car.Rigidbody.rotation,
                Velocity = _car.Rigidbody.velocity,
                AngularVelocity = _car.Rigidbody.angularVelocity,
                ThrottleAxis = _car.ThrottleAxis,
                SteerAxis = _car.SteerAxis,
                HornHeld = _car.HornHeld,
                PowerSliding = _car.PowerSliding,
                PowerSlideBoostCharge = _car.PowerSlideBoostCharge,
                PowerSlideBoostReady = _car.PowerSlideBoostReady,
                ExhaustFireLevel = _car.ExhaustFireLevel,
                FlameActive = _car.ReserveAmount > 0f || _car.Boosting,
                DriftVisualYaw = _car.DriftVisualYaw,
                DriftVisualTilt = _car.DriftVisualTilt,
                JumpAnimationActive = _car.JumpAnimationActive,
                SpraypaintActive = _car.DriverSeat != null && _car.DriverSeat.SpraypaintActive,
                BrakeActive = _car.AuthoritativeBrakeActive || _car.GroundBrakeTurning,
                RevCharge = _car.TimeTrialRevCharge,
                RevRevving = _car.TimeTrialRevving,
                RevOvercharged = _car.TimeTrialRevOvercharged,
                JumpAnimationSerial = _car.DriverSeat != null ? _car.DriverSeat.JumpAnimationSerial : (byte)0,
                JumpAnimationSetIndex = _car.DriverSeat != null ? (byte)_car.DriverSeat.JumpAnimationSetIndex : (byte)0
            });

        }

        public RevlineGhost Finish(float finishTime, IReadOnlyList<float> lapTimes)
        {
            Recording = false;
            if (_ghost == null || _ghost.Frames.Count == 0)
            {
                _ghost = null;
                _car = null;
                return null;
            }

            _ghost.FinishTime = finishTime;
            _ghost.LapTimes.Clear();
            if (lapTimes != null)
            {
                for (var index = 0; index < lapTimes.Count; index++)
                    _ghost.LapTimes.Add(lapTimes[index]);
            }
            _ghost.CarInternalName = _car != null ? _car.InternalName : string.Empty;
            _ghost.LapCount = _ghost.LapTimes.Count;
            var playerName = RevlineGhostManager.GetLocalPlayerDisplayName();
            _ghost.PlayerName = string.IsNullOrWhiteSpace(playerName) ? "Mystery Driver" : playerName;
            _ghost.PlayerIconColor = CarController.Config != null ? CarController.Config.PlayerIconColor : FavoriteColor.Red;

            var player = WorldHandler.instance != null ? WorldHandler.instance.GetCurrentPlayer() : null;
            if (player != null)
            {
                _ghost.Character = (int)player.character;
                if ((int)player.character > (int)Characters.MAX)
                {
                    try
                    {
                        _ghost.CharacterGuid = RevlineCrewBoomSupport.GetGuid((int)player.character);
                    }
                    catch (Exception)
                    {
                        _ghost.CharacterGuid = Guid.Empty;
                    }
                }
                _ghost.Outfit = Core.Instance.SaveManager.CurrentSaveSlot.GetCharacterProgress(player.character).outfit;
            }

            var result = _ghost;
            _ghost = null;
            _car = null;
            return result;
        }

        public void Cancel()
        {
            Recording = false;
            _ghost = null;
            _car = null;
        }

    }
}
