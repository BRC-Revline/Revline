using System.IO;

namespace Revline.AllCityNetwork
{
    public sealed class PlayerCarDamagePacket
    {
        private const byte Version = 0;
        public const string GUID = "Revline-PlayerCar-Damage";
        public byte DamageState;
        public float SpinDirection = 1f;

        public void Serialize(BinaryWriter writer)
        {
            writer.Write(Version);
            writer.Write(DamageState);
            writer.Write(SpinDirection);
        }

        public void Deserialize(BinaryReader reader)
        {
            reader.ReadByte();
            DamageState = reader.ReadByte();
            SpinDirection = reader.ReadSingle();
        }
    }
}
