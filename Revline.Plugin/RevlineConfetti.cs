using Revline.Common;
using System;
using System.Collections;
using UnityEngine;

namespace Revline.Plugin
{
    [DefaultExecutionOrder(1000)]
    public sealed class RevlineConfetti : MonoBehaviour
    {
        private const string MainBundleName = "revline-main";
        private const string ConfettiAssetPath = "assets/revlinemain/confetti/revlineconfetti.prefab";
        private const float RaceEndFlashInDuration = 0.07f;
        private const float RaceEndFlashOutDuration = 0.13f;

        private static RevlineConfetti _instance;
        private static GameObject _template;
        private static bool _templateWarningLogged;

        private ParticleSystem _system;
        private bool _active;
        private bool _flashing;

        public static void Initialize()
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline Confetti");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<RevlineConfetti>();
            RevlineRaceEvents.RaceCompleted += _instance.OnRaceCompleted;
            RevlineRaceEvents.CountdownStarted += _instance.Clear;
            RevlineRaceEvents.RaceStarted += _instance.Clear;
            RevlineRaceEvents.SessionExited += _instance.Clear;
            CarController.OnPlayerExitingCar += _instance.Clear;
        }

        private void OnRaceCompleted(bool onlineRace, int placement, bool newPersonalBest)
        {
            if (onlineRace ? placement == 1 : newPersonalBest)
                Begin();
        }

        private void Begin()
        {
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (car == null)
                return;
            StopFlash();
            StartCoroutine(BeginBehindFlash());
        }

        private IEnumerator BeginBehindFlash()
        {
            _flashing = true;
            yield return DrivableCar.FadePortalWhite(0f, 1f, RaceEndFlashInDuration);
            yield return null;
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (car != null)
                Play(car);
            yield return DrivableCar.FadePortalWhite(1f, 0f, RaceEndFlashOutDuration);
            _flashing = false;
        }

        private void StopFlash()
        {
            StopAllCoroutines();
            if (!_flashing)
                return;
            _flashing = false;
            StartCoroutine(DrivableCar.FadePortalWhite(0f, 0f, 0f));
        }

        private void Play(DrivableCar car)
        {
            if (!CreateSystem())
                return;
            FollowCar(car);
            var layer = car.gameObject.layer;
            var transforms = _system.GetComponentsInChildren<Transform>(true);
            for (var index = 0; index < transforms.Length; index++)
                transforms[index].gameObject.layer = layer;
            _active = true;
            _system.Clear(true);
            _system.Play(true);
        }

        private void Clear()
        {
            StopFlash();
            _active = false;
            if (_system != null)
                _system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private bool CreateSystem()
        {
            if (_system != null)
                return true;
            if (_template == null)
            {
                foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
                {
                    if (bundle == null || !string.Equals(bundle.name, MainBundleName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    _template = bundle.LoadAsset<GameObject>(ConfettiAssetPath);
                    if (_template != null)
                        break;
                }
            }
            if (_template == null)
            {
                if (!_templateWarningLogged)
                {
                    _templateWarningLogged = true;
                    Debug.LogWarning("[Revline] revline-main is missing " + ConfettiAssetPath + ", so confetti is disabled.");
                }
                return false;
            }

            var instance = Instantiate(_template, transform, false);
            instance.name = "Revline Confetti Particles";
            _system = instance.GetComponentInChildren<ParticleSystem>(true);
            if (_system == null)
            {
                Destroy(instance);
                return false;
            }
            return true;
        }

        private void FollowCar(DrivableCar car)
        {
            _system.transform.SetPositionAndRotation(car.transform.position, Quaternion.identity);
        }

        private void LateUpdate()
        {
            if (!_active || _system == null)
                return;
            var car = CarController.Instance != null ? CarController.Instance.CurrentCar : null;
            if (car == null)
            {
                Clear();
                return;
            }
            FollowCar(car);
        }
    }
}
