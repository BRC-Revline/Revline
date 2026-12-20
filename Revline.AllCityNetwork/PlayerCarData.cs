using Revline.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public struct PlayerCarSnapshot
    {
        public PlayerCarPacket Packet;
        public float ReceivedTime;
    }

    public class PlayerCarData
    {
        // network state stores remote player kart and transform
        public ushort PlayerID;
        public DrivableCar Car;
        public PlayerCarPacket LastPacket;
        public float LastPacketReceivedTime;
        public readonly PlayerCarSnapshot[] Snapshots = new PlayerCarSnapshot[8];
        public int SnapshotCount;
        public byte LastSprayUseSerial;
        public bool HasSprayUseSerial;
        public byte LastJumpAnimationSerial;
        public bool HasJumpAnimationSerial;
        
        // SlopCrew april fools stuff.
        public GameObject Polo;
        public CarSeat Seat;
        public GameObject IsolatedPlayerRoot;
        public GameObject IsolatedCarRoot;
    }
}
