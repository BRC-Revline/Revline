using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Revline.Common;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public class PlayerCarPacket
    {
        // serializes the remote kart identity + transform
        private const byte Version = 15;
        public const string GUID = "Revline-PlayerCar"; // keep seperate from CarJack
        public uint Sequence = 0;
        public string CarInternalName = "";
        public string CarNetworkId = string.Empty;
        public bool SpraypaintActive = false;
        public byte SprayUseSerial = 0;
        public bool SprayShakeActive = false;
        public byte JumpAnimationSerial = 0;
        public byte JumpAnimationSetIndex = 0;
        public Vector3 Position = Vector3.zero;
        public Quaternion Rotation = Quaternion.identity;
        public Vector3 Velocity = Vector3.zero;
        public Vector3 AngularVelocity = Vector3.zero;

        public float ThrottleAxis = 0f;
        public float SteerAxis = 0f;
        public bool HornHeld = false;
        public int PassengerSeat = -1;
        public ushort DriverPlayerID = ushort.MaxValue;
        public string RecolorGUID = string.Empty;
        public bool PowerSliding = false;
        public float PowerSlideBoostCharge = 0f;
        public bool PowerSlideBoostReady = false;
        public int ExhaustFireLevel = 0;
        public bool FlameActive = false;
        public float DriftVisualYaw = 0f;
        public float DriftVisualTilt = 0f;
        public bool JumpAnimationActive = false;
        public bool BrakeActive = false;
        public byte DamageState = 0;
        public float DamageElapsedTime = 0f;
        public float DamageSpinDirection = 1f;
        public float TimeTrialRevCharge = 0f;
        public bool TimeTrialRevving = false;
        public bool TimeTrialRevOvercharged = false;
        public FavoriteColor PlayerIconColor = (FavoriteColor)0;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Version);

            writer.Write(CarInternalName);

            writer.Write(Position.x);
            writer.Write(Position.y);
            writer.Write(Position.z);

            writer.Write(Rotation.x);
            writer.Write(Rotation.y);
            writer.Write(Rotation.z);
            writer.Write(Rotation.w);

            writer.Write(Velocity.x);
            writer.Write(Velocity.y);
            writer.Write(Velocity.z);

            writer.Write(AngularVelocity.x);
            writer.Write(AngularVelocity.y);
            writer.Write(AngularVelocity.z);

            writer.Write(ThrottleAxis);
            writer.Write(SteerAxis);
            writer.Write(HornHeld);

            writer.Write(false);
            writer.Write(0f);
            writer.Write(0f);
            writer.Write(0f);

            writer.Write(PassengerSeat);
            writer.Write(DriverPlayerID);
            writer.Write(true);

            writer.Write(RecolorGUID);

            writer.Write(PowerSliding);
            writer.Write(PowerSlideBoostCharge);
            writer.Write(PowerSlideBoostReady);
            writer.Write(ExhaustFireLevel);
            writer.Write(FlameActive);
            writer.Write(DriftVisualYaw);
            writer.Write(DriftVisualTilt);
            
            writer.Write(JumpAnimationActive);
            writer.Write(BrakeActive);
            
            writer.Write(DamageState);
            writer.Write(DamageElapsedTime);
            writer.Write(DamageSpinDirection);
            
            writer.Write(Sequence);

            writer.Write(TimeTrialRevCharge);
            writer.Write(TimeTrialRevving);
            writer.Write(TimeTrialRevOvercharged);
            writer.Write((byte)PlayerIconColor);
            
            writer.Write(CarNetworkId ?? string.Empty);
            writer.Write(SpraypaintActive);
            writer.Write(SprayUseSerial);
            writer.Write(SprayShakeActive);
            writer.Write(JumpAnimationSerial);
            writer.Write(JumpAnimationSetIndex);
        }

        public void Deserialize(BinaryReader reader)
        {
            var version = reader.ReadByte();

            CarInternalName = reader.ReadString();

            var posX = reader.ReadSingle();
            var posY = reader.ReadSingle();
            var posZ = reader.ReadSingle();

            var rotX = reader.ReadSingle();
            var rotY = reader.ReadSingle();
            var rotZ = reader.ReadSingle();
            var rotW = reader.ReadSingle();

            var velX = reader.ReadSingle();
            var velY = reader.ReadSingle();
            var velZ = reader.ReadSingle();

            var aVelX = reader.ReadSingle();
            var aVelY = reader.ReadSingle();
            var aVelZ = reader.ReadSingle();

            ThrottleAxis = reader.ReadSingle();
            SteerAxis = reader.ReadSingle();
            HornHeld = reader.ReadBoolean();
            reader.ReadBoolean();
            reader.ReadSingle();
            reader.ReadSingle();
            reader.ReadSingle();

            if (version >= 1)
            {
                PassengerSeat = reader.ReadInt32();
                DriverPlayerID = reader.ReadUInt16();
                if (version >= 2)
                    reader.ReadBoolean();
                if (version >= 3)
                    RecolorGUID = reader.ReadString();
                if (version >= 4)
                {
                    PowerSliding = reader.ReadBoolean();
                    PowerSlideBoostCharge = reader.ReadSingle();
                    PowerSlideBoostReady = reader.ReadBoolean();
                    ExhaustFireLevel = reader.ReadInt32();
                    FlameActive = reader.ReadBoolean();
                    DriftVisualYaw = reader.ReadSingle();
                    DriftVisualTilt = reader.ReadSingle();
                    if (version >= 5)
                        JumpAnimationActive = reader.ReadBoolean();
                    if (version >= 6)
                        BrakeActive = reader.ReadBoolean();
                    if (version >= 7)
                    {
                        DamageState = reader.ReadByte();
                        DamageElapsedTime = reader.ReadSingle();
                        DamageSpinDirection = reader.ReadSingle();
                        if (version >= 8)
                        {
                            Sequence = reader.ReadUInt32();
                            if (version >= 9)
                            {
                                TimeTrialRevCharge = reader.ReadSingle();
                                TimeTrialRevving = reader.ReadBoolean();
                                TimeTrialRevOvercharged = reader.ReadBoolean();
                                if (version >= 10)
                                {
                                    PlayerIconColor = (FavoriteColor)reader.ReadByte();
                                    if (version >= 11)
                                        CarNetworkId = reader.ReadString();
                                    if (version >= 12)
                                        SpraypaintActive = reader.ReadBoolean();
                                    if (version >= 13)
                                        SprayUseSerial = reader.ReadByte();
                                    if (version >= 14)
                                        SprayShakeActive = reader.ReadBoolean();
                                    if (version >= 15)
                                    {
                                        JumpAnimationSerial = reader.ReadByte();
                                        JumpAnimationSetIndex = reader.ReadByte();
                                    }
                                }
                            }
                        }
                    }
                }
            }

            Position = new Vector3(posX, posY, posZ);
            Rotation = new Quaternion(rotX, rotY, rotZ, rotW);
            Velocity = new Vector3(velX, velY, velZ);
            AngularVelocity = new Vector3(aVelX, aVelY, aVelZ);
        }
    }
}
