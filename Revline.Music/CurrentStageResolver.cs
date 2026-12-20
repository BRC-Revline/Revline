using Reptile;

namespace Revline.Music
{
    internal static class CurrentStageResolver
    {
        internal static bool TryGetCurrentStageId(out int stageId)
        {
            stageId = 0;
            Core core = Core.Instance;
            if (core == null || core.BaseModule == null)
            {
                return false;
            }

            stageId = (int)core.BaseModule.CurrentStage;
            return true;
        }
    }
}
