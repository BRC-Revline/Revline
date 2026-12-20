#if PLUGIN
using Reptile;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.Common.Runtime
{
    public class CarAudioLOD : MonoBehaviour
    {
        private const float LODDistance = 80f;
        private const float LODDistanceSqr = LODDistance * LODDistance;
        private DrivableCar _car;
#if PLUGIN
        private void Awake()
        {
            _car = GetComponentInParent<DrivableCar>();
            Core.OnUpdate += CoreUpdate;
        }

        private void OnDestroy()
        {
            Core.OnUpdate -= CoreUpdate;
        }

        private void SetActive(bool set)
        {
            if (gameObject.activeSelf && !set)
                gameObject.SetActive(false);
            else if (!gameObject.activeSelf && set)
                gameObject.SetActive(true);
        }

        public void Refresh()
        {
            CoreUpdate();
        }

        private void CoreUpdate()
        {
            if (PlayerData.Instance.MutePlayers)
            {
                if (!_car.InCar)
                {
                    SetActive(false);
                    return;
                }
            }
            var carCamera = CarCamera.Instance;

            if (carCamera != null && carCamera.Target == _car)
            {
                SetActive(true);
                return;
            }
            var cam = WorldHandler.instance.CurrentCamera;
            if (cam == null) return;
            var sqrDist = (cam.transform.position - transform.position).sqrMagnitude;
            if (sqrDist > LODDistanceSqr)
                SetActive(false);
            else
                SetActive(true);

        }
#endif
    }
}
