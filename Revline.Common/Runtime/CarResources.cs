using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common
{
    public class CarResources : MonoBehaviour
    {
        public static CarResources Instance { get; private set; }
        public AudioClip[] CrashSFX;

        private void Awake()
        {
            Instance = this;
        }

        public AudioClip GetCrashSFX()
        {
            if (CrashSFX == null || CrashSFX.Length == 0)
                return null;

            var startIndex = Random.Range(0, CrashSFX.Length);
            for (var offset = 0; offset < CrashSFX.Length; offset++)
            {
                var clip = CrashSFX[(startIndex + offset) % CrashSFX.Length];
                if (clip != null)
                    return clip;
            }

            return null;
        }
    }
}
