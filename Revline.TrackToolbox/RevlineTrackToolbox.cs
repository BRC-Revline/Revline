using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("Revline.Plugin")]

namespace Revline.TrackToolbox
{
    public enum RevlineHazardType
    {
        Spinout = 1,
        Squash = 2,
        Tumble = 3
    } // add new tumble

    public enum RevlineBoostPadType
    {
        Boost = 1,
        Turbo = 2
    }

    public enum RevlineSurfaceType
    {
        IceRoad = 1,
        Offroad = 2
    }

    public enum RevlineItemType
    {
        Missile,
        BowlingBomb,
        Vinyl,
        ProximityMine,
        BoomBox,
        DJMask
    }

    public enum RevlineItemHitKind
    {
        Direct,
        Explosion
    }

    public struct RevlineItemHit
    {
        public RevlineItemType Item;
        public RevlineItemHitKind Kind;
        public Vector3 Position;
        public bool ThrownByLocalPlayer;
    }

}
