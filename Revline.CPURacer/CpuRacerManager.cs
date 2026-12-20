using System;
using System.Collections.Generic;
using Revline.Common;
using Reptile;
using UnityEngine;

namespace Revline.CPURacer
{
    public sealed class CpuRacerManager : MonoBehaviour
    {
        private const string EnabledStatusText = "CPU Driver: Enabled";
        private const string PostRaceStatusText = "CPU Driver: Post Race";

        private enum CpuMode
        {
            Off,
            Enabled,
            PostRace
        }

        public static Func<List<Vector3>> RacePathProvider;

        private static CpuRacerManager _instance;
        private CpuDriver _driver;
        private DrivableCar _driverCar;
        private CpuMode _mode;

        public static void Initialize()
        {
            if (_instance != null)
                return;
            var gameObject = new GameObject("Revline CPU Racer");
            DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<CpuRacerManager>();
        }

        private void OnDestroy()
        {
            Disable();
            if (_instance == this)
                _instance = null;
        }

        private void Update()
        {
            var controller = CarController.Instance;
            var car = controller != null ? controller.CurrentCar : null;
            if (_driver != null && (_driverCar != car || !CanDrive(car)))
                Disable();
            if (car == null || Core.Instance == null || Core.Instance.IsCorePaused)
                return;
            if (!Input.GetKeyDown(KeyCode.Minus) && !Input.GetKeyDown(KeyCode.KeypadMinus))
                return;
            switch (_mode)
            {
                case CpuMode.Off:
                    if (!CanDrive(car))
                        return;
                    _driver = new CpuDriver(car, GetRacePath());
                    _driverCar = car;
                    car.ExternalDriver = _driver;
                    _mode = CpuMode.Enabled;
                    CarSpeedometerHud.SetDebugStatus(EnabledStatusText);
                    break;
                case CpuMode.Enabled:
                    _mode = CpuMode.PostRace;
                    CarCinematicCamera.Begin(car, _driver.PredictPosition);
                    CarSpeedometerHud.SetDebugStatus(PostRaceStatusText);
                    break;
                default:
                    Disable();
                    break;
            }
        }

        private void Disable()
        {
            if (_mode == CpuMode.PostRace)
                CarCinematicCamera.End();
            if (_driverCar != null && _driverCar.ExternalDriver == _driver)
                _driverCar.ExternalDriver = null;
            var wasActive = _driver != null;
            _driver = null;
            _driverCar = null;
            _mode = CpuMode.Off;
            if (wasActive)
                CarSpeedometerHud.SetDebugStatus(null);
        }

        private static bool CanDrive(DrivableCar car)
        {
            return car != null && DrivableCar.RevlineContributorDebugOptions && car.Driving && car.InCar && !car.NetworkTransformControlled && GetRacePath() != null;
        }

        private static List<Vector3> GetRacePath()
        {
            var path = RacePathProvider != null ? RacePathProvider() : null;
            return path != null && path.Count >= 2 ? path : null;
        }
    }
}
