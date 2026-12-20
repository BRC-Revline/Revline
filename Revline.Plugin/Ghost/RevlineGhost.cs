using Revline.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Revline.Plugin.Ghost
{
    internal sealed class RevlineGhost
    {
        internal const byte SaveVersion = 10;

        public byte Version = 8;
        public int Character = -1;
        public Guid CharacterGuid = Guid.Empty;
        public int Outfit = -1;
        public string CarInternalName = string.Empty;
        public string PlayerName = string.Empty;
        public FavoriteColor PlayerIconColor = FavoriteColor.Red;
        public int RaceStartFrameIndex = -1;
        public Guid TrackGuid = Guid.Empty;
        public int LeaderboardRevision = 1;
        public string MapVersion = string.Empty;
        public string RevlineVersion = string.Empty;
        public int PhysicsVersion = 1;
        public int LapCount;
        public float FinishTime;
        public readonly List<float> LapTimes = new List<float>();
        public readonly List<RevlineGhostFrame> Frames = new List<RevlineGhostFrame>();

        public bool Save(string path)
        {
            try
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                using (var fileStream = new FileStream(path, FileMode.Create))
                using (var gzipStream = new GZipStream(fileStream, CompressionMode.Compress))
                using (var writer = new BinaryWriter(gzipStream))
                {
                    Version = SaveVersion;
                    writer.Write(Version);
                    writer.Write(Character);
                    writer.Write(CharacterGuid.ToString());
                    writer.Write(Outfit);
                    writer.Write(CarInternalName ?? string.Empty);
                    writer.Write(FinishTime);
                    writer.Write(PlayerName ?? string.Empty);
                    writer.Write(LapTimes.Count);
                    for (var index = 0; index < LapTimes.Count; index++)
                        writer.Write(LapTimes[index]);
                    writer.Write((byte)PlayerIconColor);
                    writer.Write(RaceStartFrameIndex);
                    writer.Write(TrackGuid.ToString());
                    writer.Write(LeaderboardRevision);
                    writer.Write(RevlineVersion ?? string.Empty);
                    writer.Write(PhysicsVersion);
                    writer.Write(LapCount);
                    if (Version >= 9)
                        writer.Write(MapVersion ?? string.Empty);
                    writer.Write(Frames.Count);
                    foreach (var frame in Frames)
                    {
                        writer.Write(frame.Position.x);
                        writer.Write(frame.Position.y);
                        writer.Write(frame.Position.z);
                        writer.Write(frame.Rotation.x);
                        writer.Write(frame.Rotation.y);
                        writer.Write(frame.Rotation.z);
                        writer.Write(frame.Rotation.w);
                        writer.Write(frame.Velocity.x);
                        writer.Write(frame.Velocity.y);
                        writer.Write(frame.Velocity.z);
                        writer.Write(frame.AngularVelocity.x);
                        writer.Write(frame.AngularVelocity.y);
                        writer.Write(frame.AngularVelocity.z);
                        writer.Write(frame.ThrottleAxis);
                        writer.Write(frame.SteerAxis);
                        writer.Write(frame.HornHeld);
                        writer.Write(frame.PowerSliding);
                        writer.Write(frame.PowerSlideBoostCharge);
                        writer.Write(frame.PowerSlideBoostReady);
                        writer.Write(frame.ExhaustFireLevel);
                        writer.Write(frame.FlameActive);
                        writer.Write(frame.DriftVisualYaw);
                        writer.Write(frame.DriftVisualTilt);
                        writer.Write(frame.JumpAnimationActive);
                        writer.Write(frame.BrakeActive);
                        writer.Write(frame.RevCharge);
                        writer.Write(frame.RevRevving);
                        writer.Write(frame.RevOvercharged);
                        writer.Write(frame.SpraypaintActive);
                        writer.Write(frame.JumpAnimationSerial);
                        writer.Write(frame.JumpAnimationSetIndex);
                    }
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[Revline] Failed to save ghost to {path}\n{e}");
                return false;
            }
        }

        public static bool TryReadFinishTime(string path, out float finishTime)
        {
            finishTime = 0f;
            try
            {
                if (!File.Exists(path))
                    return false;
                using (var fileStream = new FileStream(path, FileMode.Open))
                using (var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress))
                using (var reader = new BinaryReader(gzipStream))
                {
                    if (reader.ReadByte() > SaveVersion)
                        return false;
                    reader.ReadInt32();
                    reader.ReadString();
                    reader.ReadInt32();
                    reader.ReadString();
                    finishTime = reader.ReadSingle();
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static RevlineGhost Load(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;

                using (var fileStream = new FileStream(path, FileMode.Open))
                using (var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress))
                using (var reader = new BinaryReader(gzipStream))
                {
                    var version = reader.ReadByte();
                    if (version > SaveVersion)
                        return null;
                    var ghost = new RevlineGhost
                    {
                        Version = version,
                        Character = reader.ReadInt32(),
                        CharacterGuid = ParseGuid(reader.ReadString()),
                        Outfit = reader.ReadInt32(),
                        CarInternalName = reader.ReadString(),
                        FinishTime = reader.ReadSingle()
                    };
                    if (version >= 3)
                        ghost.PlayerName = reader.ReadString();
                    if (version >= 4)
                    {
                        var lapCount = reader.ReadInt32();
                        ghost.LapTimes.Capacity = lapCount;
                        for (var index = 0; index < lapCount; index++)
                            ghost.LapTimes.Add(reader.ReadSingle());
                    }
                    if (version >= 5)
                        ghost.PlayerIconColor = (FavoriteColor)reader.ReadByte();
                    if (version >= 6)
                        ghost.RaceStartFrameIndex = reader.ReadInt32();
                    if (version >= 8)
                    {
                        ghost.TrackGuid = ParseGuid(reader.ReadString());
                        ghost.LeaderboardRevision = reader.ReadInt32();
                        ghost.RevlineVersion = reader.ReadString();
                        ghost.PhysicsVersion = reader.ReadInt32();
                        ghost.LapCount = reader.ReadInt32();
                        if (version >= 9)
                            ghost.MapVersion = reader.ReadString();
                    }

                    var frameCount = reader.ReadInt32();
                    ghost.Frames.Capacity = frameCount;
                    for (var i = 0; i < frameCount; i++)
                    {
                        var frame = new RevlineGhostFrame
                        {
                            Position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                            Rotation = new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                            Velocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                            AngularVelocity = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()),
                            ThrottleAxis = reader.ReadSingle(),
                            SteerAxis = reader.ReadSingle(),
                            HornHeld = reader.ReadBoolean(),
                            PowerSliding = reader.ReadBoolean(),
                            PowerSlideBoostCharge = reader.ReadSingle(),
                            PowerSlideBoostReady = reader.ReadBoolean(),
                            ExhaustFireLevel = reader.ReadInt32(),
                            FlameActive = reader.ReadBoolean(),
                            DriftVisualYaw = reader.ReadSingle(),
                            DriftVisualTilt = reader.ReadSingle(),
                            JumpAnimationActive = reader.ReadBoolean(),
                            BrakeActive = reader.ReadBoolean()
                        };
                        if (version >= 2)
                        {
                            frame.RevCharge = reader.ReadSingle();
                            frame.RevRevving = reader.ReadBoolean();
                            frame.RevOvercharged = reader.ReadBoolean();
                        }
                        if (version >= 7)
                            frame.SpraypaintActive = reader.ReadBoolean();
                        if (version >= 10)
                        {
                            frame.JumpAnimationSerial = reader.ReadByte();
                            frame.JumpAnimationSetIndex = reader.ReadByte();
                        }
                        ghost.Frames.Add(frame);
                    }
                    return ghost;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"[Revline] Failed to load ghost from {path}\n{e}");
                return null;
            }
        }

        private static Guid ParseGuid(string value)
        {
            return Guid.TryParse(value, out var result) ? result : Guid.Empty;
        }

    }
}
