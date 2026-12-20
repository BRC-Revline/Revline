using UnityEngine;

namespace Revline.UnlockedToolbox
{
    public enum RevlineNPCSpotId
    {
        Revette = 0,
        Celine = 1,
        [InspectorName("Celine Quest 1")]
        CelineQuest1 = 2,
        [InspectorName("Celine Quest 2")]
        CelineQuest2 = 3,
        [InspectorName("Celine Quest 3")]
        CelineQuest3 = 4,
        [InspectorName("Celine Quest 4")]
        CelineQuest4 = 5,
        [InspectorName("Celine Quest 5")]
        CelineQuest5 = 6,
        [InspectorName("DJ Cyber")]
        DJ = 7,
        Oldhead = 8
    }

    [AddComponentMenu("Revline/Unlocks/NPC Spot")]
    public sealed class RevlineNPCSpot : MonoBehaviour
    {
        [Tooltip("Which story NPC stands here. Celine's first meeting is Celine Quest 1.")]
        public RevlineNPCSpotId Spot;
        [Tooltip("Where the NPC stands and which way they face.")]
        public Transform NPCPosition;
        [Tooltip("Where the player is placed when talking on foot.")]
        public Transform PlayerSnapPosition;
        [Tooltip("Optional cutscene camera. Leave empty for the automatic camera.")]
        public Transform CutsceneCamera;
        [Tooltip("Optional talk region. Used instead of the default talk range while its GameObject is active.")]
        public Transform TriggerRegion;
    }
}
