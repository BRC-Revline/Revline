using UnityEngine;

namespace Revline.Common
{
    public sealed class MirrorModeCamera : MonoBehaviour
    {
        private static readonly Vector2 MirrorScale = new Vector2(-1f, 1f);
        private static readonly Vector2 MirrorOffset = new Vector2(1f, 0f);

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            Graphics.Blit(source, destination, MirrorScale, MirrorOffset);
        }
    }
}
