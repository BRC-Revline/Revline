using HarmonyLib;
using Revline.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace Revline.AllCityNetwork
{
    public class Plugin
    {
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        public Plugin()
        {
            if (CarController.Config.AllCityNetworkIntegration)
            {
                var harmony = new Harmony("Revline.AllCityNetwork");
                harmony.PatchAll(typeof(Plugin).Assembly);
                NetworkController.Initialize();
                OnlineRaceManager.Initialize();
                QuickRaceManager.Initialize();
            }
        }
    }
}
